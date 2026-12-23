using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace Sunflower.Editor
{
    public static class ShutterTools
    {
        public static void Reveal(Transform t)
        {
            if(!t)return;
            Selection.activeGameObject=t.gameObject;
            EditorGUIUtility.PingObject(t.gameObject);
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        [MenuItem("Tools/Sunflower/Group and select Roll")]
        public static void GroupRoll()
        {
            var scene=SceneManager.GetActiveScene();
            if(Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                !scene.path.StartsWith("Assets/Sunflower/Warehouse/Scenes/SC_ArtTest_Warehouse"))return;
            var freight=scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<Transform>(true))
                .SingleOrDefault(t=>t.name=="Freight • 8 m" && t.parent && t.parent.name=="Doors");
            if(!freight){Debug.LogWarning("Freight • 8 m 을 찾을 수 없습니다.");return;}
            var roll=freight.Find("Roll");
            var campus=scene.GetRootGameObjects().FirstOrDefault(t=>t.name=="Campus");
            var outer=campus?campus.transform.Find("01  Dispatch frontage/Roll"):null;
            bool addOuter=outer && outer.gameObject.activeSelf && (!roll || !roll.Find("Outer face"));
            if(roll&&!addOuter){Reveal(roll);return;}
            string[] names={"Closed rolling door","Slat","Inset grip","Grip","Rubber seal"};
            var parts=freight.Cast<Transform>().Where(t=>names.Contains(t.name)).ToArray();
            if(!roll && !parts.Any(t=>t.name=="Slat" || t.Find("Slat")))return;
            Undo.IncrementCurrentGroup();
            int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Group rolling shutter");
            if(!roll){
                roll=new GameObject("Roll",typeof(RollAssembly)).transform;
                roll.SetParent(freight,false);
                Undo.RegisterCreatedObjectUndo(roll.gameObject,"Roll");
                var slats=roll;
                if(parts.Any(t=>t.name=="Slat")){
                    slats=new GameObject("Slats").transform;
                    slats.SetParent(roll,false);
                    Undo.RegisterCreatedObjectUndo(slats.gameObject,"Slats");
                }
                foreach(var p in parts)Undo.SetTransformParent(p,p.name=="Slat"?slats:roll,"Group shutter parts");
            }
            if(addOuter){
                var face=Object.Instantiate(outer.gameObject,roll);
                face.name="Outer face";
                face.transform.SetPositionAndRotation(outer.position,outer.rotation);
                face.transform.localScale=outer.localScale;
                Undo.RegisterCreatedObjectUndo(face,"Outer face");
                Undo.RecordObject(outer.gameObject,"Use grouped shutter");
                outer.gameObject.SetActive(false);
                outer.gameObject.name="Outer face • source";
                PrefabUtility.RecordPrefabInstancePropertyModifications(outer.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
            if(!Application.isBatchMode)Reveal(roll);
        }
    }
}
