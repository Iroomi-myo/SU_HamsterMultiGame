using UnityEngine;

namespace Assets.Scripts
{
    // 참가자: 받은 틱 묶음을 몇 개 모아 두고 일정한 속도로 꺼내 Step한다(DP D-55). 묶음이 고르지 않게 와도(흔들림) 경비·햄스터·보스·투사체의
    // 보간(Prev → 지금, Alpha)이 끊기지 않는다. 버퍼가 목표보다 많으면 조금 빨리(5%), 적으면 조금 늦게 꺼내 천천히 맞춘다.
    // 꺼낼 묶음이 떨어지면 다시 모으고 목표를 하나 늘린다(흔들리는 회선에 맞춘다). 10초 동안 떨어지지 않으면 목표를 하나 줄인다(지연을 줄인다).
    // 세상은 목표 틱 수만큼(기본 2틱 = 약 67ms) 더 늦게 보인다. 내 이동은 내가 정하므로 늦지 않는다.
    public sealed class NetPlayout
    {
        public const int MinTarget = 1;
        public const int StartTarget = 2;
        public const int MaxTarget = 6;
        public const float RelaxSeconds = 10f;
        public const float FastRate = 1.05f;
        public const float SlowRate = 0.95f;
        public const int FarBehind = 8;   // 목표보다 이만큼 넘게 밀리면(창을 내렸다 올림 등) 한 번에 따라잡는다

        public int Target = StartTarget;
        public bool Buffering = true;
        public float Accum;
        public int Starves;               // 묶음이 떨어진 횟수(로그용)

        private float _calmSince;

        // 새 판·스냅샷을 받았다. 목표는 그대로 두고 다시 모은다.
        public void Reset(float now)
        {
            Buffering = true;
            Accum = 0f;
            _calmSince = now;
        }

        // 이번 프레임에 꺼내 Step할 묶음 수.
        public int Advance(int queued, float dt, float tickDt, float now)
        {
            if (Buffering)
            {
                if (queued < Target) return 0;
                Buffering = false;
                Accum = tickDt;   // 바로 한 틱 꺼낸다. 모으는 동안 보이던 자리(Alpha 1)에서 끊기지 않고 이어진다
            }
            else Accum += dt * (queued > Target + 1 ? FastRate : queued < Target ? SlowRate : 1f);
            int n = 0;
            while (Accum >= tickDt && n < queued && n < NetProtocol.MaxCatchUpPerFrame)
            {
                Accum -= tickDt;
                n++;
            }
            int left = queued - n;
            if (left > Target + FarBehind) n += Mathf.Min(left - Target, NetProtocol.MaxCatchUpPerFrame);
            if (Accum >= tickDt && n >= queued)
            {
                Buffering = true;
                Accum = 0f;
                Starves++;
                if (Target < MaxTarget) Target++;
                _calmSince = now;
            }
            else if (now - _calmSince > RelaxSeconds)
            {
                if (Target > MinTarget) Target--;
                _calmSince = now;
            }
            return n;
        }

        public float Alpha(float tickDt) => Buffering ? 1f : Mathf.Clamp01(Accum / tickDt);
    }
}
