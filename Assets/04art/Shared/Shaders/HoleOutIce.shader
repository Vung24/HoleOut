// Vỏ băng phủ khối trên bàn: mặt trên xanh băng sáng gần đồng màu (chuyển sắc rất nhẹ theo chiều dọc),
// mép vát nổi khối sáng bóng theo hướng, viền ngoài xanh đậm tách khối rõ, mặt băng sạch chỉ có mây băng rất dịu,
// dải sáng nhẹ, vết nứt tỏa từ tâm theo _Crack và chớp sáng theo _Flash.
// Vẽ trước chữ số của khối (Transparent-10) để số nằm rõ trên mặt băng.
Shader "HoleOut/Ice"
{
    Properties
    {
        [Header(Ice Body Colors)]
        _TopColor ("Top Ice Color", Color) = (0.40, 0.80, 1.0, 1.0)
        _MidColor ("Mid Ice Color", Color) = (0.47, 0.85, 1.0, 1)
        _BottomColor ("Bottom Ice Color", Color) = (0.55, 0.91, 1.0, 1)
        _SideTopColor ("Side Top Color", Color) = (0.22, 0.58, 0.92, 1)
        _SideBottomColor ("Side Bottom Color", Color) = (0.13, 0.40, 0.76, 1)

        [Header(Bevel And Rim)]
        _OuterEdgeColor ("Outer Contour Color", Color) = (0.18, 0.52, 0.88, 1)
        _EdgeColor ("Bevel Highlight Color", Color) = (0.86, 0.99, 1.0, 1.0)
        _BottomRimBoost ("Bottom Rim Strength", Range(0, 1.5)) = 1.05
        _SideRimStrength ("Side Rim Strength", Range(0, 1.5)) = 0.78
        _TopRimStrength ("Top Rim Strength", Range(0, 1.5)) = 0.36
        _RimWave ("Bevel Organic Wave", Range(0, 0.35)) = 0
        _BottomInnerGlow ("Bottom Inner Glow", Range(0, 0.6)) = 0.05

        [Header(Surface Detail)]
        _DetailTex ("Ice Surface Detail RGB", 2D) = "gray" {}
        _DetailScale ("Detail Tiling", Float) = 0.42
        _CloudStrength ("Internal Cloud Depth", Range(0, 0.5)) = 0
        _ScratchStrength ("Micro Scratch Strength", Range(0, 1)) = 0
        _SpeckStrength ("Frost Speck Strength", Range(0, 1)) = 0

        [Header(Depth Gloss Frost)]
        _InnerGlowColor ("Inner Edge Glow Color", Color) = (0.9, 0.99, 1, 1)
        _InnerGlow ("Inner Edge Glow", Range(0, 1)) = 0
        _InnerGlowWidth ("Inner Edge Glow Width", Range(0.01, 0.5)) = 0.12
        _CenterDeep ("Center Depth Darken", Range(0, 0.6)) = 0
        _InnerCorner ("Inner Corner Radius", Range(0, 0.4)) = 0.16
        _GlossStrength ("Gloss Streak", Range(0, 1)) = 0
        _GlossOffset ("Gloss Offset", Range(0, 1.5)) = 0.18
        _GlossWidth ("Gloss Width", Range(0.02, 0.6)) = 0.16
        _FrostStrength ("Soft Frost", Range(0, 0.6)) = 0
        _FrostScale ("Soft Frost Scale", Range(0.5, 8)) = 2.2
        _EdgeOpacity ("Bevel And Glow Opacity Boost", Range(0, 1)) = 0.05
        _IceRect ("Ice Top Rect (xmin,xmax,zmin,zmax)", Vector) = (0, 0, 0, 0)

        [Header(Specular And Sheen)]
        _RimColor ("Fresnel Rim Color", Color) = (0.72, 0.96, 1, 0.2)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3.2
        _Gloss ("Gloss", Range(4, 128)) = 56
        _SpecStrength ("Specular", Range(0, 1.5)) = 0.22
        _SheenColor ("Sheen Color", Color) = (0.9, 0.98, 1, 0)
        _SheenSpeed ("Sheen Speed", Float) = 0.28
        _SheenPeriod ("Sheen Period", Float) = 4.4
        _SheenWidth ("Sheen Width", Range(0.01, 0.5)) = 0.08

        [Header(Crack And Flash)]
        _CrackColor ("Crack Color", Color) = (1, 1, 1, 0.92)
        _CrackReach ("Crack Reach", Float) = 0.75
        _CrackTop ("Crack Top Y", Float) = 0.42
        _CrackWidth ("Crack Width", Range(0.005, 0.1)) = 0.022
        _Crack ("Crack", Range(0, 1)) = 0
        _Flash ("Flash", Range(0, 1)) = 0
        _IceBounds ("Ice Local Bounds", Vector) = (-0.55, 0.55, 0.0, 0.5)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "HoleOutIceCrack.hlsl"

            TEXTURE2D(_DetailTex);
            SAMPLER(sampler_DetailTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _TopColor;
                float4 _MidColor;
                float4 _BottomColor;
                float4 _SideTopColor;
                float4 _SideBottomColor;
                float4 _OuterEdgeColor;
                float4 _EdgeColor;
                float _BottomRimBoost;
                float _SideRimStrength;
                float _TopRimStrength;
                float _RimWave;
                float _BottomInnerGlow;
                float4 _DetailTex_ST;
                float _DetailScale;
                float _CloudStrength;
                float _ScratchStrength;
                float _SpeckStrength;
                float4 _RimColor;
                float _RimPower;
                float _Gloss;
                float _SpecStrength;
                float4 _InnerGlowColor;
                float _InnerGlow;
                float _InnerGlowWidth;
                float _CenterDeep;
                float _InnerCorner;
                float _GlossStrength;
                float _GlossOffset;
                float _GlossWidth;
                float _FrostStrength;
                float _FrostScale;
                float _EdgeOpacity;
                float4 _IceRect;
                float4 _SheenColor;
                float _SheenSpeed;
                float _SheenPeriod;
                float _SheenWidth;
                float4 _CrackColor;
                float _CrackReach;
                float _CrackTop;
                float _CrackWidth;
                float _Crack;
                float _Flash;
                float4 _IceBounds;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS : TEXCOORD3;
                float3 meshData : TEXCOORD4; // x: edge kind, y: bevelT/sideT, z: shardFlag (1 for default white vertex color)
                float2 blockOffset : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float4x4 m = GetObjectToWorldMatrix();
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.meshData = input.color.rgb;
                // Mỗi khối lấy một vùng vân xước khác nhau theo vị trí gốc, không trượt khi nảy scale.
                float2 origin = float2(m[0].w, m[2].w);
                output.blockOffset = frac(float2(dot(origin, float2(0.317, 0.193)), dot(origin, float2(0.241, 0.419))));
                return output;
            }

            // Băm không dùng sin để ổn định trên GPU di động (Mali/Adreno).
            float2 Hash2(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            float FrostNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash2(i).x, Hash2(i + float2(1, 0)).x, f.x),
                    lerp(Hash2(i + float2(0, 1)).x, Hash2(i + 1.0).x, f.x), f.y);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                float3 l = normalize(_MainLightPosition.xyz);
                float ndotl = saturate(dot(n, l));
                float fresnel = pow(1.0 - saturate(dot(n, v)), _RimPower);
                float spec = pow(saturate(dot(n, normalize(l + v))), _Gloss) * _SpecStrength;

                float edgeKind = input.meshData.x;
                float edgeT = input.meshData.y;
                float isShard = step(0.5, input.meshData.z);
                float isBevel = (1.0 - isShard) * step(0.75, edgeKind);
                float isSide = (1.0 - isShard) * step(0.1, edgeKind) * (1.0 - step(0.5, edgeKind));

                // Tỉ lệ theo chiều dọc khối: 0 ở mép dưới (-Z), 1 ở mép trên (+Z).
                float zSpan = max(0.05, _IceBounds.y - _IceBounds.x);
                float vGrad = saturate((input.positionOS.z - _IceBounds.x) / zSpan);

                // Chi tiết bề mặt (R: vân mây băng, G: vết xước tinh thể, B: hạt sương nhỏ).
                float3 an = abs(input.normalOS);
                float2 detailPlane = an.y > 0.35 ? input.positionOS.xz : (an.x > 0.5 ? input.positionOS.zy : input.positionOS.xy);
                float2 detailUV = detailPlane * _DetailScale + input.blockOffset;
                float3 detail = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, detailUV).rgb;

                // Chuyển sắc thân băng 3 điểm: xanh ngọc rực dưới -> xanh biển giữa -> xanh lam đậm phía trên.
                float3 body = lerp(_BottomColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.58, vGrad));
                body = lerp(body, _TopColor.rgb, smoothstep(0.40, 1.0, vGrad));

                // Độ sâu mây băng dịu nhẹ bên trong khối băng.
                float cloudDelta = (detail.r - 0.5) * 2.0 * _CloudStrength;
                body *= 1.0 + cloudDelta;

                // Ánh sáng mặt trên rất dịu để giữ màu băng trong và rực đúng chuẩn.
                body *= lerp(0.95, 1.05, ndotl);

                // Ánh ngọc nhẹ lan ngược từ gờ băng sáng phía dưới vào lòng mặt trên.
                float bottomGlow = smoothstep(0.18, 0.0, vGrad) * _BottomInnerGlow * (1.0 - isSide) * (1.0 - isShard);
                body = lerp(body, _EdgeColor.rgb, bottomGlow * 0.45);

                // Vết xước tinh thể mảnh và bụi sương li ti trên mặt băng.
                float scratchMask = detail.g * _ScratchStrength * (1.0 - isSide * 0.65);
                float speckMask = detail.b * _SpeckStrength * (1.0 - isSide * 0.7);
                float3 scratchCol = lerp(float3(0.75, 0.96, 1.0), float3(0.96, 1.0, 1.0), 1.0 - vGrad * 0.5);
                body = lerp(body, scratchCol, saturate(scratchMask));
                body = lerp(body, float3(0.94, 0.995, 1.0), saturate(speckMask));

                // Chiều sâu mặt trên: lòng giữa sâu hơn, viền trong sáng dần ra mép, sương mềm và vệt bóng kính góc trên trái.
                float topOpacity = 0.0; // phần đặc thêm ở viền trong và vệt bóng khi băng trong suốt
                float2 rMin = _IceRect.xz, rMax = _IceRect.yw;
                float2 rHalf = (rMax - rMin) * 0.5;
                if (rHalf.x > 0.01 && isSide < 0.5 && isShard < 0.5)
                {
                    float2 q = abs(input.positionOS.xz - (rMin + rMax) * 0.5) - (rHalf - _InnerCorner);
                    float edgeD = max(-(length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - _InnerCorner), 0.0);
                    body *= 1.0 - _CenterDeep * smoothstep(0.0, _InnerGlowWidth * 3.0, edgeD);
                    float glow = exp(-edgeD / _InnerGlowWidth) * _InnerGlow;
                    body = lerp(body, _InnerGlowColor.rgb, glow);
                    topOpacity = glow;

                    float2 fp = input.positionOS.xz * _FrostScale + input.blockOffset * 7.0;
                    float frost = FrostNoise(fp) * 0.65 + FrostNoise(fp * 2.3 + 5.1) * 0.35;
                    body = lerp(body, float3(0.94, 0.99, 1.0), smoothstep(0.35, 0.9, frost) * _FrostStrength);

                    float gs = (input.positionOS.x - rMin.x) + (rMax.y - input.positionOS.z);
                    float soft = _GlossWidth * 0.35;
                    float band = smoothstep(_GlossOffset, _GlossOffset + soft, gs) * smoothstep(_GlossOffset + _GlossWidth + soft, _GlossOffset + _GlossWidth, gs);
                    float g2o = _GlossOffset + _GlossWidth * 1.6;
                    float band2 = smoothstep(g2o, g2o + soft * 0.5, gs) * smoothstep(g2o + _GlossWidth * 0.35 + soft * 0.5, g2o + _GlossWidth * 0.35, gs);
                    float gloss = saturate(band + band2 * 0.7) * _GlossStrength;
                    body = lerp(body, float3(1.0, 1.0, 1.0), gloss);
                    topOpacity = saturate(topOpacity + gloss);
                }

                // Mặt vát mép (bevel): viền ngoài xanh đậm tách khối + gờ băng sáng bóng tự nhiên theo hướng.
                float3 color = body;
                if (isBevel > 0.5)
                {
                    float wave = ((detail.r - 0.5) * 0.7 + (FrostNoise(input.positionOS.xz * 5.0 + input.blockOffset * 9.0) - 0.5) * 0.9) * _RimWave;
                    float bt = saturate(edgeT + wave * sin(edgeT * 3.14159265));

                    // Viền xanh lam đậm sát mép ngoài (bt = 0..0.30) để các khối băng kề nhau tách nét rõ ràng.
                    float outerContour = 1.0 - smoothstep(0.08, 0.30, bt);
                    float2 nXZ = input.normalOS.xz;
                    float nLen = length(nXZ);
                    nXZ = nLen > 1e-4 ? nXZ / nLen : float2(0.0, -1.0);

                    float bottomDir = saturate(-nXZ.y);
                    float topDir = saturate(nXZ.y);
                    float sideDir = abs(nXZ.x);
                    float corner = saturate(abs(nXZ.x) * abs(nXZ.y) * 2.2);

                    // Gờ sáng mạnh nhất ở mép dưới, sáng vừa hai cạnh bên (rực dần xuống dưới), dịu ở mép trên.
                    float dirStrength = bottomDir * _BottomRimBoost
                        + sideDir * _SideRimStrength * lerp(1.02, 0.48, vGrad)
                        + topDir * (_TopRimStrength + corner * 0.22);

                    // Băng sáng gồ mềm từ bt ~ 0.16..0.98 rồi hòa mịn hoàn toàn vào mặt phẳng tại bt = 1.0.
                    float rimBroad = smoothstep(0.16, 0.44, bt) * smoothstep(1.0, 0.48, bt);
                    float rimCore = smoothstep(0.28, 0.44, bt) * smoothstep(0.70, 0.46, bt);
                    float rimMix = saturate(rimBroad * dirStrength * 0.72 + rimCore * dirStrength * 0.32);

                    float3 rimTint = lerp(lerp(_BottomColor.rgb, _EdgeColor.rgb, 0.62), _EdgeColor.rgb, saturate(dirStrength * 0.82));
                    color = lerp(color, rimTint, rimMix * _EdgeColor.a);
                    // Vệt sáng trắng ngọc mảnh dọc mép dưới và góc dưới (không cháy trắng).
                    float hotSpecular = rimCore * saturate(bottomDir * 0.85 + sideDir * (1.0 - vGrad) * 0.38 + corner * 0.22);
                    color = lerp(color, float3(0.94, 0.995, 1.0), hotSpecular * 0.24);
                    // Viền ngoài xanh đậm bao quanh chu vi khối.
                    float3 contourCol = lerp(_OuterEdgeColor.rgb, _SideTopColor.rgb, bottomDir * 0.20);
                    color = lerp(color, contourCol, outerContour * 0.92);
                }
                else if (isSide > 0.5)
                {
                    // Thành băng đứng: chuyển sâu từ xanh lam đậm dưới chân lên xanh lam giàu sát mép vát.
                    float3 sideCol = lerp(_SideBottomColor.rgb, _SideTopColor.rgb, smoothstep(0.0, 0.85, edgeT));
                    float rimMeet = smoothstep(0.72, 1.0, edgeT);
                    sideCol = lerp(sideCol, _OuterEdgeColor.rgb, rimMeet * 0.55);
                    // Phản sáng ngọc dịu sát ngay dưới gờ trên mặt thành phía trước (-Z).
                    float frontFace = saturate(-input.normalOS.z);
                    float topGlint = smoothstep(0.84, 0.98, edgeT) * frontFace * 0.28;
                    sideCol = lerp(sideCol, _BottomColor.rgb, topGlint);
                    color = sideCol * lerp(0.92, 1.06, ndotl);
                }
                else if (isShard > 0.5)
                {
                    // Mảnh băng vỡ văng ra: tinh thể xanh ngọc sáng trong.
                    color = lerp(_MidColor.rgb, _BottomColor.rgb, 0.55) * (0.85 + ndotl * 0.35);
                    color += _EdgeColor.rgb * fresnel * 0.45;
                }

                // Dải sáng chéo trôi chậm dịu nhẹ + bóng specular tinh thể.
                float s = frac((dot(input.positionOS.xz, float2(0.86, 0.5)) - _Time.y * _SheenSpeed) / _SheenPeriod);
                float sheen = smoothstep(0.0, _SheenWidth, s) * smoothstep(_SheenWidth * 2.0, _SheenWidth, s);
                color += _RimColor.rgb * fresnel * _RimColor.a * (1.0 - isSide * 0.5) + spec + _SheenColor.rgb * sheen * _SheenColor.a * (1.0 - isSide);

                // Vết nứt tỏa từ tâm khối khi băng mất lớp.
                IceCrackResult ck = IceCrack(IceCrackPlane(input.positionOS, normalize(input.normalOS), _CrackTop), _Crack, _CrackReach, _CrackWidth);
                color = lerp(color, float3(0.88, 0.98, 1.0), ck.halo * 0.22);
                color = lerp(color, color * float3(0.55, 0.72, 0.88), ck.shadow * 0.28);
                color = lerp(color, _CrackColor.rgb, ck.core * _CrackColor.a);

                float alpha = isShard > 0.5 ? 0.90 : _TopColor.a;
                alpha += isBevel * _EdgeOpacity + isSide * _EdgeOpacity + topOpacity * _EdgeOpacity * (1.0 - isBevel) + ck.core * _CrackColor.a + ck.halo * 0.12 + sheen * _SheenColor.a * 0.3;
                color = lerp(color, 1.0, _Flash * 0.72);
                alpha = saturate(alpha + _Flash * 0.35);
                return float4(color, alpha);
            }
            ENDHLSL
        }
    }
}
