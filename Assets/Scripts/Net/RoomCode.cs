using System.Text;

namespace Assets.Scripts
{
    // 호스트의 주소(IPv4)와 포트를 친구에게 불러 줄 방 코드로 바꾼다. 48비트(주소 32 + 포트 16)를 Crockford base32 10자 + 확인 1자로 쓰고 4자마다 '-'를 넣는다.
    // 읽을 때는 '-'·빈칸을 무시하고 소문자, O→0, I·L→1을 받아 준다. 잘못 친 코드는 확인 글자로 거른다.
    // 방 코드는 주소를 글자로 바꾼 것일 뿐이라 누구나 풀 수 있다(숨기는 용도가 아니다).
    public sealed class RoomCode
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const int Digits = 10;

        public string Encode(string address, ushort port)
        {
            if (!NetAddress.TryParseIPv4(address, out var ip)) return null;
            var b = ip.GetAddressBytes();
            ulong value = ((ulong)b[0] << 40) | ((ulong)b[1] << 32) | ((ulong)b[2] << 24) | ((ulong)b[3] << 16) | port;
            var chars = new char[Digits + 1];
            int check = 0;
            for (int i = Digits - 1; i >= 0; i--)
            {
                chars[i] = Alphabet[(int)(value & 31UL)];
                value >>= 5;
            }
            for (int i = 0; i < Digits; i++) check += Alphabet.IndexOf(chars[i]) * (i + 1);
            chars[Digits] = Alphabet[check % 32];
            var text = new StringBuilder();
            for (int i = 0; i < chars.Length; i++)
            {
                if (i > 0 && i % 4 == 0) text.Append('-');
                text.Append(chars[i]);
            }
            return text.ToString();
        }

        public bool TryDecode(string code, out string address, out ushort port)
        {
            address = null;
            port = 0;
            if (string.IsNullOrEmpty(code)) return false;
            var digits = new int[Digits + 1];
            int count = 0;
            foreach (char raw in code.ToUpperInvariant())
            {
                if (raw == '-' || raw == ' ') continue;
                char c = raw == 'O' ? '0' : raw == 'I' || raw == 'L' ? '1' : raw;
                int v = Alphabet.IndexOf(c);
                if (v < 0 || count > Digits) return false;
                digits[count++] = v;
            }
            if (count != Digits + 1) return false;
            int check = 0;
            ulong value = 0;
            for (int i = 0; i < Digits; i++)
            {
                value = (value << 5) | (uint)digits[i];
                check += digits[i] * (i + 1);
            }
            if (check % 32 != digits[Digits] || (value >> 48) != 0) return false;
            port = (ushort)(value & 0xFFFF);
            if (port == 0) return false;
            address = $"{(value >> 40) & 255}.{(value >> 32) & 255}.{(value >> 24) & 255}.{(value >> 16) & 255}";
            return true;
        }
    }
}
