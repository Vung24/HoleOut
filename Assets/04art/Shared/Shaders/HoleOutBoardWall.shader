// Thành viền 3D cho bàn khối (ShapedFrame và má cổng): chuyển sắc theo chiều cao thành,
// đổ sáng mềm trên vai vát bo tròn theo hướng sáng trên-trái và vệt bóng viền mảnh.
Shader "HoleOut/Board Wall"
{
    Properties
    {
        _TopColor ("Crown Top Color", Color) = (0.43, 0.43, 0.84, 1)
        _TopShadeColor ("Crown Edge Color", Color) = (0.37, 0.36, 0.76, 1)
        _SideTopColor ("Inner/Side Top Color", Color) = (0.28, 0.27, 0.63, 1)
        _SideBottomColor ("Inner/Side Bottom Color", Color) = (0.11, 0.10, 0.34, 1)
        _SideDepthPower ("Side Gradient Power", Range(0.3, 3)) = 1.15

        [Header(Bevel Highlight)]
        _LightDir ("Screen Light Dir (XY)", Vector) = (-0.30, 0.95, 0, 0)
        _RimColor ("Rim Highlight Color", Color) = (0.74, 0.74, 1.0, 1)
        _RimStrength ("Rim Strength", Range(0, 1.5)) = 0.65
        _GlintColor ("Bevel Glint Color", Color) = (0.92, 0.92, 1.0, 1)
        _GlintStrength ("Bevel Glint Strength", Range(0, 1.5)) = 0.35
        _ShadeStrength ("Opposite Bevel Shade", Range(0, 0.8)) = 0.28

        [Header(Wall Height Range)]
        _WallBottom ("Wall Bottom Y", Float) = -0.025
        _WallTop ("Wall Top Y", Float) = 0.30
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

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _TopShadeColor;
                half4 _SideTopColor;
                half4 _SideBottomColor;
                half _SideDepthPower;
                float4 _LightDir;
                half4 _RimColor;
                half _RimStrength;
                half4 _GlintColor;
                half _GlintStrength;
                half _ShadeStrength;
                float _WallBottom;
                float _WallTop;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float localY : TEXCOORD0;
                float normalUp : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.localY = input.positionOS.y;
                output.normalUp = input.normalOS.y;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half nUp = saturate(input.normalUp);
                half heightT = saturate((input.localY - _WallBottom) / max(_WallTop - _WallBottom, 0.001));
                half sideGrad = pow(heightT, _SideDepthPower);

                // Pháp tuyến trong không gian màn hình: đồng nhất giữa ShapedFrame và các bệ cổng đã xoay.
                float3 nVS = normalize(mul((float3x3)UNITY_MATRIX_V, normalize(input.normalWS)));
                float2 lightXY = normalize(_LightDir.xy);
                float sideLen = length(nVS.xy);
                float2 dirXY = sideLen > 1e-4 ? (nVS.xy / sideLen) : float2(0.0, 0.0);
                half facing = dot(dirXY, lightXY);

                // Mặt thành đứng chuyển từ chân tối lên vai sáng; mặt đỉnh phẳng sáng dịu.
                half3 sideColor = lerp(_SideBottomColor.rgb, _SideTopColor.rgb, sideGrad);
                // Thành hướng về nguồn sáng nhích sáng hơn thành quay lưng.
                sideColor *= lerp(1.0h - _ShadeStrength * 0.5h, 1.12h, saturate(facing * 0.5h + 0.5h));

                half3 crownColor = lerp(_TopShadeColor.rgb, _TopColor.rgb, saturate(heightT * 0.5h + 0.5h));
                half topBlend = smoothstep(0.18h, 0.88h, nUp);
                half3 color = lerp(sideColor, crownColor, topBlend);

                // Dải vai vát cong (đỉnh tại góc ~45 độ, bằng 0 ở mặt phẳng đỉnh và thành đứng).
                half bevelBand = smoothstep(0.08h, 0.52h, nUp) * (1.0h - smoothstep(0.72h, 0.995h, nUp));
                half litFacing = saturate((facing + 0.25h) / 1.25h);
                half rimMask = bevelBand * smoothstep(0.15h, 0.95h, litFacing) * smoothstep(0.25h, 0.75h, heightT);
                color = lerp(color, _RimColor.rgb, saturate(rimMask * _RimStrength));

                // Vệt bóng sáng mảnh dọc mép vát đón sáng (cạnh dưới và cạnh phải lòng khay).
                half glintBand = smoothstep(0.25h, 0.62h, nUp) * (1.0h - smoothstep(0.74h, 0.97h, nUp));
                half glint = glintBand * pow(saturate(facing), 2.5h) * smoothstep(0.35h, 0.85h, heightT);
                color = lerp(color, _GlintColor.rgb, saturate(glint * _GlintStrength));

                // Tối nhẹ vai vát quay ngược hướng sáng để tăng tương phản khối 3D.
                half shadowFacing = saturate((-facing - 0.15h) / 0.85h);
                color *= 1.0h - bevelBand * shadowFacing * _ShadeStrength;

                return half4(saturate(color), 1.0h);
            }
            ENDHLSL
        }
    }
}
