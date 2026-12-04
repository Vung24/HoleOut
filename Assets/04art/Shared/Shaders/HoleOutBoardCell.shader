// Ô bàn khối 3D bo góc: đổ bóng mềm theo hướng sáng trên-trái (đồng bộ với khối trên bàn),
// dùng gradient dọc mép vát để tạo độ sâu rãnh, kết hợp MatCap, ánh viền trên vai cong
// và bóng đổ mềm từ thành viền lòng khay xuống hàng/cột ô sát tường.
Shader "HoleOut/Board Cell"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.145, 0.135, 0.365, 1)
        _BaseMap ("Bevel Gradient", 2D) = "white" {}
        _GradientStrength ("Gradient Depth", Range(0, 2)) = 0.90
        _GrooveShade ("Groove Darken", Range(0, 0.8)) = 0.16

        [Header(Lighting)]
        _HighlightColor ("Highlight Color", Color) = (1, 1, 1, 1)
        _ShadowColor ("Shadow Color", Color) = (0.26, 0.30, 0.60, 1)
        _Ambient ("Ambient", Color) = (0.35, 0.35, 0.42, 1)
        _RampThreshold ("Ramp Threshold", Range(0.01, 1)) = 0.70
        _RampSmoothing ("Ramp Smoothing", Range(0.01, 1)) = 0.60
        _LightDir ("Key Light Dir (Object)", Vector) = (-0.14, 0.80, 0.58, 0)

        [Header(Bevel Sheen)]
        [NoScaleOffset] _MatCapTex ("MatCap", 2D) = "black" {}
        _MatCapColor ("MatCap Color", Color) = (0.30, 0.29, 0.46, 1)
        _MatCapStrength ("MatCap Strength", Range(0, 2)) = 0.28
        _SpecColor ("Bevel Specular Color", Color) = (0.52, 0.50, 0.85, 1)
        _SpecStrength ("Bevel Specular Strength", Range(0, 2)) = 0.14
        _SpecRoughness ("Bevel Specular Roughness", Range(0.05, 1)) = 0.62

        [Header(Wall Tray Shadow)]
        _WallShadowColor ("Wall Shadow Color", Color) = (0.045, 0.042, 0.13, 0.74)
        _ShadowReach ("Shadow Reach (Top, Left, Right, Bottom)", Vector) = (0.56, 0.36, 0.22, 0.12)
        _ShadowFalloff ("Shadow Falloff", Range(0.5, 4)) = 1.4
        _CellHalfSize ("Cell Half Size", Float) = 0.62
        [HideInInspector] _WallShadow ("Wall Shadow Mask", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MatCapTex);
            SAMPLER(sampler_MatCapTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _GradientStrength;
                half _GrooveShade;
                half4 _HighlightColor;
                half4 _ShadowColor;
                half4 _Ambient;
                half _RampThreshold;
                half _RampSmoothing;
                float4 _LightDir;
                half4 _MatCapColor;
                half _MatCapStrength;
                half4 _SpecColor;
                half _SpecStrength;
                half _SpecRoughness;
                half4 _WallShadowColor;
                float4 _ShadowReach;
                half _ShadowFalloff;
                float _CellHalfSize;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _WallShadow)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 localXZ : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalOS = input.normalOS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.localXZ = input.positionOS.xz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 nOS = normalize(input.normalOS);
                float3 nWS = normalize(input.normalWS);

                // Gradient theo UV + tối nhẹ phần chân vát để tách rõ khe 3D giữa các ô.
                half gradTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).r;
                half grad = saturate(lerp(1.0h, gradTex, _GradientStrength));
                half bevel = saturate((1.0h - nOS.y) * 2.8h);
                half groove = lerp(1.0h, 1.0h - _GrooveShade, bevel);
                half3 albedo = _BaseColor.rgb * (grad * groove);

                // Chiếu sáng mềm theo pháp tuyến vật thể: mép trên bắt sáng, mép dưới đổ bóng sâu.
                float3 lightDir = normalize(_LightDir.xyz);
                half ndl = dot(nOS, lightDir) * 0.5h + 0.5h;
                half halfSmooth = max(_RampSmoothing * 0.5h, 0.001h);
                half ramp = smoothstep(_RampThreshold - halfSmooth, _RampThreshold + halfSmooth, ndl);
                half3 lit = lerp(_ShadowColor.rgb, _HighlightColor.rgb, ramp);
                half3 color = albedo * (_Ambient.rgb + lit);

                // MatCap trong không gian nhìn tạo độ bóng mịn trên vai bo góc.
                float3 normalVS = normalize(mul((float3x3)UNITY_MATRIX_V, nWS));
                float2 matCapUV = normalVS.xy * 0.5 + 0.5;
                half3 matCap = SAMPLE_TEXTURE2D(_MatCapTex, sampler_MatCapTex, matCapUV).rgb * _MatCapColor.rgb;
                color += matCap * (_MatCapStrength * groove);

                // Ánh viền mảnh chỉ bắt trên vai cong phía trên (bằng 0 trên mặt phẳng đỉnh).
                half specExp = lerp(6.0h, 28.0h, 1.0h - _SpecRoughness);
                half bevelSpec = max(0.0h, pow(saturate(dot(nOS, lightDir)), specExp) - pow(saturate(lightDir.y), specExp));
                color += _SpecColor.rgb * (bevelSpec * _SpecStrength);

                // Bóng mềm từ thành viền lòng khay hắt vào hàng/cột ô sát tường (kể cả góc lõm & lỗ khuyết).
                float4 wallMask = UNITY_ACCESS_INSTANCED_PROP(Props, _WallShadow);
                float halfCell = max(_CellHalfSize, 0.01);
                half dTop = (half)saturate((halfCell - input.localXZ.y) / max(_ShadowReach.x, 0.001));
                half dLeft = (half)saturate((input.localXZ.x + halfCell) / max(_ShadowReach.y, 0.001));
                half dRight = (half)saturate((halfCell - input.localXZ.x) / max(_ShadowReach.z, 0.001));
                half dBottom = (half)saturate((input.localXZ.y + halfCell) / max(_ShadowReach.w, 0.001));

                half sTop = pow(1.0h - dTop, _ShadowFalloff) * (half)wallMask.x;
                half sLeft = pow(1.0h - dLeft, _ShadowFalloff) * (half)wallMask.y;
                half sRight = pow(1.0h - dRight, _ShadowFalloff) * (half)wallMask.z;
                half sBottom = pow(1.0h - dBottom, _ShadowFalloff) * (half)wallMask.w;
                half wallShadow = 1.0h - (1.0h - sTop) * (1.0h - sLeft) * (1.0h - sRight) * (1.0h - sBottom);
                color = lerp(color, _WallShadowColor.rgb, saturate(wallShadow * _WallShadowColor.a));

                return half4(saturate(color), 1.0h);
            }
            ENDHLSL
        }
    }
}
