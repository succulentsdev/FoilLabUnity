// FoilLabMotionVectors.hlsl - the body of a "MotionVectors" pass for the hand-written forward shaders, so TAA / motion blur
// see moving objects (boat, sails, foil) instead of camera-only vectors. Rigid object motion only: unity_MatrixPreviousM
// is the previous model matrix, a vertex displacement (sail billow) is treated as static between frames.
// Usage: include after FoilLabHDRP.hlsl, vertex stage fills FL_MVVaryings via FL_MVVertex(positionOS), fragment is FL_MVFrag.
#ifndef FOILLAB_MOTIONVECTORS_INCLUDED
#define FOILLAB_MOTIONVECTORS_INCLUDED

struct FL_MVVaryings { float4 positionCS : SV_POSITION; float4 curCS : TEXCOORD0; float4 prevCS : TEXCOORD1; };

FL_MVVaryings FL_MVVertex(float3 positionOS)
{
    FL_MVVaryings o;
    float3 curRWS = mul(GetObjectToWorldMatrix(), float4(positionOS, 1.0)).xyz;
    float3 prevRWS = mul(GetPrevObjectToWorldMatrix(), float4(positionOS, 1.0)).xyz;
    o.positionCS = mul(UNITY_MATRIX_VP, float4(curRWS, 1.0));
    o.curCS = mul(UNITY_MATRIX_UNJITTERED_VP, float4(curRWS, 1.0));
    o.prevCS = mul(UNITY_MATRIX_PREV_VP, float4(prevRWS, 1.0));
    return o;
}

/// As FL_MVVertex for a vertex the shader itself moved: its object-space position this frame and last.
FL_MVVaryings FL_MVVertexMoved(float3 positionOS, float3 previousOS)
{
    FL_MVVaryings o;
    float3 curRWS = mul(GetObjectToWorldMatrix(), float4(positionOS, 1.0)).xyz;
    float3 prevRWS = mul(GetPrevObjectToWorldMatrix(), float4(previousOS, 1.0)).xyz;
    o.positionCS = mul(UNITY_MATRIX_VP, float4(curRWS, 1.0));
    o.curCS = mul(UNITY_MATRIX_UNJITTERED_VP, float4(curRWS, 1.0));
    o.prevCS = mul(UNITY_MATRIX_PREV_VP, float4(prevRWS, 1.0));
    return o;
}

float4 FL_MVEncode(FL_MVVaryings i)
{
    float2 mv = i.curCS.xy / i.curCS.w - i.prevCS.xy / i.prevCS.w;   // clip space; the buffer stores NDC 0..1, i.e. half
    float4 outMV = float4(mv * 0.5, 0.0, 0.0);
    if (unity_MotionVectorsParams.y == 0.0) outMV = float4(2.0, 0.0, 0.0, 0.0);   // renderer opted out of motion
    return outMV;
}
#endif
