// UnlitTexture.shader — a flat texture (sRGB, × colour), faded by camera distance into a fog colour: the menu's world
// chart (worldMap.js's MeshBasicMaterial chart planes under THREE.Fog). Opaque, no lighting, no tone mapping.
Shader "FoilLab/UnlitTexture"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour (linear)", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Texture (sRGB)", 2D) = "white" {}
        _FadeColor ("Fog colour (linear)", Color) = (0, 0, 0, 1)
        _Fade ("Fog near, far (m)", Vector) = (1000000, 2000000, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabUrp.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _FadeColor, _Fade;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            Varyings Vert(Attributes IN)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(IN.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = IN.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                float f = saturate((distance(i.positionWS, _WorldSpaceCameraPos) - _Fade.x) / max(_Fade.y - _Fade.x, 1e-3));
                return float4(lerp(c, _FadeColor.rgb, f), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
