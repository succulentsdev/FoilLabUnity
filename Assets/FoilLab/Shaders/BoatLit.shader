// BoatLit.shader — three's MeshStandardMaterial as the web build lights the boats: URP PBR for the sun / moon (its
// intensity carries three's 1/π) and the environment (SH × envMapIntensity), plus env.js's HemisphereLight fill
// (getHemisphereLightIrradiance: mix(ground, sky, 0.5·n.y + 0.5) × intensity, through BRDF_Lambert = albedo / π), then
// three's per-material tone mapping (FoilLabGlslCompat toneMapping: AgX by day, ACES at night, as EnvironmentView sets).
// EnvironmentView sets the fill globally per mode (_FlHemiSky / _FlHemiGround, linear × intensity).
Shader "FoilLab/BoatLit"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour (linear)", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Albedo (sRGB)", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission (linear, added before tone mapping)", Color) = (0, 0, 0, 0)
        _Roughness ("Roughness (three)", Range(0, 1)) = 0.5
        _Metalness ("Metalness", Range(0, 1)) = 0
        _EnvIntensity ("Env map intensity", Range(0, 2)) = 1
        _Wet ("Waterline band (m), darkening (1 = none)", Vector) = (0.09, 1, 0, 0)
        [Toggle] _VertexColors ("Vertex colours (linear, multiply the albedo)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Header(Sail cloth (ClassBoatView sets it on sails))]
        _Cloth ("Cloth: x on, y weave cycles per m, z roughness floor, w backlit translucency", Vector) = (0, 90, 0.6, 0.25)
        _ClothB ("Cloth: x batten pockets (count, 0 = none), y crease shading", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "ForwardOnly" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Include/FoilLabBoatPatch.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float3 _FlHemiSky, _FlHemiGround;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float3 vcol : TEXCOORD3; float3 positionOS : TEXCOORD4; };

            float ClothHash(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float ClothNoise(float2 x)
            {
                float2 i = floor(x), f = frac(x), u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(ClothHash(i), ClothHash(i + float2(1, 0)), u.x), lerp(ClothHash(i + float2(0, 1)), ClothHash(i + 1), u.x), u.y);
            }

            Varyings Vert(Attributes IN)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(IN.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                o.vcol = _VertexColors > 0.5 ? IN.color.rgb : float3(1, 1, 1);
                o.positionOS = IN.positionOS;
                return o;
            }

            float4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS); n = front ? n : -n;
                float3 albedo = _BaseColor.rgb * i.vcol * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                float rough = _Roughness, pocket = 0.0;
                if (_Cloth.x > 0.5)
                {
                    // Sail cloth (carbon / laminate): a woven micro-relief and roughness variation instead of one smooth sheen,
                    // batten pockets, soft creases. The sail lies in its node's x-y plane, so the weave is laid out in metres.
                    float2 q = i.positionOS.xy * _Cloth.y;
                    float weaveFade = 1.0 - smoothstep(0.35, 0.9, max(length(ddx(q)), length(ddy(q))));   // gone once a pixel spans a tow
                    float2 sw = sin(q * 6.2831853);
                    float weave = sw.x * sw.y * weaveFade;                                                // crossing tows
                    float nb = _ClothB.x;
                    pocket = nb > 0.5 ? exp(-pow((frac(i.uv.y * nb) - 0.5) / 0.012, 2.0)) : 0.0;          // uv.y: height on the sail
                    float crease = smoothstep(0.55, 0.95, ClothNoise(i.positionOS.xy * float2(0.45, 1.3) + 7.1)) * _ClothB.y;
                    float h = weave * 0.0004 + pocket * 0.006 + crease * 0.003;                            // relief (m)
                    float3 dpdx = ddx(i.positionWS), dpdy = ddy(i.positionWS);
                    float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                    float det = dot(dpdx, r1);
                    n = normalize(abs(det) * n - sign(det) * (ddx(h) * r1 + ddy(h) * r2));                  // bump from the relief
                    rough = saturate(max(_Roughness, _Cloth.z) + 0.07 * weave + 0.12 * pocket + 0.05 * crease);
                    albedo *= 1.0 - 0.14 * pocket - 0.07 * crease;
                }
                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.bakedGI = SampleSH(n);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = 1;
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.metallic = _Metalness; s.smoothness = 1 - rough; s.occlusion = _EnvIntensity; s.alpha = 1;
                float3 c = UniversalFragmentPBR(d, s).rgb;
                if (_Cloth.x > 0.5)
                {   // sun behind the sail: light through the cloth, brightest looking toward the sun, blocked by the batten pockets
                    Light sun = GetMainLight();
                    float back = saturate(-dot(n, sun.direction)) * (0.5 + 0.5 * pow(saturate(dot(d.viewDirectionWS, -sun.direction)), 3.0));
                    c += sun.color * back * (albedo * 0.8 + 0.015) * _Cloth.w * (1.0 - 0.7 * pocket);
                }
                float3 hemi = lerp(_FlHemiGround, _FlHemiSky, 0.5 * n.y + 0.5);    // getHemisphereLightIrradiance
                c += hemi * albedo * (1.0 - _Metalness) * INV_PI;                   // RE_IndirectDiffuse: × BRDF_Lambert
                float wk; float3 dif = albedo * (1.0 - _Metalness), spc = lerp(0.04.xxx, albedo, _Metalness);
                c += BoatPatchAdd(i.positionWS, n, d.viewDirectionWS, dif, spc, _Wet.xy, wk);   // boat.js patchBounce
                c *= wk;
                c += _EmissionColor.rgb;
                return float4(toneMapping(c), 1.0);
            }
            ENDHLSL
        }

        // Depth prepass. Without it HDRP's prepass and depth pyramid miss the hull, and volumetric clouds, fog and
        // screen-space effects composite over it as if it were sky.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertDepth
            #pragma fragment FragNull
            #include "Include/FoilLabHDRP.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors;
            CBUFFER_END

            float4 VertDepth(float3 positionOS : POSITION) : SV_POSITION
            {
                return TransformWorldToHClip(TransformObjectToWorld(positionOS));
            }
            half4 FragNull() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
