Shader "MEATGRINDER/Bounded Volumetric Mist"
{
 Properties { _Color("Scattering",Color)=(.5,.55,.45,1) _Density("Extinction per metre",Range(0,.1))=.008 _Drift("Drift",Float)=.1 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" "RenderType"="Transparent" }
  Pass
  {
   Blend One OneMinusSrcAlpha
   ZWrite Off ZTest Always Cull Front
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma target 3.5
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
    float4 _Color; float _Density, _Drift;
   CBUFFER_END
   struct V { float4 pos:SV_POSITION; float3 world:TEXCOORD0; };
   V Vert(float4 p:POSITION) { V o; o.world=TransformObjectToWorld(p.xyz); o.pos=TransformWorldToHClip(o.world); return o; }
   half4 Frag(V i):SV_Target
   {
    float2 uv=GetNormalizedScreenSpaceUV(i.pos);
    float depth=SampleSceneDepth(uv);
    #if !UNITY_REVERSED_Z
     depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
    #endif
    float3 surface=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
    float3 origin=_WorldSpaceCameraPos, dir=normalize(i.world-origin);
    float3 ro=TransformWorldToObject(origin), rd=mul((float3x3)unity_WorldToObject,dir);
    rd=sign(rd+1e-8)*max(abs(rd),1e-7);
    float3 t0=(-.5-ro)/rd, t1=(.5-ro)/rd;
    float3 nearT=min(t0,t1), farT=max(t0,t1);
    float entry=max(0,max(nearT.x,max(nearT.y,nearT.z)));
    float exit=min(min(farT.x,min(farT.y,farT.z)),dot(surface-origin,dir));
    if(exit<=entry) return 0;
    float stepLength=(exit-entry)/12, optical=0;
    [unroll] for(int k=0;k<12;k++)
    {
     float3 p=origin+dir*(entry+(k+.5)*stepLength);
     float noise=.65+.35*sin(p.x*.07+_Time.y*_Drift)*sin(p.z*.09+p.y*.06);
     float3 localPoint=abs(TransformWorldToObject(p))*2;
     float boundary=max(localPoint.x,max(localPoint.y,localPoint.z));
     float edge=1-smoothstep(.55,1,boundary);
     optical+=noise*edge*stepLength*_Density;
    }
    half alpha=1-exp(-optical);
    Light sun=GetMainLight();
    float phase=pow(saturate(dot(dir,-sun.direction)),8);
    return half4(_Color.rgb*(.75+sun.color*.25+phase*.4)*alpha,alpha);
   }
   ENDHLSL
  }
 }
}
