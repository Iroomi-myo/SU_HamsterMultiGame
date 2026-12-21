using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Assets.Scripts
{
    // 호스트 쪽 일(DP D-51, DP D-52, DP D-81): 접속 승인, 참가자 목록, 틱마다 명령을 모아 Step하고 틱 묶음·해시를 보내기, 새 참가자에게 자리와 스냅샷 보내기,
    // 참가자의 입력·명령·다시 맞추기 요청·나가기 받기. 방의 수명(열기·닫기)은 GameNetworkSystem이 맡는다.
    public sealed class NetHost
    {
        public List<NetPeer> Peers = new List<NetPeer>();
        public List<SimCommand> Pending = new List<SimCommand>();   // 다음 틱에 넣을 나가기·끊김

        private GameNetworkSystem _net;
        private Dictionary<ulong, string> _approvedTokens = new Dictionary<ulong, string>();   // 승인했지만 아직 연결 완료 전
        private bool _hasPendingHash;
        private ulong _pendingHash;
        private List<ulong> _sendTo = new List<ulong>();
        private bool _rosterDirty;
        private NetMoveGuard _moves = new NetMoveGuard();
        private Dictionary<int, byte[]> _hashedStates = new Dictionary<int, byte[]>();   // 최근 해시 틱의 판 상태(어긋남 기록용, DP D-127)

        public NetHost(GameNetworkSystem net)
        {
            _net = net;
        }

        public void Reset()
        {
            Peers.Clear();
            _approvedTokens.Clear();
            Pending.Clear();
            _rosterDirty = false;
            _hashedStates.Clear();
        }

        // 방을 열었다. 접속 승인과 참가자 메시지를 받기 시작한다.
        public void Register(NetworkManager manager)
        {
            manager.ConnectionApprovalCallback = OnApproval;
            manager.OnClientConnectedCallback += OnClientConnected;
            manager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        public void RegisterMessages(CustomMessagingManager messages)
        {
            messages.RegisterNamedMessageHandler(NetProtocol.Input, OnInput);
            messages.RegisterNamedMessageHandler(NetProtocol.Command, OnCommand);
            messages.RegisterNamedMessageHandler(NetProtocol.Resync, OnResync);
            messages.RegisterNamedMessageHandler(NetProtocol.Bye, OnBye);
            messages.RegisterNamedMessageHandler(NetProtocol.Endpoint, OnEndpoint);
        }

        public void Unregister(NetworkManager manager)
        {
            manager.OnClientConnectedCallback -= OnClientConnected;
            manager.OnClientDisconnectCallback -= OnClientDisconnected;
            if (manager.ConnectionApprovalCallback != null) manager.ConnectionApprovalCallback = null;
        }

        // 호스트가 나간다: 판에 있는 참가자 중 새 호스트 후보의 맨 앞(NetCandidates: 붙을 수 있는 사람 먼저, 판 번호 순서)을 새 호스트로 알린다.
        // 없으면 판을 닫는다고 알린다.
        public void HandOver()
        {
            NetPeer next = null;
            var sim = _net.SimSource?.Invoke();
            if (sim != null)
            {
                int hostSlot = sim.State.Players.FindIndex(p => p.Token == _net.SessionToken);
                foreach (int slot in NetCandidates.Order(sim.State, hostSlot, EndpointOf))
                {
                    next = Peers.Find(x => x.Live && x.Slot == slot);
                    if (next != null) break;
                }
            }
            foreach (var peer in Peers)
            {
                if (!peer.Live) continue;
                if (next != null) _net.SendSmall(NetProtocol.Migrate, peer.ClientId, w => w.WriteValueSafe(next.Slot));
                else _net.SendSmall(NetProtocol.End, peer.ClientId, w => w.WriteValueSafe(NetProtocol.ReasonClosed));
            }
        }

        // 그 토큰의 참가자가 알려 준 주소. 모르면 null.
        public NetEndpointInfo? EndpointOf(string token)
        {
            var peer = Peers.Find(x => x.Token == token);
            return peer != null && peer.HasEndpoint ? peer.Endpoint : (NetEndpointInfo?)null;
        }

        // 지금 내 방에 있는 사람 수(나 포함, 스냅샷을 받은 참가자만).
        public int PlayerCount()
        {
            int count = 1;
            foreach (var peer in Peers) if (peer.Live) count++;
            return count;
        }

        // ---------- 접속 ----------

        private void OnApproval(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            if (request.ClientNetworkId == NetworkManager.ServerClientId)
            {
                response.Approved = true;
                return;
            }
            // 토큰은 참가자가 적어 보낸 값이고 확인할 방법이 없다(DP는 Steam이 확인한 계정과 비교했다). 남의 토큰을 알면 그 사람이 맡겨 둔 자리에 들어올 수 있다.
            string reason = CheckJoin(request.Payload, out string token);
            response.Approved = reason == null;
            response.Reason = reason;
            if (reason == null) _approvedTokens[request.ClientNetworkId] = token;
        }

        // 들어와도 되면 null, 아니면 거절 이유 키. 같은 토큰으로 맡아 둔 자리가 있으면 가득 차도 들어온다.
        private string CheckJoin(byte[] payload, out string token)
        {
            token = null;
            ushort version;
            string appVersion;
            int seed;
            int epoch;
            try
            {
                using (var r = new FastBufferReader(payload, Allocator.Temp))
                {
                    r.ReadValueSafe(out version);
                    r.ReadValueSafe(out appVersion);
                    r.ReadValueSafe(out token);
                    r.ReadValueSafe(out seed);
                    r.ReadValueSafe(out epoch);
                }
            }
            catch (Exception)
            {
                return NetProtocol.ReasonVersion;
            }
            var sim = _net.SimSource?.Invoke();
            if (version != NetProtocol.Version || appVersion != GameEdition.AppVersion || string.IsNullOrEmpty(token)) return NetProtocol.ReasonVersion;
            if (sim == null) return NetProtocol.ReasonNoGame;
            if (seed != sim.State.Seed) return NetProtocol.ReasonVersion;   // 맵 seed가 다르다(다른 빌드)
            if (token.Length > NetProtocol.MaxKeyLength) return NetProtocol.ReasonVersion;
            // 호스트 세대(DP D-127): 참가자가 나보다 뒤 세대의 호스트를 알면 나는 이미 버려진 옛 호스트다.
            if (epoch > _net.Epoch) return NetProtocol.ReasonStale;
            string joining = token;
            if (joining == _net.SessionToken || Peers.Exists(x => x.Token == joining) || _approvedTokens.ContainsValue(joining)) return NetProtocol.ReasonSameToken;   // 같은 사람이 이미 붙어 있다(호스트 자신 포함)
            bool held = false;
            int seats = 0;
            foreach (var p in sim.State.Players)
            {
                if (p.Present && p.Token == joining && joining != _net.SessionToken) held = true;   // 호스트가 바뀌어 다시 붙는 사람(곧 맡아 둔 자리가 된다)
                else if (p.Present) seats++;
                else if (p.ReserveTimer > 0f)
                {
                    if (p.Token == joining) held = true;
                    else seats++;
                }
            }
            if (held) return null;
            foreach (var peer in Peers) if (peer.Slot < 0) seats++;
            seats += _approvedTokens.Count;
            if (seats >= sim.MaxPlayers) return NetProtocol.ReasonFull;
            return null;
        }

        private void OnClientConnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return;
            if (!_approvedTokens.TryGetValue(clientId, out var token))
            {
                _net.Manager.DisconnectClient(clientId, NetProtocol.ReasonVersion);
                return;
            }
            _approvedTokens.Remove(clientId);
            Peers.Add(new NetPeer { ClientId = clientId, Token = token });
        }

        private void OnClientDisconnected(ulong clientId)
        {
            _approvedTokens.Remove(clientId);
            var peer = Peers.Find(x => x.ClientId == clientId);
            if (peer == null) return;
            Peers.Remove(peer);
            // 스스로 나가면(Bye) 자리를 비우고, 끊기면 자리를 맡아 둔다.
            if (peer.Slot >= 0) Pending.Add(peer.SaidBye ? SimCommand.Leave(peer.Slot) : SimCommand.Disconnect(peer.Slot));
            _rosterDirty = true;
        }

        // ---------- 틱 ----------

        // Step 전에 부른다. 참가·나가기·끊김과 참가자들의 입력·명령을 commands에 더하고, 이번 틱이 해시 틱이면 해시를 잰다.
        public void BeforeStep(GameSim sim, List<SimCommand> commands)
        {
            // 끊김·나가기를 참가보다 먼저 넣는다(새 호스트가 맡아 두려는 자리에 그 사람이 바로 돌아오는 경우).
            commands.AddRange(Pending);
            Pending.Clear();
            foreach (var peer in Peers)
            {
                if (peer.JoinQueued) continue;
                commands.Add(SimCommand.Join(peer.Token));
                peer.JoinQueued = true;
            }
            float now = Time.realtimeSinceStartup;
            foreach (var peer in Peers)
            {
                if (!peer.Live || peer.Slot < 0) continue;
                foreach (var cmd in peer.Commands)
                {
                    var c = cmd;
                    c.PlayerId = peer.Slot;   // 남의 자리로 보낸 명령을 막는다
                    commands.Add(c);
                }
                peer.Commands.Clear();
                if (!peer.HasInput || peer.LastInput.WasDead) continue;
                var input = peer.LastInput;
                if (peer.Slot < sim.State.Players.Count) _moves.Check(sim, sim.State.Players[peer.Slot], peer, ref input, now);
                bool interact = input.InteractCount != peer.ConsumedInteract;
                peer.ConsumedInteract = input.InteractCount;
                bool attack = input.Attack && now - peer.LastInputTime < NetProtocol.InputStaleSeconds;
                commands.Add(SimCommand.Input(peer.Slot, input.Position, input.YawDeg, input.PitchDeg, attack, interact, input.InteractHeld));
            }
            _hasPendingHash = false;
            if (sim.State.Tick % NetProtocol.HashInterval == 0 && AnyLive())
            {
                byte[] bytes = _net.Codec.Write(sim.State);
                _pendingHash = _net.Codec.Hash(bytes);
                _hasPendingHash = true;
                _hashedStates[sim.State.Tick] = bytes;
                _hashedStates.Remove(sim.State.Tick - NetProtocol.HashInterval * NetProtocol.KeptHashStates);
            }
        }

        // Step 뒤에 부른다. 이번 틱 묶음을 보내고, 참가가 처리된 참가자에게 자리와 스냅샷, 바뀐 명단을 보낸다.
        public void AfterStep(GameSim sim, List<SimCommand> commands)
        {
            var manager = _net.Manager;
            int tick = sim.State.Tick - 1;
            _sendTo.Clear();
            foreach (var peer in Peers) if (peer.Live) _sendTo.Add(peer.ClientId);
            if (_sendTo.Count > 0)
            {
                using (var w = new FastBufferWriter(512, Allocator.Temp, 64 * 1024))
                {
                    w.WriteValueSafe(tick);
                    w.WriteValueSafe(_hasPendingHash);
                    if (_hasPendingHash) w.WriteValueSafe(_pendingHash);
                    w.WriteValueSafe(commands.Count);
                    foreach (var cmd in commands) _net.Commands.Write(w, cmd);
                    manager.CustomMessagingManager.SendNamedMessage(NetProtocol.Tick, _sendTo, w, NetworkDelivery.ReliableFragmentedSequenced);
                }
            }

            foreach (var e in sim.State.Events)
            {
                if (e.Type != SimEventType.PlayerJoined && e.Type != SimEventType.PlayerReturned) continue;
                var peer = Peers.Find(x => x.Token == e.Key);
                if (peer == null)
                {
                    // 그 사이에 나갔다. 들어온 자리를 다음 틱에 다시 맡아 둔다.
                    if (e.Key != _net.SessionToken) Pending.Add(SimCommand.Disconnect(e.PlayerId));
                    continue;
                }
                peer.Slot = e.PlayerId;
                peer.NeedsSnapshot = true;
            }
            // 참가 명령을 넣었는데 자리를 못 받았으면(그 사이 가득 참) 내보낸다.
            for (int i = Peers.Count - 1; i >= 0; i--)
            {
                var peer = Peers[i];
                if (!peer.JoinQueued || peer.Slot >= 0 || !commands.Exists(c => c.Type == SimCommandType.Join && c.Key == peer.Token)) continue;
                manager.DisconnectClient(peer.ClientId, NetProtocol.ReasonFull);
                Peers.RemoveAt(i);
            }

            byte[] snapshot = null;
            foreach (var peer in Peers)
            {
                if (!peer.NeedsSnapshot) continue;
                if (snapshot == null) snapshot = _net.Codec.Compress(_net.Codec.Write(sim.State));
                SendSnapshot(peer, sim.State.Tick, snapshot);
                peer.NeedsSnapshot = false;
                peer.Live = true;
                _rosterDirty = true;
            }
            if (_rosterDirty) SendRoster(sim);
        }

        private bool AnyLive()
        {
            foreach (var peer in Peers) if (peer.Live) return true;
            return false;
        }

        // 명단: 지금 호스트 번호와 참가자마다 토큰·주소. 호스트가 사라지면 참가자들이 새 호스트를 찾는 데 쓴다.
        private void SendRoster(GameSim sim)
        {
            _rosterDirty = false;
            _sendTo.Clear();
            foreach (var peer in Peers) if (peer.Live) _sendTo.Add(peer.ClientId);
            if (_sendTo.Count == 0) return;
            int hostSlot = sim.State.Players.FindIndex(p => p.Token == _net.SessionToken);
            using (var w = new FastBufferWriter(256, Allocator.Temp, 16 * 1024))
            {
                w.WriteValueSafe(hostSlot);
                w.WriteValueSafe(_sendTo.Count);
                foreach (var peer in Peers)
                {
                    if (!peer.Live) continue;
                    w.WriteValueSafe(peer.Token);
                    w.WriteValueSafe(peer.HasEndpoint);
                    if (peer.HasEndpoint) peer.Endpoint.Write(w);
                }
                _net.Manager.CustomMessagingManager.SendNamedMessage(NetProtocol.Roster, _sendTo, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        // 자리·스냅샷 틱·길이를 먼저 보내고 조각을 이어 보낸다. 같은 순서 보장 채널이라 그 뒤의 틱 묶음은 스냅샷 다음에 도착한다.
        private void SendSnapshot(NetPeer peer, int tick, byte[] data)
        {
            int chunks = (data.Length + NetProtocol.SnapshotChunk - 1) / NetProtocol.SnapshotChunk;
            var messages = _net.Manager.CustomMessagingManager;
            using (var w = new FastBufferWriter(64, Allocator.Temp))
            {
                w.WriteValueSafe(peer.Slot);
                w.WriteValueSafe(tick);
                w.WriteValueSafe(data.Length);
                w.WriteValueSafe(chunks);
                w.WriteValueSafe(_net.Epoch);
                messages.SendNamedMessage(NetProtocol.Welcome, peer.ClientId, w, NetworkDelivery.ReliableFragmentedSequenced);
            }
            for (int i = 0; i < chunks; i++)
            {
                int offset = i * NetProtocol.SnapshotChunk;
                int size = Math.Min(NetProtocol.SnapshotChunk, data.Length - offset);
                using (var w = new FastBufferWriter(size + 16, Allocator.Temp))
                {
                    w.WriteValueSafe(i);
                    w.WriteValueSafe(size);
                    w.WriteBytesSafe(data, size, offset);
                    messages.SendNamedMessage(NetProtocol.Snapshot, peer.ClientId, w, NetworkDelivery.ReliableFragmentedSequenced);
                }
            }
        }

        // ---------- 받기 ----------

        private void OnInput(ulong sender, FastBufferReader r)
        {
            var peer = Peers.Find(x => x.ClientId == sender);
            if (peer == null) return;
            float now = Time.realtimeSinceStartup;
            if (!peer.InputRate.Take(NetProtocol.InputPerSecond, NetProtocol.InputBurst, now))
            {
                Drop(peer, now, "입력");
                return;
            }
            var input = new NetInput();
            byte flags;
            try
            {
                r.ReadValueSafe(out input.Seq);
                r.ReadValueSafe(out input.Position);
                r.ReadValueSafe(out input.YawDeg);
                r.ReadValueSafe(out input.PitchDeg);
                r.ReadValueSafe(out flags);
                r.ReadValueSafe(out input.InteractCount);
            }
            catch (Exception)
            {
                Drop(peer, now, "깨진 입력");
                return;
            }
            input.Attack = (flags & 1) != 0;
            input.InteractHeld = (flags & 2) != 0;
            input.WasDead = (flags & 4) != 0;
            var relay = _net.Relay;
            if (relay.Enabled)
            {
                if (relay.Lag.Drop())
                {
                    relay.Dropped++;
                    return;
                }
                relay.Hold(new NetDelayed { At = relay.Lag.UnreliableAt(Time.realtimeSinceStartup), Sender = sender, IsInput = true, Input = input });
                return;
            }
            ApplyInput(peer, input);
        }

        private void ApplyInput(NetPeer peer, NetInput input)
        {
            if (peer.HasInput && unchecked((int)(input.Seq - peer.LastInput.Seq)) <= 0) return;   // 늦게 온 옛 입력
            if (!peer.HasInput) peer.ConsumedInteract = input.InteractCount;   // 처음 입력의 누른 수는 이미 처리한 것으로 본다
            peer.LastInput = input;
            peer.LastInputTime = Time.realtimeSinceStartup;
            peer.HasInput = true;
        }

        // 지연 흉내로 늦춘 입력·명령이 때가 되었다.
        public void ApplyDelayed(NetDelayed delayed)
        {
            var peer = Peers.Find(x => x.ClientId == delayed.Sender);
            if (peer == null) return;
            if (delayed.IsInput) ApplyInput(peer, delayed.Input);
            else if (delayed.IsCommand) peer.Commands.Add(delayed.Command);
        }

        private void OnCommand(ulong sender, FastBufferReader r)
        {
            var peer = Peers.Find(x => x.ClientId == sender);
            if (peer == null) return;
            float now = Time.realtimeSinceStartup;
            if (!peer.CommandRate.Take(NetProtocol.CommandPerSecond, NetProtocol.CommandBurst, now))
            {
                Drop(peer, now, "명령");
                return;
            }
            SimCommand cmd;
            try
            {
                cmd = _net.Commands.Read(r);
            }
            catch (Exception)
            {
                Drop(peer, now, "깨진 명령");
                return;
            }
            // 참가자는 판 명령(Action)만 보낼 수 있다. 참가·나가기·끊김은 호스트만 만든다.
            if (cmd.Type != SimCommandType.Action) return;
            if (cmd.Key != null && cmd.Key.Length > NetProtocol.MaxKeyLength)
            {
                Drop(peer, now, "긴 명령");
                return;
            }
            var relay = _net.Relay;
            if (relay.Enabled) relay.Hold(new NetDelayed { At = relay.Lag.ReliableAt(Time.realtimeSinceStartup), Sender = sender, IsCommand = true, Command = cmd });
            else peer.Commands.Add(cmd);
        }

        private void OnResync(ulong sender, FastBufferReader r)
        {
            var peer = Peers.Find(x => x.ClientId == sender);
            if (peer == null || peer.Slot < 0) return;
            float now = Time.realtimeSinceStartup;
            int tick;
            try
            {
                r.ReadValueSafe(out tick);
            }
            catch (Exception)
            {
                Drop(peer, now, "깨진 다시 맞추기");
                return;
            }
            // 스냅샷을 이미 보낼 참이거나 방금 요청했으면 무시한다(스냅샷은 크다, DP D-127).
            if (peer.NeedsSnapshot || now - peer.LastResyncAt < NetProtocol.ResyncMinSeconds) return;
            peer.LastResyncAt = now;
            DumpDesync(peer.Slot, tick);
            peer.ResyncTimes.RemoveAll(t => now - t > NetProtocol.ResyncWindow);
            peer.ResyncTimes.Add(now);
            Debug.LogError($"참가자 {peer.Slot + 1}의 판 상태가 틱 {tick}에서 호스트와 다릅니다. 스냅샷을 다시 보냅니다({peer.ResyncTimes.Count}번째).");
            if (peer.ResyncTimes.Count > NetProtocol.MaxResyncs)
            {
                _net.Manager.DisconnectClient(peer.ClientId, NetProtocol.ReasonDesync);
                return;
            }
            peer.NeedsSnapshot = true;
        }

        // 참가자의 판이 tick에서 어긋났다: 그 틱의 내 판 상태를 글로 남긴다(참가자도 자기 것을 남긴다. 둘을 비교한다, DP D-127).
        private void DumpDesync(int slot, int tick)
        {
            if (!_hashedStates.TryGetValue(tick, out var bytes)) return;
            try
            {
                GameLog.DumpState(_net.Codec.Read(bytes), tick, "host", $"참가자 {slot + 1}이 어긋남");
            }
            catch (Exception error)
            {
                Debug.LogWarning("어긋난 판 상태를 풀지 못했습니다: " + error.Message);
            }
        }

        // 제한을 넘거나 깨진 메시지를 버렸다. 짧은 시간에 너무 많이 버리면 그 참가자를 내보낸다(DP D-127).
        private void Drop(NetPeer peer, float now, string what)
        {
            if (now - peer.DroppedSince > NetProtocol.FloodWindow)
            {
                peer.DroppedSince = now;
                peer.Dropped = 0;
            }
            peer.Dropped++;
            if (peer.Dropped == 1) Debug.LogWarning($"참가자 {peer.Slot + 1}의 메시지를 버렸습니다({what}).");
            if (peer.Dropped <= NetProtocol.FloodKickDrops) return;
            Debug.LogError($"참가자 {peer.Slot + 1}이 메시지를 너무 많이 보내 내보냅니다({what}, {NetProtocol.FloodWindow}초에 {peer.Dropped}개).");
            peer.Dropped = int.MinValue / 2;   // 끊김이 처리될 때까지 다시 내보내지 않는다
            _net.Manager.DisconnectClient(peer.ClientId, NetProtocol.ReasonFailed);
        }

        // 참가자가 호스트가 되면 붙을 주소를 알렸다. 명단에 실어 모두에게 돌린다.
        private void OnEndpoint(ulong sender, FastBufferReader r)
        {
            var peer = Peers.Find(x => x.ClientId == sender);
            if (peer == null) return;
            float now = Time.realtimeSinceStartup;
            if (!peer.CommandRate.Take(NetProtocol.CommandPerSecond, NetProtocol.CommandBurst, now))
            {
                Drop(peer, now, "주소");
                return;
            }
            NetEndpointInfo info;
            try
            {
                info = NetEndpointInfo.Read(r);
            }
            catch (Exception)
            {
                Drop(peer, now, "깨진 주소");
                return;
            }
            if ((info.ExternalAddress != null && info.ExternalAddress.Length > NetProtocol.MaxKeyLength) || (info.LanAddress != null && info.LanAddress.Length > NetProtocol.MaxKeyLength))
            {
                Drop(peer, now, "긴 주소");
                return;
            }
            info.Sanitize();
            peer.Endpoint = info;
            peer.HasEndpoint = true;
            _rosterDirty = true;
        }

        private void OnBye(ulong sender, FastBufferReader r)
        {
            var peer = Peers.Find(x => x.ClientId == sender);
            if (peer != null) peer.SaidBye = true;
        }

        // ---------- 연결 번호로 묻기 ----------

        // 그 연결의 판 자리. 판에 들어오지 않았으면 -1.
        public int SlotOfClient(ulong clientId)
        {
            foreach (var peer in Peers)
                if (peer.ClientId == clientId && peer.Live) return peer.Slot;
            return -1;
        }

        // 틱 묶음을 받는 참가자들의 연결 번호(except 빼고).
        public void LiveClients(List<ulong> into, ulong except)
        {
            into.Clear();
            foreach (var peer in Peers)
                if (peer.Live && peer.Slot >= 0 && peer.ClientId != except) into.Add(peer.ClientId);
        }
    }
}
