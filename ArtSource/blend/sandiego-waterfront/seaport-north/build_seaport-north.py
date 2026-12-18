"""seaport-north: the Spanish-colonial / hotel-wing buildings just north and north-west of Seaport Village, plus the seawall face along that stretch.
Run: D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P ArtSource/blend/sandiego-waterfront/seaport-north/build_seaport-north.py [-- preview]
Reuses ../seaport-village/sv_kit.py, sv_arch.py and textures (make_textures_north.py adds tile_dark / stucco_sand / precast)."""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
SVD = os.path.join(os.path.dirname(HERE), "seaport-village")
sys.path.insert(0, SVD); sys.path.insert(0, os.path.dirname(HERE))
import bpy
from sd_common import *
from sv_kit import *
from sv_arch import *

PREV = "preview" in sys.argv
REPL = ["Harbor Drive Parking Structure", "BD Embarcadero hotel block", "HL 31804189", "HL 1482358956", "HL 410182415", "HL 1118812625", "HL 31803634", "HL 31802721"]
A0 = Anchor(32.7097, -117.1712)

SAND = mtex("stucco_sand", "stucco_sand", 0.9, strength=0.8)
PRE = mtex("precast", "precast", 0.85, strength=0.9)
TILED = mtex("tile_dark", "tile_dark", 0.65)
ROOFM = mflat("roof_membrane", (206, 204, 196), 0.9)
CONCW = mflat("seawall_concrete", (176, 172, 164), 0.95)
rr = random.Random(4)

def hero_ll(x, y, lat0, lon0, heading):
    h = math.radians(heading); an = Anchor(lat0, lon0)
    return an.latlon(math.sin(h) * x + math.sin(h - math.pi / 2) * y, math.cos(h) * x + math.cos(h - math.pi / 2) * y)
SV = (32.708657, -117.170075, 125.0)
def sv_g(x, y): return dem(*hero_ll(x, y, *SV))[1]
def sv_wet(x, y): return dem(*hero_ll(x, y, *SV))[0]

b = Acc("sn_buildings", bevel=0.05); s = Acc("sn_site", bevel=0.03); f = Acc("sn_foliage", bevel=0, smooth=True)
def frame_hero(lat, lon, heading):
    ox, oy = A0.xy(lat, lon)
    for acc in (b, s, f): acc.push(90.0 - heading, ox, oy)
def unframe():
    for acc in (b, s, f): acc.pop()
def zshift(g):
    for acc in (b, s, f): acc.push(0, 0, 0, g)
def zpop():
    for acc in (b, s, f): acc.pop()
def sea_local(compass, hd):
    a = math.radians(hd - compass); return (math.cos(a), math.sin(a))

def pent(a, W, u0, u1, z, depth=1.7, drop=0.9, mat=TILED):
    P = W.P; h = W.n3()
    a.slope([P(u0, z - drop, depth), P(u1, z - drop, depth), P(u1, z, 0), P(u0, z, 0)], mat, (h[0], h[1], 0.6))
    a.poly([P(u0, z - drop - 0.01, depth), P(u0, z - drop - 0.01, depth), P(u1, z - drop - 0.01, depth)], mat) if False else None
    a.poly([P(u0, z - drop, depth), P(u1, z - drop, depth), P(u1, z - drop - 0.2, depth), P(u0, z - drop - 0.2, depth)], SAND, hint=h)
    a.poly([P(u0, z - 0.1, 0), P(u1, z - 0.1, 0), P(u1, z - drop - 0.2, depth), P(u0, z - drop - 0.2, depth)], WOOD, hint=(0, 0, -1))
    for u in (u0, u1):
        a.poly([P(u, z, 0), P(u, z - drop, depth), P(u, z - drop - 0.2, depth), P(u, z - 0.1, 0)], SAND, hint=((W.t[0], W.t[1], 0) if u == u1 else (-W.t[0], -W.t[1], 0)))

def block(ring, H, style, wallm, sea, tile=2.0, fh=None, parapet=0.8, penthouse=False, seed=0):
    """A ring-footprint building: punched / arched windows per floor on every edge, cornice + parapet, flat membrane roof, optional tile pent over the bay-side ground floor."""
    ring = ccw(ring); n = len(ring); col = style == "col"
    nf = max(1, int(round(H / (fh or (4.4 if col else 3.6))))); fhh = H / nf
    for i in range(n):
        W = WF(ring[i], ring[(i + 1) % n]); dn = W.n[0] * sea[0] + W.n[1] * sea[1]; front = dn > 0.35; side = dn > -0.45
        holes = []
        if W.L >= 3.0:
            nb = max(1, int((W.L - 2.0) // (3.4 if col else 3.0))); bw = (W.L - 2.0) / nb
            for k in range(nb):
                c = 1.0 + (k + 0.5) * bw; ww = min(1.7 if col else 1.9, bw - 1.0)
                for fl in range(nf):
                    z0 = fl * fhh
                    if fl == 0:
                        if front and col: holes.append(hole_arch(c - ww / 2 - 0.15, c + ww / 2 + 0.15, z0 + 0.3, z0 + fhh - 0.7, 0.85, 0.5, GLASS, wallm))
                        elif front: holes.append(shopfront(b, W, c - bw / 2 + 0.3, c + bw / 2 - 0.3, z0 + 0.3, z0 + fhh - 0.4, 0.4))
                        elif side and k % 2 == 0: holes.append(window(b, W, c - ww / 2, c + ww / 2, z0 + 1.0, z0 + fhh - 1.0))
                    elif front or (side and k % 2 == 0) or (not col):
                        if col: holes.append(window(b, W, c - ww / 2, c + ww / 2, z0 + 1.0, z0 + fhh - 0.9, shut=(SHUT if (k + fl) % 2 == 0 and front else None)))
                        else: holes.append(window(b, W, c - ww / 2, c + ww / 2, z0 + 0.9, z0 + fhh - 0.8, d=0.35, mull=1, trans=False))
        wall(b, W, -1.5, H, wallm, holes, tile=tile, rev_mat=TRIM if col else wallm)
        W.box(b, -0.15, W.L + 0.15, H - 0.5, H, 0, 0.3, TRIM if col else PRE)
        W.box(b, -0.15, W.L + 0.15, H, H + parapet, -0.35, 0.15, wallm)
        if nf > 1 and W.L > 3: W.box(b, -0.1, W.L + 0.1, fhh - 0.18, fhh + 0.12, 0, 0.16, TRIM if col else PRE)
        if col and front and W.L > 4 and nf >= 2: pent(b, W, 0.5, W.L - 0.5, fhh + 0.55)
    b.tess(ring, [], lambda x, y: (x, y, H), ROOFM, (0, 0, 1), uv=lambda x, y: (x / 3, y / 3))
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]; cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    w_, d_ = (max(xs) - min(xs)), (max(ys) - min(ys))
    if penthouse and min(w_, d_) > 10: b.box(cx - w_ * 0.12, cx + w_ * 0.12, cy - d_ * 0.12, cy + d_ * 0.12, H, H + 3.2, WHITE if col else PRE); b.box(cx - w_ * 0.12 - 0.2, cx + w_ * 0.12 + 0.2, cy - d_ * 0.12 - 0.2, cy + d_ * 0.12 + 0.2, H + 3.1, H + 3.3, TRIM)
    if col and max(w_, d_) > 8:   # a couple of chimney / vent stacks on the roof
        chimney(b, cx - 3, cy - 1, H, H + 2.2, 1.0, 0.9, wallm)

def tower(cx, cy, z0=0.0, W_=6.2, H=15.0, top=19.5):
    """The Headquarters' Spanish-colonial bell tower: arched openings, string courses, tile cap."""
    h = W_ / 2; R = rect_ring(cx - h, cx + h, cy - h, cy + h)
    for i in range(4):
        W = WF(R[i], R[(i + 1) % 4]); hs = [hole_arch(W.L / 2 - 0.9, W.L / 2 + 0.9, 5.0, 9.6, 0.9, 0.5, INTERIOR, SAND)] if i in (0, 3) else [window(b, W, W.L / 2 - 0.7, W.L / 2 + 0.7, 5.5, 8.5)]
        hs.append(hole_arch(W.L / 2 - 0.85, W.L / 2 + 0.85, H, top - 1.2, 1.0, 0.8, INTERIOR, SAND))
        wall(b, W, -1.5, top, SAND, hs)
        W.box(b, -0.2, W.L + 0.2, H - 0.7, H - 0.2, 0, 0.3, TRIM); W.box(b, -0.2, W.L + 0.2, 10.4, 10.8, 0, 0.25, TRIM)
        W.box(b, -0.2, W.L + 0.2, top - 0.6, top, 0, 0.4, TRIM)
    b.pyramid([(cx - h - 0.5, cy - h - 0.5), (cx + h + 0.5, cy - h - 0.5), (cx + h + 0.5, cy + h + 0.5), (cx - h - 0.5, cy + h + 0.5)], top, (cx, cy, top + 1.6), TILED)

# ---------------- buildings ----------------
HQ_RING = [(-31.9, 16.5), (32.8, 17.6), (32.9, 1.1), (27.2, 1.4), (27.0, -19.2), (-17.0, -18.9), (-16.6, -18.0), (-22.5, -18.1), (-22.8, -14.3), (-30.3, -14.3)]
def ring10(v): return [(v[i] / 10.0, v[i + 1] / 10.0) for i in range(0, len(v), 2)]
LST = [
 ("sh1", 32.7093744, -117.1718464, 78.2, ring10([27,23,27,-18,49,-18,49,-35,134,-35,134,-114,80,-114,80,-123,23,-123,-17,-123,-17,-111,-111,-111,-111,-79,-134,-79,-134,-42,-110,-42,-109,92,-15,92,-15,106,1,106,1,123,130,123,130,39,76,39,76,28,76,23]), 8.6, "col", SAND),
 ("shed", 32.7096241, -117.1716448, 62.3, ring10([-112,20,112,20,112,-20,-51,-20,-51,-8,-112,-8]), 3.8, "col", STUCCO),
 ("sh2", 32.7106949, -117.1718042, 59.3, ring10([-70,-38,70,-38,70,2,37,2,37,38,-38,38,-38,7,-70,7]), 8.6, "col", SAND),
 ("sh3", 32.7103069, -117.1708065, 140.1, ring10([-98,70,-83,29,-53,-7,-46,-18,-42,-39,-37,-53,-25,-65,-10,-70,3,-67,16,-57,21,-41,98,62,89,70,12,-23]), 5.6, "col", STUCCO),
 ("hot1", 32.7089918, -117.1700142, 70.4, ring10([105,101,105,44,169,44,168,-70,124,-70,124,-82,27,-82,27,-105,-117,-104,-117,-77,-142,-77,-142,-29,-169,-29,-168,78,-168,92,-112,92,-112,105,-30,104,-30,75,11,75,11,101]), 25.2, "off", PRE),
 ("hot2", 32.7085763, -117.1696942, 89.7, ring10([-26,109,-2,109,30,109,30,123,88,123,88,109,178,108,178,14,173,14,96,14,58,14,58,-18,58,-131,-134,-130,-134,-94,-178,-94,-178,-13,-167,-13,-144,-13,-144,99,-123,99,-123,131,-26,131]), 18.0, "off", PRE),
]
def centroid_of(r): return (sum(p[0] for p in r) / len(r), sum(p[1] for p in r) / len(r))

def buildings():
    # The Headquarters at Seaport (old SD police HQ): two-storey peach stucco, arcaded, dark tile pents, flat roofs, bell tower
    lat, lon, hd = 32.710157, -117.172008, 161.0
    frame_hero(lat, lon, hd)
    g = dem(lat, lon)[1]; zshift(g)
    block(HQ_RING, 9.0, "col", SAND, sea_local(235, hd), seed=1)
    tower(-14.0, -12.0)
    zpop(); unframe()
    for name, la, lo, h_, ring, H, st, wm in LST:
        frame_hero(la, lo, h_); g = dem(la, lo)[1]; zshift(g)
        c = centroid_of(ring)
        block(ring, H, st, wm, sea_local(225, h_), tile=4.8 if st == "off" else 2.0, penthouse=(st == "off"), seed=len(name))
        zpop(); unframe()

# ---------------- shore: seawall face down to the water + cap + rail ----------------
def seawall():
    sets = (( -280, -108), (92, 150))
    for (xa, xb) in sets:
        xs = [xa + 4.0 * i for i in range(int((xb - xa) / 4.0) + 1)]; edge = []
        for x in xs:
            y = -9.5
            while y > -60 and not sv_wet(x, y - 0.5): y -= 0.5
            edge.append(y)
        for i in range(len(xs) - 1):
            a_ = (xs[i], edge[i] + 0.15); b_ = (xs[i + 1], edge[i + 1] + 0.15)
            if a_[1] < -55 or b_[1] < -55: continue
            za, zb = sv_g(*a_) + 0.08, sv_g(*b_) + 0.08
            hint = (0, -1, 0)
            s.poly([(a_[0], a_[1] - 0.05, za + 0.04), (a_[0], a_[1] - 0.05, -1.2), (b_[0], b_[1] - 0.05, -1.2), (b_[0], b_[1] - 0.05, zb + 0.04)], CONCW,
                   hint=(b_[1] - a_[1] and -(b_[1] - a_[1]) * 0 or 0, -1, 0), uvs=[(0, za / 3), (0, -1.2 / 3), (4 / 3, -1.2 / 3), (4 / 3, zb / 3)])
            s.beam((a_[0], a_[1], za + 0.04), (b_[0], b_[1], zb + 0.04), 0.7, 0.2, CONC, tile=2.0)
            s.beam((a_[0], a_[1], za + 1.15), (b_[0], b_[1], zb + 1.15), 0.06, 0.06, METAL, tile=1.0)
            s.beam((a_[0], a_[1], za + 0.7), (b_[0], b_[1], zb + 0.7), 0.04, 0.04, METAL, tile=1.0)
            s.beam((a_[0], a_[1], za + 0.1), (a_[0], a_[1], za + 1.15), 0.07, 0.07, METAL, tile=1.0)
        # paver promenade strip behind the cap
        for i in range(len(xs) - 1):
            ye0, ye1 = edge[i] + 0.35, edge[i + 1] + 0.35
            pts = [(xs[i], ye0 + 6.0), (xs[i + 1], ye1 + 6.0), (xs[i + 1], ye1), (xs[i], ye0)]
            pts = [(x_, y_, sv_g(x_, y_) + 0.07) for x_, y_ in pts]
            s.poly(pts, PAVER, hint=(0, 0, 1), uvs=[(p[0] / 4.0, p[1] / 4.0) for p in pts])
        for x in xs[::3]:
            i = xs.index(x); y = edge[i] + 3.0; zshift(sv_g(x, y)); lamp(s, x, y); zpop()
        for x in xs[1::9]:
            i = xs.index(x); y = edge[i] + 4.5; zshift(sv_g(x, y)); palm(f, x, y, 7.5 + 2 * rr.random(), 0.3 * (rr.random() - 0.5), int(abs(x))); zpop()

frame_hero(*SV); seawall(); unframe()
buildings()

coll = bpy.context.scene.collection
objs = [b.build(coll), s.build(coll), f.build(coll)]
tris = 0
for o in objs:
    o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles); print("OBJ", o.name, len(o.data.loop_triangles))
print("TOTAL tris", tris)
export("seaport-north", A0, REPL, objs, os.path.join(HERE, "seaport-north.blend"))
if PREV:
    OUTP = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\seaport-north"
    os.makedirs(OUTP, exist_ok=True)
    def off(lat, lon, brg, d):
        t = math.radians(brg); return Anchor(lat, lon).latlon(d * math.sin(t), d * math.cos(t))
    HQ = (32.710157, -117.172008)
    shots = {"n100_hq": (off(*HQ, 235, 100), HQ, 3.0, 8.0), "n100_sv": (hero_ll(-30, -105, *SV), (32.7097, -117.1712), 3.0, 8.0),
             "n100_hot": (off(32.7089918, -117.1700142, 210, 100), (32.7089918, -117.1700142), 3.0, 10.0), "n300": (hero_ll(-30, -300, *SV), (32.7097, -117.1712), 3.0, 10.0)}
    for k, (cam, look, ch, lh) in shots.items():
        preview(A0, cam, look, os.path.join(OUTP, k + ".png"), cam_h=ch, look_h=lh, res=(1600, 900))
