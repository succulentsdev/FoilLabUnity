// BowSplashPoint.shader — draws the BowSplashParticles.compute pool (15,000 ballistic droplets, 0.8..3.4 cm)
// as velocity-stretched quads: each droplet is a soft bead elongated along its screen-projected velocity by
// a short exposure time (projected speed, so a droplet flying at the camera stays round), lit by sky SH
// plus the sun with two-lobe forward scattering: backlit spray is bright white-blue, front-lit spray is
// darker, glassier and more transparent (refs.md), fine mist scattering more than coarse drops. HDRP
// transparent, premultiplied alpha (Blend One OneMinusSrcAlpha — never additive, so dense spray occludes
// like water instead of blowing out), no depth write.
//
// Host contract: bind the same ComputeBuffer the compute shader writes as the material buffer "_Particles"
// (48000 x 48 bytes, struct layout below must match BowSplashParticles.compute exactly), set _OceanY to the
// mean-sea-level world y used by the compute kill and _OceanAmp to the same wave scale set on the compute
// (material default 0.30 m), and draw procedurally with no mesh:
//   Graphics.DrawProceduralNow(material, bounds, MeshTopology.Triangles, 48000 * 6);
// Six vertices per droplet (two triangles); the corner is derived from SV_VertexID. Bounds must cover the
// spray volume around the boat or frustum culling will drop the whole draw. Queue Transparent+12 puts the
// beads just after FineSpray (+11). Alpha fades in from 0.25..0.90 m (deck-walking through spray does not
// white out) and out over 18..35 m, culled past 35 m where a centimetre droplet is sub-pixel shimmer.
// Fog is WakeFoamPoint's affine vertex form (legacy MixFog then FL_HdrpFog; exactly one is live per mode),
// applied to the lit colour before premultiplying, as BowSheet ends.
Shader "FoilLab/BowSplashPoint"
{
    Properties
    {
        _Opacity ("Opacity", Range(0, 1)) = 0.85
        _BacklitGain ("Backlit gain", Range(0, 6)) = 2.6
        _FrontLit ("Front-lit level", Range(0, 1)) = 0.55
        _StretchTime ("Stretch exposure (s)", Range(0, 0.02)) = 0.006
        _MinPixels ("Min diameter (px)", Range(0.5, 4)) = 1.65
        _MistOpacity ("Mist puff opacity", Range(0, 0.6)) = 0.15
        _OceanY ("Ocean Y (world)", Float) = 0
        _OceanAmp ("Ocean amp (m)", Float) = 0.3
        _ClearGain ("Clear-bead share (0 = old white beads)", Range(0, 1)) = 1
        _GlintStrength ("Clear-bead sun glint", Range(0, 4)) = 1
        _GlintRoughness ("Clear-bead glint roughness", Range(0.02, 0.5)) = 0.08
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+12" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabBowSplashPoint"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex BowSplashVert
            #pragma fragment BowSplashFrag

            #include "Include/FoilLabHDRP.hlsl"

            // Must match BowSplashParticle in BowSplashParticles.compute byte for byte (48 bytes).
            struct BowSplashParticle
            {
                float4 posAge;   // xyz: world position, w: age s (< 0 or >= velLife.w = dead)
                float4 velLife;  // xyz: world velocity m/s, w: life s
                float4 misc;     // x: diameter m, y: brightness, z: seed, w: wind entrainment
            };
            StructuredBuffer<BowSplashParticle> _Particles;

            float _Opacity;
            float _BacklitGain;
            float _FrontLit;
            float _StretchTime;
            float _MinPixels;
            float _MistOpacity;
            float _OceanY;
            float _OceanAmp;
            float _ResolveSurfaceHits;
            float _ClearGain, _GlintStrength, _GlintRoughness;

            struct BowSplashVaryings
            {
                float4 positionCS : SV_Position;
                float2 corner : TEXCOORD0;      // quad corner in [-1,1]^2, x along velocity
                float4 shade : TEXCOORD1;       // x: alpha, y: brightness, z: broad forward scatter, w: seed
                float3 halfway : TEXCOORD2;     // sun/view halfway vector in screen-axis space, for the glint
                float mist : TEXCOORD3;         // 1 = fine bead, 0 = coarse drop, 2 = mist puff (compute brightness < 0)
                float3 fogA : TEXCOORD4;        // affine fog: fogged(colour) = colour * fogA + fogB
                float3 fogB : TEXCOORD5;
                nointerpolation float3 axA : TEXCOORD6;   // quad axes in world space: along velocity, across, toward camera
                nointerpolation float3 axB : TEXCOORD7;
                nointerpolation float3 axC : TEXCOORD8;
            };

            BowSplashVaryings BowSplashVert(uint vertexID : SV_VertexID)
            {
                BowSplashVaryings o = (BowSplashVaryings)0;
                BowSplashParticle p = _Particles[vertexID / 6u];

                // Two triangles, corners (-1,-1) (1,-1) (-1,1) / (-1,1) (1,-1) (1,1); Cull Off, so winding
                // does not matter and the corner alone drives the bead shape in the fragment stage.
                uint v = vertexID % 6u;
                float2 corner = float2((v == 1u || v == 4u || v == 5u) ? 1.0 : -1.0,
                                       (v == 2u || v == 3u || v == 5u) ? 1.0 : -1.0);
                o.corner = corner;

                float age = p.posAge.w;
                float life = p.velLife.w;
                float3 posWS = p.posAge.xyz;
                float3 vel = p.velLife.xyz;
                float4 clip = FL_WorldAbsToHClip(posWS);
                float3 toCam = posWS - _WorldSpaceCameraPos;
                float camDist = length(toCam);

                // Dead, unborn, expired, behind the camera, or past the 35 m cull (header): collapse
                // off-screen with zero alpha.
                if (age < 0.0 || age >= life || clip.w <= 0.05 || camDist >= 35.0)
                {
                    o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }

                float lifeFrac = saturate(age / max(life, 1e-4));
                // Mist (small end of the size band) swells as it disperses, after FineSpray's mist growth.
                // The bead band is 2..14 mm now, so the fine/coarse split sits at 6..12 mm. A puff is the
                // compute's mist class: a soft disc that swells to ~2.6x as it disperses.
                bool puff = p.misc.y < 0.0;
                float mist = puff ? 1.0 : 1.0 - smoothstep(0.006, 0.012, p.misc.x);
                float size = max(p.misc.x, 0.001) * (1.0 + (puff ? 0.75 : 0.3 * mist) * lifeFrac);
                o.mist = puff ? 2.0 : mist;

                // Projected diameter in pixels (FineSpray's bow-bead sizing), floored so distant droplets
                // still rasterise; coverage compensates the energy the floor would otherwise add.
                float pxPerMetre = 0.5 * _ScreenSize.y * abs(UNITY_MATRIX_P[1][1]) / clip.w;
                float diameterPx = size * pxPerMetre;
                float drawnPx = max(diameterPx, _MinPixels);
                float coverage = saturate(diameterPx / drawnPx);
                float acrossHalfPx = 0.5 * drawnPx;

                // Screen-space axis of travel from the projected velocity tangent (FineSpray's motion axis).
                // UNITY_MATRIX_VP is camera-relative; a direction vector is unaffected by that translation,
                // and the projection flip is already inside clip/tangent, so the axis is consistent as-is.
                // motion / clip.w is d(NDC)/dt, so motion * _ScreenSize / (2 * clip.w) is projected px/s.
                float4 tangent = mul(UNITY_MATRIX_VP, float4(vel, 0.0));
                float2 motion = tangent.xy - clip.xy * (tangent.w / clip.w);
                float2 motionPx = motion * _ScreenSize.xy * (0.5 / clip.w);
                float projSpeedPx = length(motionPx);
                float2 axis = projSpeedPx > 1e-4 ? motionPx / projSpeedPx : float2(1.0, 0.0);
                float2 perp = float2(-axis.y, axis.x);

                // Velocity stretch: the bead smears over _StretchTime of *projected* travel (a droplet
                // flying at the camera does not streak sideways), capped at 3:1 after FineSpray's bead
                // stretch so a fast droplet reads as a streak, not a line; mist barely stretches. Alpha
                // is divided by sqrt(stretch) below to conserve coverage.
                float alongHalfPx = min(0.5 * drawnPx + projSpeedPx * _StretchTime * (1.0 - 0.7 * mist),
                                        acrossHalfPx * 3.0);
                float stretch = alongHalfPx / max(acrossHalfPx, 1e-4);

                float2 offsetPx = axis * (corner.x * alongHalfPx) + perp * (corner.y * acrossHalfPx);
                clip.xy += offsetPx * (2.0 / _ScreenSize.xy) * clip.w;
                o.positionCS = clip;

                // Forward scattering: looking toward the sun through the spray is the bright case. Broad
                // lobe (cos^3) drives the backlit lift and front-lit dimming; the fragment derives the
                // tight cos^18 lobe as scatter^6.
                float3 ray = toCam / max(camDist, 1e-4);
                float3 sunDir = GetMainLight().direction;
                float scatter = pow(saturate(dot(ray, sunDir)), 3.0);

                float alpha = _Opacity * coverage * sqrt(coverage) / sqrt(stretch);
                alpha *= lerp(1.0, puff ? 0.5 : 0.82, mist);                    // mist is translucent, drops are solid
                alpha *= lerp(0.7, 1.0, scatter);                 // front-lit spray is more transparent
                alpha *= smoothstep(0.0, lerp(0.015, 0.05, mist), age); // fade in off the shoulder
                if (puff)   // thin haze that disperses over its whole life, not a bead that lands
                    alpha *= (_MistOpacity / max(0.5 * _Opacity, 1e-4)) * (1.0 - smoothstep(0.25, 1.0, lifeFrac));
                else
                    alpha *= 1.0 - smoothstep(0.72, 1.0, lifeFrac);   // life now ends at landing, fade late
                alpha *= smoothstep(0.25, 0.90, camDist);         // near fade: no white-out on deck
                alpha *= 1.0 - smoothstep(18.0, 35.0, camDist);   // distance fade into the 35 m cull
                if (vel.y < 0.0)
                {
                    // Soften into the sea against the same per-droplet kill level the compute uses
                    // (seed-spread inside the wave band), over a band that widens with wave scale.
                    float killY = _OceanY + (p.misc.z - 0.5) * 0.8 * _OceanAmp;
                    if (_ResolveSurfaceHits < 0.5) alpha *= smoothstep(0.0, max(0.02, 0.5 * size + 0.25 * _OceanAmp), posWS.y - killY);
                }

                // Glint frame: halfway vector expressed in the quad's screen axes plus view depth, as
                // FineSpray's beadLight, so the fragment sphere normal can dot against it directly.
                float3 halfway = sunDir - ray;
                halfway *= rsqrt(max(1e-5, dot(halfway, halfway)));
                float3 screenAxis = axis.x * UNITY_MATRIX_V[0].xyz + axis.y * UNITY_MATRIX_V[1].xyz;
                float3 screenAcross = -axis.y * UNITY_MATRIX_V[0].xyz + axis.x * UNITY_MATRIX_V[1].xyz;
                o.halfway = float3(dot(halfway, screenAxis), dot(halfway, screenAcross), dot(halfway, -ray));
                o.shade = float4(alpha, abs(p.misc.y), scatter, p.misc.z);
                o.axA = screenAxis; o.axB = screenAcross; o.axC = -ray;

                // Affine fog coefficients from the droplet centre (header): both fog forms are
                // colour * a + b, so the fragment pays one mad instead of the height-fog integral.
                float fogFactor = ComputeFogFactor(clip.z);
                o.fogB = FL_HdrpFog(MixFog(float3(0.0, 0.0, 0.0), fogFactor), posWS);
                o.fogA = FL_HdrpFog(MixFog(float3(1.0, 1.0, 1.0), fogFactor), posWS) - o.fogB;
                return o;
            }

            float4 BowSplashFrag(BowSplashVaryings i) : SV_Target
            {
                float r2 = dot(i.corner, i.corner);
                float2 grainUV = i.corner * 6.0 + i.shade.w * 173.0;
                float2 footprint = fwidth(grainUV);
                clip(1.0 - r2);
                float puff = step(1.5, i.mist);
                float mist = min(i.mist, 1.0);
                // Resolve small mist clusters up close, fading to their mean below pixel scale.
                float3 hashCell = frac(floor(grainUV).xyx * float3(0.1031, 0.1030, 0.0973));
                hashCell += dot(hashCell, hashCell.yzx + 33.33);
                float grain = frac((hashCell.x + hashCell.y) * hashCell.z);
                float resolved = 1.0 - smoothstep(0.35, 1.0, max(footprint.x, footprint.y));
                float rim = lerp(1.0 - smoothstep(0.6, 1.0, r2), (1.0 - r2) * (1.0 - r2), puff);
                rim *= lerp(1.0, 3.0 * grain * grain, puff * resolved);

                // Bead shading after FineSpray's bow beads: sky ambient brightening toward the rim, a sun
                // term dominated by forward scatter when backlit, and a tight specular glint on the
                // implied sphere. Front-lit (scatter ~ 0) the sky term drops to _FrontLit and the bead
                // reads dark and glassy; backlit the sun term lifts and tints white-blue, mist more
                // than coarse drops. Brightness (misc.y) is the compute's size-scaled per-bead variation.
                float3 n = float3(i.corner, sqrt(saturate(1.0 - r2)));
                float glint = pow(saturate(dot(n, i.halfway)), 24.0) * (1.0 - puff);
                Light sun = GetMainLight();
                float3 sky = SampleSH(float3(0.0, 1.0, 0.0));
                float broad = i.shade.z;
                float tight = pow(broad, 6.0); // cos^18 from the vertex cos^3
                float3 sunTint = sun.color * lerp(float3(1.0, 1.0, 1.0), float3(0.82, 0.92, 1.10), broad);
                float3 colour = sky * lerp(0.82, 1.32, sqrt(r2)) * lerp(_FrontLit, 1.0, saturate(broad * 1.4))
                              + sunTint * (0.32 + 0.22 * mist + _BacklitGain * (0.55 * broad + 0.9 * tight) * (1.0 + 0.5 * mist)
                                           + 2.5 * glint);
                colour *= i.shade.y;
                colour = colour * i.fogA + i.fogB; // fog before premultiply, as BowSheet ends

                float alpha = saturate(i.shade.x * lerp(0.79 + 0.21 * glint, 1.0, puff) * rim);

                // Clear water bead (not for mist puffs): a refracting sphere reads as a see-through lens, not a white dot.
                // Schlick F (F0 0.02) over a sky reflection along reflect(-V, N), a sharp GGX sun glint and a faint teal
                // in-scatter; alpha ~0.2 through the middle and rising toward the rim with the Fresnel term.
                float k = _ClearGain * (1.0 - puff);
                if (k > 0.0)
                {
                    float3 N = normalize(i.axA * n.x + i.axB * n.y + i.axC * n.z);
                    float3 V = i.axC;
                    float NdV = saturate(dot(N, V));
                    float F = 0.02 + 0.98 * pow(1.0 - NdV, 5.0);
                    float3 refl = SampleSH(reflect(-V, N));
                    float3 amb = SampleSH(float3(0.0, 1.0, 0.0));
                    float3 H = normalize(sun.direction + V);
                    float NdH = saturate(dot(N, H)), NdL = saturate(dot(N, sun.direction)), VdH = saturate(dot(V, H));
                    float ga = max(_GlintRoughness, 0.02); ga *= ga;
                    float ga2 = ga * ga;
                    float dd = NdH * NdH * (ga2 - 1.0) + 1.0;
                    float D = ga2 / (PI * dd * dd);
                    float Fh = 0.02 + 0.98 * pow(1.0 - VdH, 5.0);
                    float spec = min(D * Fh * 0.25 / max(NdV, 0.05), 8.0) * saturate(NdL * 4.0);
                    float3 teal = float3(0.02, 0.10, 0.09) * amb * 0.3;
                    float af = F + (1.0 - F) * 0.2;
                    float3 cc = (F * refl + sun.color * spec * _GlintStrength + (1.0 - F) * teal) / af;
                    cc = cc * i.fogA + i.fogB;
                    float baseA = saturate(i.shade.x * rim);
                    float alphaC = baseA * af;
                    return float4(lerp(colour * alpha, cc * alphaC, k), lerp(alpha, alphaC, k));
                }
                // Premultiplied: rgb already carries alpha, matching Blend One OneMinusSrcAlpha.
                return float4(colour * alpha, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
