using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts
{
    // 지연·손실 흉내(개발 빌드, DP D-54, DP D-81). 받은 메시지를 NetLagSimulator가 정한 시각까지 들고 있다가 GameNetworkSystem에 돌려준다.
    // 10초마다 버린 입력, 다시 맞추기, 밀린 틱 최대를 Console에 남긴다.
    public sealed class NetLagRelay
    {
        public NetLagSimulator Lag = new NetLagSimulator();
        public int Dropped, Resyncs;

        private List<NetDelayed> _delayed = new List<NetDelayed>();
        private float _statsAt;
        private int _maxQueued;

        public bool Enabled => Lag.Enabled;
        public bool Any => _delayed.Count > 0;

        public void Hold(NetDelayed delayed) => _delayed.Add(delayed);

        public void Clear() => _delayed.Clear();

        // 때가 된 메시지를 하나씩 꺼낸다. 없으면 null.
        public NetDelayed TakeDue()
        {
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < _delayed.Count; i++)
            {
                if (_delayed[i].At > now) continue;
                var due = _delayed[i];
                _delayed.RemoveAt(i);
                return due;
            }
            return null;
        }

        public void NoteQueued(int queuedTicks)
        {
            if (queuedTicks > _maxQueued) _maxQueued = queuedTicks;
        }

        public void LogStats(int queuedTicks, bool online)
        {
            float now = Time.realtimeSinceStartup;
            NoteQueued(queuedTicks);
            if (now < _statsAt) return;
            if (_statsAt > 0f && online)
                Debug.Log($"[네트워크 지연 흉내] 지난 10초: 버린 입력 {Dropped}, 다시 맞추기 {Resyncs}, 밀린 틱 최대 {_maxQueued}, 늦추는 중 {_delayed.Count}");
            _statsAt = now + 10f;
            Dropped = 0;
            Resyncs = 0;
            _maxQueued = 0;
        }
    }
}
