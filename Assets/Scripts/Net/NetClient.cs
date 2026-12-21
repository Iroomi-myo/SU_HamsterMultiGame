using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts
{
    // 참가자 쪽 일(DP D-51, DP D-55, DP D-81): 자리와 스냅샷 받기(조각 모으기), 틱 묶음 받아 두기, 해시 비교와 다시 맞추기 요청,
    // 입력·명령 보내기, 판 닫힘·명단·호스트 이전 알림 받기. 연결의 수명과 호스트 이전은 GameNetworkSystem과 NetMigrator가 맡는다.
    public sealed class NetClient
    {
        public int HostSlot = -1;              // 지금 호스트의 판 번호(명단으로 안다)
        public bool AwaitHostRoster;           // 이전이 끝났다. 다음 명단의 호스트 번호를 알림으로 보인다

        private GameNetworkSystem _net;
        private int _snapshotTick = int.MinValue;
        private byte[] _snapshot;
        private bool[] _chunkSeen;
        private int _chunksLeft;
        private GameState _readyState;
        private List<NetTickBundle> _ticks = new List<NetTickBundle>();
        private uint _inputSeq;
        private byte _interactCount;
        private Dictionary<string, NetEndpointInfo> _endpoints = new Dictionary<string, NetEndpointInfo>();   // 명단: 토큰 → 그 사람이 호스트가 되면 붙을 주소

        public NetClient(GameNetworkSystem net)
        {
            _net = net;
        }

        public int QueuedTicks => _ticks.Count;

        public void Reset()
        {
            _snapshotTick = int.MinValue;
            _snapshot = null;
            _chunkSeen = null;
            _chunksLeft = 0;
            _readyState = null;
            _ticks.Clear();
            _inputSeq = 0;
            _interactCount = 0;
            HostSlot = -1;
            _endpoints.Clear();
        }

        // 명단에서 그 토큰의 주소. 모르면 null. 호스트를 잃은 뒤에도 남아 있다(새 호스트를 찾는 데 쓴다).
        public NetEndpointInfo? EndpointOf(string token) => token != null && _endpoints.TryGetValue(token, out var info) ? info : (NetEndpointInfo?)null;

        // 호스트 이전을 시작했다: 받던 것을 버린다.
        public void DropPending()
        {
            _ticks.Clear();
            _readyState = null;
            _snapshot = null;
        }

        // 새 호스트에 붙어 본다: 그 호스트의 틱부터 받는다.
        public void ForgetTicks()
        {
            _ticks.Clear();
            _snapshotTick = int.MinValue;
        }

        public void RegisterMessages(CustomMessagingManager messages)
        {
            messages.RegisterNamedMessageHandler(NetProtocol.Welcome, OnWelcome);
            messages.RegisterNamedMessageHandler(NetProtocol.Snapshot, OnSnapshot);
            messages.RegisterNamedMessageHandler(NetProtocol.Tick, OnTick);
            messages.RegisterNamedMessageHandler(NetProtocol.End, OnEnd);
            messages.RegisterNamedMessageHandler(NetProtocol.Roster, OnRoster);
            messages.RegisterNamedMessageHandler(NetProtocol.Migrate, OnMigrate);
        }

        // ---------- 받기 ----------

        private void OnWelcome(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out int slot);
            r.ReadValueSafe(out int tick);
            r.ReadValueSafe(out int length);
            r.ReadValueSafe(out int chunks);
            r.ReadValueSafe(out int epoch);
            if (length <= 0 || length > 64 * 1024 * 1024 || chunks <= 0) return;
            _net.Epoch = Math.Max(_net.Epoch, epoch);   // 이 호스트의 세대(DP D-127)
            _net.LocalSlot = slot;
            _snapshotTick = tick;
            _snapshot = new byte[length];
            _chunkSeen = new bool[chunks];
            _chunksLeft = chunks;
            _readyState = null;
            _net.LoadProgress = 0f;
            _ticks.Clear();   // 이 스냅샷보다 앞의 틱 묶음은 버린다
            if (_net.State == NetState.Playing) _net.Resyncing = true;
        }

        private void OnSnapshot(ulong sender, FastBufferReader r)
        {
            if (_snapshot == null) return;
            r.ReadValueSafe(out int index);
            r.ReadValueSafe(out int size);
            if (index < 0 || index >= _chunkSeen.Length || _chunkSeen[index]) return;
            int offset = index * NetProtocol.SnapshotChunk;
            if (size <= 0 || offset + size > _snapshot.Length) return;
            var chunk = new byte[size];
            r.ReadBytesSafe(ref chunk, size);
            Buffer.BlockCopy(chunk, 0, _snapshot, offset, size);
            _chunkSeen[index] = true;
            _chunksLeft--;
            _net.LoadProgress = 1f - (float)_chunksLeft / _chunkSeen.Length;
            if (_chunksLeft > 0) return;
            try
            {
                _readyState = _net.Codec.Read(_net.Codec.Decompress(_snapshot));
            }
            catch (Exception error)
            {
                Debug.LogError("스냅샷을 읽지 못했습니다: " + error.Message);
                _net.Migrator.Cancel();
                _net.Lose(NetProtocol.ReasonVersion);
            }
            _snapshot = null;
            _chunkSeen = null;
        }

        private void OnTick(ulong sender, FastBufferReader r)
        {
            var bundle = new NetTickBundle();
            r.ReadValueSafe(out bundle.Tick);
            r.ReadValueSafe(out bundle.HasHash);
            if (bundle.HasHash) r.ReadValueSafe(out bundle.Hash);
            r.ReadValueSafe(out int count);
            for (int i = 0; i < count; i++) bundle.Commands.Add(_net.Commands.Read(r));
            if (bundle.Tick < _snapshotTick) return;
            var relay = _net.Relay;
            if (relay.Enabled) relay.Hold(new NetDelayed { At = relay.Lag.ReliableAt(Time.realtimeSinceStartup), Bundle = bundle });
            else _ticks.Add(bundle);
        }

        // 지연 흉내로 늦춘 틱 묶음이 때가 되었다. 그 사이 스냅샷을 다시 받았거나 이전 중이면 버린다.
        public void ApplyDelayed(NetDelayed delayed)
        {
            if (delayed.Bundle.Tick >= _snapshotTick && !_net.Migrator.Active) _ticks.Add(delayed.Bundle);
        }

        private void OnEnd(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out string reason);
            _net.Lose(reason);
        }

        private void OnRoster(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out int hostSlot);
            r.ReadValueSafe(out int count);
            HostSlot = hostSlot;
            if (AwaitHostRoster)
            {
                AwaitHostRoster = false;
                _net.HostChangedSlot = hostSlot;
            }
            if (count < 0 || count > 64) return;
            _endpoints.Clear();
            for (int i = 0; i < count; i++)
            {
                r.ReadValueSafe(out string token);
                r.ReadValueSafe(out bool hasEndpoint);
                if (!hasEndpoint) continue;
                var info = NetEndpointInfo.Read(r);
                info.Sanitize();
                if (token != null) _endpoints[token] = info;
            }
        }

        private void OnMigrate(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out int slot);
            _net.Migrator.Begin(slot, true);
        }

        // ---------- 판(GameSession)이 쓰는 것 ----------

        // 스냅샷을 다 받았으면 한 번 돌려준다.
        public bool TakeSnapshot(out GameState state)
        {
            state = _readyState;
            if (state == null) return false;
            _readyState = null;
            return true;
        }

        // 받은 틱 묶음을 순서대로 하나 꺼낸다.
        public bool TryTakeTick(out NetTickBundle bundle)
        {
            bundle = null;
            if (_net.Resyncing || _net.State != NetState.Playing || _ticks.Count == 0) return false;
            bundle = _ticks[0];
            _ticks.RemoveAt(0);
            return true;
        }

        // Step 전에 부른다. 해시가 있는 묶음이면 내 상태와 비교해 다르면 스냅샷을 다시 달라고 하고 false.
        public bool CheckHash(GameSim sim, NetTickBundle bundle)
        {
            if (sim.State.Tick != bundle.Tick)
            {
                Debug.LogError($"틱이 맞지 않습니다(내 틱 {sim.State.Tick}, 받은 틱 {bundle.Tick}). 스냅샷을 다시 받습니다.");
                RequestResync(bundle.Tick);
                return false;
            }
            if (!bundle.HasHash) return true;
            ulong mine = _net.Codec.Hash(_net.Codec.Write(sim.State));
            if (mine == bundle.Hash) return true;
            Debug.LogError($"판 상태가 틱 {bundle.Tick}에서 호스트와 다릅니다. 스냅샷을 다시 받습니다.");
            GameLog.DumpState(sim.State, bundle.Tick, "client", $"플레이어 {_net.LocalSlot + 1}");   // 호스트도 같은 틱을 남긴다(DP D-127)
            RequestResync(bundle.Tick);
            return false;
        }

        private void RequestResync(int tick)
        {
            _net.Relay.Resyncs++;
            _net.Resyncing = true;
            _ticks.Clear();
            _net.SendSmall(NetProtocol.Resync, NetworkManager.ServerClientId, w => w.WriteValueSafe(tick));
        }

        // 이번 틱 입력을 호스트로 보낸다. 늦게 와도 되는 값이라 순서만 지키고 다시 보내지 않는다.
        public void SendInput(NetworkManager manager, Vector3 position, float yaw, float pitch, bool attack, bool interactPressed, bool interactHeld, bool dead)
        {
            if (interactPressed) _interactCount++;
            byte flags = (byte)((attack ? 1 : 0) | (interactHeld ? 2 : 0) | (dead ? 4 : 0));
            using (var w = new FastBufferWriter(64, Allocator.Temp))
            {
                w.WriteValueSafe(++_inputSeq);
                w.WriteValueSafe(position);
                w.WriteValueSafe(yaw);
                w.WriteValueSafe(pitch);
                w.WriteValueSafe(flags);
                w.WriteValueSafe(_interactCount);
                manager.CustomMessagingManager.SendNamedMessage(NetProtocol.Input, NetworkManager.ServerClientId, w, NetworkDelivery.UnreliableSequenced);
            }
        }

        // 내가 호스트가 되면 붙을 주소를 호스트에 알린다.
        public void SendEndpoint(NetworkManager manager, NetEndpointInfo info)
        {
            using (var w = new FastBufferWriter(256, Allocator.Temp))
            {
                info.Write(w);
                manager.CustomMessagingManager.SendNamedMessage(NetProtocol.Endpoint, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        // 판 명령(Action)을 호스트로 보낸다. 호스트가 다음 틱 묶음에 넣으면 모두에게 적용된다.
        public void SendCommand(NetworkManager manager, SimCommand command)
        {
            using (var w = new FastBufferWriter(256, Allocator.Temp))
            {
                _net.Commands.Write(w, command);
                manager.CustomMessagingManager.SendNamedMessage(NetProtocol.Command, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }
    }
}
