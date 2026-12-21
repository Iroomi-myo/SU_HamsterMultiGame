using System.IO;
using Assets.Scripts;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 부팅 씬(0_Start)과 게임 씬(1_Game)을 만든다(DP StoreSceneBuilder의 자리).
// - 0_Start: 루트 Main 하나. Play하면 Main이 1_Game을 Additive로 연다.
// - 1_Game: 바닥, 조명, 플레이어(CharacterController + PlayerController + 카메라), 게임 세션(GameSession).
// 두 씬을 Build Settings의 Scenes In Build에 0_Start, 1_Game 순서로 넣는다. 바닥·몸은 기본 도형이다(임시).
public static class HamsterSceneBuilder
{
    public const string StartPath = "Assets/Scenes/0_Start.unity";
    public const string GamePath = Main.GameScene;

    [MenuItem("Hamster/씬 만들기 (0_Start, 1_Game)")]
    private static void BuildFromMenu()
    {
        if ((File.Exists(StartPath) || File.Exists(GamePath)) &&
            !EditorUtility.DisplayDialog("씬 만들기", $"{StartPath}와 {GamePath}를 새로 만듭니다. 그 씬에서 손으로 고친 내용은 사라집니다.", "만들기", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory("Assets/Scenes");

        BuildGame();
        BuildStart();
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(StartPath, true),
            new EditorBuildSettingsScene(GamePath, true),
        };
        EditorSceneManager.OpenScene(StartPath, OpenSceneMode.Single);
        Debug.Log($"씬을 만들었습니다: {StartPath}, {GamePath}. 0_Start에서 Play합니다.");
    }

    private static void BuildGame()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(10f, 1f, 10f);   // 100m × 100m. GameSim.World(200m) 안이다

        // 플레이어. 위치는 Play할 때 세션이 출발 자리로 옮긴다.
        var player = new GameObject("Player");
        var body = player.AddComponent<CharacterController>();
        body.height = PlayersView.BodyHeight;
        body.radius = PlayersView.BodyHeight * 0.35f;
        body.center = new Vector3(0f, PlayersView.BodyHeight * 0.5f, 0f);
        body.stepOffset = 0.15f;
        var controller = player.AddComponent<PlayerController>();
        var model = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        model.name = "Body";
        Object.DestroyImmediate(model.GetComponent<Collider>());
        model.transform.SetParent(player.transform, false);
        model.transform.localPosition = body.center;
        model.transform.localScale = new Vector3(PlayersView.BodyHeight * 0.7f, PlayersView.BodyHeight * 0.5f, PlayersView.BodyHeight * 0.7f);
        controller.Body = model.GetComponent<Renderer>();

        // 카메라는 몸의 자식이 아니다. PlayerController가 매 프레임 눈 자리나 3인칭 자리로 옮긴다.
        var cameraGo = new GameObject("Camera");
        cameraGo.tag = "MainCamera";
        cameraGo.transform.position = new Vector3(0f, 1.5f, -3f);
        var camera = cameraGo.AddComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        cameraGo.AddComponent<AudioListener>();
        controller.CameraPivot = cameraGo.transform;

        var session = new GameObject("Game").AddComponent<GameSession>();
        session.Player = controller;

        EditorSceneManager.SaveScene(scene, GamePath);
    }

    private static void BuildStart()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Main").AddComponent<Main>();
        EditorSceneManager.SaveScene(scene, StartPath);
    }
}
