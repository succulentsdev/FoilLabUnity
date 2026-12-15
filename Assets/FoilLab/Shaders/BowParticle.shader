// Soft procedural particles for the bow wave (BowParticles): _Mode 0 = surface whitewash (noise-eroded foam blob), 1 = droplet / mist (soft dot).
// Shuriken world-space billboards; absolute-world transform comes from FoilLabHDRP.hlsl like BowSheet. Lit by main light + SH, tone-mapped like the sheet.
Shader "FoilLab/BowParticle"
{
    Properties
    {
        _Mode ("0 foam, 1 droplet", Float) = 0
        _FoamColor ("Colour", Color) = (0.93, 0.96, 0.97, 1)
        _Brightness ("Brightness", Range(0.3, 2)) = 1
        _Softness ("Softness", Range(0.1, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+6" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabBowParticle"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabHDRP.hlsl"

            float4 _FoamColor; float _Mode, _Brightness, _Softness;
            uniform float uTM, uAtmExposure;
            struct Attr { float3 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct V2F { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float4 color : COLOR; float2 uv : TEXCOORD1; float fog : TEXCOORD2; };
            V2F Vert(Attr v)
            {
                V2F o; o.posWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.color = v.color; o.uv = v.uv; o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            float hash12(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p), u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash12(i), hash12(i + float2(1, 0)), u.x), lerp(hash12(i + float2(0, 1)), hash12(i + float2(1, 1)), u.x), u.y);
            }
            float fbm(float2 p) { return 0.55 * vnoise(p) + 0.3 * vnoise(p * 2.13 + 7.1) + 0.15 * vnoise(p * 4.37 + 3.3); }
            float3 ToneMap(float3 e)
            {
                e *= _Brightness;
                if (FL_IsPhysical()) return e;
                float ex = uAtmExposure > 0 ? uAtmExposure : 1.0;
                const float3x3 ACESIn = float3x3(0.59719, 0.35458, 0.04823, 0.07600, 0.90834, 0.01566, 0.02840, 0.13383, 0.83777);
                const float3x3 ACESOut = float3x3(1.60475, -0.53108, -0.07367, -0.10208, 1.10813, -0.00605, -0.00327, -0.07276, 1.07602);
                float3 c = mul(ACESIn, e * ex / 0.6);
                c = (c * (c + 0.0245786) - 0.000090537) / (c * (0.983729 * c + 0.4329510) + 0.238081);
                return saturate(mul(ACESOut, c));
            }
            float4 Frag(V2F i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float r = length(p);
                float a;
                float seed = i.color.r * 0 + frac(i.uv.x * 0);   // (colour carries only tint / alpha)
                if (_Mode < 0.5)
                {
                    float n = fbm(i.posWS.xz * 14.0 + hash12(floor(i.posWS.xz * 0.37)) * 11);
                    float lace = fbm(i.posWS.xz * 33.0 + n * 3);
                    float d = r * 0.8 + (n - 0.5) * 1.2 + (lace - 0.5) * 0.5;
                    a = smoothstep(1.0, 1.0 - _Softness * 1.1, d);
                    a *= 0.55 + 0.45 * lace;
                }
                else a = pow(saturate(1 - r), 1.0 + 2.2 * (1 - _Softness));
                a *= i.color.a;
                clip(a - 0.004);
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 amb = SampleSH(float3(0, 1, 0));
                float3 light = amb * 0.9 + ml.color * (0.35 + 0.4 * ml.shadowAttenuation);
                float3 col = ToneMap(light * _FoamColor.rgb * i.color.rgb);
                col = MixFog(col, i.fog);
                col = FL_HdrpFog(col, i.posWS);
                return float4(col * a, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
