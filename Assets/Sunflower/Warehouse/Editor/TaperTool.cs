using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Linq;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

namespace Sunflower.Editor
{
    public sealed class TaperTool : EditorWindow
    {
        [MenuItem("Tools/Sunflower/Warehouse Taper")]
        public static void ShowTool() => GetWindow<TaperTool>("Warehouse Taper");
        float top=1.04f,bottom=1;
        bool all=true;
        void OnSelectionChange()=>Repaint();

        static Mesh Source(WarehouseLook look,MeshFilter mf)
        {
            var p=System.Array.Find(look.variations,a=>a.target==mf);
            return p.original?p.original:mf.sharedMesh;
        }
        internal static MeshFilter[] Matches(WarehouseLook look,MeshFilter mf)
        {
            Mesh src=Source(look,mf);
            return mf.transform.root.GetComponentsInChildren<MeshFilter>(true)
                .Where(f=>f.name==mf.name && Source(look,f)==src).ToArray();
        }
        void OnGUI()
        {
            var go=Selection.activeGameObject;
            var mf=go?go.GetComponent<MeshFilter>():null;
            if(mf && mf.name=="Warning" && mf.transform.parent?.Find("Crash guard"))
                mf=mf.transform.parent.Find("Crash guard").GetComponent<MeshFilter>();
            EditorGUILayout.HelpBox("보호대는 노란 몸체 또는 사선판을 선택하세요. 같은 이름과 원형 메시를 가진 부품만 묶습니다. 위치와 충돌체는 유지됩니다.",MessageType.Info);
            EditorGUILayout.ObjectField("선택",mf,typeof(MeshFilter),true);
            if(!mf||!mf.sharedMesh||EditorUtility.IsPersistent(mf)||Application.isPlaying||
                (go.scene.name!="SC_ArtTest_Warehouse" && go.scene.name!="SC_ArtTest_Warehouse_Campus" && go.scene.name!="SC_ArtTest_Warehouse_Shift")||go.scene!=SceneManager.GetActiveScene())return;
            if(mf.transform.root.name!="Environment"&&mf.transform.root.name!="TestObjects"&&mf.transform.root.name!="Lighting")return;
            if((mf.transform.root.Find("Floor") && mf.transform.IsChildOf(mf.transform.root.Find("Floor"))) || mf.name.StartsWith("SM_Wall") || mf.name.StartsWith("SM_Floor")){
                EditorGUILayout.HelpBox("접합부 보호를 위해 바닥과 연결 벽은 변형하지 않습니다.",MessageType.Warning);return;
            }
            var look=FindFirstObjectByType<WarehouseLook>();
            if(!look)return;
            var group=Matches(look,mf);
            all=GUILayout.Toggle(all,"같은 부품 전체  ·  "+group.Length+"개");
            bottom=EditorGUILayout.Slider("하단 비율",bottom,.95f,1.05f);
            top=EditorGUILayout.Slider("상단 비율",top,.95f,1.08f);
            if(look.preset==WarehouseLook.Look.A_Original)
                EditorGUILayout.HelpBox("A는 변형 전 모습입니다. 결과는 B / C / D에서 보입니다.",MessageType.Info);
            int count=all?group.Length:1;
            if(GUILayout.Button("새 비율 적용  ·  "+count+"개"))Apply(look,mf,all,top,bottom,false);
            using(new EditorGUI.DisabledScope(!all || count<2 || look.preset==WarehouseLook.Look.A_Original))
                if(GUILayout.Button("선택한 모양을 전체에 복사  ·  "+count+"개"))Apply(look,mf,true,1,1,true);
            EditorGUILayout.HelpBox("새 비율은 원형에서 계산합니다. 복사는 현재 보이는 메시를 공유합니다. Ctrl+Z로 묶어서 되돌릴 수 있습니다.",MessageType.None);
        }

        static Mesh Asset(Mesh mesh,string name){
            mesh.RecalculateBounds();mesh.RecalculateNormals();mesh.RecalculateTangents();
            string path=AssetDatabase.GenerateUniqueAssetPath("Assets/Sunflower/Warehouse/Meshes/"+name+"_Taper.asset");
            AssetDatabase.CreateAsset(mesh,path);
            return mesh;
        }
        static float Width(Mesh m,bool upper){
            var pts=m.vertices.Where(p=>upper?p.y>0:p.y<0);
            return pts.Max(p=>p.x)-pts.Min(p=>p.x);
        }
        internal static int Apply(WarehouseLook look,MeshFilter mf,bool all,float top,float bottom,bool copy)
        {
            var targets=all?Matches(look,mf):new[]{mf};
            var src=Source(look,mf);
            var mesh=copy?mf.sharedMesh:Instantiate(src);
            if(!copy){
                var points=mesh.vertices;var b=src.bounds;
                for(int i=0;i<points.Length;i++){
                    Vector3 q=points[i]-b.center;
                    float scale=Mathf.Lerp(bottom,top,Mathf.InverseLerp(b.min.y,b.max.y,points[i].y));
                    points[i]=b.center+new Vector3(q.x*scale,q.y,q.z*scale);
                }
                mesh.vertices=points;
                Asset(mesh,src.name);
            }
            var pairs=look.variations.ToList();
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Warehouse • "+mf.name);
            Undo.RegisterCompleteObjectUndo(look,"Edit shared taper");
            void Link(MeshFilter target,Mesh result){
                var p=new WarehouseLook.Pair{target=target,original=Source(look,target),shaped=result};
                int i=pairs.FindIndex(a=>a.target==target);
                if(i<0)pairs.Add(p);else pairs[i]=p;
                Undo.RecordObject(target,"Edit shared taper");
                target.sharedMesh=look.preset==WarehouseLook.Look.A_Original?p.original:result;
                if(PrefabUtility.IsPartOfPrefabInstance(target))PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            }
            Mesh stripe=null;
            foreach(var target in targets){
                Link(target,mesh);
                if(target.name!="Crash guard")continue;
                var plate=target.transform.parent.Find("Warning")?.GetComponent<MeshFilter>();
                if(!plate)continue;
                if(!stripe){
                    // Match the plate to the guard's near face so it never sinks into a wider top.
                    stripe=Instantiate(Source(look,plate));
                    var pts=stripe.vertices;
                    for(int i=0;i<pts.Length;i++){
                        float t=.5f+pts[i].y*plate.transform.localScale.y/target.transform.localScale.y;
                        float ratio=Mathf.Lerp(Width(mesh,false),Width(mesh,true),t);
                        pts[i].x*=ratio;
                        pts[i].z-=(ratio-1)*.5f*target.transform.localScale.z/plate.transform.localScale.z;
                    }
                    stripe.vertices=pts;Asset(stripe,"GuardStripe");
                }
                Link(plate,stripe);
            }
            look.variations=pairs.ToArray();
            EditorUtility.SetDirty(look);EditorSceneManager.MarkSceneDirty(look.gameObject.scene);
            Undo.CollapseUndoOperations(group);SceneView.RepaintAll();
            return targets.Length;
        }
    }
}
