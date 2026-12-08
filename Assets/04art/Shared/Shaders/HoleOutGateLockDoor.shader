// Khối băng 3D phủ kín cổng khóa: mặt trên trắng tuyết ánh xanh băng, vai vát bóng sáng,
// thành đứng có dải tuyết chảy lượn sóng trên nền băng xanh lam đậm, vết nứt lan dần theo _Crack
// và chớp trắng theo _Flash khi giảm nấc hoặc vỡ băng.
Shader "HoleOut/Gate Lock Door"
{
    Properties
    {
        _BaseColor ("Gate Color Hint", Color) = (0.82, 0.94, 0.99, 1)
        _GateTint ("Gate Color Tint Mix", Range(0, 0.5)) = 0.0
        _CrownTopColor ("Crown Highlight Color", Color) = (0.94, 0.99, 1.0, 1)
        _CrownMidColor ("Crown Ice Color", Color) = (0.77, 0.92, 0.98, 1)
        _RimCyanColor ("Frost Bevel Rim Color", Color) = (0.36, 0.80, 0.98, 1)
        _DripMidColor ("Ice Drip Cyan", Color) = (0.14, 0.60, 0.88, 1)
        _DripDeepColor ("Ice Skirt Cobalt", Color) = (0.03, 0.34, 0.72, 1)

        [Header(Bevel Sheen)]
        _LightDir ("Screen Light Dir (XY)", Vector) = (-0.30, 0.95, 0, 0)
        _DoorTop ("Door Top Y", Float) = 0.36
        _DoorHalfT ("Door Half Thickness", Float) = 0.21
        _FrostEdge ("Frost Band Edge (-1..1)", Range(-1, 1)) = 0.05
        _FrostSpeckle ("Frost Speckle", Range(0, 1)) = 0.35
        _SheenSpeed ("Sheen Speed", Float) = 0.32
        _SheenPeriod ("Sheen Period", Float) = 3.4
        _SheenWidth ("Sheen Width", Range(0.02, 0.4)) = 0.12
        _SheenStrength ("Sheen Strength", Range(0, 1)) = 0.32

        [Header(Cracks Flash)]
        _Crack ("Crack Amount", Range(0, 1)) = 0
        _CrackReach ("Crack Reach", Float) = 1.3
        _CrackWidth ("Crack Width", Range(0.005, 0.08)) = 0.022
        _Flash ("Flash", Range(0, 1)) = 0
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
            #include "HoleOutIceCrack.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _GateTint;
                half4 _CrownTopColor;
                half4 _CrownMidColor;
                half4 _RimCyanColor;
                half4 _DripMidColor;
                half4 _DripDeepColor;
                float4 _LightDir;
                float _DoorTop;
                float _DoorHalfT;
                float _FrostEdge;
                half _FrostSpeckle;
                float _SheenSpeed;
                float _SheenPeriod;
                float _SheenWidth;
                half _SheenStrength;
                half _Crack;
                float _CrackReach;
                float _CrackWidth;
                half _Flash;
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
                float3 positionOS : TEXCOORD0;
                float3 normalOS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float frostSide : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // Dải tuyết nằm ở mép dài phía đón sáng (trên màn hình là mép trên của thanh ngang).
                float3 axisWS = TransformObjectToWorldDir(float3(0.0, 0.0, 1.0));
                output.frostSide = dot(axisWS.xz, normalize(_LightDir.xy)) >= 0.0 ? 1.0 : -1.0;
                return output;
            }

            // Băm an toàn trên GPU di động (không dùng sin số lớn).
            float2 Hash2(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash2(i).x, Hash2(i + float2(1.0, 0.0)).x, f.x),
                    lerp(Hash2(i + float2(0.0, 1.0)).x, Hash2(i + float2(1.0, 1.0)).x, f.x),
                    f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 nOS = normalize(input.normalOS);
                half nUp = saturate(nOS.y);
                half heightT = saturate(input.positionOS.y / max(_DoorTop, 0.001));

                float3 nVS = normalize(mul((float3x3)UNITY_MATRIX_V, normalize(input.normalWS)));
                float2 lightXY = normalize(_LightDir.xy);
                float sideLen = length(nVS.xy);
                float2 dirXY = sideLen > 1e-4 ? (nVS.xy / sideLen) : float2(0.0, 0.0);
                half facing = dot(dirXY, lightXY);

                // Tọa độ chạy dọc chu vi cho đường băng chảy lượn sóng đều nhau ở mọi độ dài cổng.
                float along = input.positionOS.x + input.positionOS.z * 0.85;
                float dripWave = 0.56
                    + 0.14 * sin(along * 5.4 + 0.6)
                    + 0.08 * sin(along * 9.8 + 2.1)
                    + 0.045 * cos(along * 15.2);

                // Thành đứng: dưới đường chảy là nền băng xanh lam đậm, trên đường chảy là lớp tuyết băng sáng.
                float facetNoise = ValueNoise(float2(along * 4.2 + heightT * 1.8, heightT * 5.0));
                half3 deepIce = lerp(_DripDeepColor.rgb, _DripMidColor.rgb, saturate(heightT * 1.15h + facetNoise * 0.22h));
                // Vệt sáng chéo nhẹ trong lớp băng xanh lam.
                half diagFacet = smoothstep(0.55h, 0.92h, (half)ValueNoise(float2(along * 2.8 - heightT * 3.6, along * 1.2 + heightT * 2.4)));
                deepIce = lerp(deepIce, _RimCyanColor.rgb, diagFacet * 0.30h);

                // Mặt trên: nền băng xanh trong, dải tuyết trắng mép lượn sóng ở phía đón sáng, chấm sương lấm tấm.
                float across = input.positionOS.z * input.frostSide / max(_DoorHalfT, 0.01);
                float frostNoise = ValueNoise(float2(input.positionOS.x * 6.0, 1.7)) * 0.6
                    + ValueNoise(float2(input.positionOS.x * 13.0, 5.3)) * 0.4;
                float frostLine = _FrostEdge + (frostNoise - 0.5) * 0.42 + 0.06 * sin(input.positionOS.x * 9.0);
                half frost = smoothstep(frostLine - 0.06, frostLine + 0.06, across);
                half nearShade = smoothstep(-0.35, -1.0, across);
                half3 crownIce = lerp(_CrownMidColor.rgb, _RimCyanColor.rgb, nearShade * 0.55h);
                float speck = ValueNoise(input.positionOS.xz * 38.0);
                crownIce = lerp(crownIce, _CrownTopColor.rgb, smoothstep(0.78, 0.92, speck) * _FrostSpeckle);
                half3 crownColor = lerp(crownIce, _CrownTopColor.rgb, frost);
                // Viền sáng mảnh ngay dưới mép tuyết cho cảm giác lớp tuyết dày.
                half frostLip = smoothstep(frostLine - 0.16, frostLine - 0.05, across) * (1.0h - frost);
                crownColor = lerp(crownColor, _RimCyanColor.rgb * 0.85h, frostLip * 0.35h);
                crownColor = lerp(crownColor, lerp(crownColor, _BaseColor.rgb, 0.55h), _GateTint);

                // Đổ bóng mảnh ngay dưới mép tuyết chảy và viền sáng trên gờ chảy.
                half snowMask = smoothstep(dripWave - 0.055, dripWave + 0.055, (float)heightT);
                half dripShadow = smoothstep(dripWave - 0.15, dripWave - 0.03, (float)heightT) * (1.0h - snowMask);
                half dripRim = smoothstep(dripWave - 0.02, dripWave + 0.04, (float)heightT) * (1.0h - smoothstep(dripWave + 0.04, dripWave + 0.15, (float)heightT));

                half3 sideSnow = lerp(_RimCyanColor.rgb, _CrownMidColor.rgb, saturate((heightT - (half)dripWave) * 2.4h));
                half3 sideColor = lerp(deepIce * (1.0h - dripShadow * 0.42h), sideSnow, snowMask);
                sideColor = lerp(sideColor, _CrownTopColor.rgb, dripRim * 0.58h);
                // Cạnh hướng xuống màn hình tăng độ tương phản màu lam cho giống viền băng 3D.
                half bottomFace = saturate(-nVS.y);
                sideColor = lerp(sideColor, deepIce * 0.92h, bottomFace * (1.0h - snowMask) * 0.35h);

                half topBlend = smoothstep(0.24h, 0.86h, nUp);
                half3 color = lerp(sideColor, crownColor, topBlend);

                // Viền vai bo tròn xanh băng tươi nổi rõ cả 4 cạnh + ánh sáng trắng trên mép vát đón sáng.
                half bevelBand = smoothstep(0.08h, 0.54h, nUp) * (1.0h - smoothstep(0.74h, 0.995h, nUp));
                half3 bevelColor = lerp(_RimCyanColor.rgb, _CrownTopColor.rgb, smoothstep(-0.2h, 0.6h, (half)across));
                color = lerp(color, bevelColor, bevelBand * 0.72h);
                half litFacing = saturate((facing + 0.35h) / 1.35h);
                half glint = bevelBand * pow(litFacing, 2.0h) * smoothstep(0.35h, 0.85h, heightT);
                color = lerp(color, half3(1.0h, 1.0h, 1.0h), saturate(glint * 0.85h));

                // Dải ánh băng chéo trôi chậm nhẹ trên mặt đỉnh.
                float s = frac((dot(input.positionOS.xz, float2(0.82, 0.57)) - _Time.y * _SheenSpeed) / max(0.2, _SheenPeriod));
                half sheen = (half)(smoothstep(0.0, _SheenWidth, s) * smoothstep(_SheenWidth * 2.0, _SheenWidth, s));
                color = lerp(color, half3(1.0h, 1.0h, 1.0h), sheen * _SheenStrength * topBlend);

                // Vết nứt băng lan dần khi số nấc giảm xuống gần 0.
                // Vết nứt tỏa từ tâm cổng: mảnh vỡ bắt sáng lệch, quầng sữa, khe tối rồi lõi nứt trắng.
                IceCrackResult ck = IceCrack(IceCrackPlane(input.positionOS, nOS, _DoorTop), _Crack, _CrackReach, _CrackWidth);
                color *= 1.0h + (half)ck.facet * 0.10h;
                color = lerp(color, half3(0.92h, 0.98h, 1.0h), (half)ck.halo * 0.35h);
                color = lerp(color, _DripDeepColor.rgb * 0.9h, (half)ck.shadow * 0.25h);
                color = lerp(color, half3(1.0h, 1.0h, 1.0h), (half)ck.core * 0.95h);

                // Chớp sáng trắng băng khi giảm nấc hoặc sắp vỡ.
                color = lerp(color, half3(1.0h, 1.0h, 1.0h), saturate(_Flash * 0.88h));
                return half4(saturate(color), 1.0h);
            }
            ENDHLSL
        }
    }
}
