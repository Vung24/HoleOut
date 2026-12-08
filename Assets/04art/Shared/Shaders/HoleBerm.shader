// Gờ mềm quanh miệng hố chờ: sáng nhất sát miệng rồi loang trong suốt dần ra nền (không có mép cứng),
// phía gần camera có bóng nhẹ dưới gờ. Vẽ trong suốt nên hoà vào mọi nền (caro sáng, gradient tối).
// _BaseColor là màu gờ (khay chờ đổi màu này khi cảnh báo); bán kính/độ cao khớp mesh HoleOutDockRing.
Shader "HoleOut/HoleBerm"
{
    Properties
    {
        _BaseColor ("Berm Color (a = strength)", Color) = (0.69, 0.64, 0.8, 0.9)
        _ShadeColor ("Near Shade (a = strength)", Color) = (0.08, 0.05, 0.18, 0.4)
        _Falloff ("Berm Falloff", Range(0.3, 6)) = 1.8
        _Width ("Berm Width (0..1 of ring)", Range(0.1, 1)) = 0.85
        _InnerRadius ("Inner Radius (object)", Float) = 0.385
        _OuterRadius ("Outer Radius (object)", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _ShadeColor;
                float _Falloff;
                float _Width;
                float _InnerRadius;
                float _OuterRadius;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 ring : TEXCOORD0; // x: 0 sát miệng .. 1 mép ngoài, y: hướng dọc màn hình (-1 gần .. 1 xa)
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 upOS = TransformWorldToObjectDir(UNITY_MATRIX_V[1].xyz);
                float2 up = upOS.xz;
                up = dot(up, up) > 1e-6 ? normalize(up) : float2(0, 1);
                float2 p = input.positionOS.xz;
                float r = length(p);
                output.ring = float2(saturate((r - _InnerRadius) / max(_OuterRadius - _InnerRadius, 1e-4)),
                                     r > 1e-4 ? dot(p / r, up) : 0);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float t = saturate(input.ring.x / max(_Width, 1e-3));
                float u = input.ring.y;
                // Gờ: đậm nhất sát miệng, nhạt dần ra ngoài.
                float berm = _BaseColor.a * pow(1 - t, _Falloff);
                // Bóng dưới gờ phía gần camera, nằm giữa dải gờ.
                float shade = _ShadeColor.a * saturate(-u) * smoothstep(0.0, 0.45, t) * (1 - smoothstep(0.55, 1.0, t));
                float alpha = saturate(berm + shade * (1 - berm));
                float3 col = lerp(_ShadeColor.rgb, _BaseColor.rgb, berm / max(berm + shade * (1 - berm), 1e-4));
                return float4(col, alpha);
            }
            ENDHLSL
        }
    }
}
