using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Sunflower.Editor
{
    public static partial class WarehouseStudio
    {
        [MenuItem("Tools/Sunflower/Attach Campus")]
        public static void AttachCampus()
        {
            var sc=SceneManager.GetActiveScene();
            if(sc.path!=ScenePath||Application.isPlaying||SceneManager.sceneCount!=1)
                throw new InvalidOperationException("Open only SC_ArtTest_Warehouse in Edit Mode.");
            var look=UnityEngine.Object.FindFirstObjectByType<WarehouseLook>();
            if(!look || GameObject.Find("Campus") || look.marks.Length!=3)return;
            var site=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Campus/Campus.prefab");
            var sky=AssetDatabase.LoadAssetAtPath<Material>(Root+"Campus/LateAfternoon.mat");
            if(!site|| !sky)throw new IOException("Missing campus assets.");
            if(!Application.isBatchMode){
                Directory.CreateDirectory("Library/SunflowerBackup");
                string key=DateTime.Now.ToString("yyyyMMdd_HHmmss");
                File.Copy(sc.path,"Library/SunflowerBackup/Disk_"+key+".unity");
                if(sc.isDirty){
                    string copy=AssetDatabase.GenerateUniqueAssetPath(Root+"Scenes/BeforeCampus_"+key+".unity");
                    if(!EditorSceneManager.SaveScene(sc,copy,true))throw new IOException("Backup failed.");
                    Debug.Log("Preserved edits in "+copy);
                }
            }
            int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Attach campus");
            var obj=(GameObject)PrefabUtility.InstantiatePrefab(site,sc);
            Undo.RegisterCreatedObjectUndo(obj,"Add campus");
            Undo.RecordObjects(new UnityEngine.Object[]{look,look.lens},"Campus cameras");
            RenderSettings.skybox=sky;
            look.lens.clearFlags=CameraClearFlags.Skybox;
            look.lens.farClipPlane=352;
            Array.Resize(ref look.marks,6); Array.Resize(ref look.fovs,6);
            void Mark(int i,string name,Vector3 pos,Vector3 aim,float fov){
                var t=Group(name,look.marks[0].parent);
                t.position=pos;t.LookAt(aim);look.marks[i]=t;look.fovs[i]=fov;
                Undo.RegisterCreatedObjectUndo(t.gameObject,"Viewpoint");
            }
            Mark(3,"04 • Yard",V(-12,4.3f,42),V(0,4.46f,14),52);
            Mark(4,"05 • Parking",V(36,2.48f,35),V(11,3.49f,29),59);
            Mark(5,"06 • Aerial",V(43,24,77),V(0,4,17),51);
            EditorUtility.SetDirty(look);
            EditorUtility.SetDirty(look.lens);
            EditorSceneManager.MarkSceneDirty(sc);
            Undo.CollapseUndoOperations(group);
            if(!EditorSceneManager.SaveScene(sc))throw new IOException("Unable to save campus");
            Selection.activeGameObject=look.gameObject;
            Debug.Log("Sunflower campus attached with six views.");
        }
    }
}
