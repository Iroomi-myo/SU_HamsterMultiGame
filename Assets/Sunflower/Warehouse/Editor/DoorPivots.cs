using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sunflower.Editor
{
    public static class DoorPivots
    {
        [MenuItem("Tools/Sunflower/Align door pivots")]
        public static void Align()
        {
            var scene=SceneManager.GetActiveScene();
            if(Application.isPlaying || scene.path!="Assets/Sunflower/Warehouse/Scenes/SC_ArtTest_Warehouse_Campus.unity")return;
            var doors=GameObject.Find("Environment/Doors")?.transform;
            if(!doors || doors.gameObject.scene!=scene)return;
            var door=doors.Find("Personnel/SM_Door_Single");
            var roll=doors.Find("Freight • 8 m/Roll");
            if(!door || !roll || !door.TryGetComponent<BoxCollider>(out var box))return;
            var plate=roll.Find("Closed rolling door");
            var seal=plate?plate.Find("Rubber seal"):null;
            if(!seal)seal=roll.Find("Rubber seal");
            if(!seal || !seal.TryGetComponent<MeshFilter>(out var filter))return;
            Undo.IncrementCurrentGroup();
            int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Align door pivots");
            Undo.RecordObjects(new Object[]{door,box,roll},"Door pivots");
            // Hinge clearance includes the exterior jamb and the 50 mm thick leaf.
            // Keep the kit's existing hinge origin and any authored opening angle.
            door.localPosition=new Vector3(.522f,.055f,.062f);
            door.localScale=new Vector3(1.07f/1.16f,2.21f/2.28f,1);
            // The supplier's 170 mm box included both projecting handles.
            box.size=new Vector3(1.16f,2.28f,.05f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(door);
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            var bounds=filter.sharedMesh.bounds;
            var bottom=seal.TransformPoint(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
            var delta=roll.InverseTransformPoint(bottom);
            if(delta.sqrMagnitude>1e-10f){
                foreach(Transform child in roll){
                    Undo.RecordObject(child,"Preserve shutter geometry");
                    child.localPosition-=delta;
                }
                roll.position=bottom;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
            if(!Application.isBatchMode){
                Tools.pivotMode=PivotMode.Pivot;
                Tools.pivotRotation=PivotRotation.Local;
                SceneView.RepaintAll();
            }
            Debug.Log("Warehouse pivots aligned: "+door.position.ToString("F3")+" / "+roll.position.ToString("F3"));
        }
    }
}
