Shader "HoleOut/Picture Cell"
{
    Properties
    {
        _BaseColor ("Body", Color) = (1, 0.5, 0, 1)
        _HighlightColor ("Highlight", Color) = (1, 0.73, 0.2, 1)
        _EdgeColor ("Edge", Color) = (0.9, 0.3, 0, 1)
        _FrontColor ("Front", Color) = (0.7, 0.2, 0, 1)
        [Header(Shape)]
        _HalfSize ("Mesh Half Width", Float) = 0.39
        _Height ("Mesh Height", Float) = 0.92
        [Header(Shading)]
        _BackRim ("Back Rim Light", Range(0, 1)) = 0.45
        _SideShade ("Side Shade", Range(0, 1)) = 0.55
        _GlintWidth ("Glint Width", Range(0.1, 1)) = 0.68
        _GlintStrength ("Glint Strength", Range(0, 1)) = 1
        [Header(Board Block Lighting)]
        _GradientStrength ("Surface Lighting", Range(0, 2)) = 1
        _FaceShade ("Face Shade", Range(0, 1)) = 0.6
        _KeyLight ("Key Light (upper left)", Range(0, 1)) = 0.95
        _LowerCornerGlow ("Lower Corner Reflection", Range(0, 2)) = 0.8
        _HighlightTightness ("Highlight Tightness", Range(4, 32)) = 6
        _FaceReflection ("Face Reflection", Range(0, 0.6)) = 0.55
        _SoftGloss ("Soft Reflection", Range(0, 2)) = 1.15
        _LowerLight ("Lower Reflection", Range(0, 2)) = 0.7
        _CornerGlow ("Upper Left Sparkle", Range(0, 2)) = 0.7
        _GlossWhite ("Highlight Whiteness", Range(0, 1)) = 0.12
        _RecessLift ("Badge Floor Lift (nen o so cung tong)", Range(0, 1)) = 0.45
        [HideInInspector] _BlockSurface ("Board Block Mesh", Float) = 0
        [HideInInspector] _BaseVertexGreen ("Body Vertex Green", Float) = 1
        [HideInInspector] _GradientHeight ("Body Height", Float) = 1
        [HideInInspector] _FaceFrame ("Face Frame", Vector) = (0, 1, 2, 2)
        [HideInInspector] _ClipPlane ("Exit Clip Plane", Vector) = (0, 0, 0, 1)
        [HideInInspector] _BodyShade ("Agent Body Shade", Float) = 1
        [HideInInspector] _AgentSize ("Agent Size (half width, height) + Facing (xz)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _AgentOrigin ("Agent World Feet Position", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // Ô tranh đứng yên được vẽ gộp bằng instancing (PictureView).
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _HighlightColor, _EdgeColor, _FrontColor;
                float _HalfSize, _Height;
                half _BackRim, _SideShade, _GlintWidth, _GlintStrength;
                half _GradientStrength, _FaceShade, _KeyLight;
                half _SoftGloss, _LowerLight, _GlossWhite, _CornerGlow;
                half _LowerCornerGlow, _HighlightTightness, _FaceReflection, _RecessLift;
                float _BlockSurface, _BaseVertexGreen, _GradientHeight;
                float4 _FaceFrame, _ClipPlane;
                half _BodyShade;
                float4 _AgentSize, _AgentOrigin;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                // Vị trí trong ô theo trục thế giới: x trái/phải, y đáy→đỉnh (0→1), z trước→sau (-1→1).
                float3 cellPos : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float4 meshColor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionWS = positionWS;
                output.meshColor = half4(1, 1, 1, 1);
                if (_BlockSurface > 0.5)
                {
                    output.meshColor = input.color;
                    // Mesh bàn có trục đứng Y và có thể xoay theo khung khối.
                    float2 forward = _FaceFrame.xy;
                    float2 right = float2(forward.y, -forward.x);
                    output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                    output.normalWS = float3(dot(input.normalOS.xz, right), input.normalOS.y, dot(input.normalOS.xz, forward));
                    float2 facePos = float2(dot(input.positionOS.xz, right), dot(input.positionOS.xz, forward)) * _FaceFrame.zw;
                    output.cellPos = float3(facePos.x, input.positionOS.y / max(_GradientHeight, 0.01), facePos.y);
                    return output;
                }
                // Mesh ô dựng đứng theo trục z của nó (gốc ở đáy), nên z của mesh là chiều cao trên tranh.
                float3 origin = UNITY_MATRIX_M._m03_m13_m23;
                float halfX = length(UNITY_MATRIX_M._m00_m10_m20) * _HalfSize;
                float halfZ = length(UNITY_MATRIX_M._m01_m11_m21) * _HalfSize;
                float height = length(UNITY_MATRIX_M._m02_m12_m22) * _Height;
                // Thân nhân vật là mesh có xương: khi skin trên GPU, ma trận object không còn là gốc chân/tỉ lệ thật,
                // nên AgentRig truyền thẳng gốc, kích thước và hướng đầu để vệt sáng mép trên khớp như ô tranh.
                if (_AgentSize.x > 0)
                {
                    // Khung theo hướng đầu: mặt trước nhân vật nhận vai "mép trước" của ô tranh,
                    // nên vệt sáng và mảng tường xoay theo khi nhân vật quay.
                    float2 facing = _AgentSize.zw;
                    float3 right = float3(-facing.y, 0, facing.x);
                    float3 back = -float3(facing.x, 0, facing.y);
                    float3 offset = positionWS - _AgentOrigin.xyz;
                    float3 n = output.normalWS;
                    output.normalWS = float3(dot(n, right), n.y, dot(n, back));
                    output.cellPos = float3(dot(offset, right) / max(_AgentSize.x, 1e-4),
                        offset.y / max(_AgentSize.y, 1e-4), dot(offset, back) / max(_AgentSize.x, 1e-4));
                    return output;
                }
                float3 d = positionWS - origin;
                output.cellPos = float3(d.x / max(halfX, 1e-4), d.y / max(height, 1e-4), d.z / max(halfZ, 1e-4));
                return output;
            }

            half3 ShadeBlockSurface(float3 n, float2 p, float height, float4 meshColor)
            {
                // Màu thân giữ theo tranh; chuyển sáng trên mặt và thành lấy từ cấu hình khối.
                half3 base = _BaseColor.rgb;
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
                // Chỉ nới bóng ở dải nối dưới mép sáng; giữ nguyên thang màu mặt và thành.
                half crease = smoothstep(0.35, 0.55, n.y) * (1 - smoothstep(0.72, 0.90, n.y));
                lighting = lerp(lighting, 1, crease * 0.35);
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

                height = saturate(height);
                half3 wall = lerp(_FrontColor.rgb, _EdgeColor.rgb, height);
                half3 painted = lerp(wall, face, smoothstep(0.04, 0.60, n.y));

                // Giữ thành hố cong và đáy tối; vành trên chuyển mềm sang màu mặt.
                half shade = saturate(meshColor.g / _BaseVertexGreen);
                half hole = 1 - smoothstep(0.84, 0.89, meshColor.a);
                half floor = 1 - smoothstep(0.04, 0.09, meshColor.a);
                half rim = smoothstep(0.55, 0.88, meshColor.a);
                // Nền ô số: màu khối đậm cùng tông thay vì gần đen.
                half3 recess = base * lerp(lerp(0.20, 0.42, _RecessLift), lerp(0.52, 0.66, _RecessLift), shade);
                recess = lerp(recess, reflection, reflectionAmount * (1 - floor) * 0.7);
                recess = lerp(recess, face, rim * lerp(0.65, 1, smoothstep(0.4, 0.95, n.y)));
                half3 color = lerp(painted, recess, hole);
                return saturate(color);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 p = input.cellPos;
                if (_BlockSurface > 0.5)
                {
                    clip(_ClipPlane.w - dot(_ClipPlane.xyz, input.positionWS));
                    return half4(ShadeBlockSurface(n, p.xz, p.y, input.meshColor), 1);
                }

                half3 color = _BaseColor.rgb;
                half back = smoothstep(0.6, 0.95, p.z);
                color = lerp(color, _HighlightColor.rgb, back * _BackRim);
                half side = smoothstep(0.7, 1.0, abs(p.x));
                color = lerp(color, _EdgeColor.rgb, side * _SideShade);
                half glintBand = smoothstep(-1.0, -0.9, p.z) * (1 - smoothstep(-0.74, -0.6, p.z));
                half glintSpan = 1 - smoothstep(_GlintWidth - 0.15, _GlintWidth, abs(p.x));
                half glintTop = smoothstep(0.75, 0.9, p.y);
                color = lerp(color, _HighlightColor.rgb, glintBand * glintSpan * glintTop * _GlintStrength);
                half3 wall = n.z < -0.4 ? lerp(_FrontColor.rgb, _EdgeColor.rgb, saturate(p.y)) : _EdgeColor.rgb;
                half wallMask = 1 - smoothstep(0.35, 0.8, saturate(n.y));
                // Thân nhân vật có thể tối hơn ô tranh cùng màu (AgentRig.bodyShade); ô tranh giữ 1.
                return half4(lerp(color, wall, wallMask) * _BodyShade, 1);
            }
            ENDHLSL
        }
    }
}
