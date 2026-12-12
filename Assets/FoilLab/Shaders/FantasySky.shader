// FantasySky.shader — materials.js skyMaterial for Unity: the fantasy sky dome (skyColor() from core.js SKY_GLSL, converted by build_fantasy_shaders.sh).
// A sphere that FantasyMapView centres on the camera; drawn at the far plane. Web frame (z mirrored), tone mapped like the maps' props.
Shader "FoilLab/FantasySky"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Background" }
        Pass
        {
            Name "FantasySky"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ FA_ULTRA
            #pragma multi_compile _ FA_STYLIZED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Generated/FantasySkyFS.hlsl"

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes IN)
            {
                Varyings o;
                o.dir = normalize(float3(IN.positionOS.x, IN.positionOS.y, -IN.positionOS.z));   // web frame
                float4 cs = TransformObjectToHClip(IN.positionOS);
                #if defined(UNITY_REVERSED_Z)
                    cs.z = cs.w * 1e-5;
                #else
                    cs.z = cs.w * 0.99999;
                #endif
                o.positionCS = cs;
                return o;
            }
            float4 Frag(Varyings IN) : SV_Target
            {
                float3 c = skyColor(normalize(IN.dir), 1.0);
                if (any(isnan(c)) || any(isinf(c))) c = 0;
                return float4(toneMapping(c), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
