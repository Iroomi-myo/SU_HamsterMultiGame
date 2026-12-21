using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Assets.Scripts
{
    // 문제 보고용 기록(DP GameLog에서 판 상태 남기기만 옮겼다).
    // 판 상태가 호스트와 어긋나면(해시 다름) 어긋난 틱의 판 상태를 글로 풀어 Logs/desync_시각_틱_host|client.txt로 남긴다(DumpState).
    // 호스트와 참가자가 같은 틱을 남기므로 두 파일을 비교하면 어느 값이 달랐는지 보인다. 폴더는 Application.persistentDataPath/Logs.
    // DP에 있는 실행 로그 파일(Console을 파일로), Sentry 보고는 아직 없다.
    public static class GameLog
    {
        private const int KeepDumps = 20;

        private static string _folder;

        public static string Folder => _folder;

        public static void Start()
        {
            try
            {
                _folder = Path.Combine(Application.persistentDataPath, "Logs");
                Directory.CreateDirectory(_folder);
            }
            catch (Exception error)
            {
                _folder = null;
                Debug.LogWarning("로그 폴더를 만들지 못했습니다: " + error.Message);
            }
        }

        public static void Stop()
        {
        }

        public static void DumpState(GameState state, int tick, string who, string note)
        {
            if (state == null || _folder == null) return;
            try
            {
                Prune("desync_*.txt", KeepDumps - 1);
                var text = new StringBuilder();
                text.AppendLine($"# Hamster {GameEdition.AppVersion} / 프로토콜 {NetProtocol.Version} / 틱 {tick} / {who} / {note}");
                Dump(text, "State", state, 0);
                string path = Path.Combine(_folder, $"desync_{DateTime.Now:yyyyMMdd_HHmmss}_t{tick}_{who}.txt");
                File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
                Debug.LogWarning("어긋난 판 상태를 남겼습니다: " + path);
            }
            catch (Exception error)
            {
                Debug.LogWarning("어긋난 판 상태를 남기지 못했습니다: " + error.Message);
            }
        }

        // 오래된 파일부터 지워 keep개만 남긴다.
        private static void Prune(string pattern, int keep)
        {
            var files = Directory.GetFiles(_folder, pattern);
            if (files.Length <= keep) return;
            Array.Sort(files, string.CompareOrdinal);   // 이름이 시각 순서다
            for (int i = 0; i < files.Length - keep; i++) File.Delete(files[i]);
        }

        // 값을 한 줄에 하나씩 글로 푼다. 판 상태는 같은 객체를 두 곳에서 가리키지 않으므로(SimStateCodec의 약속) 깊이만 막는다.
        private static void Dump(StringBuilder text, string name, object value, int depth)
        {
            string indent = new string(' ', depth * 2);
            if (value == null)
            {
                text.AppendLine($"{indent}{name}: null");
                return;
            }
            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is string)
            {
                text.AppendLine(value is float f ? $"{indent}{name}: {f:R}" : $"{indent}{name}: {value}");
                return;
            }
            if (value is Vector3 v)
            {
                text.AppendLine($"{indent}{name}: ({v.x:R}, {v.y:R}, {v.z:R})");
                return;
            }
            if (depth > 12)
            {
                text.AppendLine($"{indent}{name}: ...");
                return;
            }
            if (value is IDictionary dict)
            {
                text.AppendLine($"{indent}{name}: {dict.Count}개");
                foreach (DictionaryEntry entry in dict) Dump(text, "[" + entry.Key + "]", entry.Value, depth + 1);
                return;
            }
            if (value is IEnumerable list)
            {
                text.AppendLine($"{indent}{name}:");
                int index = 0;
                foreach (var item in list) Dump(text, "[" + index++ + "]", item, depth + 1);
                return;
            }
            text.AppendLine($"{indent}{name}:");
            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Array.Sort(fields, (a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (var field in fields)
            {
                if (type == typeof(GameState) && field.Name == nameof(GameState.Events)) continue;
                Dump(text, field.Name, field.GetValue(value), depth + 1);
            }
        }
    }
}
