// Underwater.shader — the camera below (or straddling) the surface: a quad on the camera's near plane (UnderwaterPass) fogs
// everything behind it with the same per-map water optics as WaterRealistic (absorption RGB / clarity + turbidity, deep
// tint), and draws the waterline where the surface crosses the lens. Two passes as two materials (HDRP draws one pass per
// LightMode): _Mode 0 multiplies the scene by the transmittance (Blend DstColor Zero), _Mode 1 adds the in-scattered light
// (Blend One One). The surface near the camera is a plane (uUW: height, slope x, slope z at uUWCam, Unity world), so a wave
// rolling over the lens splits the view along a tilted line. Rays that look up stop at that plane, so the underside of the
// surface (shaded by WaterRealistic's camera-under mode) is fogged only over the water actually in between.
Shader "FoilLab/Underwater"
{
    Properties
    {
        _ShallowColor ("Shallow tint", Color) = (0.12, 0.62, 0.58, 1)
        _DeepColor ("Deep tint", Color) = (0.008, 0.07, 0.115, 1)
        _AbsorbRGB ("Absorption RGB (per m at clarity 1)", Vector) = (1.6, 0.32, 0.2, 0)
        _Clarity ("Clarity (m)", Float) = 7
        _Turbidity ("Turbidity (per m)", Float) = 0.9
        _Mode ("0 multiply, 1 add", Float) = 0
        [HideInInspector] _SrcBlend ("", Float) = 2
        [HideInInspector] _DstBlend ("", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+400" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FoilLabUnderwater"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #define FL_NEED_SCENE
            #include "Include/FoilLabUrp.hlsl"

            float4 _ShallowColor, _DeepColor, _AbsorbRGB;
            float _Clarity, _Turbidity, _Mode;
            uniform float4 uUW;       // (surface height at uUWCam, dh/dx, dh/dz, on)
            uniform float4 uUWCam;    // (camera x, y, z, max fog distance), Unity world
            uniform float4 uUWFwd;    // camera forward, Unity world

            struct Attr { float3 positionOS : POSITION; };
            struct V2F { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; };

            V2F Vert(Attr v)
            {
                V2F o;
                o.posWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.posWS);
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float3 cam = uUWCam.xyz;
                float3 p = i.posWS;                                   // on the near plane
                float h = uUW.x + uUW.y * (p.x - cam.x) + uUW.z * (p.z - cam.z);
                float below = h - p.y;
                float edge = max(fwidth(below), 1e-5);
                float m = saturate(below / edge + 0.5) * uUW.w;       // 1 under the surface
                float wl = (1.0 - saturate(abs(below) / (2.5 * edge))) * uUW.w;

                float3 dir = normalize(p - cam);
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float raw = SampleSceneDepth(suv);
                float eye = LinearEyeDepth(raw, _ZBufferParams);
                float dist = min(eye / max(dot(dir, uUWFwd.xyz), 1e-3), uUWCam.w);
                // looking up: the water ends at the surface (its underside is drawn by WaterRealistic)
                float slopeUp = dir.y - uUW.y * dir.x - uUW.z * dir.z;
                if (slopeUp > 1e-4) dist = min(dist, max(below, 0.0) / slopeUp);

                float3 ext = _AbsorbRGB.rgb / max(_Clarity, 0.1) + max(_Turbidity, 0.0);
                float3 T = exp(-ext * dist);

                if (_Mode < 0.5)
                {   // multiply: transmittance under water, a dark meniscus on the waterline, untouched above
                    float3 t = lerp(1.0.xxx, T, m);
                    return float4(t * (1.0 - 0.55 * wl), 1.0);
                }
                Light L = GetMainLight();
                float3 amb = SampleSH(float3(0, 1, 0));
                float depthDim = exp(-0.08 * max(below, 0.0));        // darker the deeper the camera
                float3 lit = lerp(_ShallowColor.rgb, _DeepColor.rgb, 0.7) * (amb + L.color * saturate(L.direction.y) * 0.3) * depthDim;
                if (!FL_IsPhysical()) lit = saturate(lit);
                return float4(lit * (1.0 - T) * m, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
