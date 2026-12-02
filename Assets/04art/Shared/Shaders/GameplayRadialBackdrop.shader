Shader "HoleOut/Gameplay Radial Backdrop"
{
    Properties
    {
        _CenterColor ("Center", Color) = (0.20, 0.13, 0.38, 1)
        _EdgeColor ("Edge", Color) = (0.43, 0.34, 0.66, 1)
        _Gradient ("Center UV / Radius / Falloff", Vector) = (0.5, 0.5, 1.15, 1.2)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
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
            CBUFFER_START(UnityPerMaterial)
                float4 _CenterColor;
                float4 _EdgeColor;
                float4 _Gradient;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }
            float4 Frag(Varyings input) : SV_Target
            {
                float2 aspect = _ScaledScreenParams.xy / min(_ScaledScreenParams.x, _ScaledScreenParams.y);
                float distance = length((input.uv - _Gradient.xy) * aspect);
                float t = pow(saturate(distance / _Gradient.z), _Gradient.w);
                float3 color = lerp(_CenterColor.rgb, _EdgeColor.rgb, smoothstep(0, 1, t));
                // Nhiễu dưới một mức màu 8-bit để làm mượt dải chuyển sắc.
                float noise = frac(52.9829189 * frac(dot(input.positionCS.xy, float2(0.06711056, 0.00583715))));
                return float4(saturate(color + (noise - 0.5) / 255.0), 1);
            }
            ENDHLSL
        }
    }
}
