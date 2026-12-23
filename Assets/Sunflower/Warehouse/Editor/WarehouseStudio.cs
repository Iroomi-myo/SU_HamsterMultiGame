using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using RetroPSX;
using RetroPSX.Rendering;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace Sunflower.Editor
{
    // One-time authoring recipe. Only generates into a new directory.
    public static partial class WarehouseStudio
    {
        const string Root = "Assets/Sunflower/Warehouse/";
        const string Kit = "Assets/TWELF_CreativeStudio/LowPolyWarehouseKit/Prefabs/";
        const string ScenePath = Root + "Scenes/SC_ArtTest_Warehouse.unity";
        const string Render = Root + "Rendering/";
        const float W = 40, D = 30, H = 10;
        const int Bays = 5;
        static readonly Dictionary<string,Material> paint = new();
        static readonly Dictionary<string,Mesh> models = new();
        static readonly List<WarehouseLook.Pair> pairs = new();
        static Transform floor,walls,roof,steel,windows,doors,lights;
        static WarehouseLook control;
        static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
        static Color C(string hex) { ColorUtility.TryParseHtmlString("#"+hex,out var c); return c; }
        static T Save<T>(T obj,string path) where T : Object {
            AssetDatabase.CreateAsset(obj,path);
            return obj;
        }
        static Transform Group(string name,Transform parent=null,float x=0,float y=0,float z=0,float yaw=0)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false); t.localPosition=V(x,y,z); t.localRotation=Quaternion.Euler(0,yaw,0);
            return t;
        }
        static GameObject KitPart(Transform p,string id,Vector3 pt,Vector3 scale)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Kit+id+".prefab");
            var obj=(GameObject)PrefabUtility.InstantiatePrefab(source,p);
            obj.transform.localPosition=pt; obj.transform.localScale=scale;
            return obj;
        }
        static Mesh AssetMesh(string id,Mesh m)
        {
            m.name=id; m.RecalculateBounds();
            models[id]=Save(m,Root+"Meshes/"+id+".asset");
            return m;
        }
        static Mesh Block(string id,float top=1,float bevel=0,float lean=0)
        {
            // Truncated square prism with optional one-segment cuts on vertical corners.
            if(models.TryGetValue(id,out var cached)) return cached;
            var v=new List<Vector3>(); var uv=new List<Vector2>(); var tri=new List<int>();
            float b=.5f-bevel;
            var ring=bevel==0 ? new[]{new Vector2(-b,-b),new Vector2(b,-b),new Vector2(b,b),new Vector2(-b,b)} :
              new[]{new Vector2(-b,-.5f),new Vector2(b,-.5f),new Vector2(.5f,-b),new Vector2(.5f,b),
                    new Vector2(b,.5f),new Vector2(-b,.5f),new Vector2(-.5f,b),new Vector2(-.5f,-b)};
            Vector3 P(int i,int level) { var q=ring[i%ring.Length]*(level==1?top:1); return V(q.x+level*lean,level-.5f,q.y); }
            for(int i=0;i<ring.Length;i++){
                int k=v.Count;
                v.AddRange(new[]{P(i,0),P(i,1),P(i+1,1),P(i+1,0)});
                uv.AddRange(new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right});
                tri.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
            }
            for(int f=0;f<2;f++){
                int k=v.Count;
                for(int i=0;i<ring.Length;i++){
                    v.Add(P(i,f)); uv.Add(ring[i]+Vector2.one*.5f);
                    if(i>=2) tri.AddRange(new[]{k,k+i-1+f,k+i-f});
                }
            }
            var mesh=new Mesh {vertices=v.ToArray(),uv=uv.ToArray(),triangles=tri.ToArray()};
            mesh.RecalculateNormals(); mesh.RecalculateTangents();
            return AssetMesh(id,mesh);
        }
        static void Pair(MeshFilter mf, Mesh normal, Mesh shaped)
        {
            mf.sharedMesh=shaped;
            pairs.Add(new WarehouseLook.Pair{target=mf,original=normal,shaped=shaped});
        }
        static Transform Box(Transform parent,string name,string mat,Vector3 center,Vector3 size,bool solid=false,string shape=null)
        {
            var t=Group(name,parent);
            t.localPosition=center;t.localScale=size;
            var mf=t.gameObject.AddComponent<MeshFilter>();
            var mr=t.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial=paint[mat]; mr.reflectionProbeUsage=ReflectionProbeUsage.Off;
            if(mat=="Glass"||mat=="Tube"||mat=="Amber"||mat=="Line") mr.shadowCastingMode=ShadowCastingMode.Off;
            if(shape==null) mf.sharedMesh=Block("Block");
            else Pair(mf,Block("Cut",1,.07f),models[shape]);
            if(solid)t.gameObject.AddComponent<BoxCollider>();
            return t;
        }
        static void Beam(Transform p,Vector3 a,Vector3 b,float width,float depth,string mat="Steel")
        {
            var t=Box(p,"Brace",mat,(a+b)*.5f,V(width,depth,(b-a).magnitude));
            t.localRotation=Quaternion.LookRotation(b-a,Vector3.forward);
        }

        // Reproject only a copy of the atlas UVs. All kit source vertices and .meta files stay untouched.
        static void Refinish(GameObject obj,string mat,bool flat=false)
        {
            var mf=obj.GetComponent<MeshFilter>();
            string id=flat?"SlabUV":"WallUV";
            if(!models.TryGetValue(id,out Mesh mesh)){
                mesh=Object.Instantiate(mf.sharedMesh);
                var pts=mesh.vertices;var uvs=new Vector2[pts.Length];var bounds=mesh.bounds;
                for(int i=0;i<pts.Length;i++){
                    var q=pts[i]-bounds.min;
                    uvs[i]=new Vector2(q.x/bounds.size.x,flat?q.z/bounds.size.z:q.y/bounds.size.y);
                }
                mesh.uv=uvs;AssetMesh(id,mesh);
                if(!flat){
                    var alt=Object.Instantiate(mesh);
                    for(int i=0;i<pts.Length;i++){
                        var q=pts[i];
                        if(q.y>.01f && q.y<bounds.max.y-.01f) q.z*=1.038f;
                        pts[i]=q;
                    }
                    alt.vertices=pts;alt.RecalculateNormals();AssetMesh("WallRelief",alt);
                }
            }
            if(flat)mf.sharedMesh=mesh;else Pair(mf,mesh,models["WallRelief"]);
            obj.GetComponent<MeshRenderer>().sharedMaterial=paint[mat];
            foreach(var col in obj.GetComponents<Collider>())col.enabled=false;
        }

        static Texture2D Grain(string id,int size,Func<float,float,Color> pixel)
        {
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,true,false);
            tex.wrapMode=TextureWrapMode.Clamp;
            tex.filterMode=FilterMode.Bilinear;
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                tex.SetPixel(x,y,pixel((x+.5f)/size,(y+.5f)/size));
            tex.Apply();
            return Save(tex,Root+"Textures/"+id+".asset");
        }
        static void Mat(string id,string color,Texture2D map=null,float glow=0,bool lit=false)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/"+(lit||glow>0?"Lit":"Simple Lit")));
            m.SetColor("_BaseColor",C(color));m.SetFloat("_Smoothness",.055f);
            if(m.HasProperty("_SpecColor"))m.SetColor("_SpecColor",Color.black);
            if(m.HasProperty("_SpecularHighlights"))m.SetFloat("_SpecularHighlights",0);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            if(map)m.SetTexture("_BaseMap",map);
            if(glow>0){
                m.SetColor("_EmissionColor",C(color).linear*glow);
                if(map)m.SetTexture("_EmissionMap",map);
                m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;
                m.EnableKeyword("_EMISSION");
            }
            paint[id]=Save(m,Root+"Materials/"+id+".mat");
        }
        static void Palette()
        {
            var rng=new System.Random(1948);
            float Noise() => (float)rng.NextDouble()-.5f;
            Color Tint(Color c,float v) => new Color(c.r*v,c.g*v,c.b*v,1);
            var slab=Grain("Trowelled",128,(u,v)=>{
                float edge=Min(Min(u,1-u),Min(v,1-v));
                float n=PerlinNoise(5*u,5*v)*.09f+PerlinNoise(14*u,19*v)*.032f+Noise()*.052f;
                return Tint(C("A99E94"),(.935f+n)*(edge<.006f?.79f:edge<.014f?.95f:1));
            });
            var wall=Grain("Enamel",128,(u,v)=>{
                float n=Noise()*.033f+.045f*PerlinNoise(14*u,v*5);
                Color c=v<.044f?C("344348"):v<.346f?C("398E80"):v<.361f?C("2C625F"):v<.379f?C("E1A748"):C("F4DBAC");
                if(v<.39f && Noise()>.477f)c=Color.Lerp(c,C("BFB097"),.36f);
                return Tint(c,(.74f+.245f*SmoothStep(0,1,Min(1,v*6))+n)*(u<.005f||u>.995f?.87f:1));
            });
            var high=Grain("Cladding",128,(u,v)=>{
                float seam=Repeat(u*8,1);
                return Tint(C("E4D4B9"),(.78f+.2f*Sin(v*PI)+Noise()*.022f)*(seam<.07f?.87f:1));
            });
            var hazard=Grain("Caution",64,(u,v)=>Tint(Repeat(v*3+u*.84f,1)<.5f?C("F2B347"):C("30373A"),.92f+Noise()*.11f));
            var glass=Grain("Daylight",64,(u,v)=>Color.Lerp(C("FFE3A6"),C("C0ECFF"),v)*(.97f+Noise()*.035f));
            var steelGrain=Grain("Mill",64,(u,v)=>Tint(Color.white,.8f+.18f*Sin(v*PI)+.035f*Noise()));
            Mat("Concrete","FFFFFF",slab,0,true);Mat("Enamel","FFFFFF",wall);Mat("Panel","FFFFFF",high);
            Mat("Steel","49606A",steelGrain);Mat("Flange","62797A");Mat("Graphite","323F49");
            Mat("Safety","FFFFFF",hazard);Mat("Line","FBBB4B");Mat("Gold","E89C3E",steelGrain);
            Mat("Oxide","B35D3E");Mat("Roll","62A197",steelGrain);Mat("Inset","335957");
            Mat("Ivory","E2D6BC");Mat("Roof","81888F",steelGrain);
            Mat("Glass","FFFFFF",glass,3.7f);Mat("Tube","A1F7FF",null,2.65f);Mat("Amber","FFB544",null,2.4f);
            Block("Column",1.043f,.07f,.085f); Block("Foot",1.032f,.07f,-.018f);
            Block("Hood",1.023f,.07f);Block("LampShell",1.028f,.07f,.006f);
        }
    }
}
