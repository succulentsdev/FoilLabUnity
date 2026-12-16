// KelvinTrack.shader — rasterises one hull's sailed track (KelvinWakeView's ribbon) top-down into its tile of the track
// coordinate target. It writes smooth coordinates only (metres since the bow passed, metres to the side, the track's
// direction scaled by the source strength); the wake pattern itself is evaluated by the water (Include/FoilLabKelvin.hlsl).
// Vertex data is web-frame world space; clip space comes straight from the window (_FLKelvinRasterXf), no camera involved.
Shader "Hidden/FoilLab/KelvinTrack"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "FoilLabKelvinTrack"
            ZTest Always ZWrite Off Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            float4 _FLKelvinRasterXf;   // xy = web-frame xz of uv (0, 0), z = 1 / window size (m)

            struct Attributes { float3 positionOS : POSITION; float4 data : TEXCOORD0; };
            struct V2F { float4 positionCS : SV_POSITION; float4 data : TEXCOORD0; };

            V2F Vert(Attributes IN)
            {
                V2F o;
                float2 uv = (IN.positionOS.xz - _FLKelvinRasterXf.xy) * _FLKelvinRasterXf.z;
                float2 ndc = uv * 2.0 - 1.0;
                #if UNITY_UV_STARTS_AT_TOP
                    ndc.y = -ndc.y;   // rendering into a target: keep row 0 at uv.y = 0, as the water samples it
                #endif
                o.positionCS = float4(ndc, 0.5, 1.0);
                o.data = IN.data;
                return o;
            }

            float4 Frag(V2F i) : SV_Target { return i.data; }
            ENDHLSL
        }
    }
}
