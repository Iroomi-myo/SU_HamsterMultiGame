using System;
using System.Collections.Generic;
using Assets.Scripts;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using Object = UnityEngine.Object;

// 앱의 네트워크 수명 주기(DP D-51, D-52에서 옮김). 방식은 명령 중계·결정적 시뮬레이션이다. 모두가 같은 GameSim을 돌리고, 호스트가 틱마다 모든 사람의 명령을 모아 보내면 모두 같은 순서로 Step한다.
// - 전송: 직접 IP(NGO의 UnityTransport, UDP). Steam은 쓰지 않는다(햄스터 허브 P-07). 호스트는 포트를 열어 듣고 참가자는 호스트의 주소와 포트로 붙는다.
// - 방 코드: 호스트의 주소와 포트를 글자로 바꾼 것(RoomCode). 참가 칸에는 방 코드나 "주소:포트"를 넣는다.
// - 자동 포트 포워딩(NetPortMapper, UPnP): 방을 열면 공유기에 포트를 열어 달라고 요청한다. 되면 방 코드는 바깥 주소이고 인터넷에서 들어올 수 있다.
//   안 되면 방 코드는 안쪽 주소라 같은 네트워크에서만 들어올 수 있다(PortStatus, PortFail).
// - 참가자는 틱마다 입력을 보내고, 그 밖의 판 명령(Action)은 따로 보낸다. 자기 Step은 호스트의 틱 묶음이 와야 한다.
// - 진행 중인 판에 들어오면 호스트가 참가 명령을 넣고, 그 틱 뒤의 전체 상태(SimStateCodec 스냅샷)를 보낸다.
// - 연결이 끊기면 자리를 맡아 두고(Disconnect), 같은 토큰(SessionToken)으로 돌아오면 그 자리로 돌려준다. 스스로 나가면(Bye) 자리를 비운다.
// - 호스트가 나가거나 끊기면 남은 사람 중 한 명이 새 호스트가 되고 나머지는 그쪽으로 다시 붙는다(NetMigrator). 그러려고 참가자도 자동 포트 포워딩을 해 두고 주소를 알린다.
// - 호스트는 HashInterval 틱마다 상태 해시를 틱 묶음에 넣고, 참가자는 자기 상태와 비교해 다르면 스냅샷을 다시 받는다.
// 일은 나눠 맡긴다(DP D-81): 호스트 쪽(NetHost), 참가자 쪽(NetClient), 호스트 이전(NetMigrator), 명령 읽고 쓰기(NetCommandCodec), 지연 흉내(NetLagRelay).
// 이 클래스는 방의 수명(열기·참가·나가기·끝남)과 NGO 오브젝트, 바깥에 보이는 상태를 맡는다.
// NetworkObject·RPC·씬 동기화는 쓰지 않고 NGO의 접속 승인과 이름 붙은 메시지(CustomMessagingManager)만 쓴다. 메시지는 NetProtocol, 정리는 Docs/Network.md.
public sealed class GameNetworkSystem
{
    public const string TokenPref = "hm_player_token";
    public const string TokenArgument = "-playerToken";

    public bool IsInitialized;

    public RoomCode Codes = new RoomCode();
    public NetPortMapper Ports = new NetPortMapper();
    public Func<GameSim> SimSource;    // 지금 판. GameSession이 정한다. 판이 없으면(타이틀) 참가를 거절한다
    public Action DrainTicks;          // 참가자: 받아 둔 틱 묶음을 모두 Step한다(호스트 이전 직전, DP D-127). GameSession이 정한다

    public NetState State;
    public string EndReasonKey;        // 마지막으로 판이 끝나거나 접속하지 못한 이유(글 키). 타이틀이 보여 준다
    public bool RoomCodeCopied;        // 방 코드를 클립보드에 넣었다. 화면이 보인다
    public string RoomAddress;         // 방 코드. 호스트: 친구가 넣을 코드(포트 포워딩이 끝나면 바깥 주소로 바뀐다). 참가자: 들어온 코드
    public string RoomEndpoint;        // 방 코드가 가리키는 "주소:포트". 방 코드 대신 넣어도 된다
    public int LocalSlot = -1;         // 참가자: 판의 내 플레이어 번호
    public float LoadProgress;         // 참가자: 스냅샷을 받은 비율(0~1)
    public bool Resyncing;             // 참가자: 해시가 달라 스냅샷을 다시 기다린다(Step하지 않는다)
    public int HostChangedSlot = -1;   // 호스트가 바뀌었다(이전·복구). 화면이 보인다
    public string SessionToken;        // 나를 알아보는 값. 이 PC에 한 번 만들어 저장한다(끊겼다 돌아오면 같은 자리를 받는다)
    public int Epoch;                  // 호스트 세대(DP D-127). 방을 열면 1, 호스트가 바뀔 때마다 새 호스트가 아는 값 + 1. 참가자는 Welcome으로 받는다
    public ushort ListenPort;          // 내가 듣는(호스트) 또는 호스트가 되면 들을(참가자) UDP 포트

    // 나눠 맡은 일(DP D-81). 같은 어셈블리의 도우미만 쓴다.
    internal SimStateCodec Codec = new SimStateCodec(SimStateFormat.Compact);
    internal NetCommandCodec Commands = new NetCommandCodec();
    internal NetLagRelay Relay = new NetLagRelay();
    internal NetHost Host;
    internal NetClient Client;
    internal NetMigrator Migrator;
    internal bool Leaving;             // 우리가 끝내는 중이라 끊김을 장애로 보지 않는다
    internal string HostAddress;       // 참가자: 지금 붙어 있는 호스트
    internal ushort HostPort;

    private GameObject _object;
    private NetworkManager _manager;
    private UnityTransport _transport;
    private bool _lost;                // 의도하지 않게 끝났다. 판(GameSession)이 TakeLost로 읽고 타이틀로 돌아간다
    private bool _destroyWhenStopped;  // NGO 종료가 끝나면 오브젝트를 지운다(세션은 이어질 수 있다: 이전)
    private int _seed;
    private bool _joinedPrivately;     // 참가자: 처음에 호스트의 안쪽 주소로 붙었다(호스트와 같은 네트워크)
    private bool _copyWhenReady;       // 방을 열었다. 방 코드가 정해지면 클립보드에 한 번 넣는다

    public GameNetworkSystem()
    {
        Host = new NetHost(this);
        Client = new NetClient(this);
        Migrator = new NetMigrator(this);
    }

    public bool IsHost => State == NetState.Hosting;
    public bool IsClient => State == NetState.Connecting || State == NetState.Loading || State == NetState.Playing || State == NetState.Migrating;
    public bool Online => State != NetState.Offline;
    public NetPortStatus PortStatus => Ports.Status;
    public NetPortFail PortFail => Ports.Fail;
    public NetLagSimulator Lag => Relay.Lag;   // 지연·손실 흉내(개발 빌드, DP D-54)
    internal NetworkManager Manager => _manager;

    public void Initialize()
    {
        if (IsInitialized) return;
        State = NetState.Offline;
        SessionToken = LoadToken();
        IsInitialized = true;
    }

    // 나를 알아보는 값. 한 PC에서 빌드 두 개를 띄워 확인할 때는 값이 같아 서로 들어가지 못하므로, 한쪽을 "-playerToken 아무값"으로 실행한다.
    // (에디터와 빌드는 저장 위치가 달라 값이 다르다.)
    private string LoadToken()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == TokenArgument && args[i + 1].Length > 0 && args[i + 1].Length <= NetProtocol.MaxKeyLength) return args[i + 1];
        string token = PlayerPrefs.GetString(TokenPref, "");
        if (token.Length != 32)
        {
            token = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(TokenPref, token);
            PlayerPrefs.Save();
        }
        return token;
    }

    // 프레임마다 Main이 부른다. NGO 종료가 끝나면 오브젝트를 지우고, 호스트를 찾는 중이면 다음 시도를 하고, 자동 포트 포워딩의 결과를 받는다.
    public void Tick()
    {
        if (_destroyWhenStopped && (_manager == null || (!_manager.ShutdownInProgress && !_manager.IsListening)))
        {
            DestroyManager();
            _destroyWhenStopped = false;
        }
        if (State == NetState.Closing && _manager == null) FinishClosing();
        if (State == NetState.Migrating) Migrator.Update();
        if (Relay.Any) ReleaseDelayed();
        if (Ports.Tick()) OnPortsFinished();
        if (Relay.Enabled) Relay.LogStats(Client.QueuedTicks, Online);
    }

    // 지연 흉내로 늦춘 받은 메시지 중 때가 된 것을 처리한다(DP D-54).
    private void ReleaseDelayed()
    {
        NetDelayed due;
        while ((due = Relay.TakeDue()) != null)
        {
            if (due.Bundle != null) Client.ApplyDelayed(due);
            else Host.ApplyDelayed(due);
        }
        Relay.NoteQueued(Client.QueuedTicks);
    }

    // 자동 포트 포워딩이 끝났다(성공이든 실패든). 호스트면 방 코드를 정하고, 참가자면 내 주소를 호스트에 알린다.
    private void OnPortsFinished()
    {
        if (State == NetState.Hosting) UpdateRoomAddress(true);
        else if (State == NetState.Playing) SendEndpoint();
    }

    // ---------- 시작 ----------

    // 방을 연다(게임 만들기 → 멀티). 듣기 시작하고 자동 포트 포워딩을 요청한다.
    public bool HostGame()
    {
        if (!IsInitialized || Online) return false;
        EndReasonKey = null;
        ListenPort = NetAddress.FreeUdpPort(NetAddress.DefaultPort, NetAddress.PortTries);
        if (ListenPort == 0)
        {
            EndReasonKey = NetProtocol.ReasonNoPort;
            return false;
        }
        Epoch = 1;
        _joinedPrivately = false;
        _copyWhenReady = true;
        RoomCodeCopied = false;
        if (!StartHosting()) return false;
        return true;
    }

    // ListenPort에서 듣기 시작한다(방 열기, 새 호스트 되기).
    internal bool StartHosting()
    {
        if (ListenPort == 0) ListenPort = NetAddress.FreeUdpPort(NetAddress.DefaultPort, NetAddress.PortTries);
        CreateManager();
        _transport.SetConnectionData("127.0.0.1", ListenPort, "0.0.0.0");   // 모든 랜카드에서 듣는다
        Host.Register(_manager);
        if (!_manager.StartHost())
        {
            Debug.LogError($"방을 열지 못했습니다(UDP 포트 {ListenPort}).");
            EndReasonKey = NetProtocol.ReasonFailed;
            DestroyManager();
            ResetSession();
            return false;
        }
        Host.RegisterMessages(_manager.CustomMessagingManager);
        State = NetState.Hosting;
        Ports.Begin(ListenPort);   // 이미 같은 포트로 열어 뒀으면(참가자였다가 호스트가 됨) 그대로 쓴다
        UpdateRoomAddress(Ports.Status != NetPortStatus.Working);
        return true;
    }

    // 호스트: 방 코드를 지금 아는 주소로 정한다. 포트 포워딩이 됐으면 바깥 주소, 아니면 안쪽 주소.
    // final(포트 포워딩의 결과가 나왔다)이고 방을 직접 연 것이면 클립보드에 한 번 넣는다(메신저에 붙여 넣게). 호스트를 이어받았을 때는 넣지 않는다.
    private void UpdateRoomAddress(bool final)
    {
        bool open = Ports.Status == NetPortStatus.Open;
        string address = open ? Ports.ExternalAddress : Ports.LanAddress ?? NetAddress.LocalLanAddress();
        ushort port = open ? Ports.ExternalPort : ListenPort;
        RoomAddress = Codes.Encode(address, port);
        RoomEndpoint = address + ":" + port;
        if (!final || !_copyWhenReady || RoomAddress == null) return;
        _copyWhenReady = false;
        GUIUtility.systemCopyBuffer = RoomAddress;
        RoomCodeCopied = true;
    }

    // 호스트의 주소와 포트로 참가한다(방 코드를 푼 값, 또는 직접 넣은 "주소:포트").
    public bool JoinAddress(string address, ushort port, int seed)
    {
        if (!IsInitialized || Online) return false;
        if (!NetAddress.TryParseIPv4(address, out _) || port == 0)
        {
            EndReasonKey = NetProtocol.ReasonFailed;
            return false;
        }
        EndReasonKey = null;
        _seed = seed;
        Epoch = 0;
        RoomAddress = Codes.Encode(address, port);
        RoomEndpoint = address + ":" + port;
        RoomCodeCopied = false;
        ResetSession();
        _joinedPrivately = NetAddress.IsPrivate(address);
        _copyWhenReady = false;
        // 호스트가 사라지면 내가 이어받을 수 있게 들을 포트를 정하고 열어 달라고 요청해 둔다.
        ListenPort = NetAddress.AnyFreeUdpPort();
        if (ListenPort != 0) Ports.Begin(ListenPort);
        State = NetState.Connecting;
        if (!Connect(address, port))
        {
            Fail(NetProtocol.ReasonFailed);
            return false;
        }
        return true;
    }

    // NGO 참가자를 시작한다(처음 참가, 호스트 이전 중 후보에 붙어 보기).
    internal bool Connect(string address, ushort port)
    {
        CreateManager();
        _transport.SetConnectionData(address, port);
        HostAddress = address;
        HostPort = port;
        _manager.NetworkConfig.ConnectionData = ApprovalPayload(_seed);
        _manager.OnClientConnectedCallback += OnClientConnected;
        _manager.OnClientDisconnectCallback += OnClientDisconnected;
        if (!_manager.StartClient())
        {
            DestroyManager();
            return false;
        }
        Client.RegisterMessages(_manager.CustomMessagingManager);
        if (!Migrator.Active) State = NetState.Connecting;
        return true;
    }

    private void CreateManager()
    {
        _destroyWhenStopped = false;   // 옛 오브젝트를 다 지운 뒤에만 부른다
        _object = new GameObject("NetworkManager");
        Object.DontDestroyOnLoad(_object);
        _transport = _object.AddComponent<UnityTransport>();
        _transport.ConnectTimeoutMS = NetProtocol.ConnectTimeoutMs;
        _transport.MaxConnectAttempts = NetProtocol.ConnectAttempts;
        _transport.DisconnectTimeoutMS = NetProtocol.DisconnectTimeoutMs;
        _manager = _object.AddComponent<NetworkManager>();
        if (_manager.NetworkConfig == null) _manager.NetworkConfig = new NetworkConfig();
        var config = _manager.NetworkConfig;
        config.NetworkTransport = _transport;
        config.ConnectionApproval = true;
        config.EnableSceneManagement = false;    // 씬은 각자 연다(게임 씬은 seed로 같은 배치)
        config.ProtocolVersion = NetProtocol.Version;
        config.TickRate = 30;
        config.PlayerPrefab = null;
        config.AutoSpawnPlayerPrefabClientSide = false;
        Leaving = false;
        _lost = false;
    }

    // NGO 오브젝트만 지운다(세션 상태는 ResetSession).
    private void DestroyManager()
    {
        if (_manager != null)
        {
            Host.Unregister(_manager);
            _manager.OnClientConnectedCallback -= OnClientConnected;
            _manager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
        if (_object != null) Object.Destroy(_object);
        _object = null;
        _manager = null;
        _transport = null;
    }

    private void ResetSession()
    {
        Host.Reset();
        Client.Reset();
        Migrator.Reset();
        Relay.Clear();
        LocalSlot = -1;
        LoadProgress = 0f;
        Resyncing = false;
        HostAddress = null;
        HostPort = 0;
        HostChangedSlot = -1;
    }

    // NGO를 멈추고 다 멈추면 지운다.
    internal void StopManager(bool discard = false)
    {
        if (_manager != null && !_manager.ShutdownInProgress && (_manager.IsListening || _manager.IsClient || _manager.IsServer)) _manager.Shutdown(discard);
        _destroyWhenStopped = true;
    }

    // ---------- 끝내기 ----------

    // 판에서 나간다. 참가자면 호스트에 나간다고 알리고(자리를 비운다), 호스트면 남은 사람에게 새 호스트를 정해 알린 뒤 끝낸다.
    public void Leave()
    {
        if (!Online || State == NetState.Closing) return;
        Leaving = true;
        Migrator.Cancel();
        if (_manager != null && _manager.IsListening)
        {
            if (State == NetState.Hosting) Host.HandOver();
            else if (State == NetState.Playing) SendSmall(NetProtocol.Bye, NetworkManager.ServerClientId, w => w.WriteValueSafe(true));
        }
        StopManager();
        State = NetState.Closing;
        Ports.Release();
    }

    // 의도하지 않게 끝났으면(호스트가 닫음, 연결 끊김, 접속 거절) 한 번 true. 판은 타이틀로 돌아간다.
    public bool TakeLost()
    {
        if (!_lost) return false;
        _lost = false;
        return true;
    }

    internal void Fail(string reasonKey)
    {
        Leaving = false;
        Lose(reasonKey);
    }

    internal void Lose(string reasonKey)
    {
        if (Leaving) return;
        Debug.LogWarning($"네트워크 판이 끝났습니다: {reasonKey ?? NetProtocol.ReasonLost} (상태 {State}, 세대 {Epoch})");
        EndReasonKey = string.IsNullOrEmpty(reasonKey) ? NetProtocol.ReasonLost : reasonKey;
        _lost = true;
        Leaving = true;
        StopManager();
        State = NetState.Closing;
        Ports.Release();
    }

    private void FinishClosing()
    {
        if (_manager != null) DestroyManager();
        ResetSession();
        State = NetState.Offline;
        RoomAddress = null;
        RoomEndpoint = null;
        RoomCodeCopied = false;
    }

    // ---------- 참가자: 연결 ----------

    private byte[] ApprovalPayload(int seed)
    {
        using (var w = new FastBufferWriter(256, Allocator.Temp))
        {
            w.WriteValueSafe(NetProtocol.Version);
            w.WriteValueSafe(GameEdition.AppVersion);   // 앱 버전 + 빌드 종류
            w.WriteValueSafe(SessionToken);
            w.WriteValueSafe(seed);
            w.WriteValueSafe(Epoch);               // 내가 아는 호스트 세대(DP D-127)
            return w.ToArray();
        }
    }

    private void OnClientConnected(ulong clientId)
    {
        if (clientId != _manager.LocalClientId) return;
        if (Migrator.Active) return;   // 새 호스트에 붙었다. 스냅샷이 오면 이전이 끝난다
        State = NetState.Loading;
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (_manager == null || Leaving) return;
        if (clientId != _manager.LocalClientId && clientId != NetworkManager.ServerClientId) return;
        string reason = _manager.DisconnectReason;
        bool refused = reason != null && reason.StartsWith("KEY_");
        // 새 호스트에 붙어 보다 실패했으면 다음 후보로.
        if (Migrator.Active)
        {
            if (reason == NetProtocol.ReasonStale)
            {
                Migrator.Skip();   // 버려진 옛 호스트다. 다시 붙어 보지 않고 다음 후보로
                return;
            }
            if (refused && reason != NetProtocol.ReasonNoGame)
            {
                Migrator.Cancel();
                Lose(reason);
            }
            else Migrator.RetryOrNext();
            return;
        }
        // 판 중에 호스트가 사라졌다(거절·내보내기가 아님): 새 호스트를 찾는다.
        if (State == NetState.Playing && !refused)
        {
            Migrator.Begin(-1, false);
            return;
        }
        Lose(refused ? reason : State == NetState.Connecting ? NetProtocol.ReasonFailed : NetProtocol.ReasonLost);
    }

    // 내가 호스트가 되면 다른 사람이 붙을 주소(지금 아는 만큼).
    internal NetEndpointInfo LocalEndpoint()
    {
        bool open = Ports.Status == NetPortStatus.Open;
        return new NetEndpointInfo
        {
            HasExternal = open,
            ExternalAddress = open ? Ports.ExternalAddress : "",
            ExternalPort = open ? Ports.ExternalPort : (ushort)0,
            LanAddress = ListenPort != 0 ? Ports.LanAddress ?? NetAddress.LocalLanAddress() : "",
            LanPort = ListenPort,
            JoinedPrivately = _joinedPrivately,
        };
    }

    private void SendEndpoint()
    {
        if (State != NetState.Playing || _manager == null || !_manager.IsListening) return;
        Client.SendEndpoint(_manager, LocalEndpoint());
    }

    // ---------- 참가자: 판(GameSession)이 쓰는 것 ----------

    // 스냅샷을 다 받았으면 한 번 돌려준다. 판(GameSession)이 이 상태로 시작하거나 다시 맞춘다.
    public bool TakeSnapshot(out GameState state)
    {
        if (!Client.TakeSnapshot(out state)) return false;
        Resyncing = false;
        bool joined = State != NetState.Playing;   // 처음 들어왔거나 새 호스트에 붙었다(다시 맞추기가 아니다)
        if (Migrator.Active)
        {
            Migrator.Cancel();
            Client.AwaitHostRoster = true;   // 새 호스트 번호는 스냅샷 뒤에 오는 명단으로 안다(알림용)
        }
        State = NetState.Playing;
        if (joined) SendEndpoint();   // 이 호스트에 내 주소를 알린다(포트 포워딩이 아직이면 끝났을 때 다시 보낸다)
        return true;
    }

    public int QueuedTicks => Client.QueuedTicks;

    // 받은 틱 묶음을 순서대로 하나 꺼낸다.
    public bool TryTakeTick(out NetTickBundle bundle) => Client.TryTakeTick(out bundle);

    // Step 전에 부른다. 해시가 있는 묶음이면 내 상태와 비교해 다르면 스냅샷을 다시 달라고 하고 false.
    public bool CheckHash(GameSim sim, NetTickBundle bundle) => Client.CheckHash(sim, bundle);

    // 참가자: 이번 틱 입력을 호스트로 보낸다.
    public void SendInput(Vector3 position, float yaw, float pitch, bool attack, bool interactPressed, bool interactHeld, bool dead)
    {
        if (State != NetState.Playing || _manager == null) return;
        Client.SendInput(_manager, position, yaw, pitch, attack, interactPressed, interactHeld, dead);
    }

    // 참가자: 판 명령(Action)을 호스트로 보낸다. 호스트가 다음 틱 묶음에 넣으면 모두에게 적용된다.
    public void SendCommand(SimCommand command)
    {
        if (State != NetState.Playing || _manager == null) return;
        Client.SendCommand(_manager, command);
    }

    // ---------- 호스트: 틱(GameSession이 부른다) ----------

    // Step 전에 부른다. 참가·나가기·끊김과 참가자들의 입력·명령을 commands에 더하고, 이번 틱이 해시 틱이면 해시를 잰다.
    public void HostBeforeStep(GameSim sim, List<SimCommand> commands)
    {
        if (State == NetState.Hosting) Host.BeforeStep(sim, commands);
    }

    // Step 뒤에 부른다. 이번 틱 묶음을 보내고, 참가가 처리된 참가자에게 자리와 스냅샷, 바뀐 명단을 보낸다.
    public void HostAfterStep(GameSim sim, List<SimCommand> commands)
    {
        if (State == NetState.Hosting) Host.AfterStep(sim, commands);
    }

    internal void SendSmall(string name, ulong target, Action<FastBufferWriter> write)
    {
        if (_manager == null || _manager.CustomMessagingManager == null) return;
        using (var w = new FastBufferWriter(64, Allocator.Temp, 1024))
        {
            write(w);
            _manager.CustomMessagingManager.SendNamedMessage(name, target, w, NetworkDelivery.ReliableFragmentedSequenced);
        }
    }

    // ---------- NGO 메시지를 직접 쓰는 기능(예: 음성)이 쓰는 것 ----------

    // 지금 방의 NGO 메시지 관리자. 방이 없으면 null. 방을 새로 열거나 붙으면(이전 포함) 다른 객체가 된다.
    public CustomMessagingManager Messages => _manager != null && _manager.IsListening ? _manager.CustomMessagingManager : null;

    // 호스트: 그 연결의 판 자리. 판에 들어오지 않았으면 -1.
    public int SlotOfClient(ulong clientId) => Host.SlotOfClient(clientId);

    // 호스트: 틱 묶음을 받는 참가자들의 연결 번호(except 빼고).
    public void LiveClients(List<ulong> into, ulong except) => Host.LiveClients(into, except);

    public void Shutdown()
    {
        Leaving = true;
        if (_manager != null && _manager.IsListening) _manager.Shutdown(true);
        DestroyManager();
        ResetSession();
        Ports.Release(true);   // 연 포트를 닫는다(잠깐 기다린다)
        State = NetState.Offline;
        IsInitialized = false;
    }
}
