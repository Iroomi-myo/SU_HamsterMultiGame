using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using RetroPSX.Rendering;
using System.Linq;

namespace Sunflower.Editor
{
    [CustomEditor(typeof(WarehouseLook))]
    public class LookInspector : UnityEditor.Editor
    {
        static void Preview(WarehouseLook look)
        {
            if(Application.isPlaying){
                look.ApplySceneLook();
                look.Refresh(Screen.width,Screen.height);
                return;
            }
            Undo.RecordObject(look.lens,"Preview camera");
            Undo.RecordObject(look.lens.transform,"Viewpoint");
            foreach(var pair in look.variations)if(pair.target)Undo.RecordObject(pair.target,"Warehouse shape");
            look.ApplySceneLook();
            foreach(var pair in look.variations)
                if(pair.target&&PrefabUtility.IsPartOfPrefabInstance(pair.target))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(pair.target);
            EditorSceneManager.MarkSceneDirty(look.gameObject.scene);
            EditorApplication.QueuePlayerLoopUpdate();SceneView.RepaintAll();
        }

        [InitializeOnLoadMethod]
        static void RegisterShaftOutline()
        {
            SceneView.duringSceneGui-=OutlineShaft;
            SceneView.duringSceneGui+=OutlineShaft;
        }

        // Only the selected light card is outlined in the editor. The rendered material stays unchanged.
        static void OutlineShaft(SceneView scene)
        {
            if(Event.current.type!=EventType.Repaint)return;
            var t=Selection.activeTransform;
            if(!t || !t.parent || t.name!="Shaft" || t.parent.name!="Dust • west glazing")return;
            if(!t.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable)return;
            var v=filter.sharedMesh.vertices;
            if(v.Length!=4)return;
            using(new Handles.DrawingScope(new Color(1f,.54f,.08f,.95f),t.localToWorldMatrix))
                Handles.DrawAAPolyLine(3f,v[0],v[1],v[2],v[3],v[0]);
        }

        static void FocusShaft(Transform card)
        {
            Selection.activeGameObject=card.gameObject;
            EditorGUIUtility.PingObject(card.gameObject);
            var scene=SceneView.lastActiveSceneView;
            if(!scene)return;
            // From the middle aisle, looking towards the windows rather than through the outer wall.
            var eye=card.position+new Vector3(18f,-2.46f,-10.6f);
            var target=Vector3.Lerp(card.position,card.GetComponent<Renderer>().bounds.center,.87f);
            var delta=target-eye;
            float size=delta.magnitude*Mathf.Sin(scene.cameraSettings.fieldOfView*.5f*Mathf.Deg2Rad);
            scene.LookAt(target,Quaternion.LookRotation(delta),size,false,true);
            scene.Repaint();
        }

        static void Daylight(WarehouseLook look)
        {
            Light sun=RenderSettings.sun;
            if(!sun||sun.gameObject.scene!=look.gameObject.scene)return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("채광창  /  오후 햇빛",EditorStyles.boldLabel);
            var f=sun.transform.forward;
            float angle=Mathf.Atan2(f.z,f.x)*Mathf.Rad2Deg;
            float elev=Mathf.Asin(-f.y)*Mathf.Rad2Deg;
            EditorGUI.BeginChangeCheck();
            float intensity=EditorGUILayout.Slider("밝기",sun.intensity,0,9);
            float az=EditorGUILayout.Slider("방향",angle,-35,45);
            float el=EditorGUILayout.Slider("고도",elev,12,45);
            var tint=EditorGUILayout.ColorField("햇빛 색상",sun.color);
            var cards=sun.transform.parent?.Find("Dust • west glazing");
            if(EditorGUI.EndChangeCheck()){
                Undo.RecordObjects(new Object[]{sun,sun.transform},"Sunlight");
                sun.intensity=intensity;sun.color=tint;
                float a=az*Mathf.Deg2Rad;
                sun.transform.rotation=Quaternion.LookRotation(new Vector3(Mathf.Cos(a),-Mathf.Tan(el*Mathf.Deg2Rad),Mathf.Sin(a)));
                if(cards){
                    foreach(Transform t in cards){
                        Undo.RecordObject(t,"Light shaft");
                        t.localRotation=Quaternion.Euler(0,Mathf.Atan(.35f)*Mathf.Rad2Deg-az,0);
                        float ratio=.378f/(Mathf.Sqrt(1+.35f*.35f)*Mathf.Tan(el*Mathf.Deg2Rad));
                        t.localScale=new Vector3(ratio,1,ratio);
                    }
                }
                SceneView.RepaintAll();
            }
            if(cards){
                if(cards.childCount>0 && GUILayout.Button("빛줄기 메시 선택  /  Shaft")) FocusShaft(cards.GetChild(cards.childCount/2));
                bool on=EditorGUILayout.Toggle("먼지 빛줄기",cards.gameObject.activeSelf);
                if(on!=cards.gameObject.activeSelf){
                    Undo.RecordObject(cards.gameObject,"Light shaft visibility");cards.gameObject.SetActive(on);
                }
            }
        }
        public override bool RequiresConstantRepaint()=>Application.isPlaying;
        public override void OnInspectorGUI()
        {
            var look=(WarehouseLook)target;
            EditorGUILayout.HelpBox("Play Mode   •   1–4  프리셋      V  시점      R  해상도\nA 원형    B 변형    C 저해상도    D RetroPSX",MessageType.Info);
            bool apply=false;
            EditorGUI.BeginChangeCheck();
            var p=(WarehouseLook.Look)EditorGUILayout.EnumPopup("프리셋",look.preset);
            if(EditorGUI.EndChangeCheck()){
                Undo.RecordObject(look,"Warehouse preset");look.SetPreset(p);EditorUtility.SetDirty(look);apply=true;
            }
            serializedObject.Update();
            foreach(string field in new[]{"resolution","view","haze","outdoorHaze","indoorMist","outdoorMist","marks","fovs"})
                EditorGUILayout.PropertyField(serializedObject.FindProperty(field),true);
            apply|=serializedObject.ApplyModifiedProperties();
            if(!Application.isPlaying)
                EditorGUILayout.HelpBox("편집 중 형태·시점·안개·햇빛은 즉시 반영됩니다. 해상도와 RetroPSX는 Play의 Game 탭에서 확인하세요.",MessageType.None);
            if(GUILayout.Button("현재 설정 다시 적용")||apply)Preview(look);
            if(!Application.isPlaying && GUILayout.Button("Game 미리보기 시작"))EditorApplication.EnterPlaymode();
            if(GUILayout.Button("같은 부품 일괄 변형 도구"))TaperTool.ShowTool();
            if(!Application.isPlaying && GUILayout.Button("셔터 묶기 및 선택  /  Roll")) ShutterTools.GroupRoll();
            ShuttleDoorInspector.Controls(look.Shuttle);
            Daylight(look);
            if(!look.profile || !look.profile.Color)return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("D   /   RetroPSX",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("아래 색상 설정은 공유 프로필에 저장됩니다. Play 중에도 유지됩니다.",MessageType.None);
            var color=new SerializedObject(look.profile.Color);
            foreach(var field in new[]{"posterizeLevels","posterizeStrength","posterizeDither","posterizeDitherStrength"})
                EditorGUILayout.PropertyField(color.FindProperty(field));
            color.ApplyModifiedProperties();
            if(GUILayout.Button("RetroPSX 프로필 선택"))Selection.activeObject=look.profile;
            if(Application.isPlaying && look.Frame){
                EditorGUILayout.LabelField("3D buffer",look.Frame.width+" × "+look.Frame.height);
                if(GUILayout.Button("현재 시점 A–D 촬영  /  1920 × 1080")) WarehouseStudio.Capture(look);
            }
        }
    }

    public static partial class WarehouseStudio
    {
        public static void Capture(WarehouseLook look)
        {
            var old=look.preset;var res=look.resolution;
            var rt=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var save=RenderTexture.active;
            string folder="ArtReview/"+look.view;
            Directory.CreateDirectory(folder);
            try{
                look.Output.targetTexture=rt;
                void Shot(string id){
                    look.Refresh(rt.width,rt.height);
                    look.lens.Render();look.Output.Render();
                    RenderTexture.active=rt;
                    var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                    tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();
                    File.WriteAllBytes(folder+"/"+id+".png",tex.EncodeToPNG());
                    Debug.Log("Captured "+id+" at "+look.Frame.width+"x"+look.Frame.height+" mid "+tex.GetPixel(960,540));
                    Object.Destroy(tex);
                    RenderTexture.active=save;
                }
                for(int i=0;i<4;i++){
                    look.SetPreset((WarehouseLook.Look)i);Shot(look.preset.ToString());
                }
                if(look.view==WarehouseLook.Angle.Overview){
                    foreach(var size in new[]{WarehouseLook.Resolution.Native,WarehouseLook.Resolution.R480x270,WarehouseLook.Resolution.R320x180}){
                        look.resolution=size;Shot("D_"+size);
                    }
                }
            }finally{
                look.Output.targetTexture=null;
                RenderTexture.active=save;rt.Release();Object.Destroy(rt);
                look.preset=old;look.resolution=res;look.Refresh(Screen.width,Screen.height);
            }
        }
    }
}
