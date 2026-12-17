// FoilLabKelvin.hlsl — the slow boat's wake, evaluated per water pixel from KelvinWakeView's track coordinates.
// A displacement hull below about Froude 0.35 (a beach cat up to ~4 kt) makes no white water; its wake is
//   1. wavelets: the Kelvin pattern, fine diverging ripples feathering back inside the 19.5 degree lines from the bow and the
//      stern of every hull (wavelength set by speed alone: 2 pi U^2 / g and shorter), crossing between a catamaran's hulls;
//   2. the lane: the strip each hull has just stirred, where the ambient ripples are calmed and the surface slowly boils;
//   3. flecks: a little churn at the transom and rudder, then single bubbles and foam specks strung along the lane.
// The pattern is the stationary-phase Kelvin solution in track coordinates (X metres back along the sailed path, y to the
// side): with r = |y| / X and t = tan(theta) of the wave's heading, t = (1 +- sqrt(1 - 8 r^2)) / (4 r) (+ diverging,
// - transverse), phase = k0 X (1 + t^2)^1.5 / (1 + 2 t^2), wavenumber k0 (1 + t^2), k0 = g / U^2.
#ifndef FOILLAB_KELVIN_INCLUDED
#define FOILLAB_KELVIN_INCLUDED

#include "FoilLabWakeLayers.hlsl"

#define FLK_HULLS 3

TEXTURE2D(_FLKelvinTex); SAMPLER(sampler_FLKelvinTex);
float4 _FLKelvinXf;                // xy: web-frame xz of the window's corner, z: 1 / window size, w: tiles in the target (0 = off)
float4 _FLKelvinHull[FLK_HULLS];   // x: speed m/s, y: wet length m, z: half beam m, w: 1 while the hull has a track
float4 _FLKelvinRudder[FLK_HULLS]; // x: blade's distance behind the stern m, y: 0..1 strength, w: 1 when the hull's rudder is in the water
float4 _FLKelvinLook;            // x: wavelet slope, y: lane calming, z: fleck density, w: wavelet life s
float4 _FLKelvinLook2;             // x: transverse share, y: cutoff wavenumber rad/m, z: body contrast, w: stern churn
float4 _FLKelvinLook3;             // x: 0..1 how much of the wave-equation wake's foam and bubbles a slow hull keeps

// 0 while every hull is below the speed where its wake starts to break (about Froude 0.34), 1 from Froude 0.5: the
// wave-equation wake's foam and bubble layers are white water, which a slow displacement hull does not make.
float FL_KelvinWhiteWater()
{
    if (FL_PhysicalWake()) return 1.0;   // the spectral field makes the white water at every speed
    if (_FLKelvinXf.w < 0.5) return 1.0;
    float fr = 0.0; bool any = false;
    for (int h = 0; h < FLK_HULLS; h++)
    {
        float4 hull = _FLKelvinHull[h];
        if (hull.w < 0.5) continue;
        any = true;
        fr = max(fr, hull.x / sqrt(9.81 * max(hull.y, 0.5)));
    }
    return any ? max(smoothstep(0.34, 0.5, fr), _FLKelvinLook3.x) : 1.0;
}

struct FLKelvin
{
    float2 slope;    // added surface slope (web xz)
    float height;    // -1..1 wavelet phase proxy (crest +), scaled by the local amplitude
    float lane;      // 0..1 the stirred strip behind a stern
    float air;       // 0..1 fine bubbles just under the surface
    float foam;      // 0..1 foam flecks and transom churn
    float slick;     // 0..1 the glassy triangle between a catamaran's two stern wedges
    float2 track;   // web xz: the strongest hull track's backward direction times its strength (0 off the tracks)
};

float FLK_Hash(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
float2 FLK_Hash2(float2 p) { float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.xx + p3.yz) * p3.zy); }

float FLK_Noise(float2 p)
{
    float2 i = floor(p), f = p - i; f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(FLK_Hash(i), FLK_Hash(i + float2(1, 0)), f.x), lerp(FLK_Hash(i + float2(0, 1)), FLK_Hash(i + float2(1, 1)), f.x), f.y);
}

// One Kelvin system whose source passed X metres back along the track. back / lat: unit vectors (web xz) pointing back
// along the track and to its +y side. Returns the slope; height gets the matching crest proxy.
float2 FLK_System(float X, float y, float k0, float U, float fr, float sign_, float footprint, float2 back, float2 lat, inout float height)
{
    if (X < 0.03) return 0.0;
    float ay = abs(y), sy = y < 0.0 ? -1.0 : 1.0;
    float r = ay / X;
    const float R0 = 0.35355;                    // tan 19.47 deg
    float kx = k0 * X;
    // outside the cusp line the waves die over an Airy width that narrows with distance
    float delta = clamp(0.55 * pow(max(kx, 1.0), -0.6667), 0.02, 0.2);
    float outside = max(r - R0, 0.0);
    if (outside > 2.6 * delta) return 0.0;
    float edge = exp(-(outside * outside) / (delta * delta));
    float rr = min(r, R0);
    float s = sqrt(max(1.0 - 8.0 * rr * rr, 0.0));
    float tD = (1.0 + s) / max(4.0 * rr, 1e-4);
    float tT = 2.0 * rr / (1.0 + s);
    float life = max(U * _FLKelvinLook.w, 1.0);
    float decay = rsqrt(1.0 + X / 1.5) * smoothstep(0.0, 0.7, X);
    float cusp = min(rsqrt(max(s, 0.05)), 1.7);  // amplitude ~ (1 - 8 r^2)^-1/4 toward the cusp line
    float kc = max(_FLKelvinLook2.y, 1.0);
    float2 g = 0.0;
    {   // diverging: the feathered wavelets along each arm
        float q = 1.0 + tD * tD, k = k0 * q;
        float w = exp(-(k * k) / (kc * kc)) * (1.0 - smoothstep(0.7, 1.9, k * footprint));
        [branch] if (w > 0.002)
        {
            float ph = kx * q * sqrt(q) / (1.0 + 2.0 * tD * tD);
            float c = rsqrt(q);
            float2 dir = back * c - lat * (sy * tD * c);
            // a slender hull makes wavelets a few hull beams long whatever its speed, so what reads is a band of ~0.7 m
            // waves (shorter when the whole pattern is: k is never under the cusp's 1.5 k0). Faster, that band sits further
            // inside the 19.5 degree line and the arms look narrower; the long waves on the line itself stay faint, and the
            // ever shorter ripples toward the track die within a few metres, leaving the wake's middle smooth.
            float kPeak = max(1.5 * k0, 11.0);
            float lk = log(k / kPeak) / 1.1;
            float band = (0.06 + 1.0 * exp(-lk * lk)) * exp(-X * saturate((k / kPeak - 2.0) / 4.0) / max(1.6 * U, 0.4));
            // crests come in short staggered packets, not unbroken lines (fixed in the hull's frame, like the pattern)
            float pk = FLK_Noise(float2(X * 0.45 + 3.1 * sign_, y * 1.4 + 11.0));
            band *= 0.7 + 0.6 * smoothstep(0.2, 0.8, pk);
            float a = sign_ * w * band * min(cusp, 1.4) * decay * edge * exp(-X / life);
            // short steep wavelets have peaked crests: a second harmonic sharpens them, so they catch the sun as thin lines
            g -= dir * (a * (sin(ph) + 0.55 * sin(2.0 * ph)));
            height += a * (cos(ph) + 0.15 * cos(2.0 * ph));
        }
    }
    float wT = _FLKelvinLook2.x * smoothstep(0.12, 0.4, fr);
    [branch] if (wT > 0.002)
    {   // transverse: the long crests across the track, only once the hull is moving properly
        float q = 1.0 + tT * tT, k = k0 * q;
        float w = wT * exp(-(k * k) / (kc * kc)) * (1.0 - smoothstep(0.7, 1.9, k * footprint));
        float ph = kx * q * sqrt(q) / (1.0 + 2.0 * tT * tT);
        float c = rsqrt(q);
        float2 dir = back * c - lat * (sy * tT * c);
        float a = sign_ * w * min(cusp, 1.3) * decay * edge * exp(-X / (0.6 * life));
        g -= dir * (a * sin(ph));
        height += a * cos(ph);
    }
    return g;
}

// a field of small foam specks fixed in the (drifting) water: one per cell where the cell's hash is under the density.
// Each is a ragged blob (never a disc), shrinking as the density that keeps it falls away, so specks thin out and wink off.
float FLK_Flecks(float2 q, float cell, float density, float footprint)
{
    float2 c = q / cell, ci = floor(c), cf = c - ci;
    float h = FLK_Hash(ci);
    if (h >= density) return 0.0;
    float2 j = 0.3 + 0.4 * FLK_Hash2(ci + 17.3);
    float2 e = cf - j;
    float h2 = FLK_Hash(ci + 5.1);
    float rad = lerp(0.10, 0.30, h2 * h2) * saturate(0.5 + 1.2 * (density - h) / max(density, 1e-3));
    float ang = atan2(e.y, e.x);
    float d = length(e) * (1.0 + 0.16 * sin(2.0 * ang + 40.0 * h) + 0.10 * sin(5.0 * ang + 91.0 * h2));
    float aa = max(footprint / cell, 0.04);
    return 1.0 - smoothstep(rad - aa, rad + aa, d);
}

FLKelvin FL_Kelvin(float2 p, float2 drift, float time, float footprint)
{
    FLKelvin o = (FLKelvin)0;
    [branch] if (_FLKelvinXf.w < 0.5) return o;
    float2 uv = (p - _FLKelvinXf.xy) * _FLKelvinXf.z;
    float2 ed = min(uv, 1.0 - uv);
    float win = smoothstep(0.0, 0.05, min(ed.x, ed.y));
    [branch] if (win <= 0.0) return o;
    float tiles = _FLKelvinXf.w;
    float2 qf = p - drift * time;
    float fleckDensity = 0.0, churn = 0.0, chop = 0.0;
    float slickN = 0.0, slickSide = 1.0, slickOut = 1.0;
    float frMax = 0.0;   // the fastest hull's length Froude number (physical wake: the slick fades out above 0.34)
    float2 fleckBack = float2(0.0, 1.0);
    for (int h = 0; h < FLK_HULLS; h++)
    {
        float4 hull = _FLKelvinHull[h];
        if (hull.w < 0.5 || hull.x < 0.05) continue;
        float2 tuv = float2((clamp(uv.x, 0.004, 0.996) + h) / tiles, uv.y);
        float4 c = SAMPLE_TEXTURE2D_LOD(_FLKelvinTex, sampler_FLKelvinTex, tuv, 0.0);
        float strength = length(c.zw);
        if (strength < 1e-3 || abs(c.y) > 200.0) continue;
        float2 fwd = c.zw / strength;
        strength = saturate(strength) * win;
        float2 back = -fwd, lat = float2(-fwd.y, fwd.x);
        if (strength > length(o.track)) o.track = back * strength;
        float U = hull.x, L = hull.y, hb = hull.z;
        float k0 = 9.81 / (U * U);
        float fr = U / sqrt(9.81 * L);
        frMax = max(frMax, fr);
        // no gravity wave travels slower than 0.23 m/s: under about half a knot the hull leaves only its lane
        float gate = smoothstep(0.15, 0.45, U) * strength * _FLKelvinLook.x
                   * lerp(1.0, 0.45, smoothstep(0.42, 0.8, fr));   // faster, the wave-equation wake and white water take over
        // the water the wavelets cross is never uniform: their strength comes and goes in patches fixed in the water, so
        // the pattern, which stands still beside the hull, is seen to pass through water that does not
        gate *= 0.5 + 1.0 * FLK_Noise(qf * 0.8 + float2(0.05, -0.03) * time) * (0.7 + 0.6 * FLK_Noise(qf * 2.7 + 9.1));
        // physical wake: the grid carries every wave it resolves; the analytic wavelets fade over 6 to 12 texels of 2 pi U^2 / g
        if (FL_PhysicalWake()) { float texel = max(_WakeGridParams.w, 1e-3); gate *= 1.0 - smoothstep(6.0 * texel, 12.0 * texel, 6.2831853 * U * U / 9.81); }
        float height = 0.0;
        float2 g = FLK_System(c.x - 0.1 * L, c.y, k0, U, fr, 1.0, footprint, back, lat, height);
        g += FLK_System(c.x - 0.96 * L, c.y, k0, U, fr, -0.85, footprint, back, lat, height);
        o.slope += g * gate;
        o.height += height * gate;

        // the lane and its flecks, behind the stern
        float as = c.x - L, ay = abs(c.y);
        [branch] if (as > -0.5)
        {
            float X = max(as, 0.0);
            float start = smoothstep(-0.3, 0.5, as);
            float wl = 0.10 + 0.9 * hb + 0.20 * sqrt(X);
            float lane = exp(-(ay * ay) / (wl * wl)) * start * exp(-X / max(U * 14.0, 2.0))
                       * smoothstep(0.08, 0.6, U) * strength;
            o.lane = max(o.lane, lane);
            float speedF = smoothstep(0.8, 2.0, U) * strength * start;
            // the air the transom and rudder drag under comes back up over a few seconds, big bubbles first: a turquoise
            // cloud under the surface right behind the stern, thinning as its bubbles arrive on top as specks. So the
            // specks start from nothing at the transom, are densest a length or so back, then burst and thin out.
            float age = X / max(U, 0.2);
            float rise = smoothstep(0.3, 2.6, age);
            float surfaced = rise * exp(-max(age - 2.6, 0.0) / 4.5);
            o.air = max(o.air, speedF * exp(-(ay * ay) / ((0.5 * wl) * (0.5 * wl))) * exp(-age / 1.3) * (1.0 - 0.5 * rise));
            // where they come up: along the rudder's line, and along the lane's two edges, where the hull's boundary
            // layer rolls up and gathers them
            float wc = 0.05 + 0.035 * sqrt(X), we = 0.75 * wl, wr = 0.05 + 0.03 * sqrt(X);
            float core = exp(-(ay * ay) / (wc * wc));
            float rim = exp(-((ay - we) * (ay - we)) / (wr * wr));
            float fd = speedF * surfaced * (0.22 * core + 0.12 * rim);
            if (fd > fleckDensity) { fleckDensity = fd; fleckBack = back; }
            // the transom and rudder: a short white churn
            churn = max(churn, smoothstep(0.7, 1.9, U) * strength * start * _FLKelvinLook2.w
                               * exp(-(ay * ay) / (0.075 * 0.075 + 0.012 * X)) * (1.0 - smoothstep(0.1, 0.45 + 0.3 * U, X)));
            // the stirred wedge behind each stern: short chop inside a narrow V, a low ridge along each of its edges
            float wHalf = hb + 0.05 + 0.21 * X;
            float wedge = smoothstep(0.5, 1.6, U) * strength * start * exp(-X / max(U * 4.5, 1.5));
            // the stipple is agitation, not waves: it dies within a second or two (the lace's span), while the wedge's
            // ridges and the slick beside it carry on
            float roughL = max(1.1 * U, 0.8);
            chop = max(chop, wedge * exp(-(X * X) / (roughL * roughL)) * (1.0 - smoothstep(0.8 * wHalf, 1.05 * wHalf, ay)));
            // between two hulls and outside both of their wedges the water is left glassy
            slickN += 1.0; slickSide *= c.y < 0.0 ? -1.0 : 1.0;
            slickOut = min(slickOut, smoothstep(wHalf, 1.25 * wHalf + 0.06, ay) * wedge * smoothstep(-0.3, 0.3, as));
            // white lace where the wedge is youngest, fanning out with it and gone within a couple of metres
            churn = max(churn, 0.75 * wedge * _FLKelvinLook2.w * exp(-X / max(1.1 * U, 0.8)) * (1.0 - smoothstep(0.6 * wHalf, wHalf, ay)));
            float rw = 0.07 + 0.02 * X, re = (ay - wHalf) / rw;
            o.slope += lat * ((c.y < 0.0 ? -1.0 : 1.0) * wedge * _FLKelvinLook2.w * 0.012 * (-2.0 * re / rw) * exp(-re * re));

            // the rudder blade: a thin white tail straight off it, a narrow V of breaking white whose two edges diverge
            // about 9 degrees, and a low mound right behind it (shading only). Gone in about two seconds of water.
            float4 rud = _FLKelvinRudder[h];
            float runR = (rud.w > 0.5 && !FL_PhysicalWake()) ? smoothstep(1.4, 3.2, U) * strength * saturate(rud.y * 2.5) * _FLKelvinLook2.w * FL_WakeLayerKeep(11) : 0.0;
            float Xs = as - rud.x;
            [branch] if (runR > 0.0 && Xs > -0.15)
            {
                float Xr = max(Xs, 0.0);
                float onR = smoothstep(-0.15, 0.05, Xs);
                float lifeR = exp(-Xr / max(1.0 * U, 0.8));
                float wV = 0.03 + 0.22 * Xr, wE = 0.03 + 0.03 * sqrt(Xr);
                float edgeR = exp(-((ay - wV) * (ay - wV)) / (wE * wE));
                float2 qr = float2(dot(qf, lat), dot(qf, back));
                edgeR *= smoothstep(0.30, 0.62, FLK_Noise(float2(qr.x * 6.0, qr.y * 1.3) + 4.1)) * (0.6 + 0.4 * FLK_Noise(qr * 3.0 - 2.2));
                float insideR = 1.0 - smoothstep(0.7 * wV, wV, ay);
                float wT = 0.03 + 0.02 * sqrt(Xr);
                float tailR = exp(-(ay * ay) / (wT * wT)) * exp(-Xr / max(0.35 * U, 0.5));
                // solid white only right at the blade; further back it is lace (the lace path below thins churn under ~0.6)
                churn = max(churn, runR * onR * lifeR * max(max(edgeR, 0.9 * tailR), 0.35 * insideR) * lerp(1.0, 0.55, smoothstep(0.4, 1.4, Xr)));
                float sxR = 0.18 + 0.05 * U, syR = 0.07 + 0.12 * Xr;
                float mxR = (Xr - 0.25 - 0.06 * U) / sxR, myR = ay / syR;
                float moundR = runR * onR * 0.04 * U * exp(-mxR * mxR - myR * myR);
                o.slope += (back * (-2.0 * mxR / sxR) + lat * ((c.y < 0.0 ? -1.0 : 1.0) * -2.0 * myR / syR)) * moundR;
            }
        }
    }
    [branch] if (chop > 0.01 && footprint < 0.2)
    {   // the wedge's chop: fine, restless, fixed in the water (so it falls astern and keeps moving), never a pattern in the hull's frame
        float2 e = float2(0.02, 0.0);
        #define FLK_CHOP(p) (0.6 * FLK_Noise((p) * 9.0 + float2(0.0, 0.5) * time) + 0.4 * FLK_Noise((p) * 21.0 - float2(0.7, 0.0) * time))
        float2 cs = float2(FLK_CHOP(qf + e.xy) - FLK_CHOP(qf - e.xy), FLK_CHOP(qf + e.yx) - FLK_CHOP(qf - e.yx)) / (2.0 * e.x);
        #undef FLK_CHOP
        o.slope += cs * (0.025 * chop * _FLKelvinLook2.w * (1.0 - smoothstep(0.05, 0.2, footprint)));
    }
    o.slick = (abs(slickN - 2.0) < 0.5 && slickSide < 0.0) ? saturate(1.6 * slickOut) : 0.0;
    if (FL_PhysicalWake()) o.slick *= 1.0 - smoothstep(0.34, 0.5, frMax);   // a sailing cat's stern waves cross and break there: no glassy triangle
    o.slope *= 1.0 - 0.7 * o.slick;
    o.lane = saturate(o.lane) * saturate(_FLKelvinLook.y) * FL_WakeLayerKeep(6);
    if (FL_PhysicalWake()) churn = 0.0;   // the analytic transom and wedge churn: the field already holds that white water
    float dens = saturate(fleckDensity * _FLKelvinLook.z);
    [branch] if (dens > 0.004 || churn > 0.004)
    {
        float near = 1.0 - smoothstep(0.025, 0.11, footprint);
        float fl = 0.0;
        [branch] if (near > 0.0)
        {
            // strung out along the flow in streaks (fixed in the water), not scattered in round patches
            float2 qs = float2(dot(qf, float2(-fleckBack.y, fleckBack.x)), dot(qf, fleckBack));
            float clump = saturate(-0.3 + 2.1 * FLK_Noise(float2(qs.x * 3.2, qs.y * 0.45)));
            fl = max(FLK_Flecks(qf, 0.035, dens * clump, footprint), FLK_Flecks(qf + 3.7, 0.075, 0.2 * dens * clump, footprint));
            // churn: seething fine bubbles, broken up so it is never a solid white bar
            float n = FLK_Noise(qf * 34.0 + float2(0.0, 3.1) * time) * 0.6 + FLK_Noise(qf * 13.0 - float2(1.7, 0.0) * time) * 0.4;
            // solid white only where it is thickest; elsewhere thin curling filaments (lace), not blots
            fl = max(fl, smoothstep(1.0 - 0.45 * churn, 1.06 - 0.45 * churn, n + 0.15) * saturate(1.5 * churn) * smoothstep(0.6, 0.9, churn));
            // lace: short, thin, broken filaments a few centimetres across (close to, long thick ones read as worms)
            float n2 = FLK_Noise(qf * 58.0 + float2(0.0, 2.3) * time) * 0.5 + FLK_Noise(qf * 29.0 - float2(1.3, 0.0) * time) * 0.5;
            float broken = smoothstep(0.38, 0.62, FLK_Noise(qf * 8.0 + 3.3));
            fl = max(fl, (1.0 - smoothstep(0.0, 0.010 + 0.045 * churn, abs(n2 - 0.5))) * broken * saturate(2.5 * churn));
        }
        // too far to resolve single specks: their average cover
        o.foam = lerp(0.06 * dens + 0.3 * churn, fl, near);
    }
    return o;
}

#endif
