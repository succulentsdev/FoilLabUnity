// Minimal stand-ins for the Unity SRP/HDRP HLSL macros our include files use. Offline checking only (never shipped).
#ifndef OFFLINE_UNITY_STUBS
#define OFFLINE_UNITY_STUBS
#define real float
#define real2 float2
#define real3 float3
#define real4 float4
#define half float
#define half2 float2
#define half3 float3
#define half4 float4
#define PI 3.14159265358979
#define TWO_PI 6.28318530717959
#define HALF_PI 1.57079632679490
#define INV_PI 0.31830988618379
#define FLT_EPS 1.192092896e-07
#define FLT_MIN 1.175494351e-38
#define FLT_MAX 3.402823466e+38
#define TEXTURE2D(n) Texture2D n
#define TEXTURE2D_FLOAT(n) Texture2D<float4> n  // HDRP: precision qualifier only, still float4
#define TEXTURE2D_ARRAY(n) Texture2DArray n
#define TEXTURE3D(n) Texture3D n
#define TEXTURECUBE(n) TextureCube n
#define RW_TEXTURE2D(t,n) RWTexture2D<t> n
#define SAMPLER(n) SamplerState n
#define SAMPLER_CMP(n) SamplerComparisonState n
#define SAMPLE_TEXTURE2D(t,s,uv) t.Sample(s, uv)
#define SAMPLE_TEXTURE2D_LOD(t,s,uv,l) t.SampleLevel(s, uv, l)
#define SAMPLE_TEXTURE2D_GRAD(t,s,uv,dx,dy) t.SampleGrad(s, uv, dx, dy)
#define SAMPLE_TEXTURE2D_BIAS(t,s,uv,b) t.SampleBias(s, uv, b)
#define SAMPLE_TEXTURE2D_ARRAY(t,s,uv,i) t.Sample(s, float3(uv, i))
#define SAMPLE_TEXTURE2D_ARRAY_LOD(t,s,uv,i,l) t.SampleLevel(s, float3(uv, i), l)
#define SAMPLE_TEXTURE3D(t,s,uv) t.Sample(s, uv)
#define SAMPLE_TEXTURE3D_LOD(t,s,uv,l) t.SampleLevel(s, uv, l)
#define SAMPLE_TEXTURECUBE_LOD(t,s,uv,l) t.SampleLevel(s, uv, l)
#define LOAD_TEXTURE2D(t,p) t.Load(int3(p, 0))
#define LOAD_TEXTURE2D_LOD(t,p,l) t.Load(int3(p, l))
#define UNITY_BRANCH [branch]
#define UNITY_FLATTEN [flatten]
#define UNITY_UNROLL [unroll]
#define UNITY_LOOP [loop]
#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END }
#define UNITY_INITIALIZE_OUTPUT(t,v) v = (t)0
float Sq(float x) { return x * x; }
float Pow4(float x) { return x * x * x * x; }
#endif
