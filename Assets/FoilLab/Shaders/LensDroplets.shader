// LensDroplets.shader — Hidden/FoilLab/LensDroplets: a single fullscreen pass of refractive water droplets on the lens (see LensDropletsController).
// Up to 24 droplets (_LdDrops: xy uv, z radius in screen heights, w alpha). Each inverts and magnifies the image behind it, darkens at its rim and
// carries a small sun glint; a faint smear trails above it. The centre of the view is kept clear. Early-outs when no droplet is live (the pass is skipped on the CPU too).
Shader "Hidden/FoilLab/LensDroplets"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #include "Include/FoilLabHDRP.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        float4 _LdDrops[24];
        float4 _LdRes;     // x width, y height
        float _LdGlint;    // sun glint strength

        float3 Src(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv, 0.001, 0.999), 0).rgb; }

        float4 Frag(Varyings IN) : SV_Target
        {
            float2 uv = IN.texcoord;
            float aspect = _LdRes.x / max(_LdRes.y, 1.0);
            float3 col = Src(uv);
            // keep the central sightline clear: droplets fade out toward the middle of the view
            float edgeW = smoothstep(0.26, 0.42, length((uv - 0.5) * float2(1.0, 0.85)));
            float3 outc = col;
            [loop] for (int i = 0; i < 24; i++)
            {
                float4 d = _LdDrops[i];
                if (d.w <= 0.001) continue;
                float2 p = (uv - d.xy) * float2(aspect, 1.0);
                float r = d.z, len = length(p);
                float a = d.w * edgeW;
                // wet smear above the droplet (it slid down through it)
                float trail = step(0.0, p.y) * (1.0 - smoothstep(r * 0.2, r * 0.45, abs(p.x))) * (1.0 - smoothstep(0.0, r * 5.0, p.y));
                if (trail > 0.001) outc = lerp(outc, Src(uv + float2(0.0, -r * 0.2)) * 0.97, trail * 0.35 * a);
                if (len > r) continue;
                float nrm = len / r;
                float inside = (1.0 - smoothstep(0.9, 1.0, nrm)) * a;
                float2 refr = d.xy - (uv - d.xy) * (0.85 - 0.25 * nrm);   // the inverted, magnified image of a water lens
                float3 lens = Src(refr) * (1.0 - 0.28 * smoothstep(0.6, 1.0, nrm));
                outc = lerp(outc, lens, inside);
                float2 q = p - float2(-0.35, 0.35) * r;                    // glint toward the upper left
                outc += exp(-dot(q, q) / (r * r * 0.03)) * _LdGlint * inside;
            }
            return float4(outc, 1.0);
        }
        ENDHLSL
        Pass { Name "Droplets" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL }
    }
    Fallback Off
}
