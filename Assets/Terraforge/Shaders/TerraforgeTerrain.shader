// TERRAFORGE terrain (PLAN.md T1.4, §3.3, §5). Hand-written URP HLSL.
// Mesh: positionOS = local frame metres (+X east, +Y raw DEM height, +Z north); uv = raster UV (v grows southward).
// Exaggeration is applied to Y in the vertex stage of every pass and nowhere else.
Shader "Terraforge/Terrain"
{
    Properties
    {
        [NoScaleOffset] _TF_SlopeTex ("Slope (deg, R16F)", 2D) = "black" {}
        [NoScaleOffset] _TF_GradientTex ("Gradient (dh/dx, dh/dy, RG16F)", 2D) = "black" {}
        [NoScaleOffset] _TF_ElevationLut ("Elevation LUT", 2D) = "white" {}
        [NoScaleOffset] _TF_SlopeLut ("Slope LUT", 2D) = "white" {}
        [NoScaleOffset] _TF_AspectLut ("Aspect LUT", 2D) = "white" {}
        _TF_Exaggeration ("Vertical exaggeration", Range(1, 5)) = 1.5
        _TF_RasterSize ("Raster W, H", Vector) = (3496, 2430, 0, 0)
        _TF_ElevRange ("Elevation min, max (m)", Vector) = (377, 3775, 0, 0)
        _TF_Contour ("Contour interval, major every, minor opacity, major opacity", Vector) = (50, 5, 0.35, 0.85)
        _TF_SectorGrid ("Sector origin X, Z, size, visible", Vector) = (0, 0, 1000, 0)
        _TF_SectorSelected ("Selected sector minX, minZ, maxX, maxZ", Vector) = (0, 0, 0, 0)
        _TF_SectorHover ("Hover sector minX, minZ, maxX, maxZ", Vector) = (0, 0, 0, 0)
        _TF_Layer ("Layer opacity, contour overlay, grid opacity, -", Vector) = (1, 1, 0.35, 0)
        [NoScaleOffset] _TF_SuitabilityTex ("Suitability classes (R8: 0 no, 1 yes, 2 water, 3 nodata)", 2D) = "black" {}
        _TF_Scenario ("Suitability opacity, visible, -, -", Vector) = (0.85, 0, 0, 0)
        _TF_Scan ("Scan centre X, Z, radius (m), alpha", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _TF_GeologyTex ("GSJ geology legend colours (RGBA, a = 0 no polygon)", 2D) = "clear" {}
        _TF_Geology ("Geology opacity, visible, -, -", Vector) = (0.8, 0, 0, 0)
        _TF_ColorWarning ("Warning Orange #F46A35", Color) = (0.9569, 0.4157, 0.2078, 1)
        _TF_ColorCarbon ("Carbon Black #111214", Color) = (0.0667, 0.0706, 0.0784, 1)
        _TF_ColorGraphite ("Graphite #282B2D", Color) = (0.1569, 0.1686, 0.1765, 1)
        _TF_ColorOffWhite ("Off White #E8E8DF", Color) = (0.9098, 0.9098, 0.8745, 1)
        _TF_ColorAccent ("Industrial Yellow #E2F52B", Color) = (0.8863, 0.9608, 0.1686, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float _TF_Exaggeration;
        float4 _TF_RasterSize;
        float4 _TF_ElevRange;
        float4 _TF_Contour;
        float4 _TF_SectorGrid;
        float4 _TF_SectorSelected;
        float4 _TF_SectorHover;
        float4 _TF_Layer;
        float4 _TF_Scenario;
        float4 _TF_Scan;
        float4 _TF_Geology;
        half4 _TF_ColorWarning;
        half4 _TF_ColorCarbon;
        half4 _TF_ColorGraphite;
        half4 _TF_ColorOffWhite;
        half4 _TF_ColorAccent;
    CBUFFER_END

    TEXTURE2D(_TF_SlopeTex);
    TEXTURE2D(_TF_GradientTex);
    TEXTURE2D(_TF_ElevationLut);
    TEXTURE2D(_TF_SlopeLut);
    TEXTURE2D(_TF_AspectLut);
    TEXTURE2D(_TF_SuitabilityTex);
    TEXTURE2D(_TF_GeologyTex);
    SAMPLER(sampler_linear_clamp);
    SAMPLER(sampler_point_clamp);

    struct Attributes
    {
        float3 positionOS : POSITION;
        float2 uv : TEXCOORD0;
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 local : TEXCOORD0; // east, raw height, north
        float2 uv : TEXCOORD1;
    };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float3 p = v.positionOS;
        p.y *= _TF_Exaggeration;
        o.positionCS = TransformObjectToHClip(p);
        o.local = v.positionOS;
        o.uv = v.uv;
        return o;
    }

    // NaN by bit pattern: Metal fast-math may fold isnan() to false.
    bool TF_IsNaN(float x) { return (asuint(x) & 0x7fffffffu) > 0x7f800000u; }

    float2 TF_Gradient(float2 uv) { return SAMPLE_TEXTURE2D(_TF_GradientTex, sampler_linear_clamp, uv).rg; }

    // Object-space normal of the displayed (exaggerated) surface.
    float3 TF_NormalOS(float2 g) { return normalize(float3(-g.x * _TF_Exaggeration, 1.0, -g.y * _TF_Exaggeration)); }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _TF_MODE_SOLID _TF_MODE_WIREFRAME _TF_MODE_CONTOURS _TF_MODE_ELEVATION _TF_MODE_SLOPE _TF_MODE_ASPECT

            // Hillshade light: azimuth 315° (NW), altitude 45° (§5). (sin az·cos alt, sin alt, cos az·cos alt).
            static const float3 TF_LightDir = float3(-0.5, 0.70710678, 0.5);
            static const float TF_FlatHillshade = 0.70710678;

            // Anti-aliased line at integer values of v, given its screen derivative fw, widthPx wide.
            float TF_LineFw(float v, float fw, float widthPx)
            {
                float d = abs(frac(v + 0.5) - 0.5) / max(fw, 1e-6);
                return saturate(widthPx * 0.5 + 0.5 - d);
            }

            float TF_Line(float v, float widthPx) { return TF_LineFw(v, fwidth(v), widthPx); }

            // Outline of an axis-aligned rect (minX, minZ, maxX, maxZ) in local metres.
            float TF_RectOutline(float2 p, float2 fw, float4 rect, float widthPx)
            {
                if (rect.z <= rect.x || rect.w <= rect.y) return 0.0;
                float2 dMin = abs(p - rect.xy) / max(fw, 1e-6);
                float2 dMax = abs(p - rect.zw) / max(fw, 1e-6);
                float2 inSpan = step(rect.xy - fw, p) * step(p, rect.zw + fw);
                float lx = inSpan.y * saturate(widthPx * 0.5 + 0.5 - min(dMin.x, dMax.x));
                float lz = inSpan.x * saturate(widthPx * 0.5 + 0.5 - min(dMin.y, dMax.y));
                return max(lx, lz);
            }

            // Minor + major iso-lines on raw height (§3.3). Minor lines fade out where they would be under ~4 px apart.
            float TF_Contours(float h, float minorScale)
            {
                float interval = max(_TF_Contour.x, 1e-3);
                float vMinor = h / interval;
                float fwMinor = fwidth(vMinor);
                float minor = TF_LineFw(vMinor, fwMinor, 0.75) * _TF_Contour.z * minorScale * saturate(2.0 - fwMinor * 4.0);
                float major = TF_Line(h / (interval * max(_TF_Contour.y, 1.0)), 1.5) * _TF_Contour.w;
                return max(minor, major);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float h = i.local.y;
                float slope = SAMPLE_TEXTURE2D(_TF_SlopeTex, sampler_linear_clamp, i.uv).r;
                float2 g = TF_Gradient(i.uv);
                bool noData = TF_IsNaN(slope) || TF_IsNaN(g.x) || TF_IsNaN(g.y);

                float3 n = TF_NormalOS(noData ? float2(0, 0) : g);
                float hs = saturate(dot(n, TF_LightDir));
                float shade = saturate(0.45 + 0.55 * hs / TF_FlatHillshade);
                half3 col;

            #if defined(_TF_MODE_SOLID)
                col = lerp(_TF_ColorGraphite.rgb, _TF_ColorOffWhite.rgb, hs);
                col = lerp(col, _TF_ColorGraphite.rgb, TF_Contours(h, 0.6) * 0.6 * _TF_Layer.y);
            #elif defined(_TF_MODE_WIREFRAME)
                col = lerp(_TF_ColorCarbon.rgb, _TF_ColorGraphite.rgb, hs / TF_FlatHillshade);
                float2 cell = i.uv * _TF_RasterSize.xy - 0.5;
                float2 fwc = fwidth(cell);
                // Power-of-two cell spacing keeps lines ≥ ~4 px apart at any distance.
                float stride = exp2(max(0.0, ceil(log2(max(max(fwc.x, fwc.y) * 4.0, 1.0)))));
                float grid = max(TF_LineFw(cell.x / stride, fwc.x / stride, 1.0), TF_LineFw(cell.y / stride, fwc.y / stride, 1.0));
                col = lerp(col, _TF_ColorOffWhite.rgb, grid * 0.7);
            #elif defined(_TF_MODE_CONTOURS)
                col = lerp(_TF_ColorCarbon.rgb, _TF_ColorGraphite.rgb, hs / TF_FlatHillshade);
                col = lerp(col, _TF_ColorOffWhite.rgb, TF_Contours(h, 1.0));
            #elif defined(_TF_MODE_ELEVATION)
                float t = saturate((h - _TF_ElevRange.x) / max(_TF_ElevRange.y - _TF_ElevRange.x, 1e-3));
                col = SAMPLE_TEXTURE2D(_TF_ElevationLut, sampler_linear_clamp, float2(t, 0.5)).rgb * shade;
            #elif defined(_TF_MODE_SLOPE)
                // Classes 0/5/15/30/45/60+ degrees.
                float cls = step(5.0, slope) + step(15.0, slope) + step(30.0, slope) + step(45.0, slope) + step(60.0, slope);
                col = SAMPLE_TEXTURE2D(_TF_SlopeLut, sampler_point_clamp, float2((cls + 0.5) / 6.0, 0.5)).rgb * shade;
            #else // _TF_MODE_ASPECT
                // Downslope azimuth clockwise from north (§3.2): atan2(-dh/dx, -dh/dy).
                float az = degrees(atan2(-g.x, -g.y));
                az = az < 0.0 ? az + 360.0 : az;
                float sector = floor(fmod(az + 22.5, 360.0) / 45.0);
                col = SAMPLE_TEXTURE2D(_TF_AspectLut, sampler_point_clamp, float2((sector + 0.5) / 8.0, 0.5)).rgb;
                half lum = dot(col, half3(0.2126, 0.7152, 0.0722));
                col = lerp(lum.xxx, col, slope < 5.0 ? 0.25 : 1.0);
                col = slope < 1.0 ? _TF_ColorGraphite.rgb * 2.0 : col; // FLAT
                col *= shade;
            #endif

            #if defined(_TF_MODE_ELEVATION) || defined(_TF_MODE_SLOPE) || defined(_TF_MODE_ASPECT)
                // Data layers blend over the survey hillshade by layer opacity; contours overlay by their own opacity.
                half3 survey = lerp(_TF_ColorGraphite.rgb, _TF_ColorOffWhite.rgb, hs);
                col = lerp(survey, col, _TF_Layer.x);
                col = lerp(col, _TF_ColorCarbon.rgb, TF_Contours(h, 0.8) * 0.5 * _TF_Layer.y);
            #endif

                // GSJ geology classes (T3.5): official legend colours, shaded by the hillshade so relief stays readable.
                if (_TF_Geology.y > 0.5)
                {
                    half4 geo = SAMPLE_TEXTURE2D(_TF_GeologyTex, sampler_point_clamp, i.uv);
                    col = lerp(col, geo.rgb * (half)(0.55 + 0.45 * shade), geo.a * _TF_Geology.x);
                }

                if (noData) col = _TF_ColorCarbon.rgb;

                // SCENARIO overlay (§3.7): orange 45° hatch, 8 px period in screen space, on suitable cells only (§5: hatch
                // and orange are reserved for SCENARIO / SIMULATED). Point-sampled class texture; water/nodata untouched.
                if (_TF_Scenario.y > 0.5)
                {
                    float cls = round(SAMPLE_TEXTURE2D(_TF_SuitabilityTex, sampler_point_clamp, i.uv).r * 255.0);
                    if (abs(cls - 1.0) < 0.5)
                    {
                        float stripe = frac((i.positionCS.x + i.positionCS.y) / 8.0);
                        float hatch = smoothstep(0.0, 0.08, stripe) * (1.0 - smoothstep(0.30, 0.38, stripe));
                        col = lerp(col, _TF_ColorWarning.rgb, _TF_Scenario.x * (0.18 + 0.62 * hatch));
                    }
                }

                // Overlays, all modes: sector grid (off-white), hover (off-white), selection (yellow).
                float2 p = i.local.xz;
                float2 fwp = fwidth(p);
                if (_TF_SectorGrid.w > 0.5)
                {
                    float2 q = (p - _TF_SectorGrid.xy) / _TF_SectorGrid.z;
                    float2 fwq = fwp / _TF_SectorGrid.z;
                    float gridLine = max(TF_LineFw(q.x, fwq.x, 1.0), TF_LineFw(q.y, fwq.y, 1.0));
                    col = lerp(col, _TF_ColorOffWhite.rgb, gridLine * _TF_Layer.z);
                }
                // One-shot scan sweep (T3.2): ring expanding from the selected point to the radius that covers its sector
                // (the sector-stats sampling area); cells of the selected sector inside the ring get a faint tint.
                if (_TF_Scan.w > 0.0)
                {
                    float d = distance(p, _TF_Scan.xy);
                    float ring = saturate(1.5 - abs(d - _TF_Scan.z) / max(fwidth(d), 1e-4));
                    float4 sr = _TF_SectorSelected;
                    float inSector = step(sr.x, p.x) * step(p.x, sr.z) * step(sr.y, p.y) * step(p.y, sr.w);
                    float fill = step(d, _TF_Scan.z) * inSector;
                    col = lerp(col, _TF_ColorAccent.rgb, saturate(ring * 0.9 + fill * 0.12) * _TF_Scan.w);
                }
                col = lerp(col, _TF_ColorOffWhite.rgb, TF_RectOutline(p, fwp, _TF_SectorHover, 1.5) * 0.8);
                col = lerp(col, _TF_ColorAccent.rgb, TF_RectOutline(p, fwp, _TF_SectorSelected, 2.0));

                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment FragDepth

            half FragDepth(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment FragDepthNormals

            half4 FragDepthNormals(Varyings i) : SV_Target
            {
                float2 g = TF_Gradient(i.uv);
                if (TF_IsNaN(g.x) || TF_IsNaN(g.y)) g = 0;
                float3 nWS = TransformObjectToWorldNormal(TF_NormalOS(g));
                return half4(NormalizeNormalPerPixel(nWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
