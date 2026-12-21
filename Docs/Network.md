# 네트워크와 Main 구조

2026-12-22 AI 작성. DP 저장소(Rob The Market)의 Main 구조와 네트워크를 이 프로젝트로 옮긴 뒤(2026-12-21), Steam을 빼고 직접 IP + 자동 포트 포워딩으로 바꿨다(2026-12-22, 햄스터 허브 P-07). 컴파일과 실행은 확인하지 않았다(테스트하지 않음).

코드 주석의 `DP D-51`, `DP P-85` 같은 번호는 DP 저장소 `DP/Docs/Decisions.md`와 DP Notion 허브의 결정 번호다. 결정의 이유는 그쪽에 있다.

## 구조

| 자리 | 파일 | 맡는 일 |
| --- | --- | --- |
| 앱 수명 | `Scripts/Main.cs` | 0_Start의 루트. 시스템(Network, Input, UI)을 만들고 1_Game을 Additive로 연다. 프레임마다 Network.Tick, Input.Tick |
| 네트워크 수명 | `Scripts/GameNetworkSystem.cs` | 방 열기·참가·나가기·끝남, NGO 오브젝트, 방 코드, 바깥에 보이는 상태 |
| 호스트 | `Scripts/Net/NetHost.cs` | 접속 승인, 참가자 목록, 틱마다 명령 모으기와 틱 묶음·해시 보내기, 스냅샷·명단 보내기 |
| 참가자 | `Scripts/Net/NetClient.cs` | 스냅샷 받기, 틱 묶음 받아 두기, 해시 비교와 다시 맞추기, 입력·명령·내 주소 보내기 |
| 호스트 이전 | `Scripts/Net/NetMigrator.cs`, `NetCandidates.cs` | 호스트가 나가거나 끊기면 새 호스트 찾기. 후보 순서와 붙을 주소 |
| 주소 | `Scripts/Net/RoomCode.cs`, `NetAddress.cs`, `NetEndpointInfo.cs` | 방 코드(주소+포트), 안쪽 주소·빈 포트 찾기, 명단에 싣는 주소 |
| 자동 포트 포워딩 | `Scripts/Net/NetPortMapper.cs`, `UpnpClient.cs` | 공유기에 UDP 포트를 열어 달라고 요청(UPnP). 배경 스레드 |
| 판 상태 | `Scripts/Net/SimStateCodec.cs` | 판 상태를 바이트로(스냅샷·해시). 리플렉션이라 GameState에 필드를 더해도 고치지 않는다 |
| 판 | `Scripts/Sim/` | GameSim(30Hz, 순수 C#), GameState, SimPlayer, SimCommand, SimEvent |
| 한 판의 진행 | `Scripts/Game/GameSession.cs`, `SessionTicker.cs` | 타이틀 → 플레이, 고정 틱, 입력을 명령으로 |
| 화면 명령 | `Scripts/GameInputSystem.cs`, `*CommandHandler.cs` | 버튼이 넣은 명령을 프레임마다 처리 |

방식은 DP와 같은 명령 중계·결정적 시뮬레이션이다. 모두가 같은 GameSim을 돌리고, 호스트가 틱마다 모든 사람의 명령을 모아 보내면 모두 같은 순서로 Step한다. NGO는 접속 승인과 이름 붙은 메시지만 쓴다(NetworkObject·RPC·씬 동기화는 쓰지 않는다).

## 접속

- 전송은 NGO의 UnityTransport(UDP)다. 호스트는 UDP 7777(쓰는 중이면 다음 번호)에서 듣고, 참가자는 호스트의 주소와 포트로 붙는다. Steam, Unity Relay 같은 외부 서비스는 쓰지 않는다.
- 방 코드는 호스트의 IPv4 주소와 포트를 글자로 바꾼 것이다(11자, 예: `XXXX-XXXX-XXX`). 누구나 풀 수 있는 값이고 숨기는 용도가 아니다.
- 참가 칸에는 방 코드 또는 `주소:포트`를 넣는다. 같은 PC에서 확인할 때는 `127.0.0.1:7777`.
- 방을 열면 자동 포트 포워딩을 요청한다(몇 초 걸린다).
  - 되면: 방 코드가 공유기의 바깥 주소로 바뀌고 클립보드에 들어간다. 인터넷에서 들어올 수 있다.
  - 안 되면: 방 코드는 안쪽 주소다. 같은 네트워크에서만 들어올 수 있다. 인터넷으로 하려면 공유기에서 UPnP를 켜거나 UDP 포트를 직접 열고, 친구에게 `공인 IP:포트`를 알려 준다.
- 안 되는 경우: 공유기에서 UPnP가 꺼져 있음, 공유기가 두 겹, 통신사가 공인 IP를 주지 않음(바깥 주소가 사설 대역이면 실패로 본다), Windows 방화벽에서 막음.
- 연 포트는 방을 나갈 때 닫는다. 기한(2시간)을 두고 열고 30분마다 다시 요청하므로 게임이 갑자기 꺼져도 공유기에 계속 남지 않는다(기한을 받지 않는 공유기는 기한 없이 연다. 이때 갑자기 꺼지면 남는다).

## 메시지

| 메시지 | 방향 | 전송 | 내용 |
| --- | --- | --- | --- |
| 접속 승인 payload | C → H | NGO ConnectionData | ushort 프로토콜, string 앱 버전, string 토큰, int seed, int 세대 |
| `HM.Welcome` | H → C | ReliableFragmentedSequenced | int 자리, int 스냅샷 틱, int 길이, int 조각 수, int 호스트 세대 |
| `HM.Snap` | H → C | 같음 | int 번호, int 크기, 바이트(GZip된 상태의 조각, 4000바이트) |
| `HM.Tick` | H → 살아 있는 C 모두 | 같음 | int 틱(Step 전), bool 해시 있음, [ulong 해시], int 명령 수, 명령들 |
| `HM.End` | H → C | 같음 | string 이유 키(호스트가 방을 닫음) |
| `HM.Roster` | H → 모두 | 같음 | int 호스트 번호, int 수, 사람마다 string 토큰, bool 주소 있음, [주소] |
| `HM.Migrate` | H → 모두 | 같음 | int 새 호스트 번호(호스트가 스스로 나갈 때) |
| `HM.Input` | C → H | UnreliableSequenced | uint 순번, Vector3 위치, float yaw, float pitch, byte 플래그, byte E 누른 수 |
| `HM.Cmd` | C → H | ReliableFragmentedSequenced | 명령 하나(Action만 받는다) |
| `HM.Resync` | C → H | 같음 | int 어긋난 틱 |
| `HM.Bye` | C → H | 같음 | bool(스스로 나간다) |
| `HM.Endpoint` | C → H | 같음 | 주소: bool 바깥 주소 있음, string 바깥 주소, ushort 바깥 포트, string 안쪽 주소, ushort 안쪽 포트, bool 안쪽 주소로 붙었음 |

## 호스트 이전

- 참가자도 접속할 때 들을 포트를 하나 정해 자동 포트 포워딩을 요청하고, 결과(주소)를 호스트에 알린다. 호스트는 명단에 실어 모두에게 돌린다.
- 호스트가 사라지면 남은 사람이 같은 순서로 후보를 세운다: 붙을 수 있는 사람(포트가 열렸거나, 남은 사람이 모두 같은 네트워크) 먼저, 판 번호 순서. 내 차례면 내 판 그대로 방을 열고, 아니면 그 후보의 주소로 붙어 스냅샷을 받는다.
- 시간: 처음 2초 기다림, 후보당 8초, 전체 30초. 못 찾으면 타이틀로 돌아간다.
- 호스트가 꺼진 것은 6초 동안 아무것도 안 오면 안다(`NetProtocol.DisconnectTimeoutMs`).
- 한계: 공유하는 로비가 없어 DP의 "갈라진 판 합치기"와 "진행이 앞선 사람부터"는 없다. 후보의 주소로 붙지 못하면 그 사람은 혼자 호스트가 되고 나머지는 다음 후보로 모인다. 아무도 포트가 열리지 않았고 서로 다른 네트워크면 이전은 실패한다.

## Steam을 뺀 뒤 달라진 것

- 나를 알아보는 값(토큰)은 SteamID 대신 PC에 한 번 만들어 저장하는 값이다(`PlayerPrefs`의 `hm_player_token`). 끊겼다 돌아오면 같은 자리를 받는다. 호스트가 확인할 방법이 없어 남의 토큰을 아는 사람은 그 자리에 들어올 수 있다.
- 한 PC에서 빌드 두 개를 띄우면 토큰이 같아 거절된다(`KEY_UI_Net_SameToken`). 한쪽을 `-playerToken 아무값`으로 실행한다. 에디터와 빌드 하나는 저장 위치가 달라 그대로 된다.
- 친구 초대(Steam 오버레이), 로비 버전 확인은 없다. 버전은 접속 승인에서 본다.
- 방 코드에 호스트의 IP가 들어 있다.

## DP와 다른 그 밖의 점

- 메시지 이름은 `HM.*`, 프로토콜 버전은 2다. 최대 인원은 3이다(`GameSim.DefaultMaxPlayers`).
- 참가자가 보낼 수 있는 판 명령은 `SimCommandType.Action` 하나다. 상하차·미니게임 규칙이 생기면 종류를 나눈다.
- 근접 음성, 저장과 이어하기, 내 맞힘 예측, 지연 흉내 값 읽기(시트), 넉백·텔레포트 위치 예외는 옮기지 않았다. 지연 흉내 코드(`NetLagRelay`)는 있고 `Network.Lag.Configure`를 부르면 켜진다.
- Main의 시스템은 Network, Input, UI 셋이다. DP의 Settings, Voice, Achievements, Telemetry, Sound, 데이터 시트는 없다.
- 화면은 임시 IMGUI(`TempMenuView`)다. 글 키(KEY_UI_Net_*)를 글로 바꾸는 표가 없어 키를 그대로 보인다.

## AI가 정한 임시값

- 포트 7777부터, 접속 시도 1초 × 8번, 끊김 판단 6초, 포트 기한 2시간·다시 요청 30분, 공유기 찾기 3초
- 끊긴 자리를 맡아 두는 시간 120초(`GameSim.ReconnectSeconds`)
- 달리기 속도 6m/s, 점프 5m/s, 눈높이 0.5m, 몸 높이 0.6m
- 맵 범위 200m × 200m(`GameSim.World`), 출발 자리는 번호마다 2m 간격
- 1인칭 ↔ 3인칭 키는 왼쪽 Shift(DP와 같다)

## 처음 실행

1. 프로젝트에서 지울 것: `Assets/Scripts/Net/SteamService.cs`, `SteamNetTransport.cs`, `SteamLobbyCode.cs`(내용을 비워 둔 파일이다)와 그 `.meta`, 프로젝트 루트의 `steam_appid.txt`.
2. Unity로 프로젝트를 연다. 패키지는 Netcode for GameObjects 2.7.0, Unity Transport 2.6.0이다(Steamworks.NET은 뺐다).
3. 메뉴 `Hamster > 씬 만들기 (0_Start, 1_Game)`를 누른다. 두 씬을 만들고 Build Settings에 넣는다.
4. 한 PC에서 확인: 빌드를 하나 만들어 실행하고 "판 종류: 멀티"로 게임을 만든다. 에디터에서 0_Start를 Play하고 참가 칸에 `127.0.0.1:7777`을 넣는다. Windows 방화벽 허용 창이 뜨면 허용한다.
5. 인터넷으로 확인: 호스트 화면의 "자동 포트 포워딩: 열림"을 본 뒤 방 코드를 다른 네트워크의 PC에 넣는다.

## 판에 규칙을 더할 때 지킬 것

- 판 상태는 `GameState`에만 둔다. 일반 값과 sealed 클래스만 쓰고, 같은 객체를 두 곳에서 가리키지 않는다.
- 난수는 `State.Random`만, 시간은 `TickDt`만 쓴다. `Time.*`, `UnityEngine.Random`, 물리 결과를 판에 넣지 않는다.
- 사전을 돌 때는 키 순서로 정렬한다.
- 상태나 메시지 모양을 바꾸면 `NetProtocol.Version`을 올린다.
