using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts
{

    // 0_Start(부팅 씬)의 앱 수명 루트. DP의 Main과 같은 구조다: 시스템을 초기화한 뒤 게임 씬(1_Game)을 Additive로 열어 활성 씬으로 정한다(DP D-34, D-43).
    // 타이틀·게임은 1_Game이 맡고, 이 오브젝트는 판이 바뀌어도 남는다.
    // 시스템은 MonoBehaviour가 아닌 일반 C# 클래스이고 순서를 여기에 직접 적는다. 지금은 Network, Input, UI 셋이다.
    // DP에 있는 Settings, Voice, Achievements, Telemetry, Sound, 데이터 시트는 아직 없다. 생기면 DP와 같은 자리에 더한다.
    public sealed class Main : MonoBehaviour
    {
        public const string GameScene = "Assets/Scenes/1_Game.unity";

        public static Main Instance;

        public GameNetworkSystem Network;
        public GameInputSystem Input;
        public GameUISystem UI;

        public bool IsInitialized;

        private AsyncOperation _gameLoad;   // 게임 씬을 여는 중이면 그 작업. Update에서 끝났는지 본다
        private AsyncOperation _gameUnload; // 타이틀로 나가려고 게임 씬을 내리는 중이면 그 작업

        private void Awake()
        {
            IsInitialized = false;
            if (Instance != null && Instance != this)
            {
                // 씬에 중복 생성된 컴포넌트가 같은 GameObject의 다른 구성 요소를 삭제하지 않게 한다.
                enabled = false;
                Destroy(this);
                return;
            }
            if (transform.parent != null)
            {
                Debug.LogError("Main requires a dedicated root GameObject to persist across scenes.", this);
                enabled = false;
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            InitializeSystems();
        }

        private void InitializeSystems()
        {
            GameLog.Start();   // 문제 보고용 로그 폴더. 다른 시스템보다 먼저
            Network = new GameNetworkSystem();
            Input = new GameInputSystem();
            UI = new GameUISystem();
            try
            {
                Network.Initialize();
                UI.Initialize();
                Input.Initialize();
                IsInitialized = true;
            }
            catch (Exception error)
            {
                Debug.LogError(error.Message, this);
                ShutdownSystems();
                enabled = false;
            }
        }

        private void Update()
        {
            if (!IsInitialized) return;
            ActivateGameWhenLoaded();

            // 프레임 작업만 한다. 판(GameSim)은 게임 씬의 GameSession이 30Hz 틱으로 진행한다.
            Network.Tick();
            Input.Tick();
        }

        private void Start()
        {
            LoadGameScene();
        }

        // 게임 씬이 아직 없으면 Additive로 연다. 에디터에서 1_Game을 같이 열어 둔 채 Play했으면 그대로 쓴다.
        private void LoadGameScene()
        {
            if (!IsInitialized) return;
            var game = SceneManager.GetSceneByPath(GameScene);
            if (game.IsValid() && game.isLoaded)
            {
                SceneManager.SetActiveScene(game);
                return;
            }
            _gameLoad = SceneManager.LoadSceneAsync(GameScene, LoadSceneMode.Additive);
            if (_gameLoad == null) Debug.LogError($"게임 씬을 열 수 없습니다: {GameScene}. 메뉴 Hamster > 씬 만들기로 씬을 만들고 Build Settings의 Scenes In Build에 있는지 확인하세요.", this);
        }

        // 타이틀로 나가기(DP D-34): 게임 씬을 내리고 다 내려가면 다시 연다. 이 오브젝트는 그대로 남는다.
        public void ReloadGameScene()
        {
            if (_gameLoad != null || _gameUnload != null) return;
            var game = SceneManager.GetSceneByPath(GameScene);
            if (!game.IsValid() || !game.isLoaded)
            {
                LoadGameScene();
                return;
            }
            Input.Clear();
            _gameUnload = SceneManager.UnloadSceneAsync(game);
        }

        // 게임 씬이 다 내려가면 다시 열고, 다 열리면 활성 씬으로 정한다(조명·새로 만드는 오브젝트가 그 씬에 들어간다).
        private void ActivateGameWhenLoaded()
        {
            if (_gameUnload != null && _gameUnload.isDone)
            {
                _gameUnload = null;
                LoadGameScene();
            }
            if (_gameLoad == null || !_gameLoad.isDone) return;
            _gameLoad = null;
            var game = SceneManager.GetSceneByPath(GameScene);
            if (game.IsValid() && game.isLoaded) SceneManager.SetActiveScene(game);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && Input != null) Input.Clear();
        }

        private void ShutdownSystems()
        {
            IsInitialized = false;
            // 초기화의 역순으로 정리한다. 일부만 초기화된 경우에도 정리할 수 있다.
            Input?.Shutdown();
            UI?.Shutdown();
            Network?.Shutdown();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            ShutdownSystems();
            GameLog.Stop();
            Instance = null;
        }
    }
}
