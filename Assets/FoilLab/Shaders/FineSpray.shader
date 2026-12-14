// FineSpray.shader — wake.js's fine foil spray (FINE_VS / FINE_FS, converted by unity/tools/glsl2hlsl.py): ballistic
// droplets with drag, soft round sprites lit by the sun or moon with forward scattering. three draws THREE.Points;
// URP has no point size, so FineSprayView gives each droplet four vertices (corner in TEXCOORD2) and this wrapper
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

                // web frame: position (birth point), aVel (m/s), aP = (birth time, life, size m, brightness), corner ±1
                struct FL_FineAttributes { float3 positionOS : POSITION; float3 aVel : TEXCOORD0; float4 aP : TEXCOORD1; float2 corner : TEXCOORD2; };

                FL_FINE_V2F FL_FineVert(FL_FineAttributes IN, out float2 corner : TEXCOORD7)
                {
                    FL_ProjNoFlip = UNITY_MATRIX_P;
                    FL_ProjNoFlip[1] *= _ProjectionParams.x;   // row 1 is clip y
                    position = IN.positionOS;
                    aVel = IN.aVel; aP = IN.aP;
                    fine_vs_main();
                    // Bow beads have a launch height relative to their own crest.
                    // Use elapsed flight time rather than clipping at world y=0.
                    if (aP.w < 0 && _glPointSize > 0)
                    {
                        float age = uTime-aP.x;
                        float pixels = aP.z * 0.5 * _ScreenSize.y * abs(UNITY_MATRIX_P[1][1]) / max(0.05, _glPosition.w);
                        _glPointSize = clamp(pixels, 1.45, 12.0);
                        float coverage = saturate(pixels / _glPointSize);
                        vAlpha = smoothstep(0, 0.012, age) * (1-smoothstep(0.62,1,age/aP.y)) * coverage * coverage;
                        float3 originWS = float3(position.x, position.y, -position.z);
                        float3 ray = normalize(originWS - _WorldSpaceCameraPos);
                        vBright *= lerp(0.45, 1.0, FL_MainLightShadow(originWS));
                        vScatter = pow(saturate(dot(ray, GetMainLight().direction)), 6);
                    }
                    _glPosition.y *= _ProjectionParams.x;
                    // a gl_PointSize-pixel square round the point: ±ps/2 px = ±ps / screen in NDC
                    _glPosition.xy += IN.corner * (_glPointSize / _ScreenSize.xy) * _glPosition.w;
                    FL_FINE_V2F o = (FL_FINE_V2F)0;
                    FL_FINE_Pack(o);
                    o.positionCS = _glPosition;
                    corner = IN.corner;
                    return o;
                }
            #else
                #include "Generated/FineFS.hlsl"

                float4 FL_FineFrag(FL_FINE_V2F i, float2 corner : TEXCOORD7) : SV_Target
                {
                    FL_FINE_Unpack(i);
                    _glFragCoord = i.positionCS;
                    _glPointCoord = corner * 0.5 + 0.5;
                    if (vBright < 0)
                    {
                        float r2 = dot(corner,corner);
                        clip(1-r2);
                        Light sun = GetMainLight();
                        float3 ambient = SampleSH(float3(0,1,0));
                        float3 c = ambient * 1.1 + sun.color * (0.42 + 1.1*vScatter + 1.85*exp(-7*r2));
                        return float4(c * (-vBright), saturate(vAlpha * (1-smoothstep(0.035,1,r2))));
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
