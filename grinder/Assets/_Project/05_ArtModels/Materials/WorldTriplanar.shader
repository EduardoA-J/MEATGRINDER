Shader "MEATGRINDER/World Triplanar PBR"
{
 Properties
 {
  _BaseColor("Tint", Color)=(1,1,1,1)
  _BaseMap("Albedo", 2D)="white" {}
  _NormalMap("World normal detail (RGB)", 2D)="bump" {}
  _MaskMap("Metallic / AO / Smoothness / Height", 2D)="white" {}
  _WorldScale("Tiles per metre", Float)=0.3
  _NormalStrength("Normal strength", Range(0,2))=0.65
  _Metallic("Metallic", Range(0,1))=0
  _Smoothness("Smoothness", Range(0,1))=0.3
  _Moss("Organic moss coverage", Range(0,1))=0
  _MossColor("Moss", Color)=(0.13,0.19,0.07,1)
 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Name "ForwardLit"
   Tags { "LightMode"="UniversalForwardOnly" }
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma target 3.5
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
   #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
   #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
   #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
   #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
   #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
   TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);
   CBUFFER_START(UnityPerMaterial)
    float4 _BaseColor, _MossColor;
    float _WorldScale, _NormalStrength, _Metallic, _Smoothness, _Moss;
   CBUFFER_END
   struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
   struct V { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float fog:TEXCOORD2; };
   V Vert(A i) { V o; o.world=TransformObjectToWorld(i.positionOS.xyz); o.positionCS=TransformWorldToHClip(o.world); o.normal=TransformObjectToWorldNormal(i.normalOS); o.fog=ComputeFogFactor(o.positionCS.z); return o; }
   half4 Frag(V i):SV_Target
   {
    float3 p=i.world*_WorldScale, n=normalize(i.normal);
    float3 w=pow(abs(n),4); w/=max(dot(w,1),0.001);
    half4 ax=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.zy);
    half4 ay=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.xz);
    half4 az=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.xy);
    half4 mx=SAMPLE_TEXTURE2D(_MaskMap,sampler_MaskMap,p.zy);
    half4 my=SAMPLE_TEXTURE2D(_MaskMap,sampler_MaskMap,p.xz);
    half4 mz=SAMPLE_TEXTURE2D(_MaskMap,sampler_MaskMap,p.xy);
    w*=max(float3(mx.a,my.a,mz.a),.15); w/=max(dot(w,1),.001);
    half4 mask=mx*w.x+my*w.y+mz*w.z;
    float3 nx=SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,p.zy).xyz*2-1;
    float3 ny=SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,p.xz).xyz*2-1;
    float3 nz=SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,p.xy).xyz*2-1;
    nx.xy*=_NormalStrength; ny.xy*=_NormalStrength; nz.xy*=_NormalStrength;
    float3 detail=normalize(float3(nx.z*sign(n.x),nx.y,nx.x)*w.x + float3(ny.x,ny.z*sign(n.y),ny.y)*w.y + float3(nz.x,nz.y,nz.z*sign(n.z))*w.z);
    float organic=sin(i.world.x*.31+sin(i.world.z*.22)*2)*sin(i.world.y*.43+sin(i.world.x*.17));
    float moss=smoothstep(1-_Moss*1.8,1,organic)*saturate(n.y*.6+.5);
    SurfaceData s=(SurfaceData)0;
    s.albedo=lerp((ax.rgb*w.x+ay.rgb*w.y+az.rgb*w.z)*_BaseColor.rgb,_MossColor.rgb,moss);
    s.metallic=_Metallic*mask.r*(1-moss); s.smoothness=_Smoothness*mask.b;
    s.occlusion=mask.g; s.alpha=1; s.normalTS=half3(0,0,1);
    InputData d=(InputData)0; d.positionWS=i.world; d.normalWS=detail;
    d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world); d.shadowCoord=TransformWorldToShadowCoord(i.world);
    d.bakedGI=SampleSH(detail); d.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
    d.shadowMask=half4(1,1,1,1); d.vertexLighting=VertexLighting(i.world,detail);
    half4 col=UniversalFragmentPBR(d,s); col.rgb=MixFog(col.rgb,i.fog); return col;
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
  UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
 FallBack "Universal Render Pipeline/Lit"
}
