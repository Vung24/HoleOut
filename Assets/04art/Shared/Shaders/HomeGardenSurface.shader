Shader "Home/Garden Depth"
{
    Properties
    {
        _Opening ("Opening Radius", Float) = 0.69
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry-40" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Opening;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float2 ground : TEXCOORD0; };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.ground = positionOS.xz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(dot(input.ground, input.ground) - _Opening * _Opening);
                return 0;
            }
            ENDHLSL
        }
    }
}
