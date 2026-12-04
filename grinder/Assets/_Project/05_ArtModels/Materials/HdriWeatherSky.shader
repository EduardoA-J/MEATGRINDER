Shader "MEATGRINDER/HDRI Weather Sky"
{
    Properties
    {
        _MainTex ("Equirectangular HDRI", 2D) = "white" {}
        _FlipVertical ("Flip vertical", Float) = 0
        _Exposure ("Exposure", Range(0, 8)) = 1
        _Rotation ("Orientation", Range(0, 360)) = 0
        _RotationSpeed ("Rotation speed (1000 = 1 degree/second)", Float) = 1000
        _Distortion ("Procedural distortion", Range(0, 0.05)) = 0.003
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Pass
        {
            ZWrite Off Cull Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float _FlipVertical;
            float _Exposure, _Rotation, _RotationSpeed, _Distortion;
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float angle = radians(_Rotation + _RotationSpeed * _Time.y * 0.001);
                float cosine = cos(angle), sine = sin(angle);
                direction.xz = float2(direction.x * cosine - direction.z * sine,
                                      direction.x * sine + direction.z * cosine);
                float2 uv = float2(atan2(direction.z, direction.x) * (0.5 / PI) + 0.5,
                                   acos(clamp(direction.y, -1.0, 1.0)) / PI);
                uv.y = lerp(uv.y, 1.0 - uv.y, _FlipVertical);
                float wave = sin(uv.x * 31.0 + _Time.y * 0.63) * cos(uv.y * 19.0 - _Time.y * 0.41);
                uv += _Distortion * wave * float2(1.0, 0.35);
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv) * _Exposure;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
