namespace Assets.Scripts
{
    // 네트워크 메시지 이름과 약속한 값(DP D-51). 버전이 다른 빌드는 섞지 않는다(Version을 올린다).
    public sealed class NetProtocol
    {
        public const ushort Version = 2;           // NGO 접속 승인에서도 비교한다(NetworkConfig.ProtocolVersion). 1: DP 프로토콜 10의 구조를 옮김(2026-12-21), 2: Steam을 빼고 직접 IP·주소 명단(2026-12-22)
        public const int HashInterval = 60;       // 이 틱마다 호스트가 상태 해시를 틱 묶음에 넣는다(2초)
        public const int KeptHashStates = 4;      // 호스트: 어긋남 기록용으로 최근 해시 틱의 판 상태를 이만큼 들고 있는다(DP D-127)
        public const int SnapshotChunk = 4000;    // 스냅샷 조각 크기(바이트). UnityTransport의 한 번 보내기 한도(6KB) 안에 들게
        public const float InputStaleSeconds = 0.5f;   // 이만큼 입력이 안 오면 공격을 멈춘다
        public const int MaxResyncs = 3;          // ResyncWindow 안에 이보다 많이 어긋나면 그 참가자를 내보낸다
        public const float ResyncWindow = 60f;
        public const int MaxCatchUpPerFrame = 8;  // 클라이언트가 밀린 틱을 한 프레임에 따라잡는 최대 수
        public const float MigrationSeconds = 30f;        // 호스트를 잃은 뒤 새 호스트를 찾는 최대 시간
        public const float MigrationWait = 2f;            // 옛 호스트가 포트를 놓고 모두가 끊김을 알아채도록 첫 시도 전에 기다린다
        public const float MigrationAttemptSeconds = 8f;  // 한 후보에 붙어 보는 시간. 지나면 다음 후보

        // 직접 IP 전송(UnityTransport)의 시간. AI가 정한 임시값이다.
        public const int ConnectTimeoutMs = 1000;         // 접속 요청을 다시 보내는 간격
        public const int ConnectAttempts = 8;             // 이만큼 보내도 답이 없으면 접속 실패(8초). MigrationAttemptSeconds보다 길지 않게
        public const int DisconnectTimeoutMs = 6000;      // 이만큼 아무것도 안 오면 끊긴 것으로 본다(Unity 기본 30초는 호스트가 꺼진 것을 너무 늦게 안다)

        // 참가자 위치 검사(NetMoveGuard, DP D-127)
        public const float MoveSpeedRatio = 1.5f;         // 달리기 속도의 이 배까지(프레임·전송 흔들림 여유)
        public const float MoveSlack = 1.5f;              // 시간과 상관없이 더 움직여도 되는 거리(m)
        public const float MoveBudgetSeconds = 2f;        // 거리 예산을 이 시간까지만 쌓는다
        public const float JumpArrivalRadius = 7f;        // 출발 자리에서 이 안이면 거리를 보지 않는다(판이 나를 출발 자리로 옮긴 경우)
        public const float WorldMargin = 20f;             // 맵을 감싼 상자(GameSim.World)의 여유(m)
        public const float WorldMinY = -40f;
        public const float WorldMaxY = 80f;
        public const float PullToSimDistance = 5f;        // 참가자: 내 몸이 판 위치와 이만큼 넘게
        public const float PullToSimSeconds = 1.5f;       // 이 시간 동안 떨어져 있으면 판 위치로 옮긴다(호스트가 위치를 받지 않았다)

        // 참가자가 보내는 양 제한(DP D-127). 넘는 것은 버리고, FloodWindow 안에 FloodKickDrops개 넘게 버리면 그 참가자를 내보낸다.
        public const float InputPerSecond = 60f;          // 입력은 틱마다(초당 30) 온다
        public const float InputBurst = 30f;
        public const float CommandPerSecond = 10f;        // 판 명령(SimCommandType.Action)
        public const float CommandBurst = 20f;
        public const float ResyncMinSeconds = 2f;         // 다시 맞추기 요청 사이 최소 간격
        public const int MaxKeyLength = 64;               // 명령 Key 최대 길이
        public const int FloodKickDrops = 300;
        public const float FloodWindow = 10f;

        // 메시지 이름. H = 호스트, C = 참가자.
        public const string Welcome = "HM.Welcome";   // H → C: 내 자리, 스냅샷 틱, 길이, 조각 수
        public const string Snapshot = "HM.Snap";     // H → C: 스냅샷 조각(번호, 바이트)
        public const string Tick = "HM.Tick";         // H → 모두: 한 틱의 명령 묶음(+ 상태 해시)
        public const string End = "HM.End";           // H → 모두: 호스트가 판을 닫았다(이유 키)
        public const string Input = "HM.Input";       // C → H: 이번 틱 입력(위치·시선·주 행동·E 누른 수)
        public const string Command = "HM.Cmd";       // C → H: 판 명령(Action)
        public const string Resync = "HM.Resync";     // C → H: 해시가 달라 스냅샷을 다시 달라
        public const string Bye = "HM.Bye";           // C → H: 스스로 나간다(자리를 비운다). 없이 끊기면 자리를 맡아 둔다
        public const string Roster = "HM.Roster";     // H → 모두: 호스트 번호, 참가자마다 토큰과 주소(NetEndpointInfo). 호스트가 사라지면 새 호스트를 찾는 데 쓴다
        public const string Endpoint = "HM.Endpoint"; // C → H: 내가 호스트가 되면 붙을 주소(NetEndpointInfo). 접속했을 때와 자동 포트 포워딩이 끝났을 때 보낸다
        public const string Migrate = "HM.Migrate";   // H → 모두: 호스트가 나간다. 새 호스트 번호

        // 접속 거절·끊김 이유. 클라이언트가 Texts 키로 글을 찾는다.
        public const string ReasonVersion = "KEY_UI_Net_Version";
        public const string ReasonFull = "KEY_UI_Net_Full";
        public const string ReasonNoGame = "KEY_UI_Net_NoGame";
        public const string ReasonClosed = "KEY_UI_Net_Closed";
        public const string ReasonLost = "KEY_UI_Net_Lost";
        public const string ReasonDesync = "KEY_UI_Net_Desync";
        public const string ReasonFailed = "KEY_UI_Net_Failed";
        public const string ReasonSameToken = "KEY_UI_Net_SameToken";   // 같은 토큰의 사람이 이미 붙어 있다(한 PC에서 빌드 두 개면 한쪽을 -playerToken으로 실행)
        public const string ReasonNoPort = "KEY_UI_Net_NoPort";   // 들을 포트를 구하지 못했다
        public const string ReasonStale = "KEY_UI_Net_Stale";   // 호스트 이전 중: 붙어 본 호스트가 내가 아는 세대보다 옛 호스트다(다음 후보로, 화면에 보이지 않는다)
    }
}
