// Lòng hố chỗ chờ (thành trong + đáy): tối dần theo độ sâu, thành phía xa trên màn hình sáng lên,
// sát mép phía gần có bóng, để vòng mesh đọc như một lỗ khoét xuống mặt ô.
// Hướng "trên/dưới" lấy theo trục dọc của camera nên đúng với mọi góc đặt chỗ chờ.
// _PitRadius/_PitTop/_PitFloor khớp kích thước lòng hố của mesh HoleOutDockRing (đơn vị object).
Shader "HoleOut/HolePit"
{
    Properties
    {
        _BaseColor ("Pit Edge Color", Color) = (0.12, 0.09, 0.26, 1)
        _DeepColor ("Pit Deep Color", Color) = (0.02, 0.01, 0.05, 1)
        _HighlightColor ("Far Wall Light (a = strength)", Color) = (0.26, 0.23, 0.48, 0.7)
        _ShadowColor ("Near Edge Shadow (a = strength)", Color) = (0, 0, 0, 0.6)
        _WallShare ("Depth Reached At Wall Bottom", Range(0, 1)) = 0.45
        _Falloff ("Depth Falloff", Range(0.3, 4)) = 1.4
        _EdgeBand ("Light/Shadow Band Width", Range(0.05, 1)) = 0.35
        _PitRadius ("Pit Radius (object)", Float) = 0.385
        _PitTop ("Pit Top Y (object)", Float) = 0.12
        _PitFloor ("Pit Floor Y (object)", Float) = 0.004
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
                float4 _BaseColor;
                float4 _DeepColor;
                float4 _HighlightColor;
                float4 _ShadowColor;
                float _WallShare;
                float _Falloff;
                float _EdgeBand;
                float _PitRadius;
                float _PitTop;
                float _PitFloor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 pit : TEXCOORD0; // x: ngang màn hình, y: dọc màn hình (chuẩn hoá theo bán kính), z: độ sâu thành 0..1
                float3 positionOS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);

                // Trục dọc camera chiếu xuống mặt hố (mặt XZ của object).
                float3 upOS = TransformWorldToObjectDir(UNITY_MATRIX_V[1].xyz);
                float2 up = upOS.xz;
                up = dot(up, up) > 1e-6 ? normalize(up) : float2(0, 1);
                float2 right = float2(up.y, -up.x);
                float2 p = input.positionOS.xz / max(_PitRadius, 1e-4);
                float depth = saturate((_PitTop - input.positionOS.y) / max(_PitTop - _PitFloor, 1e-4));
                output.pit = float3(dot(p, right), dot(p, up), depth);
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                // Chỉ thấy lòng hố qua miệng: lần ngược tia nhìn lên mặt miệng, ra ngoài bán kính miệng thì bị gờ che.
                float3 toPoint = -GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 dirOS = TransformWorldToObjectDir(toPoint, false);
                if (dirOS.y < -1e-4)
                {
                    float s = (_PitTop - input.positionOS.y) / -dirOS.y;
                    float2 mouth = input.positionOS.xz - s * dirOS.xz;
                    clip(_PitRadius * 1.002 - length(mouth));
                }
                float r = saturate(length(input.pit.xy));
                float u = input.pit.y / max(r, 1e-4);   // -1 phía gần .. 1 phía xa
                float depth = input.pit.z;

                // Thành: sâu dần tới _WallShare; đáy: tiếp tục sâu vào giữa.
                float z = saturate(_WallShare * depth + (1 - _WallShare) * (1 - r));
                float3 col = lerp(_BaseColor.rgb, _DeepColor.rgb, pow(z, _Falloff));

                float band = smoothstep(1 - _EdgeBand, 1, r);
                // Thành phía xa đón sáng, nhạt dần khi xuống sâu.
                col = lerp(col, _HighlightColor.rgb, saturate(u) * band * (1 - 0.6 * depth) * _HighlightColor.a);
                // Phía gần nằm khuất dưới mép: bóng đổ.
                col = lerp(col, _ShadowColor.rgb, saturate(-u) * band * _ShadowColor.a);
                return float4(col, 1);
            }
            ENDHLSL
        }
    }
}
