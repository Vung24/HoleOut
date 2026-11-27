Shader "Home/Garden Backdrop"
{
    Properties
    {
        [MainTexture] _MainTex ("Garden", 2D) = "white" {}
        _ArtworkUv ("Artwork UV", Vector) = (0, 0, 1, 1)
        _Mouth ("Mouth Center / Half Size", Vector) = (0.496, 0.493, 0.132, 0.047)
        _MouthScale ("Mouth Scale", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Geometry-100" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Mouth;
                float4 _ArtworkUv;
                float _MouthScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = _ArtworkUv.xy + input.uv * _ArtworkUv.zw;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 offset = input.uv - _Mouth.xy;
                float d = length(offset / _Mouth.zw);
                float fromInside = d / _MouthScale;
                float boundary = 2.02;
                float fromOutside = lerp(1, boundary, saturate((d - _MouthScale) / (boundary - _MouthScale)));
                float sourceDistance = d < _MouthScale ? fromInside : max(fromOutside, d * step(boundary, d));
                float2 uv = _Mouth.xy + offset * (d > 0.001 ? sourceDistance / d : 1);
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, saturate(uv));
            }
            ENDHLSL
        }
    }
}
