// HarborLights.shader — the harbour's tiny lights (Embarcadero lamp posts, red rooftop aviation lights): vertex-coloured additive points that
// fade in when the sun is under ~12 degrees (the main light's elevation, so no script drives it). Depth-tested, no depth write, kept well under
// the 1.2 bloom threshold: they read as lights without haloing. Built by HarborLights.Emit. Crown outline strips (CrownLights) share the mesh: vertex rgb is
// pre-multiplied by CrownLights.Glow (1.5), so peak = rgb(<=1) x 1.5 x _Gain 0.6 x a 0.92 ~ 0.83, still under bloom; Glow ~2.5 would tip them just over for a soft halo.
Shader "FoilLab/HarborLights"
{
    Properties { _Gain ("Gain (frame units)", Float) = 0.6 }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabHDRP.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Gain;
            CBUFFER_END
            float4 _FlCityNight;
            // PlanarAndRefraction, only while the water's mirror renders: x 1 = mirror pass, y metres per mirror texel per metre of distance,
            // z minimum half-width (texels), w minimum half-height (texels). 0 for every other camera.
            float4 _FlMirrorLights;
            struct Attr { float3 positionOS : POSITION; float4 color : COLOR; float4 uv0 : TEXCOORD0; };   // uv0: the light's centre (object space), w 1
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; };
            Varyings Vert(Attr i)
            {
                float3 p = TransformObjectToWorld(i.positionOS);
                // In the water's mirror a 0.5-1 m lamp 1-5 km off is a fraction of a texel, and the mirror's mips and blur average it away. There
                // each light grows about its centre to at least z texels wide and w texels tall: the tall bar, mirrored onto the wavy water, is the
                // long vertical streak a city light draws across a calm night bay. Crown strips widen the same way (their long axis is kept).
                if (_FlMirrorLights.x > 0.5 && i.uv0.w > 0.5)
                {
                    float3 cw = TransformObjectToWorld(i.uv0.xyz), off = p - cw;
                    float tex = length(cw - _WorldSpaceCameraPos) * _FlMirrorLights.y;
                    off.xz = sign(off.xz) * max(abs(off.xz), _FlMirrorLights.z * tex);
                    off.y = sign(off.y) * max(abs(off.y), _FlMirrorLights.w * tex);
                    p = cw + off;
                }
                Varyings o; o.positionCS = TransformWorldToHClip(p); o.color = i.color; return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                Light L = GetMainLight();
                // sun elevation < 12 degrees: from SkyWeatherController's _FlCityNight when set (by night the main light is the moon)
                float low = _FlCityNight.z > 0.5 ? _FlCityNight.x : 1.0 - smoothstep(0.10, 0.208, L.direction.y);
                float a = i.color.a * low * (_FlMirrorLights.x > 0.5 ? 0.8 : 1.0); return float4(i.color.rgb * (_Gain * a), a);   // premultiplied: a solid light, not an additive wash that pales to pink on a bright sky
            }
            ENDHLSL
        }
    }
    Fallback Off
}
