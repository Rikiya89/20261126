// TERRAFORGE T3.6 — SIMULATED resource point cloud. One procedural-indirect draw: 6 vertices (camera-facing quad) per point,
// built from SV_VertexID / SV_InstanceID (point topology is 1 px on D3D11). Drawn through the terrain (ZTest Always) so the
// sub-surface lattice is visible; Warning Orange marks it as SIMULATED (§5).
Shader "Terraforge/ResourcePoints"
{
    Properties
    {
        _TF_Exaggeration ("Vertical exaggeration", Range(1, 5)) = 1.5
        _TF_ResourceParams ("Opacity, point size px, threshold, -", Vector) = (0.7, 3, 0.62, 0)
        _TF_ColorWarning ("Warning Orange #F46A35", Color) = (0.9569, 0.4157, 0.2078, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }
        Pass
        {
            Name "ResourcePoints"
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _TF_Exaggeration;
                float4 _TF_ResourceParams;
                half4 _TF_ColorWarning;
            CBUFFER_END

            StructuredBuffer<float4> _TF_Points;

            struct Varyings { float4 positionCS : SV_POSITION; half alpha : TEXCOORD0; };

            static const float2 TF_Corners[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };

            Varyings Vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                Varyings o;
                float4 pt = _TF_Points[iid];
                float3 p = pt.xyz;
                p.y *= _TF_Exaggeration;
                float4 c = TransformWorldToHClip(p);
                // Half-size in pixels → clip-space offset (multiply by w to cancel the perspective divide).
                c.xy += TF_Corners[vid % 6] * (_TF_ResourceParams.y / _ScreenParams.xy) * c.w;
                o.positionCS = c;
                float thr = _TF_ResourceParams.z;
                o.alpha = (half)(saturate((pt.w - thr) / max(1.0 - thr, 1e-3)) * 0.8 + 0.2);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(_TF_ColorWarning.rgb, i.alpha * (half)_TF_ResourceParams.x); }
            ENDHLSL
        }
    }
    FallBack Off
}
