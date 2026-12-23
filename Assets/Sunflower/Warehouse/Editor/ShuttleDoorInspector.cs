using UnityEditor;
using UnityEngine;
namespace Sunflower.Editor
{
    [CustomEditor(typeof(ShuttleDoor))]
    public sealed class ShuttleDoorInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            Controls((ShuttleDoor)target);
        }
        internal static void Controls(ShuttleDoor door)
        {
            if(!door || !door.FrontLeaf || !door.RearLeaf)return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("통근버스  /  승객문",door.IsOpen?"열림":door.IsClosed?"닫힘":door.Opening?"여는 중":"닫는 중");
            using(new EditorGUILayout.HorizontalScope()){
                if(GUILayout.Button("문 열기"))Set(door,true);
                if(GUILayout.Button("문 닫기"))Set(door,false);
            }
            EditorGUILayout.HelpBox(Application.isPlaying?"Game 창에서 B로 여닫습니다. 문 앞에 충돌체가 있으면 다시 열립니다.":"편집 모드에서 설정한 상태로 시작합니다. Play에서 B를 눌러 여닫을 수 있습니다.",MessageType.None);
        }
        static void Set(ShuttleDoor door,bool open)
        {
            if(Application.isPlaying){
                if(open)door.Open();else door.Close();
                return;
            }
            Object[] parts={door,door.FrontLeaf,door.RearLeaf};
            Undo.RecordObjects(parts,"Shuttle door");
            door.SetPreview(open,door.RearLeaf,door.FrontLeaf);
            foreach(var obj in parts){
                if(PrefabUtility.IsPartOfPrefabInstance(obj))PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
                EditorUtility.SetDirty(obj);
            }
            SceneView.RepaintAll();
        }
        public override bool RequiresConstantRepaint()=>Application.isPlaying;
    }
}
