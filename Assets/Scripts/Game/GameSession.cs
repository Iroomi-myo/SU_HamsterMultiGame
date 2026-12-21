using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Assets.Scripts
{
    // 1_Game의 한 판(DP GameSession의 자리, DP D-36). 타이틀부터 플레이까지 같은 씬에서 한다: 타이틀 → 게임 만들기 또는 참가 → 플레이.
    // 시뮬레이션(GameSim)을 고정 틱으로 돌리고, 입력을 명령으로 바꿔 넣는다.
    // 화면 표시는 같은 오브젝트의 표시 컴포넌트가 맡는다(DP D-41): PlayersView(다른 사람의 몸), TempMenuView(임시 메뉴와 상태 글).
    // 그 컴포넌트들은 Sim.State와 이번 프레임의 사건(FrameEvents)을 읽기만 한다.
    // 네트워크(DP D-51): 혼자면 이 오브젝트가 고정 틱으로 Step한다. 방을 열었으면(호스트) 같은 틱에 참가자들의 명령을 더해 Step하고 그 묶음을 보낸다.
    // 참가자는 틱마다 입력을 보내고, 호스트의 틱 묶음이 오면 그 명령으로 Step한다(GameNetworkSystem). 이동은 각자 정한 위치를 보낸다(DP D-36).
    // DP와 다른 점: 시작 확대 연출(Intro)·저장과 이어하기·창(SessionWindows)이 없다. 내 입력은 아래 LocalInput이 맡는다(DP는 SessionInput + GameControls).
    public sealed class GameSession : MonoBehaviour
    {
        public PlayerController Player;
        public int Seed = 1;                        // 맵 seed. 접속 승인에서 호스트의 판과 같은지 본다. 맵이 생기면 맵 배치에 쓴다
        public int LocalPlayerId;

        public GameSim Sim;
        public SessionMode Mode;
        public List<SimEvent> FrameEvents = new List<SimEvent>();   // 이번 프레임의 사건. Update 처음에 비우고 틱마다 쌓는다
        public float Alpha;                        // 지난 틱과 이번 틱 사이 어디쯤인지(0~1). 움직이는 것의 보간에 쓴다

        // 내 입력. 프레임마다 읽고 틱마다 보낸다.
        public sealed class LocalInput
        {
            public bool Attack;                    // 주 행동(마우스 왼쪽)을 누르고 있다
            public bool InteractHeld;              // E를 누르고 있다
            private bool _interactPressed;

            // 이번 틱에 보낼 E 누름. 한 번 꺼내면 지운다.
            public bool TakeInteractPressed()
            {
                bool pressed = _interactPressed;
                _interactPressed = false;
                return pressed;
            }

            public void Read(bool active)
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                Attack = active && mouse != null && mouse.leftButton.isPressed;
                InteractHeld = active && keyboard != null && keyboard.eKey.isPressed;
                if (active && keyboard != null && keyboard.eKey.wasPressedThisFrame) _interactPressed = true;
            }
        }

        private LocalInput _input = new LocalInput();
        private SessionTicker _ticker;
        private float _smoothUntil;                 // 스냅샷으로 다시 맞춘 뒤 이때까지 움직이는 것을 끌어당긴다(DP D-55)
        private float _farFromSimSince = -1f;       // 참가자: 내 몸이 판 위치와 멀어진 때(DP D-127)

        public SimPlayer Local => Sim != null && LocalPlayerId >= 0 && LocalPlayerId < Sim.State.Players.Count ? Sim.State.Players[LocalPlayerId] : null;

        private GameNetworkSystem Net => Main.Instance != null && Main.Instance.IsInitialized ? Main.Instance.Network : null;
        public bool Online => Net != null && Net.Online;
        public bool IsNetClient => Net != null && Net.IsClient;
        public bool IsNetHost => Net != null && Net.IsHost;

        // 게임을 멈추는 화면이 아직 없다. DP는 혼자일 때 Esc 메뉴·결과 화면에서 멈춘다(DP P-140).
        public bool Paused => false;

        private void Awake()
        {
            _ticker = new SessionTicker(this);
        }

        private void Start()
        {
            // 화면 상태와 네트워크는 앱 수명의 Main이 맡는다. 1_Game을 바로 Play해 Main이 없으면 만든다.
            if (Main.Instance == null) new GameObject("Main").AddComponent<Main>();
            if (Player == null) Player = FindFirstObjectByType<PlayerController>();
            // 타이틀에서 시작한다. 조작은 판을 시작할 때 켠다.
            Mode = SessionMode.Title;
            SetPlayerActive(false);
            gameObject.AddComponent<PlayersView>().Session = this;
            gameObject.AddComponent<TempMenuView>().Session = this;
            if (Main.Instance != null && Main.Instance.IsInitialized)
            {
                Main.Instance.Network.SimSource = () => Sim;
                Main.Instance.Network.DrainTicks = () => { if (Sim != null && Mode == SessionMode.Playing) _ticker.Drain(Main.Instance.Network); };
                Main.Instance.UI.BindGame(this);
            }
        }

        // 타이틀의 게임 만들기. 판을 만들고 플레이어를 출발 자리에 둔다. 멀티면 TitleCommandHandler가 방을 먼저 연다.
        public void StartGame()
        {
            if (Mode != SessionMode.Title) return;
            var net = Net;
            Sim = new GameSim(1, Seed);
            LocalPlayerId = 0;
            Sim.State.Players[LocalPlayerId].Token = net != null && net.Online ? net.SessionToken : "local";
            _ticker.Reset();
            var me = Local;
            if (Player != null && me != null) Player.Teleport(me.Position, me.YawDeg);
            SetPlayerActive(true);
            Mode = SessionMode.Playing;
        }

        // 타이틀의 참가: 호스트의 스냅샷을 받으면 그 상태로 판을 만들고 바로 시작한다.
        private void BeginJoinedGame(GameState state)
        {
            Sim = new GameSim(1, Seed);
            Sim.RestoreState(state);
            LocalPlayerId = Net.LocalSlot;
            _ticker.Reset();
            var local = Local;
            if (Player != null && local != null) Player.Teleport(local.Position, local.YawDeg);
            SetPlayerActive(true);
            Mode = SessionMode.Playing;
        }

        // 조작을 켜고 끈다. 끄면 마우스도 풀린다(PlayerController.OnDisable). 카메라는 타이틀에서도 켜 둔다(타이틀 카메라가 따로 없다).
        private void SetPlayerActive(bool active)
        {
            if (Player != null) Player.enabled = active;
        }

        // 판 명령(Action). 참가자면 호스트로 보내고, 호스트가 다음 틱 묶음에 넣어 모두에게 적용한다.
        public void Enqueue(SimCommand command) => _ticker.Enqueue(command, Net);

        // 타이틀로 나간다. 게임 씬을 다시 열어 처음 상태로 돌린다(DP D-34). 부팅 씬이 없으면(1_Game을 바로 Play) 이 씬만 다시 연다.
        public void ReturnToTitle()
        {
            if (Online) Net.Leave();   // 호스트면 남은 사람에게 새 호스트를 알리고, 혼자였으면 방을 닫는다
            if (Main.Instance != null && SceneManager.GetSceneByPath(Main.GameScene).isLoaded && SceneManager.sceneCount > 1) Main.Instance.ReloadGameScene();
            else SceneManager.LoadScene(gameObject.scene.path);
        }

        private void Update()
        {
            UpdateSession();
            var main = Main.Instance;
            if (main != null && main.IsInitialized) main.UI.GameFrame();
        }

        private void OnDestroy()
        {
            var main = Main.Instance;
            if (main != null && main.UI != null) main.UI.UnbindGame(this);
        }

        private void UpdateSession()
        {
            FrameEvents.Clear();
            var net = Net;
            // 연결이 끊기거나 호스트가 판을 닫았다. 이유는 타이틀이 보여 준다(GameNetworkSystem.EndReasonKey).
            if (net != null && net.TakeLost())
            {
                if (Mode != SessionMode.Title) ReturnToTitle();
                return;
            }
            if (net != null && net.IsClient && net.TakeSnapshot(out var snapshot))
            {
                if (Mode == SessionMode.Title) BeginJoinedGame(snapshot);
                else if (Sim != null)
                {
                    // 어긋나서 다시 받았거나 호스트가 바뀌어 새 호스트의 판을 받았다. 내 자리가 많이 다르면 몸도 옮긴다.
                    Sim.RestoreState(snapshot);
                    LocalPlayerId = net.LocalSlot;
                    _ticker.Reset();
                    _smoothUntil = Time.time + SmoothSeconds;
                    var me = Local;
                    if (Player != null && me != null && (Player.transform.position - me.Position).sqrMagnitude > 9f) Player.Teleport(me.Position, me.YawDeg);
                }
            }
            if (Mode != SessionMode.Playing || Sim == null) return;
            _input.Read(Player != null && Player.CursorLocked);
            _ticker.Advance(_input, net);
            if (net != null && net.IsClient && net.State == NetState.Playing) PullToSim();
        }

        // 참가자: 호스트가 내 위치를 받지 않으면(위치 검사, DP D-127) 판의 내 위치는 그대로 남는다. 내 몸이 판 위치와 오래 멀리 떨어져 있으면 판 위치로 옮긴다.
        // 보통 이동으로 생기는 차이(왕복 지연 + 틱 버퍼)는 PullToSimSeconds 안에 줄어든다.
        private void PullToSim()
        {
            var me = Local;
            if (Player == null || me == null)
            {
                _farFromSimSince = -1f;
                return;
            }
            float far = NetProtocol.PullToSimDistance;
            if ((Player.transform.position - me.Position).sqrMagnitude <= far * far)
            {
                _farFromSimSince = -1f;
                return;
            }
            if (_farFromSimSince < 0f) _farFromSimSince = Time.time;
            if (Time.time - _farFromSimSince < NetProtocol.PullToSimSeconds) return;
            _farFromSimSince = -1f;
            Player.Teleport(me.Position, Player.YawDeg);
        }

        public const float SmoothSeconds = 0.25f;

        // 스냅샷으로 다시 맞춘 직후에는 움직이는 것을 새 자리로 순간이동하지 않고 0.25초 동안 끌어당긴다(DP D-55). 8m 넘게 차이 나면 바로 옮긴다.
        public Vector3 Smooth(Vector3 drawn, Vector3 target)
        {
            if (Time.time >= _smoothUntil || (drawn - target).sqrMagnitude > 64f) return target;
            return Vector3.Lerp(drawn, target, 1f - Mathf.Exp(-Time.deltaTime * 18f));
        }
    }
}
