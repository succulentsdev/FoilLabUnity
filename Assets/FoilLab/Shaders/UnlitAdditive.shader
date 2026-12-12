// UnlitAdditive.shader — an additive colour (material colour × alpha × the optional texture), double-sided, no depth
// write: R2akRace's gate beams, the menu fleet's halos, stars and ruler. Stands in for three's AdditiveBlending materials.
Shader "FoilLab/UnlitAdditive"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour (linear, alpha = strength)", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Mask (rgb × a; white = flat)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabUrp.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o; o.positionCS = TransformWorldToHClip(TransformObjectToWorld(positionOS)); o.uv = uv * _BaseMap_ST.xy + _BaseMap_ST.zw; return o;
            }
            float4 Frag(Varyings i) : SV_Target { float4 m = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv); return float4(_BaseColor.rgb * m.rgb, _BaseColor.a * m.a); }
            ENDHLSL
        }
    }
    Fallback Off
}
