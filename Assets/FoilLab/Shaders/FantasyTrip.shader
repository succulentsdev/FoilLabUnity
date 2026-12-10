// FantasyTrip.shader — trip.js's TripPass fragment for Unity (Hidden/FoilLab/Trip): breathing lens, dispersion, the six-mirror kaleidoscope on a crossing, tracer echo of the last frame,
// edge rainbow, saturation lift, split-tone grade, grain. Pass 0 composites (src = camera colour, _TripPrev = last frame); pass 1 copies the result into the echo target.
Shader "Hidden/FoilLab/Trip"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        TEXTURE2D(_TripPrev); SAMPLER(sampler_TripPrev);
        float _TripAmt, _TripTime; float3 _TripShadow, _TripHigh; float4 _TripRes;

        float3 hue3(float h) { return clamp(abs(frac(h + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0, 0.0, 1.0); }
        float3 hueRot(float3 c, float a) { const float3 k = 0.57735; float ca = cos(a); return c * ca + cross(k, c) * sin(a) + k * dot(k, c) * (1.0 - ca); }
        float3 Src(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }
        float3 Prev(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_TripPrev, sampler_LinearClamp, uv, 0).rgb; }

        float4 FragComposite(Varyings IN) : SV_Target
        {
            float uTrip = _TripAmt, uTime = _TripTime; float2 vUv = IN.texcoord;
            float2 c0 = vUv - 0.5; float r0 = length(c0);
            float2 uv = vUv + c0 * sin(r0 * 14.0 - uTime * 1.3) * (0.0025 + 0.006 * uTrip) * smoothstep(0.12, 0.5, r0);
            float2 c = uv - 0.5; float r = length(c);
            float ca = (0.002 + 0.004 * uTrip) * smoothstep(0.15, 0.72, r) * 2.0;
            float3 col = float3(Src(uv + c * ca).r, Src(uv).g, Src(uv - c * ca).b);
            float kz = smoothstep(0.35, 0.95, uTrip);
            if (kz > 0.001)
            {
                float an = atan2(c.y, c.x) + uTime * 0.12, seg = 6.2831 / 6.0;
                an = abs(fmod(an + 100.0 * seg, seg) - seg * 0.5);
                float2 kp = float2(cos(an), sin(an)) * r * (1.0 + 0.08 * sin(uTime * 0.5));
                float3 kc = hueRot(Src(clamp(kp * float2(_TripRes.y / _TripRes.x, 1.0) * 1.2 + 0.5, 0.001, 0.999)), uTime * 0.4);
                col = lerp(col, max(col, kc), kz * 0.55 * smoothstep(0.1, 0.45, r));
            }
            float a = (0.002 + uTrip * 0.006) * sin(uTime * 0.21); float2x2 R = float2x2(cos(a), -sin(a), sin(a), cos(a));
            float3 echo = hueRot(Prev(mul(R, c * (0.99 - 0.006 * uTrip)) + 0.5), 0.25 + 0.5 * uTrip);
            col = lerp(col, max(col, echo * 0.97), clamp(0.12 + uTrip * 0.3, 0.0, 0.42));
            col += hue3(frac(uTime * 0.05 + r * 0.9 + atan2(c.y, c.x) / 6.2831)) * smoothstep(0.32, 0.78, r) * (0.02 + uTrip * 0.07) * (0.6 + 0.4 * dot(col, 0.33));
            { float l0 = dot(col, float3(0.2126, 0.7152, 0.0722)); col = max(lerp(l0.xxx, col, 1.18 + 0.2 * uTrip), 0.0); }
            float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
            float3 tone = lerp(_TripShadow, _TripHigh, smoothstep(0.04, 0.7, lum));
            col = lerp(col, col * tone, 0.14);
            float2 px = vUv * _TripRes.xy;
            float g = frac(sin(dot(px + frac(uTime * 37.0) * 91.7, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
            col += col * g * 0.04 + (g * 0.5) / 255.0;
            return float4(col, 1.0);
        }
        float4 FragCopy(Varyings IN) : SV_Target { return float4(Src(IN.texcoord), 1.0); }
        ENDHLSL
        Pass { Name "Composite" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            ENDHLSL }
        Pass { Name "Copy" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragCopy
            ENDHLSL }
    }
    Fallback Off
}
