using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Sunflower.Editor
{
    public static partial class WarehouseStudio
    {
        // Soft additive cards run parallel to the incident sun. No particle or camera script.
        static void Dust()
        {
            var t=Group("Dust • west glazing",lights);
            var wash=Grain("RayFalloff",128,(u,v)=>{
                float feather=SmoothStep(0,1,Min(v,1-v)*4);
                return new Color(1,.83f,.55f,.086f*feather*Pow(1-u,1.65f));
            });
            var m=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetTexture("_BaseMap",wash);m.SetFloat("_Surface",1);m.SetFloat("_Blend",2);
            m.SetFloat("_Cull",0);m.SetFloat("_ZWrite",0);
            m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.One);
            m.SetOverrideTag("RenderType","Transparent");m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue=(int)RenderQueue.Transparent;Save(m,Root+"Materials/Dust.mat");
            var dir=V(1,-.378f,.35f)*15;
            var mesh=AssetMesh("RakingLight",new Mesh {
                vertices=new[]{Vector3.zero,Vector3.up*2.59f,dir+Vector3.up*2.59f,dir},
                uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},triangles=new[]{0,1,2,0,2,3}});
            mesh.RecalculateNormals();
            for(int i=0;i<Bays;i++){
                for(int j=-1;j<=1;j++){
                    var card=Group("Shaft",t,-W/2+.2f,5.86f,(i+.5f)*D/Bays-D/2+j*1.52f);
                    card.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var r=card.gameObject.AddComponent<MeshRenderer>();
                    r.sharedMaterial=m;r.shadowCastingMode=ShadowCastingMode.Off;
                }
            }
        }
    }
}
