Shader "HoleOut/Gameplay Radial Backdrop"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.149, 0.133, 0.345, 1)
        _CenterColor ("Center", Color) = (0.20, 0.13, 0.38, 1)
        _EdgeColor ("Edge", Color) = (0.43, 0.34, 0.66, 1)
        _Gradient ("Center UV / Radius / Falloff", Vector) = (0.5, 0.5, 1.15, 1.2)
        [NoScaleOffset] _GlowTex ("Center Glow", 2D) = "black" {}
        _GlowParams ("Glow Scale XY / Strength / Enabled", Vector) = (1.18, 1.06, 1.3, 0)
        [NoScaleOffset] _EdgeFadeTex ("Edge Fade", 2D) = "black" {}
        _EdgeFadeParams ("Top Height / Bottom Height / Strength / Enabled", Vector) = (0.23, 0.21, 1.0, 0)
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
                float4 _BaseColor;
                float4 _CenterColor;
                float4 _EdgeColor;
                float4 _Gradient;
                float4 _GlowParams;
                float4 _EdgeFadeParams;
            CBUFFER_END
            TEXTURE2D(_GlowTex);
            SAMPLER(sampler_GlowTex);
            TEXTURE2D(_EdgeFadeTex);
            SAMPLER(sampler_EdgeFadeTex);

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
                float useGlow = step(0.5, _GlowParams.w);
                float useEdge = step(0.5, _EdgeFadeParams.w);
                float useLayers = saturate(useGlow + useEdge);

                float3 color;
                if (useLayers > 0.5)
                {
                    color = _BaseColor.rgb;
                    if (useGlow > 0.5)
                    {
                        float2 scale = max(_GlowParams.xy, float2(0.01, 0.01));
                        float2 glowUv = (input.uv - 0.5) / scale + 0.5;
                        float inBounds = step(0.0, glowUv.x) * step(glowUv.x, 1.0) * step(0.0, glowUv.y) * step(glowUv.y, 1.0);
                        float4 glow = SAMPLE_TEXTURE2D(_GlowTex, sampler_GlowTex, saturate(glowUv));
                        float glowAlpha = saturate(glow.a * _GlowParams.z) * inBounds;
                        color = lerp(color, glow.rgb, glowAlpha);
                    }
                    if (useEdge > 0.5)
                    {
                        float topH = _EdgeFadeParams.x;
                        if (topH > 0.001 && input.uv.y > 1.0 - topH)
                        {
                            float topV = saturate(1.0 - (1.0 - input.uv.y) / topH);
                            float4 topFade = SAMPLE_TEXTURE2D(_EdgeFadeTex, sampler_EdgeFadeTex, float2(0.5, topV));
                            color = lerp(color, topFade.rgb, saturate(topFade.a * _EdgeFadeParams.z));
                        }
                        float botH = _EdgeFadeParams.y;
                        if (botH > 0.001 && input.uv.y < botH)
                        {
                            float botV = saturate(1.0 - input.uv.y / botH);
                            float4 botFade = SAMPLE_TEXTURE2D(_EdgeFadeTex, sampler_EdgeFadeTex, float2(0.5, botV));
                            color = lerp(color, botFade.rgb, saturate(botFade.a * _EdgeFadeParams.z));
                        }
                    }
                }
                else
                {
                    float2 aspect = _ScaledScreenParams.xy / min(_ScaledScreenParams.x, _ScaledScreenParams.y);
                    float distance = length((input.uv - _Gradient.xy) * aspect);
                    float t = pow(saturate(distance / _Gradient.z), _Gradient.w);
                    color = lerp(_CenterColor.rgb, _EdgeColor.rgb, smoothstep(0, 1, t));
                }

                // Nhiễu dưới một mức màu 8-bit để làm mượt dải chuyển sắc.
                float noise = frac(52.9829189 * frac(dot(input.positionCS.xy, float2(0.06711056, 0.00583715))));
                return float4(saturate(color + (noise - 0.5) / 255.0), 1);
            }
            ENDHLSL
        }
    }
}
