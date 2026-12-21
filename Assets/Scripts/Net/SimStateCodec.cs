using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.Serialization;

namespace Assets.Scripts
{
    // 판 상태(GameState) 전체를 바이트로 쓰고 읽는다(DP D-51). 필드를 리플렉션으로 이름 순서대로 따라가므로 GameState에 필드를 더해도 이 코드는 고치지 않는다.
    // 형식은 둘이다(DP D-80).
    // - Compact: 값만 이어 쓴다. 중간 참가 스냅샷과 어긋남 검사(해시)에 쓴다. 같은 빌드끼리만 읽는다(프로토콜 버전으로 막는다).
    // - Tagged: 저장 파일. 객체마다 필드 수를 쓰고, 필드마다 이름표(이름과 값 모양의 해시) + 길이 + 값을 쓴다. 그래서 빌드가 바뀌어도 읽는다.
    //   모르는 이름표(지운 필드)는 길이만큼 건너뛴다. 저장에 없는 필드(새 필드)는 생성자 기본값이다(매개변수 없는 생성자가 있으면 부른다).
    //   필드 이름을 바꾸면 [FormerlySavedAs("옛 이름")]을 단다. 필드의 값 모양(int→float 등)이 바뀌면 다른 필드로 보고 기본값이 된다.
    //   enum은 이름으로 쓴다. 지운 이름은 그 enum의 기본값(0)이 된다.
    // 다룰 수 있는 것: 기본형, string, enum, 구조체(Vector2·Vector3·StoreBox 등), sealed 클래스, 배열, List, Dictionary, HashSet.
    // 같은 객체를 두 곳에서 가리키면 읽을 때 둘로 나뉜다. GameState는 모든 객체를 한 곳에서만 가리키게 둔다.
    // 사전·집합은 키 순서로 쓴다. 그래서 같은 상태면 사전 안 순서가 달라도 바이트와 해시가 같다.
    // 이번 틱의 사건(GameState.Events)은 넣지 않는다.
    public sealed class SimStateCodec
    {
        private SimStateFormat _format;
        private Dictionary<Type, FieldInfo[]> _fields = new Dictionary<Type, FieldInfo[]>();
        private Dictionary<Type, uint[]> _tags = new Dictionary<Type, uint[]>();
        private Dictionary<Type, Dictionary<uint, FieldInfo>> _fieldsByTag = new Dictionary<Type, Dictionary<uint, FieldInfo>>();
        private Dictionary<Type, ConstructorInfo> _constructors = new Dictionary<Type, ConstructorInfo>();
        private Dictionary<Type, MethodInfo> _setAdd = new Dictionary<Type, MethodInfo>();

        public SimStateCodec(SimStateFormat format)
        {
            _format = format;
        }

        private bool Tagged => _format == SimStateFormat.Tagged;

        // ---------- 쓰기 ----------

        public byte[] Write(GameState state)
        {
            using (var stream = new MemoryStream(64 * 1024))
            using (var writer = new BinaryWriter(stream))
            {
                WriteValue(writer, typeof(GameState), state);
                writer.Flush();
                return stream.ToArray();
            }
        }

        private void WriteValue(BinaryWriter w, Type type, object value)
        {
            if (type.IsEnum)
            {
                if (Tagged) w.Write(value.ToString());
                else w.Write(Convert.ToInt64(value));
                return;
            }
            if (type.IsPrimitive)
            {
                WritePrimitive(w, type, value);
                return;
            }
            if (type == typeof(string))
            {
                w.Write(value != null);
                if (value != null) w.Write((string)value);
                return;
            }
            var nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null)
            {
                w.Write(value != null);
                if (value != null) WriteValue(w, nullable, value);
                return;
            }
            if (type.IsValueType)
            {
                WriteFields(w, type, value);
                return;
            }
            w.Write(value != null);
            if (value == null) return;
            if (value.GetType() != type) throw new NotSupportedException($"상태 코덱: {type.Name} 칸에 {value.GetType().Name}이 들어 있다. sealed 클래스만 쓴다.");
            if (type.IsArray)
            {
                var array = (Array)value;
                var element = type.GetElementType();
                w.Write(array.Length);
                foreach (var item in array) WriteValue(w, element, item);
                return;
            }
            if (type.IsGenericType)
            {
                var definition = type.GetGenericTypeDefinition();
                var args = type.GetGenericArguments();
                if (definition == typeof(List<>))
                {
                    var list = (IList)value;
                    w.Write(list.Count);
                    foreach (var item in list) WriteValue(w, args[0], item);
                    return;
                }
                // 사전·집합은 키 순서로 쓴다. 안의 순서는 넣고 뺀 이력에 따라 PC마다 달라질 수 있어 해시가 그것에 흔들리지 않게 한다.
                // 시뮬레이션도 사전을 돌 때 키 순서로 정렬해서 쓴다(PlayerLifeSystem, FriendlyFireSystem).
                if (definition == typeof(Dictionary<,>))
                {
                    var dict = (IDictionary)value;
                    var keys = new List<object>();
                    foreach (var key in dict.Keys) keys.Add(key);
                    keys.Sort(CompareKeys);
                    w.Write(keys.Count);
                    foreach (var key in keys)
                    {
                        WriteValue(w, args[0], key);
                        WriteValue(w, args[1], dict[key]);
                    }
                    return;
                }
                if (definition == typeof(HashSet<>))
                {
                    var items = new List<object>();
                    foreach (var item in (IEnumerable)value) items.Add(item);
                    items.Sort(CompareKeys);
                    w.Write(items.Count);
                    foreach (var item in items) WriteValue(w, args[0], item);
                    return;
                }
                throw new NotSupportedException("상태 코덱: 다루지 않는 모음 " + type.Name);
            }
            WriteFields(w, type, value);
        }

        private int CompareKeys(object a, object b)
        {
            if (a is string sa && b is string sb) return string.CompareOrdinal(sa, sb);
            return Comparer.Default.Compare(a, b);
        }

        private void WriteFields(BinaryWriter w, Type type, object value)
        {
            var fields = FieldsOf(type);
            if (!Tagged)
            {
                foreach (var field in fields) WriteValue(w, field.FieldType, field.GetValue(value));
                return;
            }
            // 이름표 + 길이 + 값. 길이는 값을 쓴 뒤 자리로 돌아가 채운다.
            var tags = TagsOf(type);
            var stream = w.BaseStream;
            w.Write(fields.Length);
            for (int i = 0; i < fields.Length; i++)
            {
                w.Write(tags[i]);
                w.Flush();
                long lengthAt = stream.Position;
                w.Write(0);
                WriteValue(w, fields[i].FieldType, fields[i].GetValue(value));
                w.Flush();
                long end = stream.Position;
                stream.Position = lengthAt;
                w.Write((int)(end - lengthAt - 4));
                w.Flush();
                stream.Position = end;
            }
        }

        private void WritePrimitive(BinaryWriter w, Type type, object value)
        {
            if (type == typeof(int)) w.Write((int)value);
            else if (type == typeof(float)) w.Write((float)value);
            else if (type == typeof(bool)) w.Write((bool)value);
            else if (type == typeof(uint)) w.Write((uint)value);
            else if (type == typeof(long)) w.Write((long)value);
            else if (type == typeof(ulong)) w.Write((ulong)value);
            else if (type == typeof(double)) w.Write((double)value);
            else if (type == typeof(short)) w.Write((short)value);
            else if (type == typeof(ushort)) w.Write((ushort)value);
            else if (type == typeof(byte)) w.Write((byte)value);
            else if (type == typeof(sbyte)) w.Write((sbyte)value);
            else if (type == typeof(char)) w.Write((char)value);
            else throw new NotSupportedException("상태 코덱: 다루지 않는 기본형 " + type.Name);
        }

        // ---------- 읽기 ----------

        public GameState Read(byte[] data)
        {
            using (var stream = new MemoryStream(data))
            using (var reader = new BinaryReader(stream))
            {
                var state = (GameState)ReadValue(reader, typeof(GameState));
                if (stream.Position != stream.Length) throw new InvalidDataException("상태 코덱: 남은 바이트가 있다(버전이 다른 빌드?)");
                state.Events = new List<SimEvent>();
                return state;
            }
        }

        private object ReadValue(BinaryReader r, Type type)
        {
            if (type.IsEnum) return Tagged ? ReadEnumName(r, type) : Enum.ToObject(type, r.ReadInt64());
            if (type.IsPrimitive) return ReadPrimitive(r, type);
            if (type == typeof(string)) return r.ReadBoolean() ? r.ReadString() : null;
            var nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null) return r.ReadBoolean() ? ReadValue(r, nullable) : null;
            if (type.IsValueType)
            {
                object boxed = Activator.CreateInstance(type);
                ReadFields(r, type, boxed);
                return boxed;
            }
            if (!r.ReadBoolean()) return null;
            if (type.IsArray)
            {
                var element = type.GetElementType();
                var array = Array.CreateInstance(element, ReadCount(r));
                for (int i = 0; i < array.Length; i++) array.SetValue(ReadValue(r, element), i);
                return array;
            }
            if (type.IsGenericType)
            {
                var definition = type.GetGenericTypeDefinition();
                var args = type.GetGenericArguments();
                if (definition == typeof(List<>))
                {
                    int count = ReadCount(r);
                    var list = (IList)Activator.CreateInstance(type, count);
                    for (int i = 0; i < count; i++) list.Add(ReadValue(r, args[0]));
                    return list;
                }
                if (definition == typeof(Dictionary<,>))
                {
                    int count = ReadCount(r);
                    var dict = (IDictionary)Activator.CreateInstance(type);
                    for (int i = 0; i < count; i++)
                    {
                        var key = ReadValue(r, args[0]);
                        dict[key] = ReadValue(r, args[1]);   // 지운 enum 이름이 기본값으로 겹쳐도 멈추지 않는다
                    }
                    return dict;
                }
                if (definition == typeof(HashSet<>))
                {
                    int count = ReadCount(r);
                    var set = Activator.CreateInstance(type);
                    var add = SetAdd(type);
                    var arg = new object[1];
                    for (int i = 0; i < count; i++)
                    {
                        arg[0] = ReadValue(r, args[0]);
                        add.Invoke(set, arg);
                    }
                    return set;
                }
                throw new NotSupportedException("상태 코덱: 다루지 않는 모음 " + type.Name);
            }
            // Compact: 생성자를 부르지 않고 만든 뒤 모든 칸을 채운다(SimRandom처럼 인자 있는 생성자만 있어도 된다).
            // Tagged: 저장에 없는 필드가 기본값을 갖도록 매개변수 없는 생성자가 있으면 부른다.
            var constructor = Tagged ? DefaultConstructor(type) : null;
            object obj = constructor != null ? constructor.Invoke(null) : FormatterServices.GetUninitializedObject(type);
            ReadFields(r, type, obj);
            return obj;
        }

        private void ReadFields(BinaryReader r, Type type, object target)
        {
            if (!Tagged)
            {
                foreach (var field in FieldsOf(type)) field.SetValue(target, ReadValue(r, field.FieldType));
                return;
            }
            var byTag = FieldsByTag(type);
            int count = ReadCount(r);
            for (int i = 0; i < count; i++)
            {
                uint tag = r.ReadUInt32();
                int length = r.ReadInt32();
                long start = r.BaseStream.Position;
                if (length < 0 || start + length > r.BaseStream.Length) throw new InvalidDataException("상태 코덱: 필드 길이가 맞지 않는다 " + length);
                if (byTag.TryGetValue(tag, out var field))
                {
                    field.SetValue(target, ReadValue(r, field.FieldType));
                    if (r.BaseStream.Position != start + length) throw new InvalidDataException("상태 코덱: 필드 " + type.Name + "." + field.Name + "의 길이가 맞지 않는다");
                }
                else r.BaseStream.Position = start + length;   // 지금 빌드에 없는 필드
            }
        }

        private object ReadEnumName(BinaryReader r, Type type)
        {
            string name = r.ReadString();
            try
            {
                return Enum.Parse(type, name);
            }
            catch (ArgumentException)
            {
                return Activator.CreateInstance(type);
            }
        }

        private int ReadCount(BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > 1 << 24) throw new InvalidDataException("상태 코덱: 개수가 맞지 않는다 " + count);
            return count;
        }

        private object ReadPrimitive(BinaryReader r, Type type)
        {
            if (type == typeof(int)) return r.ReadInt32();
            if (type == typeof(float)) return r.ReadSingle();
            if (type == typeof(bool)) return r.ReadBoolean();
            if (type == typeof(uint)) return r.ReadUInt32();
            if (type == typeof(long)) return r.ReadInt64();
            if (type == typeof(ulong)) return r.ReadUInt64();
            if (type == typeof(double)) return r.ReadDouble();
            if (type == typeof(short)) return r.ReadInt16();
            if (type == typeof(ushort)) return r.ReadUInt16();
            if (type == typeof(byte)) return r.ReadByte();
            if (type == typeof(sbyte)) return r.ReadSByte();
            if (type == typeof(char)) return r.ReadChar();
            throw new NotSupportedException("상태 코덱: 다루지 않는 기본형 " + type.Name);
        }

        // ---------- 필드 목록 ----------

        // 인스턴스 필드(공개·비공개)를 이름 순서로. GameState.Events와 [NonSerialized] 필드는 뺀다.
        private FieldInfo[] FieldsOf(Type type)
        {
            if (_fields.TryGetValue(type, out var cached)) return cached;
            var list = new List<FieldInfo>();
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.IsNotSerialized) continue;
                if (type == typeof(GameState) && field.Name == nameof(GameState.Events)) continue;
                if (typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                list.Add(field);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            var fields = list.ToArray();
            _fields[type] = fields;
            return fields;
        }

        // ---------- 이름표(Tagged) ----------

        // 필드마다 이름표. 이름과 값 모양을 함께 해시한다. 한 타입 안에서 겹치면 바로 알린다.
        private uint[] TagsOf(Type type)
        {
            if (_tags.TryGetValue(type, out var cached)) return cached;
            var fields = FieldsOf(type);
            var tags = new uint[fields.Length];
            for (int i = 0; i < fields.Length; i++) tags[i] = Tag(fields[i].Name, fields[i].FieldType);
            FieldsByTag(type);   // 이름표가 겹치는지 쓰기 전에 확인한다
            _tags[type] = tags;
            return tags;
        }

        // 읽기용: 지금 이름과 옛 이름([FormerlySavedAs])의 이름표 → 필드.
        private Dictionary<uint, FieldInfo> FieldsByTag(Type type)
        {
            if (_fieldsByTag.TryGetValue(type, out var cached)) return cached;
            var map = new Dictionary<uint, FieldInfo>();
            foreach (var field in FieldsOf(type))
            {
                AddTag(map, type, Tag(field.Name, field.FieldType), field);
                foreach (FormerlySavedAsAttribute old in field.GetCustomAttributes(typeof(FormerlySavedAsAttribute), false))
                    AddTag(map, type, Tag(old.OldName, field.FieldType), field);
            }
            _fieldsByTag[type] = map;
            return map;
        }

        private static void AddTag(Dictionary<uint, FieldInfo> map, Type type, uint tag, FieldInfo field)
        {
            if (map.TryGetValue(tag, out var other) && other != field)
                throw new InvalidOperationException($"상태 코덱: {type.Name}.{field.Name}와 {other.Name}의 이름표가 겹친다. 이름을 바꾼다.");
            map[tag] = field;
        }

        private static uint Tag(string name, Type fieldType)
        {
            string text = name + "|" + Shape(fieldType);
            uint hash = 2166136261u;
            foreach (char c in text)
            {
                hash ^= c;
                hash *= 16777619u;
            }
            return hash;
        }

        // 값 모양. 클래스·구조체 이름은 넣지 않아 타입 이름을 바꿔도 읽는다.
        private static string Shape(Type type)
        {
            if (type.IsEnum) return "enum";
            if (type.IsPrimitive) return type.Name;
            if (type == typeof(string)) return "string";
            var nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null) return "nullable<" + Shape(nullable) + ">";
            if (type.IsArray) return "array<" + Shape(type.GetElementType()) + ">";
            if (type.IsGenericType)
            {
                var definition = type.GetGenericTypeDefinition();
                var args = type.GetGenericArguments();
                if (definition == typeof(List<>)) return "list<" + Shape(args[0]) + ">";
                if (definition == typeof(Dictionary<,>)) return "dict<" + Shape(args[0]) + "," + Shape(args[1]) + ">";
                if (definition == typeof(HashSet<>)) return "set<" + Shape(args[0]) + ">";
            }
            return type.IsValueType ? "struct" : "object";
        }

        private ConstructorInfo DefaultConstructor(Type type)
        {
            if (!_constructors.TryGetValue(type, out var constructor))
            {
                constructor = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                _constructors[type] = constructor;
            }
            return constructor;
        }

        private MethodInfo SetAdd(Type type)
        {
            if (!_setAdd.TryGetValue(type, out var add))
            {
                add = type.GetMethod("Add");
                _setAdd[type] = add;
            }
            return add;
        }

        // ---------- 압축·해시 ----------

        public byte[] Compress(byte[] data)
        {
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Fastest, true)) gzip.Write(data, 0, data.Length);
                return output.ToArray();
            }
        }

        public byte[] Decompress(byte[] data)
        {
            using (var input = new MemoryStream(data))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                gzip.CopyTo(output);
                return output.ToArray();
            }
        }

        // FNV-1a 64비트. 같은 상태면 어느 PC에서나 같은 값이다.
        public ulong Hash(byte[] data)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < data.Length; i++)
            {
                hash ^= data[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }
    }
}
