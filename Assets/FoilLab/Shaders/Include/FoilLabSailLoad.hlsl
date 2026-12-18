// FoilLabSailLoad.hlsl - wind load on a fabric sail, on the GPU: loaded camber and twist, pillowing between the battens, a slow
// structural pulse and a faster leech / luff ripple, all as one height field h(u, v) in metres toward the lee side
// (u = chord fraction, 0 luff to 1 leech; v = height fraction, 0 foot to 1 head: the class bake's sail uv).
// The vertex stage moves the cloth by it; the lit pass feeds the same field to its relief normal, so the lighting follows the shape.
// Every amplitude arrives already scaled by SailLoadDriver (per renderer, MaterialPropertyBlock); with nothing set the mode is 0 and
// the shader does nothing, which is every other BoatLit surface.
#ifndef FOILLAB_SAILLOAD_INCLUDED
#define FOILLAB_SAILLOAD_INCLUDED

#define FL_SL_COLS 9
#define FL_SL_ROWS 13

float4 _FlSL_A;   // mode (0 off, 1 mesh sail, 2 control-grid sail, 3 hem of a mesh sail, 4 hem of a grid sail), face sign, lee sign -1..1, slack (m)
float4 _FlSL_B;   // camber (m), draft power, twist (m), pillow (m)
float4 _FlSL_C;   // phases (rad): pulse, slow, ripple A, ripple B
float4 _FlSL_Cp;  // the same phases a frame ago (motion vectors)
float4 _FlSL_D;   // pulse (m), ripple (m), luff flutter (m), luff bubble (m)
float4 _FlSL_E;   // batten count, foot band (0 = free foot), leech power, micro relief (m)
float4 _FlSL_F;   // clew pin radius (uv, 0 = none), ripple share on the luff 0..1
float4 _FlSLGrid[FL_SL_COLS * FL_SL_ROWS];   // grid sails: the rig's surface points, row major from the foot, luff to leech

float FL_SLHeight(float2 uv, float4 ph)
{
    float u = saturate(uv.x), v = saturate(uv.y);
    float nb = _FlSL_E.x;
    float panel = nb > 0.5 ? 0.5 + 0.5 * cos(6.2831853 * v * nb) : 0.0;   // 0 on a batten, 1 mid panel (BoatLit draws the pockets at frac(v * nb) = 0.5)
    float soft = nb > 0.5 ? panel : 1.0;
    float foot = _FlSL_E.y > 0.0 ? smoothstep(0.0, _FlSL_E.y, v) : 1.0;
    float clew = _FlSL_F.x > 0.0 ? smoothstep(0.0, _FlSL_F.x, length(float2(1.0 - u, v))) : 1.0;
    float pin = smoothstep(0.0, 0.14, u) * foot * smoothstep(0.0, 0.06, 1.0 - v) * clew;
    float belly = sin(3.14159265 * pow(max(u, 1e-4), _FlSL_B.y));
    float span = 0.45 + 0.55 * sin(3.14159265 * pow(v, 0.8));
    float pu = saturate(4.0 * u * (1.0 - u)); pu *= 2.0 - pu;
    float leech = pow(u, _FlSL_E.z) * (0.35 + 0.65 * v);
    float luffM = smoothstep(0.02, 0.12, u) * (1.0 - smoothstep(0.14, 0.5, u));
    float slow = 0.6 + 0.4 * sin(ph.y + 4.1 * v);

    float h = _FlSL_B.x * belly * span;                                          // loaded camber
    h += _FlSL_B.z * u * sqrt(u) * smoothstep(0.25, 1.0, v);                      // the upper leech twists off
    h += _FlSL_B.w * panel * pu;                                                  // cloth pillows between the battens
    h += _FlSL_D.x * belly * (0.35 + 0.65 * soft) * sin(ph.x - 7.5 * u + 2.2 * v) * slow;   // panel breathing, luff to leech
    float rk = _FlSL_F.z > 0.0 ? _FlSL_F.z : 1.0;   // ripple wavenumber scale (main 1; the jib's flaps are fewer and bigger)
    float rip = 0.65 * sin(ph.z - 21.0 * rk * u + 6.0 * rk * v) + 0.35 * sin(ph.w - 33.0 * rk * u - 9.0 * rk * v + 1.3);
    h += _FlSL_D.y * (leech + _FlSL_F.y * luffM) * (0.5 + 0.5 * soft) * rip;      // leech ripple (and the luff's, when it lifts)
    h += _FlSL_D.z * luffM * sin(ph.z - 15.0 * u + 8.0 * v) * slow;          // luffing: the forward panel shakes ...
    h -= _FlSL_D.w * luffM * (0.5 + 0.5 * sin(3.14159265 * v));                   // ... and backwinds into a bubble
    if (_FlSL_A.w > 0.0)
    {   // calm: the cloth hangs baggy and wrinkles slowly (SailShake.Baggy)
        float sag = sin(3.14159265 * pow(max(u, 1e-4), 0.8)) * (0.10 + 0.04 * sin(ph.y + 3.0 * v)) * sin(3.14159265 * v * 0.9 + 0.15);
        float wr = 0.035 * sin(v * 9.0 + u * 7.0 + ph.y) * sin(u * 4.0 - v * 5.0 - ph.y);
        h += _FlSL_A.w * (sag + wr * (0.4 + u));
    }
    return h * pin;
}

float3 FL_SLCatmull(float3 p0, float3 p1, float3 p2, float3 p3, float t)
{
    float t2 = t * t, t3 = t2 * t;
    return 0.5 * (2.0 * p1 + (p2 - p0) * t + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2 + (3.0 * p1 - p0 - 3.0 * p2 + p3) * t3);
}

float3 FL_SLGridRow(int r, float x)
{
    int c1 = clamp((int)floor(x), 0, FL_SL_COLS - 2), b = r * FL_SL_COLS;
    return FL_SLCatmull(_FlSLGrid[b + max(c1 - 1, 0)].xyz, _FlSLGrid[b + c1].xyz, _FlSLGrid[b + c1 + 1].xyz, _FlSLGrid[b + min(c1 + 2, FL_SL_COLS - 1)].xyz, x - c1);
}

float3 FL_SLGridPoint(float2 uv)
{
    float x = saturate(uv.x) * (FL_SL_COLS - 1), y = saturate(uv.y) * (FL_SL_ROWS - 1);
    int r1 = clamp((int)floor(y), 0, FL_SL_ROWS - 2);
    return FL_SLCatmull(FL_SLGridRow(max(r1 - 1, 0), x), FL_SLGridRow(r1, x), FL_SLGridRow(r1 + 1, x), FL_SLGridRow(min(r1 + 2, FL_SL_ROWS - 1), x), y - r1);
}

/// The vertex stage of every pass: aux is TEXCOORD1 (hems only: the sail's normal, or the tube offset and the edge direction in uv).
void FL_SailLoadVertexAt(float2 uv, float4 aux, float4 phases, inout float3 positionOS, inout float3 normalOS)
{
    float mode = _FlSL_A.x;
    if (mode < 0.5) return;
    float h = FL_SLHeight(uv, phases) * _FlSL_A.z;
    if (mode < 1.5) { positionOS += normalOS * (_FlSL_A.y * h / max(length(normalOS), 1e-6)); return; }
    if (mode > 2.5 && mode < 3.5) { positionOS += aux.xyz * h; return; }
    // the surface through the rig's points, its tangents by differences (the chord closes to nothing at the head: take them just below)
    float vt = min(uv.y, 0.97), e = 0.012;
    float ua = max(uv.x - e, 0.0), ub = min(uv.x + e, 1.0), va = max(vt - e, 0.0), vb = min(vt + e, 1.0);
    float3 Tf = (FL_SLGridPoint(float2(ub, vt)) - FL_SLGridPoint(float2(ua, vt))) / (ub - ua);
    float3 Tv = (FL_SLGridPoint(float2(uv.x, vb)) - FL_SLGridPoint(float2(uv.x, va))) / (vb - va);
    float3 N = cross(Tf, Tv); float nl = length(N); N = nl > 1e-9 ? N / nl : float3(0.0, 0.0, 1.0);
    float3 P = FL_SLGridPoint(uv) + N * h;
    if (mode < 2.5) { positionOS = P; normalOS = N * _FlSL_A.y; return; }
    float3 T = Tf * aux.z + Tv * aux.w; float tl = length(T); T = tl > 1e-9 ? T / tl : float3(0.0, 1.0, 0.0);
    float3 Nn = N - T * dot(N, T); Nn /= max(length(Nn), 1e-6);
    float3 d = aux.x * Nn + aux.y * cross(T, Nn);
    positionOS = P + d; normalOS = d / max(length(d), 1e-9);
}

void FL_SailLoadVertex(float2 uv, float4 aux, inout float3 positionOS, inout float3 normalOS) { FL_SailLoadVertexAt(uv, aux, _FlSL_C, positionOS, normalOS); }

/// Where the same vertex was a frame ago, as far as the flutter goes (the rig's own shape is taken as this frame's).
float3 FL_SailLoadPrevious(float2 uv, float4 aux, float3 positionOS, float3 normalOS) { FL_SailLoadVertexAt(uv, aux, _FlSL_Cp, positionOS, normalOS); return positionOS; }

#ifdef FL_SAILLOAD_FRAGMENT
/// Relief (m) along the shading normal for the lit pass's bump: the load field, plus a fine travelling shimmer that only the normal carries.
float FL_SailLoadRelief(float2 uv, bool front)
{
    float mode = _FlSL_A.x;
    if (mode < 0.5 || mode > 2.5) return 0.0;
    float a = uv.x * 140.0 - uv.y * 37.0, b = uv.y * 90.0 + uv.x * 55.0;
    float fade = 1.0 - smoothstep(0.6, 1.6, max(fwidth(a), fwidth(b)));   // gone before it can alias
    float micro = _FlSL_E.w * fade * smoothstep(0.0, 0.1, uv.x) * sin(_FlSL_C.w - a + 2.0 * sin(b * 0.31)) * sin(_FlSL_C.z + b);
    // a grid sail's vertex normal already carries the rig's shape; a mesh sail's is its rest normal. Either way the load field is added here.
    return (FL_SLHeight(uv, _FlSL_C) * _FlSL_A.z + micro) * _FlSL_A.y * (front ? 1.0 : -1.0);
}
#endif
#endif
