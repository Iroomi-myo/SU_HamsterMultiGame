using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Sunflower.Editor
{
    internal static class ScenePhotos
    {
        const string CaptureMenu = "Tools/Sunflower/Capture Scene View 4K";
        internal static string Output => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ArtReview");
        internal static string Stamp => DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");

        [MenuItem(CaptureMenu, true)]
        static bool CanCapture() => !EditorApplication.isPlayingOrWillChangePlaymode && SceneView.lastActiveSceneView;

        [MenuItem(CaptureMenu)]
        static void Capture()
        {
            var path = Path.Combine(Output, "SceneView", Stamp + ".png");
            FromView(SceneView.lastActiveSceneView.camera, path);
            Debug.Log("Scene view 4K PNG → " + path);
            EditorUtility.RevealInFinder(path);
        }

        const string AlbumMenu = "Tools/Sunflower/Campus Album 4K";

        [MenuItem(AlbumMenu, true)]
        static bool CanCaptureCampus() => CanCapture() &&
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "SC_ArtTest_Warehouse_Campus" &&
            UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() == null;

        [MenuItem(AlbumMenu)]
        static void CampusAlbum()
        {
            string root = Path.Combine(Output, "Campus_4K_" + Stamp);
            string PathFor(string name) => Path.Combine(root, "Originals", name + ".png");
            void Shot(string name, Vector3 eye, Vector3 focus, float fov)
            {
                EditorUtility.DisplayProgressBar("Campus 4K", name, (int.Parse(name.Substring(0, 2)) - 1) / 10f);
                Render(PathFor(name), eye, Quaternion.LookRotation(focus - eye), fov);
            }

            try
            {
                var camera = SceneView.lastActiveSceneView.camera;
                FromView(camera, PathFor("01_SceneView"));
                Shot("02_Sunbeams", new Vector3(-13.8f, 3.15f, -10f), new Vector3(-18f, 6.2f, 2f), 48f);
                Shot("03_Shutter", new Vector3(4f, 0.38f, 2f), new Vector3(-9f, 3f, 13f), 54f);
                Shot("04_Controls", new Vector3(-1.85f, 1.42f, 10.08f), new Vector3(1.95f, 1.54f, 14.9f), 51f);
                Shot("05_LoadingBay", new Vector3(-15.5f, 1.2f, 29f), new Vector3(-2f, 3.25f, 15.5f), 49f);
                Shot("06_Shuttle", new Vector3(9.21f, 1.55f, 26f), new Vector3(16f, 1.55f, 19.32f), 41f);
                Shot("07_Aisle", new Vector3(14.25f, 1.939f, 19.47f), new Vector3(18f, 1.6f, 19.47f), 66f);
                Shot("08_Parking", new Vector3(36f, 2.48f, 35f), new Vector3(11f, 3.49f, 29f), 59f);
                Shot("09_Roadside", new Vector3(8.37f, 1.74f, 62.86f), new Vector3(14.98f, 1.82f, 58.57f), 47f);
                Shot("10_Campus", new Vector3(-33f, 20.5f, 63f), new Vector3(0f, 4f, 17f), 51f);
                Debug.Log("Campus album 4K → " + root);
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        // Keep the whole view when fitting an editor window to a 16:9 frame.
        internal static void FromView(Camera view, string path)
        {
            var fit = Mathf.Max(1, view.aspect * 9f / 16f);
            var fov = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad / 2) * fit);
            Render(path, view.transform.position, view.transform.rotation, fov, 3840,
                view.orthographic ? view.orthographicSize * fit : 0, view.cullingMask);
        }

        internal static void Render(string path, Vector3 position, Quaternion rotation, float fov,
            int width = 3840, float orthoSize = 0, int mask = ~(1 << 2))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var previous = RenderTexture.active;
            int height = width * 9 / 16;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            GameObject go = null;
            Texture2D photo = null;
            try
            {
                go = EditorUtility.CreateGameObjectWithHideFlags("Scene photograph", HideFlags.HideAndDontSave, typeof(Camera));
                var cam = go.GetComponent<Camera>();
                cam.enabled = false;
                go.transform.SetPositionAndRotation(position, rotation);
                cam.targetTexture = rt;
                cam.aspect = width / (float)height;
                cam.fieldOfView = fov;
                cam.orthographic = orthoSize > 0;
                if (cam.orthographic) cam.orthographicSize = orthoSize;
                cam.nearClipPlane = 0.045f;
                cam.farClipPlane = 500;
                cam.cullingMask = mask;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.allowHDR = true;
                cam.allowMSAA = false;
                var data = cam.GetUniversalAdditionalCameraData();
                data.SetRenderer(0);
                data.renderPostProcessing = true;
                data.renderShadows = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                cam.Render();
                RenderTexture.active = rt;
                photo = new Texture2D(width, height, TextureFormat.RGB24, false);
                photo.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                File.WriteAllBytes(path, photo.EncodeToPNG());
                cam.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (go) Object.DestroyImmediate(go);
                if (photo) Object.DestroyImmediate(photo);
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
