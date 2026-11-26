Shader "Terraforge/Lines"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _TF_Exaggeration ("Vertical exaggeration", Range(1, 5)) = 1.5
        _TF_Lift ("Lift toward camera (fraction of view distance)", Float) = 0.0015
        _TF_Pulse ("One-shot pulse 0..1 (blend toward white)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "Lines"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _TF_Exaggeration;
                float _TF_Lift;
                float _TF_Pulse;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; };

            // Vertices carry raw heights (like the terrain mesh); exaggeration is applied here only.
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS;
                p.y *= _TF_Exaggeration;
                float3 ws = TransformObjectToWorld(p);
                float3 toCam = GetCameraPositionWS() - ws;
                float d = max(length(toCam), 1e-3);
                ws += toCam / d * min(d * _TF_Lift, 150.0);
                o.positionCS = TransformWorldToHClip(ws);
                o.color = v.color * _Color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(lerp(i.color.rgb, half3(1, 1, 1), (half)_TF_Pulse), i.color.a); }
            ENDHLSL
        }
    }

    FallBack Off
}
