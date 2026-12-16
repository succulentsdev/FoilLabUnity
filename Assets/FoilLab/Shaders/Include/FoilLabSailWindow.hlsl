// FoilLabSailWindow.hlsl — the clear plastic telltale window in a jib (the real Hobie 14 / 16 competition jibs carry one near the luff, a rounded oblong
// parallel to the foot, framed in a double-cloth border). The window is a rounded box in the sail's (chord fraction u, height fraction v) coordinates, measured
// in v-lengths (u scaled by `aspect` = chord length / luff length) so the corners are round and the frame an even width.
// W = (u0, u1, v0, v1), B = (frame width, pane flag, aspect, corner radius); W.y <= W.x means no window.
#ifndef FL_SAIL_WINDOW_INCLUDED
#define FL_SAIL_WINDOW_INCLUDED

// x: 1 inside the clear pane, y: 1 on the frame (the double-cloth border), both 0 on the open sail
float2 FL_SailWindow(float2 p, float4 W, float4 B)
{
    if (W.y <= W.x) return float2(0, 0);
    float2 q = float2(p.x * B.z, p.y);
    float2 c = float2(0.5 * (W.x + W.y) * B.z, 0.5 * (W.z + W.w));
    float2 h = float2(0.5 * (W.y - W.x) * B.z, 0.5 * (W.w - W.z));
    float r = min(B.w, min(h.x, h.y) * 0.9);
    float2 d = abs(q - c) - h + r;
    float sd = length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r;
    float inner = step(sd, -B.x);
    float outer = step(sd, 0.0);
    return float2(inner, outer - inner);
}

// clip() argument: > 0 keeps the pixel. The sail cloth drops the pane area, the pane keeps only it.
float FL_SailWindowKeep(float2 p, float4 W, float4 B)
{
    if (W.y <= W.x) return 1.0;
    float inner = FL_SailWindow(p, W, B).x;
    return B.y > 0.5 ? inner - 0.5 : 0.5 - inner;
}
#endif
