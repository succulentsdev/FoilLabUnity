// UnlitAdditive.shader — a flat additive colour (material colour × alpha), double-sided, no depth write: R2akRace's gate
// beams. Stands in for the URP build's transparent-additive Universal Render Pipeline/Unlit material.
Shader "FoilLab/UnlitAdditive"
{
    Properties { [MainColor] _BaseColor ("Colour (linear, alpha = strength)", Color) = (1, 1, 1, 1) }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend SrcAlpha One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabHDRP.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END
            float4 Vert(float3 positionOS : POSITION) : SV_POSITION { return TransformWorldToHClip(TransformObjectToWorld(positionOS)); }
            float4 Frag() : SV_Target { return _BaseColor; }
            ENDHLSL
        }
    }
    Fallback Off
}
