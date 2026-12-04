Shader "HoleOut/Cube Preview"
{
    Properties
    {
        _Color ("Block Color", Color) = (1, 1, 1, 1)
        _HighlightColor ("Highlight", Color) = (1, 1, 1, 1)
        _EdgeColor ("Edge", Color) = (0.82, 0.82, 0.82, 1)
        _FrontColor ("Front", Color) = (0.58, 0.58, 0.58, 1)
        _GradientStrength ("Surface Lighting", Range(0, 2)) = 1
        _FaceShade ("Face Shade", Range(0, 1)) = 0.6
        _KeyLight ("Key Light (upper left)", Range(0, 1)) = 0.95
        _LowerCornerGlow ("Lower Corner Reflection", Range(0, 2)) = 0.8
        _HighlightTightness ("Highlight Tightness", Range(4, 32)) = 6
        _FaceReflection ("Face Reflection", Range(0, 0.6)) = 0.55
        _SoftGloss ("Soft Reflection", Range(0, 2)) = 1
        _LowerLight ("Lower Reflection", Range(0, 2)) = 0.12
        _CornerGlow ("Upper Left Sparkle", Range(0, 2)) = 1
        _GlossWhite ("Highlight Whiteness", Range(0, 1)) = 0.72
        [Header(Brighten)]
        _FaceLift ("Face Lift (sang mat khoi)", Range(0, 0.5)) = 0.24
        _Saturation ("Saturation Boost", Range(0, 0.5)) = 0.18
        _RecessLift ("Badge Floor Lift (nen o so cung tong)", Range(0, 1)) = 0.45
        [Header(Selection Highlight)]
        _SelectGlow ("Selection Glow", Range(0, 1)) = 0
        _SelectTint ("Selection Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _FaceFrame ("Face Frame", Vector) = (0, 1, 2, 2)
        [HideInInspector] _BaseVertexGreen ("Base Vertex Green", Float) = 0
        [HideInInspector] _GradientHeight ("Gradient Height", Float) = 0.42
        [HideInInspector] _ClipPlane ("Clip Plane (world n.xyz, d): giữ phần dot(n,p) <= d", Vector) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _HighlightColor, _EdgeColor, _FrontColor;
                half _BaseVertexGreen;
                half _GradientStrength;
                half _FaceShade;
                half _KeyLight;
                half _SoftGloss, _LowerLight, _GlossWhite, _CornerGlow;
                half _LowerCornerGlow, _HighlightTightness, _FaceReflection;
                half _FaceLift, _Saturation, _RecessLift;
                half _SelectGlow;
                half4 _SelectTint;
                float _GradientHeight;
                float4 _FaceFrame;
                float4 _ClipPlane;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float up : TEXCOORD1;
                float2 normalXZ : TEXCOORD4;
                float4 color : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.up = input.normalOS.y;
                output.normalXZ = input.normalOS.xz;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Khối thoát cổng: ẩn phần thân đã đi qua mép cổng.
                clip(_ClipPlane.w - dot(_ClipPlane.xyz, input.positionWS));
                if (_BaseVertexGreen <= 0) return half4(input.color.rgb, 1);

                float2 forward = _FaceFrame.xy;
                float2 right = float2(forward.y, -forward.x);
                float2 xz = input.positionOS.xz;
                float2 p = float2(dot(xz, right), dot(xz, forward)) * _FaceFrame.zw;
                float3 n = normalize(float3(dot(input.normalXZ, right), input.up, dot(input.normalXZ, forward)));
                // Mặt khối sáng và tươi hơn màu tranh một chút; thành trước giữ màu cạnh tối để khối vẫn có chiều sâu.
                half3 base = _Color.rgb;
                half luma = dot(base, half3(0.299, 0.587, 0.114));
                base = saturate(lerp(luma.xxx, base, 1 + _Saturation) * (1 + _FaceLift));
                half3 reflection = lerp(max(base, _HighlightColor.rgb), half3(1, 1, 1), _GlossWhite);

                // Vùng sáng rộng trên mặt tạo độ căng mềm; màu thân vẫn là màu chủ đạo.
                half along = saturate(p.y * 0.5 + 0.5);
                half3 face = lerp(base, _EdgeColor.rgb, (1 - along) * 0.18 * _FaceShade);
                float2 sheenAt = (p - float2(-0.5, 0.55)) * float2(0.8, 1.1);
                half sheen = exp(-dot(sheenAt, sheenAt) * 1.5);
                face = lerp(face, reflection, sheen * _FaceReflection * _FaceShade * _SoftGloss);

                // Hai nguồn sáng diện rộng bắt theo độ cong thật, kể cả nhánh T và dấu cộng.
                float3 upperHalf = normalize(float3(-0.38, 0.90, 0.40));
                float3 lowerHalf = normalize(float3(0.08, 0.88, -0.46));
                half upper = max(0, pow(saturate(dot(n, upperHalf)), _HighlightTightness) - pow(upperHalf.y, _HighlightTightness));
                half lower = max(0, pow(saturate(dot(n, lowerHalf)), _HighlightTightness + 4) - pow(lowerHalf.y, _HighlightTightness + 4));
                half reflectionAmount = saturate((upper * _KeyLight + lower * _LowerLight) * 1.3 * _SoftGloss * _GradientStrength);
                half lighting = 0.76 + 0.24 * saturate(dot(n, normalize(float3(-0.3, 0.9, 0.4))) / 0.9);
                // Nguồn trên trái chi phối; góc dưới phải chỉ nhận ánh sáng nền.
                half diagonal = saturate((p.y - p.x) * 0.35 + 0.5);
                face *= lerp(0.88, 1.02, diagonal) * lerp(1, lighting, _KeyLight);
                face = lerp(face, reflection, reflectionAmount);
                half lowerCorner = smoothstep(0.08, 0.30, abs(n.x)) * smoothstep(0.08, 0.30, -n.z);
                half lowerCornerReflection = max(0, pow(saturate(dot(n, lowerHalf)), 14) - pow(lowerHalf.y, 14));
                face = lerp(face, reflection, saturate(lowerCorner * lowerCornerReflection * _LowerCornerGlow));
                // Điểm lóe nhỏ gần trắng ở vai cong hướng trên trái, chuyển mềm ra xung quanh.
                half cornerSparkle = max(0, pow(saturate(dot(n, upperHalf)), max(28, _HighlightTightness * 3.2)) - pow(upperHalf.y, max(28, _HighlightTightness * 3.2)));
                face = lerp(face, half3(1, 1, 1), saturate(cornerSparkle * _CornerGlow * _KeyLight * 0.94));

                half height = saturate(input.positionOS.y / max(_GradientHeight, 0.01));
                half3 wall = lerp(_FrontColor.rgb, _EdgeColor.rgb, height);
                half3 painted = lerp(wall, face, smoothstep(0.04, 0.60, n.y));

                // Giữ thành hố cong và đáy tối; vành trên chuyển mềm sang màu mặt.
                half shade = saturate(input.color.g / _BaseVertexGreen);
                half hole = 1 - smoothstep(0.84, 0.89, input.color.a);
                half floor = 1 - smoothstep(0.04, 0.09, input.color.a);
                half rim = smoothstep(0.55, 0.88, input.color.a);
                // Nền ô số: màu khối đậm cùng tông thay vì gần đen.
                half3 recess = base * lerp(lerp(0.20, 0.42, _RecessLift), lerp(0.52, 0.66, _RecessLift), shade);
                recess = lerp(recess, reflection, reflectionAmount * (1 - floor) * 0.7);
                recess = lerp(recess, face, rim * lerp(0.65, 1, smoothstep(0.4, 0.95, n.y)));
                half3 color = lerp(painted, recess, hole);
                if (_SelectGlow > 0.001)
                {
                    // Làm mặt khối tươi sáng hơn và bật ánh viền dịu quanh vai cong khi đang kéo/chọn khối.
                    half shoulderRim = smoothstep(0.08, 0.85, 1.0 - saturate(n.y)) * smoothstep(0.02, 0.55, saturate(n.y));
                    half liftAmount = saturate(_SelectGlow * (0.14 + shoulderRim * 0.42) * (1.0 - hole * 0.55));
                    color = lerp(color, max(color, _SelectTint.rgb), liftAmount);
                }
                return half4(saturate(color), 1);
            }
            ENDHLSL
        }
    }
}
