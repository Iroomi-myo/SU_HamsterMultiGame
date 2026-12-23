using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using RetroPSX;
using RetroPSX.Rendering;
using Object = UnityEngine.Object;

namespace Sunflower.Editor
{
    public static partial class WarehouseStudio
    {
        static void Property(Object target,string key,object val)
        {
            var so=new SerializedObject(target);
            var prop=so.FindProperty(key);
            if(prop==null)throw new System.Exception(key);
            if(val is Object obj)prop.objectReferenceValue=obj;
            else if(val is float f)prop.floatValue=f;
            else if(val is bool b)prop.boolValue=b;
            else prop.intValue=System.Convert.ToInt32(val);
            so.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(target);
        }
        static T Profile<T>(string id) where T:ScriptableObject
        {
            var obj=Save(ScriptableObject.CreateInstance<T>(),Render+"PSX_"+id+".asset");
            Property(control.profile,id,obj);
            return obj;
        }
        static UniversalRendererData Renderer(string id,bool ao)
        {
            string path=Render+id+".asset";
            if(!AssetDatabase.CopyAsset("Assets/Settings/PC_Renderer.asset",path))throw new IOException(path);
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            foreach(var f in renderer.rendererFeatures)
                if(f && f.name.Contains("AmbientOcclusion")){
                    f.SetActive(ao);Property(f,"m_Settings.Intensity",.285f);
                }
            EditorUtility.SetDirty(renderer);
            return renderer;
        }
        static void Configure()
        {
            var profile=control.profile=Save(ScriptableObject.CreateInstance<RetroPSXPipelineProfile>(),Render+"PSX_Warehouse.asset");
            Property(profile,"sceneViewPreview",RetroSceneViewMode.Off);
            var raster=Profile<RetroRasterProfile>("raster");
            // Camera owns the physical pixel grid. Native here avoids a second downsample.
            Property(raster,"mode",RetroRasterMode.Native);Property(raster,"internalHeight",360);
            var geo=Profile<RetroGeometryProfile>("geometry");
            Property(geo,"precisionMode",RetroGeometryPrecisionMode.Off);
            Property(geo,"affineMode",RetroAffineMode.Off);
            var col=Profile<RetroColorProfile>("color");
            Property(col,"mode",RetroColorMode.Off);Property(col,"materialDither",RetroDitherMode.Off);
            Property(col,"posterizeMode",RetroPosterizeMode.RGB);Property(col,"posterizeLevels",19);
            Property(col,"posterizeStrength",.38f);Property(col,"posterizeDither",RetroDitherMode.Bayer4x4);
            Property(col,"posterizeDitherStrength",.4f);
            Property(Profile<RetroLightingProfile>("lighting"),"defaultMode",RetroLightingMode.ModernLit);
            Property(Profile<RetroFogProfile>("fog"),"mode",RetroFogMode.Off);
            Property(Profile<RetroVolumetricProfile>("volumetrics"),"enabled",false);
            Property(Profile<RetroDisplayProfile>("display"),"enabled",false);
            Profile<RetroDebugProfile>("debug");Profile<RetroUIProfile>("ui");
            var standard=Renderer("Warehouse_Standard",true);
            var retro=Renderer("Warehouse_Retro",true);
            var output=Renderer("Warehouse_Present",false);
            var feature=ScriptableObject.CreateInstance<RetroPSXRendererFeature>();
            feature.name="RetroPSX";Property(feature,"profile",profile);
            AssetDatabase.AddObjectToAsset(feature,retro);
            retro.rendererFeatures.Add(feature);
            var sr=new SerializedObject(retro);var map=sr.FindProperty("m_RendererFeatureMap");
            map.arraySize=retro.rendererFeatures.Count;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature,out string _,out long localID);
            map.GetArrayElementAtIndex(map.arraySize-1).longValue=localID;
            sr.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(retro);
            if(!AssetDatabase.CopyAsset("Assets/Settings/PC_RPAsset.asset",Render+"Warehouse_URP.asset"))throw new IOException();
            var pipe=control.pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Render+"Warehouse_URP.asset");
            var so=new SerializedObject(pipe);var list=so.FindProperty("m_RendererDataList");
            list.arraySize=3;
            list.GetArrayElementAtIndex(0).objectReferenceValue=standard;
            list.GetArrayElementAtIndex(1).objectReferenceValue=retro;
            list.GetArrayElementAtIndex(2).objectReferenceValue=output;
            so.ApplyModifiedPropertiesWithoutUndo();
            pipe.shadowDistance=68;pipe.renderScale=1;
            Property(pipe,"m_MainLightShadowmapResolution",4096);
            control.screenMaterial=Save(new Material(Shader.Find("Universal Render Pipeline/Unlit")),Render+"Present.mat");
        }
        static Light Source(Transform p,string name,LightType type,Vector3 pos,string color,float energy,float range)
        {
            var l=Group(name,p,pos.x,pos.y,pos.z).gameObject.AddComponent<Light>();
            l.type=type;l.color=C(color);l.intensity=energy;l.range=range;l.shadows=LightShadows.None;
            return l;
        }
        static void Lighting(Transform rendering)
        {
            RenderSettings.skybox=null;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=C("859ACA");RenderSettings.ambientEquatorColor=C("8E9BB1");
            RenderSettings.ambientGroundColor=C("988984");RenderSettings.reflectionIntensity=0;
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Exponential;
            RenderSettings.fogColor=C("E4CBA9");RenderSettings.fogDensity=control.haze;
            var sun=Source(lights,"15h • West",LightType.Directional,V(-18,13,-9),"FFD393",5.35f,100);
            sun.transform.rotation=Quaternion.LookRotation(V(1,-.378f,.35f));
            sun.shadowNearPlane=3;sun.shadows=LightShadows.Soft;sun.shadowStrength=.995f;sun.shadowBias=.052f;sun.shadowNormalBias=.22f;
            RenderSettings.sun=sun;
            var bounce=Group("Fluorescent spill • no shadows",lights);
            foreach(int s in new[]{-1,1})foreach(int k in new[]{-1,1})
                Source(bounce,"Cool wash",LightType.Point,V(s*10,6.45f,k*8),"A2F3F1",14,13);
            Source(bounce,"Staff entrance",LightType.Point,V(8.62f,2.42f,D/2-.89f),"97FFF4",1.1f,4.4f);
            Source(bounce,"Sun bounce",LightType.Point,V(-6,2.9f,12.4f),"FFB567",8,8);
            Dust();
            var vol=Group("Afternoon",rendering).gameObject.AddComponent<Volume>();
            vol.isGlobal=true;vol.priority=50;
            var vp=vol.sharedProfile=Save(ScriptableObject.CreateInstance<VolumeProfile>(),Render+"Afternoon.asset");
            T Add<T>() where T:VolumeComponent {
                var v=vp.Add<T>();v.name=typeof(T).Name;AssetDatabase.AddObjectToAsset(v,vp);return v;
            }
            var bloom=Add<Bloom>();bloom.threshold.Override(1.08f);bloom.intensity.Override(.121f);bloom.scatter.Override(.54f);
            var grade=Add<ColorAdjustments>();grade.contrast.Override(14);grade.saturation.Override(4);grade.postExposure.Override(.12f);
            Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            Add<Vignette>().intensity.Override(0);Add<ChromaticAberration>().intensity.Override(0);
            Add<MotionBlur>().intensity.Override(0);Add<DepthOfField>().mode.Override(DepthOfFieldMode.Off);
            Add<FilmGrain>().intensity.Override(0);
            EditorUtility.SetDirty(vp);
        }
        static void Cameras()
        {
            var p=Group("Cameras");
            Transform Mark(string name,Vector3 from,Vector3 to)
            {
                var t=Group(name,p);t.position=from;t.LookAt(to);return t;
            }
            control.marks=new[]{
                Mark("01 • Hall",V(12.3f,3.72f,-10.32f),V(-4.3f,4.1f,6.75f)),
                Mark("02 • Floor",V(-8,.95f,-8.5f),V(1,3.15f,14)),
                Mark("03 • Dock",V(-1.85f,1.42f,10.08f),V(1.95f,1.54f,14.9f))};
            control.fovs=new[]{59f,61f,48f};
            var t=Group("Art camera",p);
            t.SetPositionAndRotation(control.marks[0].position,control.marks[0].rotation);
            var cam=control.lens=t.gameObject.AddComponent<Camera>();
            cam.tag="MainCamera";cam.fieldOfView=control.fovs[0];cam.nearClipPlane=.07f;cam.farClipPlane=82;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=C("FFEDC8");cam.cullingMask=~(1<<2);
            cam.allowHDR=true;cam.allowMSAA=false;
            var data=cam.GetUniversalAdditionalCameraData();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.None;
            t.gameObject.AddComponent<AudioListener>();
        }
        static void ScaleReference()
        {
            var p=Group("TestObjects");
            for(int i=0;i<3;i++){
                var g=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                g.name="Scale "+(i+1)+" • 1.2m";g.transform.SetParent(p,false);
                g.transform.localPosition=V(-1.3f+i*1.3f,.6f,1);g.transform.localScale=V(.74f,.6f,.74f);
                g.GetComponent<MeshRenderer>().sharedMaterial=paint[new[]{"Gold","Roll","Oxide"}[i]];
                Object.DestroyImmediate(g.GetComponent<Collider>());
            }
            var box=KitPart(p,"Props/SM_Box_Cardboard_Medium",V(2.4f,0,.8f),Vector3.one);
            box.GetComponent<Rigidbody>().isKinematic=true;
            p.gameObject.SetActive(false);
        }
        public static void Build()
        {
            if(!Application.isBatchMode||File.Exists(ScenePath))throw new IOException("Generate in an empty staging project only.");
            foreach(var dir in new[]{"Scenes","Rendering","Materials","Meshes","Textures"})
                Directory.CreateDirectory(Root+dir);
            AssetDatabase.Refresh();
            var sc=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var env=Group("Environment");
            floor=Group("Floor",env);walls=Group("Walls",env);roof=Group("Ceiling",env);
            steel=Group("Structure",env);windows=Group("Windows",env);doors=Group("Doors",env);
            lights=Group("Lighting");var r=Group("Rendering");
            control=Group("ArtTestController").gameObject.AddComponent<WarehouseLook>();
            Palette();Floor();Sides(-1);Sides(1);End(-1);End(1);Entrances();Trusses();
            Configure();Lighting(r);Cameras();ScaleReference();
            control.variations=pairs.ToArray();
            foreach(var root in sc.GetRootGameObjects())
                foreach(var component in root.GetComponentsInChildren<Component>(true))
                    if(component && PrefabUtility.IsPartOfPrefabInstance(component))PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(sc,ScenePath))throw new IOException("Scene not saved");
            Debug.Log("Warehouse saved. Pairs: "+pairs.Count);
        }
    }
}
