#!/usr/bin/env python3
"""Bake each boat model's hull waterlines for the wake emitter (FoilSim.Emitters.cs).

Reads Assets/StreamingAssets/boats/<slug>/model.glb (uncompressed glTF binary) and the placement in
Assets/FoilLab/Data/Baked/boat/glb-boats.json (the Hobie 14, the default class, from its own bake Data/Baked/boat/boat-hobie.bytes,
drawn by BoatBakeView at the boat's origin), slices the hull mesh, and writes
Assets/FoilLab/Runtime/Sim/HullWaterlines.Generated.cs: for each class, at NX stations along the hull, the section's lowest point and, at NY heights above
the hull's lowest point, the half-breadth and the section area (both sides) below that height. Heights are in the class frame
(keel line at y 0, the glb raised by its manifest waterlineY, as GlbBoatView places it). glb +x is the bow, as in the sim.

Run from the repo root:  python3 -I Tools/HullWaterlineBake/bake_hull_waterlines.py
Needs numpy. Pull the models first (git lfs pull --include "Assets/StreamingAssets/boats/*/model.glb,Assets/FoilLab/Data/Baked/boat/boat-hobie.bytes").
"""
import gzip, hashlib, json, os, struct, sys
import numpy as np

ROOT = os.getcwd()
BOATS = os.path.join(ROOT, 'Assets/StreamingAssets/boats')
MANIFEST = os.path.join(ROOT, 'Assets/FoilLab/Data/Baked/boat/glb-boats.json')
HOBIE_BAKE = os.path.join(ROOT, 'Assets/FoilLab/Data/Baked/boat/boat-hobie.bytes')
OUT = os.path.join(ROOT, 'Assets/FoilLab/Runtime/Sim/HullWaterlines.Generated.cs')
NX, NY = 25, 16
# class id -> (slug, hull node, one hull of a cat (keep +z), ama node or None). Every class up to the IMOCA's length.
# KEEL_ON_LINE: classes whose manifest waterlineY is 0 although the model's waterline is not its keel. Their glb is drawn with the
# hull bottom 0.28-0.36 m below the class keel line (sunk at rest), so the bake places the keel on the keel line, as every other
# class's waterlineY does, until the placement itself is fixed. Remove a class from this set once its waterlineY is.
KEEL_ON_LINE = {'ac40', 'f50'}
CLASSES = [
    ('hobie', None, 'hullStbd', False, None),      # Hobie 14 Turbo: BoatBakeView's bake, not a glb
    ('ilca', 'laser-dinghy', 'Hull', False, None),
    ('49er', '49er', 'Hull', False, None),
    ('hobie16', 'hobie-16', 'Hull', True, None),
    ('nacra17', 'nacra-17', 'Hull', True, None),
    ('skiff18', '18ft-skiff', 'Hull', False, None),
    ('persico69f', 'persico-69f', 'Hull', False, None),
    ('moth', 'international-moth', 'Hull', False, None),
    ('corsairF27', 'corsair-f27', 'Hull', False, 'Ama_Stbd'),
    ('ac40', 'ac40', 'Hull', False, None),
    ('ac50', 'ac50', 'Hull', True, None),
    ('f50', 'f50', 'Hull', True, None),
    ('ac72', 'ac72', 'Hull', True, None),       # 34th AC cat; its glb is plain (the AC75's is Draco, which this script cannot read)
    ('imoca', 'imoca', 'Hull', False, None),
]

CT = {5126: ('<f4', 4), 5125: ('<u4', 4), 5123: ('<u2', 2), 5121: ('u1', 1)}
NC = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}

def _quat(q):
    x, y, z, w = q
    return np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
                     [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])

def _local(n):
    if 'matrix' in n: return np.array(n['matrix']).reshape(4, 4).T
    M = np.eye(4); M[:3, :3] = _quat(n.get('rotation', [0, 0, 0, 1])) @ np.diag(n.get('scale', [1, 1, 1]))
    M[:3, 3] = n.get('translation', [0, 0, 0]); return M

def load_glb(path):
    """node name -> (vertices, triangles) in the glb's scene frame."""
    d = open(path, 'rb').read()
    if d[:4] != b'glTF': raise SystemExit(f'{path}: not a glb (run git lfs pull)')
    jl = struct.unpack('<I', d[12:16])[0]; J = json.loads(d[20:20+jl]); off = 20 + jl
    B = d[off+8:off+8+struct.unpack('<I', d[off:off+4])[0]]
    def acc(i):
        a = J['accessors'][i]; bv = J['bufferViews'][a['bufferView']]; dt, sz = CT[a['componentType']]; n = NC[a['type']]
        o = bv.get('byteOffset', 0) + a.get('byteOffset', 0); st = bv.get('byteStride', sz*n)
        if st == sz*n: return np.frombuffer(B, dt, a['count']*n, o).reshape(-1, n).astype(float)
        return np.array([np.frombuffer(B, dt, n, o+k*st) for k in range(a['count'])], float)
    out = {}
    def walk(i, P):
        n = J['nodes'][i]; M = P @ _local(n)
        if 'mesh' in n:
            for pr in J['meshes'][n['mesh']]['primitives']:
                if 'KHR_draco_mesh_compression' in pr.get('extensions', {}): raise SystemExit(f'{path}: Draco meshes not supported')
                V = acc(pr['attributes']['POSITION']); V = (np.c_[V, np.ones(len(V))] @ M.T)[:, :3]
                F = acc(pr['indices']).astype(int).reshape(-1, 3) if 'indices' in pr else np.arange(len(V)).reshape(-1, 3)
                Vs, Fs = out.get(n.get('name', '?'), (np.zeros((0, 3)), np.zeros((0, 3), int)))
                out[n.get('name', '?')] = (np.vstack([Vs, V]), np.vstack([Fs, F + len(Vs)]))
        for c in n.get('children', []): walk(c, M)
    for r in J['scenes'][J.get('scene', 0)]['nodes']: walk(r, np.eye(4))
    return out

def load_fltb(path):
    """FLTB v1/v2 bake (TerrainBake.cs): mesh name -> (vertices with the bake matrix applied, sim frame, triangles)."""
    raw = open(path, 'rb').read()
    if raw[:2] != b'\x1f\x8b': raise SystemExit(f'{path}: not a bake (run git lfs pull)')
    d = gzip.decompress(raw); o = 0
    def rd(fmt):
        nonlocal o; v = struct.unpack_from('<' + fmt, d, o); o += struct.calcsize('<' + fmt); return v
    def rs():
        nonlocal o; n, = rd('H'); t = d[o:o + n].decode('utf-8'); o += n; return t
    ET = {0: ('<f4', 4), 1: ('u1', 1), 2: ('<u2', 2), 3: ('<u4', 4), 4: ('i1', 1), 5: ('<i2', 2), 6: ('<i4', 4)}
    def arr(t, n):
        nonlocal o; dt, sz = ET[t]; a = np.frombuffer(d, dt, n, o); o += n * sz; return a
    assert d[:4] == b'FLTB'; o = 4
    ver, = rd('I'); rs(); out = {}
    for _ in range(rd('I')[0]):
        name = rs(); kind, = rd('B'); rd('I'); rd('i'); M = np.array(rd('16f')).reshape(4, 4).T; rd('H')
        attrs = {}
        for _ in range(rd('B')[0]):
            an = rs(); t, isz, _n, _m, cnt = rd('BBBBI'); attrs[an] = arr(t, cnt * isz).reshape(cnt, isz)
        it, ni = rd('BI'); idx = arr(it, ni).astype(np.int64) if it in (2, 3) else None
        ng, = rd('I'); o += ng * 12
        if kind == 1:
            ic, = rd('I'); o += ic * 64
            if rd('B')[0]: o += ic * 12
        if ver >= 2: rs()
        if 'position' not in attrs: continue
        P = attrs['position'].astype(np.float64)
        V = P @ M[:3, :3].T + M[:3, 3]
        F = idx.reshape(-1, 3) if idx is not None else np.arange(len(V)).reshape(-1, 3)
        out.setdefault(name, (V, F))
    return out

def half_breadths(T, y, xs):
    """Half-breadth (outermost crossings) of the triangles T (k,3,3) cut by the plane at height y, at each station x."""
    ys = T[:, :, 1] - y
    segs = []
    for a, b in ((0, 1), (1, 2), (2, 0)):
        da, db = ys[:, a], ys[:, b]
        m = (da < 0) != (db < 0)
        t = da[m] / (da[m] - db[m])
        segs.append((m, T[m, a] + (T[m, b] - T[m, a]) * t[:, None]))
    # each crossing triangle has exactly two cut edges: pair them up
    k = len(T); P = np.full((k, 2, 3), np.nan); cnt = np.zeros(k, int)
    for m, pts in segs:
        idx = np.nonzero(m)[0]; P[idx, cnt[idx]] = pts; cnt[idx] += 1
    P = P[cnt == 2]
    out = np.zeros(len(xs))
    if len(P) == 0: return out
    x0, z0, x1, z1 = P[:, 0, 0], P[:, 0, 2], P[:, 1, 0], P[:, 1, 2]
    for i, x in enumerate(xs):
        m = ((x0 - x) * (x1 - x) <= 0) & (x0 != x1)
        if m.sum() < 2: continue
        z = z0[m] + (z1[m] - z0[m]) * (x - x0[m]) / (x1[m] - x0[m])
        out[i] = 0.5 * (z.max() - z.min())
    return out

def bottoms(T, xs):
    """Lowest point of the hull's section at each station x (the keel as modelled, with its own rocker)."""
    out = np.full(len(xs), np.nan)
    for i, x in enumerate(xs):
        dx = T[:, :, 0] - x; ys = []
        for a, b in ((0, 1), (1, 2), (2, 0)):
            m = (dx[:, a] <= 0) != (dx[:, b] <= 0)
            t = dx[m, a] / (dx[m, a] - dx[m, b])
            ys.append(T[m, a, 1] + (T[m, b, 1] - T[m, a, 1]) * t)
        y = np.concatenate(ys)
        if len(y): out[i] = y.min()
    return out

def table(V, F, lift):
    T = V[F]
    lo, hi = T[:, :, 1].min(), T[:, :, 1].max() - 2e-3      # just under the sheer: a cut exactly at the top misses the sides
    x0, x1 = T[:, :, 0].min() + 1e-3, T[:, :, 0].max() - 1e-3
    xs = np.linspace(x0, x1, NX)
    ys = lo + (hi - lo) * (np.arange(NY) / (NY - 1)) ** 1.6          # dense near the keel, where the water is
    fine = lo + (hi - lo) * (np.arange(4 * (NY - 1) + 1) / (4 * (NY - 1))) ** 1.6
    W = np.array([half_breadths(T, y, xs) for y in fine]).T            # (NX, fine)
    A = np.concatenate([np.zeros((NX, 1)), np.cumsum(2 * 0.5 * (W[:, 1:] + W[:, :-1]) * np.diff(fine)[None, :], axis=1)], axis=1)
    for i in range(NX):   # above a station's own sheer the hull is buried: keep its last waterline (the area stops growing)
        wet = np.nonzero(W[i] > 0)[0]
        if len(wet): W[i, wet[-1] + 1:] = W[i, wet[-1]]
    bot = bottoms(T, xs)
    bot = np.where(np.isnan(bot), hi, bot)
    return dict(x0=x0, x1=x1, ys=ys + lift, W=W[:, ::4], A=A[:, ::4], bottom=bot + lift)


def sha(path):
    h = hashlib.sha256(); h.update(open(path, 'rb').read()); return h.hexdigest()[:10]

def cs_floats(a):
    return ', '.join(f'{v:.4f}'.rstrip('0').rstrip('.') + 'f' if v != 0 else '0f' for v in a)

def main():
    man = {b['classId']: b for b in json.load(open(MANIFEST))['boats']}
    lines = []
    for cid, slug, node, cat, ama in CLASSES:
        if slug is None:   # the Hobie 14: BoatBakeView poses the bake's root at the boat's origin, so no lift
            lift = 0.0; path = HOBIE_BAKE; parts = load_fltb(path); src = 'Data/Baked/boat/boat-hobie.bytes'
        else:
            e = man[cid]; assert e['slug'] == slug, (cid, e['slug'])
            lift = float(e['waterlineY'])
            path = os.path.join(BOATS, slug, 'model.glb'); parts = load_glb(path); src = f'{slug}/model.glb'
        V, F = parts[node]
        if cat: F = F[(V[F][:, :, 2] > 0.05).all(1)]            # the starboard hull alone
        placed = lift
        if cid in KEEL_ON_LINE: lift = -float(V[F][:, :, 1].min())
        hull = table(V, F, lift)
        amat = None
        if ama:
            Va, Fa = parts[ama]; amat = table(Va, Fa, lift)
        print(f'{cid:11s} {slug or "hobie-14":13s} lift {lift:+.3f}  x {hull["x0"]:+.2f}..{hull["x1"]:+.2f}  keel {hull["ys"][0]:+.3f}  '
              f'max half-breadth {hull["W"].max():.3f}' + (f'  ama {amat["W"].max():.3f}' if amat else ''), file=sys.stderr)
        def emit(name, t):
            return (f'new HullWaterline("{name}", {t["x0"]:.4f}, {t["x1"]:.4f}, {NX},\n'
                    f'                new[] {{ {cs_floats(t["ys"])} }},\n'
                    f'                new[] {{ {cs_floats(t["bottom"])} }},\n'
                    f'                new[] {{ {cs_floats(t["W"].ravel())} }},\n'
                    f'                new[] {{ {cs_floats(t["A"].ravel())} }})')
        amaexpr = emit(f'{slug}/{ama}', amat) if amat else 'null'
        lines.append(f'            // {src} sha256 {sha(path)}…, node {node}{" (+z hull)" if cat else ""}, waterlineY {placed}'
                     + (f' (baked with the keel on the keel line: +{lift:.3f})' if cid in KEEL_ON_LINE else '') + '\n'
                     f'            case "{cid}": return ama ? {amaexpr} : {emit(f"{slug or 'hobie-14'}/{node}", hull)};')
    src = f'''// HullWaterlines.Generated.cs — generated by Tools/HullWaterlineBake/bake_hull_waterlines.py from the boat models
// (Assets/StreamingAssets/boats/<slug>/model.glb, the Hobie 14's Data/Baked/boat/boat-hobie.bytes) and their placement in\n// Data/Baked/boat/glb-boats.json. Do not edit by hand:
// re-run the bake after a model, its placement or the class list changes. {NX} stations x {NY} heights per hull, class frame.
namespace FoilLab.Sim
{{
    public static partial class HullWaterlines
    {{
        public const int Stations = {NX}, Heights = {NY};

        static HullWaterline Build(string id, bool ama)
        {{
            switch (id)
            {{
{chr(10).join(lines)}
                default: return null;
            }}
        }}
    }}
}}
'''
    open(OUT, 'w', newline='\n').write(src)
    print(f'wrote {os.path.relpath(OUT, ROOT)}', file=sys.stderr)

if __name__ == '__main__':
    main()
