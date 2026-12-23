Shader "Sunflower/Sky"
{
 Properties
 {
   _High ("Upper sky", Color) = (.24,.57,.79,1)
   _Low ("Horizon", Color) = (1,.87,.66,1)
   _Cloud ("Clouds", Color) = (1,.97,.86,1)
 }
 SubShader
 {
   Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline"}
   Cull Off ZWrite Off
   Pass
   {
     HLSLPROGRAM
     #pragma vertex Vert
     #pragma fragment Frag
     #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
     #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
     CBUFFER_START(UnityPerMaterial)
     float4 _High, _Low, _Cloud;
     CBUFFER_END
     struct Vary {float4 pos: SV_POSITION; float3 dir:TEXCOORD0;};
     Vary Vert(float4 p:POSITION)
     {
       Vary o; o.pos=TransformObjectToHClip(p.xyz);o.dir=p.xyz;return o;
     }
     float hash21(float2 p) {p=frac(p*float2(.1031,.11369));p+=dot(p,p.yx+19.19);return frac((p.x+p.y)*p.x);}
     float cloud(float2 p) {
       float2 a=floor(p),f=frac(p);f=f*f*(3.-2.*f);
       return lerp(lerp(hash21(a),hash21(a+float2(1,0)),f.x),lerp(hash21(a+float2(0,1)),hash21(a+1),f.x),f.y);
     }
     half4 Frag(Vary i):SV_Target
     {
       float3 d=normalize(i.dir);
       float3 c=lerp(_Low.rgb,_High.rgb,saturate(1-exp(-max(0,d.y)*4.8)));
       float2 p=d.xz/max(.05,d.y)*float2(.94,1.6);
       float v=cloud(p)*.68+cloud(p*2.8)*.23+cloud(p*7.1)*.09;
       float f=smoothstep(.11,.33,d.y);
       c=lerp(c,_Cloud.rgb*.77,smoothstep(.574,.59,v)*f*.77);
       c=lerp(c,_Cloud.rgb,smoothstep(.615,.625,v)*f*.97);
       float s=saturate(dot(d,GetMainLight().direction));
       return half4(c+.42*pow(s,24)*float3(1,.72,.42)+step(.99934,s)*2.6,1);
     }
     ENDHLSL
   }
 }
}
