// FineSpray.shader — wake.js's fine foil spray (FINE_VS / FINE_FS, converted by unity/tools/glsl2hlsl.py): ballistic
// droplets with drag, soft round sprites lit by the sun or moon with forward scattering. three draws THREE.Points;
// FineSprayView gives each droplet four vertices. This wrapper derives the quad corner from the vertex ID and
// expands the point into a quad of gl_PointSize pixels, with gl_PointCoord from the corner.
// The converted code sizes points with projectionMatrix[1][1]; Unity flips that matrix when it renders into a texture
// (_ProjectionParams.x = -1), so the code runs with the flip taken out and the clip position gets it back after.
// three: transparent, NormalBlending, no depth write, renderOrder 11.
Shader "FoilLab/FineSpray"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+11" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabFineSpray"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Stencil { WriteMask 2 Ref 2 Comp Always Pass Replace }   // HDRP ExcludeFromTUAndAA: no TAA history, so no ghost trails
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FL_FineVert
            #pragma fragment FL_FineFrag

            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Generated/FineVaryings.hlsl"

            #if defined(SHADER_STAGE_VERTEX)
                static float4x4 FL_ProjNoFlip;
                #undef projectionMatrix
                #define projectionMatrix FL_ProjNoFlip
                #include "Generated/FineVS.hlsl"

                TEXTURE2D(_FLLocalState); SAMPLER(sampler_FLLocalState);
                float4 _FLLocalGrid;
                Texture2D<float2> _FLFlightMap;
                float _FLFlightOn;

                // Web frame: birth point, launch velocity (m/s) and base sea height, particle parameters, wind x/z.
                struct FL_FineAttributes { float3 positionOS : POSITION; float4 aVel : TEXCOORD0; float4 aP : TEXCOORD1; float2 wind : TEXCOORD2; };

                FL_FINE_V2F FL_FineVert(FL_FineAttributes IN, uint vertexID : SV_VertexID, out float2 corner : TEXCOORD7, out float4 beadLight : TEXCOORD8)
                {
                    FL_ProjNoFlip = UNITY_MATRIX_P;
                    FL_ProjNoFlip[1] *= _ProjectionParams.x;   // row 1 is clip y
                    position = IN.positionOS;
                    aVel = IN.aVel.xyz; aP = IN.aP;
                    float age = uTime - aP.x;
                    uint quad = vertexID & 3u;
                    corner = float2(quad == 1u || quad == 2u ? 1.0 : -1.0, quad >= 2u ? 1.0 : -1.0);
                    float2 offset = corner;
                    beadLight = 0;
                    // Bow beads have a launch height relative to their own crest.
                    // Use elapsed flight time rather than clipping at world y=0.
                    if (aP.w < 0 && age >= 0 && age <= aP.y)
                    {
                        float e = exp(-uDrag * age);
                        float k = (1.0 - e) / uDrag;
                        float3 p = position + aVel * k;
                        p.y += (uGrav / uDrag) * (k - age);
                        p.xz += IN.wind * (age - k);
                        float3 v = aVel * e + float3(IN.wind.x * (1-e), -uGrav * k, IN.wind.y * (1-e));
                        float4x4 worldToClip = mul(projectionMatrix, viewMatrix);
                        _glPosition = mul(worldToClip, float4(p, 1.0));
                        float life = saturate(age / aP.y);
                        float mist = 1 - smoothstep(0.18, 0.40, -aP.w);
                        float pixels = aP.z * (1 + 0.6 * life * mist) * 0.5 * _ScreenSize.y
                                     * abs(UNITY_MATRIX_P[1][1]) / max(0.05, _glPosition.w);
                        _glPointSize = clamp(pixels, 1.65, 9.0);   // 20 px beads read as confetti ovals close to the lens
                        float coverage = saturate(pixels / _glPointSize);
                        vAlpha = smoothstep(0, lerp(0.009, 0.032, mist), age)
                               * (1-smoothstep(0.55,1,life)) * coverage * coverage;
                        // The projected flight tangent gives fast droplets a short streak in the viewer's plane.
                        float4 tangent = mul(worldToClip, float4(v, 0.0));
                        float2 motion = (tangent.xy - _glPosition.xy * tangent.w / max(0.05, _glPosition.w))
                                      * float2(1.0, _ProjectionParams.x) * _ScreenSize.xy;
                        float2 axis = normalize(motion + float2(0.001, 0.0));
                        float stretch = 1 + (1-mist) * 2.6 * smoothstep(0.5, 4.0, length(v));
                        offset = axis * (corner.x * stretch) + float2(-axis.y, axis.x) * corner.y;
                        vAlpha /= sqrt(stretch);
                        [branch] if (IN.aVel.w > -1e5 && age > 0.065 && v.y < 0.4)
                        {
                            float surface = IN.aVel.w;
                            [branch] if (_FLLocalGrid.z > 0.0)
                            {
                                float2 uv = (p.xz - _FLLocalGrid.xy) / _FLLocalGrid.z;
                                float2 edge = min(uv, 1.0 - uv);
                                float fade = smoothstep(0.0, 0.15, min(edge.x, edge.y));
                                [branch] if (fade > 0.0)
                                    surface += fade * SAMPLE_TEXTURE2D_LOD(_FLLocalState, sampler_FLLocalState, uv, 0.0).r;
                            }
                            vAlpha *= smoothstep(0.0, max(0.012, 0.5 * aP.z), p.y - surface);
                        }
                        // Four vertices per slot. A returning bead stays retired even
                        // if the next trough exposes its former ballistic trajectory.
                        [branch] if (_FLFlightOn > 0.5)
                        {
                            uint slot = vertexID >> 2;
                            float2 hit = _FLFlightMap.Load(int3(slot & 127, slot >> 7, 0));
                            if (hit.x == aP.x && hit.y > 0.5) vAlpha = 0;
                        }
                        float3 beadWS = float3(p.x, p.y, -p.z);
                        float3 ray = normalize(beadWS - _WorldSpaceCameraPos);
                        float3 sun = GetMainLight().direction;
                        vScatter = pow(saturate(dot(ray, sun)), 5);
                        float3 halfway = sun - ray;
                        halfway *= rsqrt(max(1e-5, dot(halfway, halfway)));
                        float3 screenAxis = axis.x * UNITY_MATRIX_V[0].xyz + axis.y * UNITY_MATRIX_V[1].xyz;
                        float3 screenAcross = -axis.y * UNITY_MATRIX_V[0].xyz + axis.x * UNITY_MATRIX_V[1].xyz;
                        beadLight = float4(dot(halfway, screenAxis), dot(halfway, screenAcross),
                                           dot(halfway, -ray), FL_MainLightShadow(beadWS));
                        vBright = aP.w;
                        vAlpha *= step(0.05, _glPosition.w);
                    }
                    else fine_vs_main();
                    _glPosition.y *= _ProjectionParams.x;
                    // a gl_PointSize-pixel square round the point: ±ps/2 px = ±ps / screen in NDC
                    _glPosition.xy += offset * (_glPointSize / _ScreenSize.xy) * _glPosition.w;
                    FL_FINE_V2F o = (FL_FINE_V2F)0;
                    FL_FINE_Pack(o);
                    o.positionCS = _glPosition;
                    return o;
                }
            #else
                #include "Generated/FineFS.hlsl"

                float4 FL_FineFrag(FL_FINE_V2F i, float2 corner : TEXCOORD7, float4 beadLight : TEXCOORD8) : SV_Target
                {
                    FL_FINE_Unpack(i);
                    _glFragCoord = i.positionCS;
                    _glPointCoord = corner * 0.5 + 0.5;
                    if (vBright < 0)
                    {
                        float r2 = dot(corner,corner);
                        clip(1-r2);
                        Light sun = GetMainLight();
                        float bead = smoothstep(0.18, 0.4, -vBright);
                        float rim = 1-smoothstep(0.10, 1, r2);
                        float3 n = float3(corner, sqrt(saturate(1-r2)));
                        float glint = pow(saturate(dot(n, beadLight.xyz)), 24) * bead;
                        float3 sky = SampleSH(float3(0,1,0));
                        float3 c = sky * lerp(0.82, 1.32, sqrt(r2))
                                 + sun.color * beadLight.w
                                 * (0.06 + lerp(1.0, 0.47, bead) * vScatter + 1.9 * glint);
                        float opacity = lerp((0.19 + 0.12 * vScatter) * rim * rim,
                                             (0.55 + 0.27 * glint) * rim, bead);
                        return float4(c, saturate(vAlpha * opacity));
                    }
                    fine_fs_main();
                    float mistWeight = 1.0-smoothstep(0.60,0.90,vBright);
                    _glFragColor.a *= lerp(0.88,0.48,mistWeight)*(1.0-smoothstep(0.42,1.0,dot(corner,corner)));
                    _glFragColor.rgb *= 1.0+0.26*mistWeight*vScatter;
                    return _glFragColor;
                }
            #endif
            ENDHLSL
        }
    }
    Fallback Off
}
