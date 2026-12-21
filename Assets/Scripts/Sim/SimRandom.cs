namespace Assets.Scripts
{
    // 판의 난수(DP StoreRandom과 같은 자리). 상태가 판 상태(GameState)에 들어 있어 모두 같은 순서로 같은 값을 뽑는다.
    // 판의 규칙은 UnityEngine.Random이나 System.Random을 쓰지 않고 이것만 쓴다(아니면 판이 어긋난다).
    public sealed class SimRandom
    {
        public uint State;

        public SimRandom(uint seed)
        {
            State = seed != 0 ? seed : 0x9E3779B9u;
        }

        // 0 이상 1 미만(xorshift32).
        public double Next()
        {
            uint x = State;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            State = x;
            return x / 4294967296.0;
        }
    }
}
