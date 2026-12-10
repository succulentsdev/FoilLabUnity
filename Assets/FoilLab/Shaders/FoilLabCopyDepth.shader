// FoilLabCopyDepth.shader — FoilLabCustomPasses' scene-depth copy: HDRP's camera depth buffer (after the opaques and the
// sky) into a plain full-size RFloat texture, _FlSceneDepth, that the water and godrays sample with 0..1 screen uvs, as
// they sampled URP's _CameraDepthTexture. Raw device depth (reversed-Z where the platform uses it), point-sampled.
Shader "Hidden/FoilLab/CopyDepth"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        ZWrite Off ZTest Always Blend Off Cull Off
        Pass
        {
            Name "FoilLabCopyDepth"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabHDRP.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X_FLOAT(_FlDepthSrc);

            float Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return LOAD_TEXTURE2D_X(_FlDepthSrc, uint2(i.positionCS.xy)).r;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
