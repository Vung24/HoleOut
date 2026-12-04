// Viền highlight 3D phát sáng cho khối đang chọn/kéo (dùng Cull Front đẩy dọc pháp tuyến):
// không che mặt trước hay chữ số, ôm khít mọi hình khối kể cả góc lõm L/T/Plus và tự cắt theo _ClipPlane.
Shader "HoleOut/Block Highlight"
{
    Properties
    {
        _Color ("Core Rim Color", Color) = (1, 1, 1, 1)
        _HaloColor ("Outer Halo Color", Color) = (1, 0.92, 0.72, 1)
        _Intensity ("Intensity", Range(0, 1)) = 1
        _OutlineWidth ("Outline Width (cell units)", Range(0.005, 0.08)) = 0.034
        _HaloScale ("Halo Width Multiplier", Range(1.1, 3.0)) = 2.0
        _HaloAlpha ("Halo Alpha", Range(0, 1)) = 0.42
        _OutlineAlpha ("Outline Alpha", Range(0, 1)) = 0.95
        [HideInInspector] _ClipPlane ("Clip Plane (world n.xyz, d): giữ phần dot(n,p) <= d", Vector) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        // Pass 0: Quầng sáng mềm rộng hơn ở ngoài cùng (Additive).
        Pass
        {
            Name "HighlightHalo"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex VertHalo
            #pragma fragment FragHalo
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HaloColor;
                half _Intensity;
                float _OutlineWidth;
                float _HaloScale;
                half _HaloAlpha;
                half _OutlineAlpha;
                float4 _ClipPlane;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings VertHalo(Attributes input)
            {
                Varyings output;
                float3 expanded = input.positionOS.xyz + normalize(input.normalOS) * (_OutlineWidth * _HaloScale);
                output.positionWS = TransformObjectToWorld(expanded);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 FragHalo(Varyings input) : SV_Target
            {
                clip(_ClipPlane.w - dot(_ClipPlane.xyz, input.positionWS));
                half a = saturate(_Intensity * _HaloAlpha);
                return half4(_HaloColor.rgb, a);
            }
            ENDHLSL
        }

        // Pass 1: Viền highlight 3D sắc nét ôm sát chu vi khối.
        Pass
        {
            Name "HighlightCore"
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex VertCore
            #pragma fragment FragCore
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HaloColor;
                half _Intensity;
                float _OutlineWidth;
                float _HaloScale;
                half _HaloAlpha;
                half _OutlineAlpha;
                float4 _ClipPlane;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings VertCore(Attributes input)
            {
                Varyings output;
                float3 expanded = input.positionOS.xyz + normalize(input.normalOS) * _OutlineWidth;
                output.positionWS = TransformObjectToWorld(expanded);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 FragCore(Varyings input) : SV_Target
            {
                clip(_ClipPlane.w - dot(_ClipPlane.xyz, input.positionWS));
                half a = saturate(_Intensity * _OutlineAlpha);
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
