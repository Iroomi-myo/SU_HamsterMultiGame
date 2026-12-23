using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using RetroPSX;

namespace Sunflower
{
    // Test scene only. No edit-mode pipeline or quality asset writes.
    public sealed class WarehouseLook : MonoBehaviour
    {
        public enum Look { A_Original, B_Shaped, C_LowRes, D_RetroPSX }
        public enum Resolution { Native = 0, R640x360 = 360, R480x270 = 270, R320x180 = 180 }
        public enum Angle { Overview, EyeLevel, Detail, Yard, Parking, Aerial, Shuttle, Roadside, Boarding, Cabin }
        [Serializable] public struct Pair { public MeshFilter target; public Mesh original, shaped; }
        public Look preset = Look.D_RetroPSX;
        public Resolution resolution = Resolution.R640x360;
        public Angle view;
        [Range(0, .025f)] public float haze = .0047f;
        [Range(0,.01f)] public float outdoorHaze=.0029f;
        public Color indoorMist=new Color(.8941f,.7961f,.6627f);
        public Color outdoorMist=new Color(.67f,.8f,.9f);
        [HideInInspector] public Camera lens;
        [HideInInspector] public Transform[] marks;
        [HideInInspector] public float[] fovs;
        [HideInInspector] public Pair[] variations;
        [HideInInspector] public UniversalRenderPipelineAsset pipeline;
        [HideInInspector] public RetroPSXPipelineProfile profile;
        [HideInInspector] public Material screenMaterial;
        RenderPipelineAsset previous;
        Camera output;
        Transform surface;
        Material display;
        RenderTexture frame;
        int lastView = -1, lastLook = -1;
        bool ownsPipeline;
        float previousHaze;
        Color previousMist;
        public Camera Output => output;
        public RenderTexture Frame => frame;

        ShuttleDoor shuttle;
        public ShuttleDoor Shuttle {
            get {
                if(!shuttle && gameObject.scene.isLoaded){
                    foreach(var root in gameObject.scene.GetRootGameObjects())
                        if(root.name=="Campus"){shuttle=root.GetComponentInChildren<ShuttleDoor>();break;}
                }
                return shuttle;
            }
        }

        void BindCampusViews()
        {
            if(marks==null || fovs==null || marks.Length!=fovs.Length || (marks.Length!=6 && marks.Length!=8))return;
            foreach(var root in gameObject.scene.GetRootGameObjects()){
                if(root.name!="Campus")continue;
                var bus=root.transform.Find("Views/Shuttle");
                var road=root.transform.Find("Views/Roadside");
                if(!bus || !road)return;
                if(marks.Length==6){
                    Array.Resize(ref marks,8);Array.Resize(ref fovs,8);
                    marks[6]=bus;marks[7]=road;
                    fovs[6]=44;fovs[7]=48;
                }
                if(!Shuttle)return;
                var step=shuttle.transform.Find("Views/Boarding");
                var cabin=shuttle.transform.Find("Views/Cabin");
                if(!step || !cabin)return;
                Array.Resize(ref marks,10);Array.Resize(ref fovs,10);
                marks[8]=step;marks[9]=cabin;
                fovs[8]=59;fovs[9]=65;
                return;
            }
        }

        void Start()
        {
            // The scene may still be loading during OnEnable.
            BindCampusViews();
        }

        void OnEnable()
        {
            if (!lens || !pipeline || !screenMaterial) return;
            BindCampusViews();
            previous = QualitySettings.renderPipeline;
            previousHaze = RenderSettings.fogDensity;
            previousMist = RenderSettings.fogColor;
            QualitySettings.renderPipeline = pipeline;
            ownsPipeline = true;
            // An isolated, unlit plane presents the point-filtered 3D buffer.
            // Screen Space Overlay canvases can still use native pixels.
            var go = new GameObject("Native output");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0,-200,0);
            output = go.AddComponent<Camera>();
            output.orthographic = true;
            output.orthographicSize = 1;
            output.nearClipPlane = .01f;
            output.farClipPlane = .5f;
            output.clearFlags = CameraClearFlags.SolidColor;
            output.backgroundColor = Color.black;
            output.allowHDR = output.allowMSAA = false;
            output.cullingMask = 1 << 2;
            output.depth = 5;
            var data = output.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.SetRenderer(2);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Point resolve";
            quad.layer = 2;
            Destroy(quad.GetComponent<Collider>());
            surface = quad.transform;
            surface.SetParent(go.transform,false);
            surface.localPosition = Vector3.forward * .1f;
            var mr = quad.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            display = new Material(screenMaterial);
            mr.sharedMaterial = display;
            lastLook = lastView = -1;
            Refresh(Screen.width,Screen.height);
        }

        public void SetPreset(Look value)
        {
            preset = value;
            resolution = value < Look.C_LowRes ? Resolution.Native : Resolution.R640x360;
        }

        public void ApplySceneLook()
        {
            BindCampusViews();
            int index=(int)view;
            if (lens && index<marks.Length && index<fovs.Length && marks[index]){
                var m=marks[index];
                lens.transform.SetPositionAndRotation(m.position,m.rotation);
                lens.fieldOfView=fovs[index];
            }
            foreach(var pair in variations)
                if(pair.target) pair.target.sharedMesh=preset==Look.A_Original?pair.original:pair.shaped;
            ApplyMist();
        }

        public void Refresh(int width, int height)
        {
            if (!ownsPipeline || width < 1 || height < 1) return;
            if (lastView != (int)view && (int)view < marks.Length && marks[(int)view])
            {
                lastView = (int)view;
                Transform mark = marks[lastView];
                lens.transform.SetPositionAndRotation(mark.position,mark.rotation);
                lens.fieldOfView = fovs[lastView];
            }
            if (lastLook != (int)preset)
            {
                lastLook = (int)preset;
                foreach (var pair in variations)
                    if (pair.target) pair.target.sharedMesh = preset == Look.A_Original ? pair.original : pair.shaped;
                lens.GetUniversalAdditionalCameraData().SetRenderer(preset == Look.D_RetroPSX ? 1 : 0);
            }
            ApplyMist();
            float aspect = (float)width / height;
            int h = resolution == Resolution.Native ? height : (int)resolution;
            int w = Mathf.Max(1, Mathf.RoundToInt(h * aspect));
            if (!frame || frame.width != w || frame.height != h)
            {
                ReleaseFrame();
                frame = new RenderTexture(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB)
                { name = "Warehouse RGB", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                frame.Create();
                lens.targetTexture = frame;
                display.SetTexture("_BaseMap",frame);
            }
            lens.aspect = output.aspect = aspect;
            surface.localScale = new Vector3(2*aspect,2,1);
        }

        public void ApplyMist()
        {
            if(gameObject.scene!=SceneManager.GetActiveScene())return;
            bool outside=view>=Angle.Yard;
            float density=outside?outdoorHaze:haze;
            var color=outside?outdoorMist:indoorMist;
            if(!Mathf.Approximately(RenderSettings.fogDensity,density))RenderSettings.fogDensity=density;
            if(RenderSettings.fogColor!=color)RenderSettings.fogColor=color;
        }

        void LateUpdate()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.digit1Key.wasPressedThisFrame) SetPreset(Look.A_Original);
                if (k.digit2Key.wasPressedThisFrame) SetPreset(Look.B_Shaped);
                if (k.digit3Key.wasPressedThisFrame) SetPreset(Look.C_LowRes);
                if (k.digit4Key.wasPressedThisFrame) SetPreset(Look.D_RetroPSX);
                if (k.bKey.wasPressedThisFrame && Shuttle)shuttle.Toggle();
                if (k.vKey.wasPressedThisFrame) view = (Angle)(((int)view+1)%marks.Length);
                if (k.rKey.wasPressedThisFrame) resolution = resolution switch {
                    Resolution.Native => Resolution.R640x360, Resolution.R640x360 => Resolution.R480x270,
                    Resolution.R480x270 => Resolution.R320x180, _ => Resolution.Native };
            }
            Refresh(Screen.width, Screen.height);
        }

        void ReleaseFrame()
        {
            if (!frame) return;
            if (lens) lens.targetTexture = null;
            frame.Release();
            Destroy(frame);
        }
        void OnDisable()
        {
            if (!ownsPipeline) return;
            if (lens) { lens.GetUniversalAdditionalCameraData().SetRenderer(-1); lens.ResetAspect(); }
            ReleaseFrame();
            if (output) Destroy(output.gameObject);
            if (display) Destroy(display);
            if (QualitySettings.renderPipeline == pipeline) QualitySettings.renderPipeline = previous;
            if (SceneManager.GetActiveScene() == gameObject.scene){
                RenderSettings.fogDensity = previousHaze;
                RenderSettings.fogColor = previousMist;
            }
            ownsPipeline = false;
        }
    }
}
