using UnityEngine;

namespace Assets.Scripts
{
    // 개발 빌드에서 받은 메시지를 늦추고 버려 지연·손실 환경을 흉내 낸다(DP D-54). 값은 시트 Config Net의 Debug* 세 줄이고 0이면 꺼진다.
    // 한 방향 지연이다. 호스트는 참가자 입력·명령을, 참가자는 틱 묶음을 늦게 받는다. 입력(순서만 지키는 전송)은 손실 비율만큼 버리고,
    // 틱 묶음·명령(다시 보내는 전송)은 버리지 않고 다시 보낸 만큼(지연의 두 배) 더 늦춘다. 다시 보내는 전송은 순서가 바뀌지 않는다.
    public sealed class NetLagSimulator
    {
        public bool Enabled;
        public float Delay;     // 초
        public float Jitter;    // 초, ±
        public float Loss;      // 0~1

        private System.Random _random = new System.Random();
        private float _lastReliable;

        public void Configure(float delayMs, float jitterMs, float lossPercent)
        {
            Delay = Mathf.Max(0f, delayMs) / 1000f;
            Jitter = Mathf.Max(0f, jitterMs) / 1000f;
            Loss = Mathf.Clamp01(lossPercent / 100f);
            Enabled = Debug.isDebugBuild && (Delay > 0f || Jitter > 0f || Loss > 0f);
            if (Enabled) Debug.LogWarning($"네트워크 지연 흉내 켜짐: 한 방향 {delayMs}ms ±{jitterMs}ms, 손실 {lossPercent}%. 시트 Config Net.Debug*를 0으로 두면 꺼진다.");
        }

        public float ReliableAt(float now)
        {
            float at = now + OneWay();
            if (_random.NextDouble() < Loss) at += Delay * 2f + 0.05f;
            if (at < _lastReliable) at = _lastReliable;
            _lastReliable = at;
            return at;
        }

        public float UnreliableAt(float now) => now + OneWay();

        public bool Drop() => _random.NextDouble() < Loss;

        private float OneWay() => Mathf.Max(0f, Delay + (float)(_random.NextDouble() * 2.0 - 1.0) * Jitter);
    }
}
