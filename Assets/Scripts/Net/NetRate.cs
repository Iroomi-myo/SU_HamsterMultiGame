using UnityEngine;

namespace Assets.Scripts
{
    // 초당 개수 제한(토큰 통, DP D-127). 호스트가 참가자 하나의 메시지 종류마다 하나씩 둔다. 꽉 찬 통(Burst)에서 시작해 초당 PerSecond개씩 채운다.
    public struct NetRate
    {
        public float Tokens;
        public float At;
        public bool Started;

        public bool Take(float perSecond, float burst, float now)
        {
            if (!Started)
            {
                Started = true;
                Tokens = burst;
            }
            else Tokens = Mathf.Min(burst, Tokens + Mathf.Max(0f, now - At) * perSecond);
            At = now;
            if (Tokens < 1f) return false;
            Tokens -= 1f;
            return true;
        }
    }
}
