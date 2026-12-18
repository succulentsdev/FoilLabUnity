"""system python: Cougar Bay (west shore of Lake CdA, by US-95) -> data/cougar.json for cougar_build.py and the game's runtime carve.

Sources: data/sat_z17_47.6643_-116.8288.jpg (Google satellite, zoom 17, 1024 css px wide = 800 px saved -> 1.0295 m / px, centre
47.6643 N -116.8288 W, high-water imagery); Grant's photos (creek meanders by US-95 at low water, reed wall along the water at summer
pool); Coeur d'Alene Press / Spokesman-Review photos of the bay's old log-boom pilings (long rows and 3-pile dolphins in open water).

The channel network follows the imagery but is widened (Grant: "enlarge the marsh so a small catamaran can comfortably float through"):
main channels ~34-38 m, branches 22-26 m (the game's grounding grid is 8 m world texels, so narrower would be patchy).
Everything here is pipeline-local metres (E, N) plus the web frame for the game; z = 0 is the lake (summer pool).
"""
import json, math, sys
from pathlib import Path
import numpy as np
from shapely.geometry import Polygon, LineString, Point, MultiPolygon
from shapely.ops import unary_union

HERE = Path(__file__).parent
sys.path.insert(0, r"C:\Users\Grant\Desktop\CDABlenderProject\pipeline"); sys.path.insert(0, str(HERE.parent / "cda-nic-west"))
from geo import Geo, load_config
from common import web

geo = Geo(load_config(Path(r"C:\Users\Grant\Desktop\CDABlenderProject\config.json")))
LAT0, LON0, MPX = 47.6643, -116.8288, 0.80428 * 1024 / 800


def px(x, y):
    lat = LAT0 + (300 - y) * MPX / 111320.0; lon = LON0 + (x - 400) * MPX / (111320.0 * math.cos(math.radians(LAT0)))
    e, n = geo.lonlat_to_local(lon, lat); return float(e), float(n)


def ll(lat, lon): e, n = geo.lonlat_to_local(lon, lat); return float(e), float(n)


# ---- traced in screenshot px -------------------------------------------------------------------------------------------------------
MARSH = [(336, -75), (332, 60), (318, 120), (290, 170), (250, 205), (215, 245), (185, 300), (160, 350), (140, 395), (175, 415), (225, 410),
         (232, 470), (225, 530), (260, 560), (330, 582), (390, 545), (450, 500), (520, 440), (590, 385), (650, 345), (705, 305), (712, 245), (672, 192), (628, 190),
         (588, 175), (530, 172), (495, 166), (470, 150), (455, 110), (440, 80), (420, 40), (404, -75)]   # SE + N ends: real open water the game DEM had as land
LAGOON = [(335, 385), (380, 350), (430, 330), (470, 320), (492, 290), (490, 250), (470, 238), (445, 272), (420, 312), (375, 342), (340, 362)]
CHANNELS = [   # (polyline px, width real m)
    ([(500, 165), (462, 222), (432, 285), (410, 335), (370, 375), (330, 410), (322, 450), (322, 520), (325, 590)], 38),   # main: bay -> lagoon -> south
    ([(322, 560), (380, 522), (440, 482), (500, 432), (560, 392), (612, 352), (652, 300), (700, 262)], 34),             # forest-edge channel back to the bay
    ([(325, 425), (290, 428), (255, 432), (222, 442)], 26),                                                              # west branch toward US-95
    ([(398, 346), (355, 320), (320, 294), (290, 264), (252, 232)], 26),                                                  # NW branch
    ([(290, 264), (262, 292), (238, 318)], 22),
    ([(462, 222), (420, 205), (385, 190), (348, 176), (340, 110), (346, 40), (356, -80)], 24),                           # north channel along the highway (duckweed strip)
    ([(445, 262), (412, 218), (392, 172), (402, 118)], 22),
]

marsh = Polygon([px(*p) for p in MARSH]).buffer(0)
water = [Polygon([px(*p) for p in LAGOON]).buffer(4, join_style=1),
         Polygon([px(*p) for p in [(638, 196), (672, 190), (712, 245), (705, 305), (650, 345), (618, 338), (636, 280)]])]   # SE bay arm between the reed island and the wooded point
for pl, w in CHANNELS: water.append(LineString([px(*p) for p in pl]).buffer(w / 2, cap_style=1, join_style=1))
water = unary_union(water).intersection(marsh.buffer(30))
reeds = marsh.difference(water.buffer(0.01))
rng = np.random.default_rng(1927)   # the year the Cougar Bay mill booms filled the bay, near enough
islands = [g for g in (reeds.geoms if isinstance(reeds, MultiPolygon) else [reeds]) if g.area > 120]
# tiny reed tussocks in the lagoon / bay mouth (from the imagery's islets)
for (x, y, r) in ((605, 175, 11), (432, 122, 9), (540, 182, 7), (512, 302, 6), (360, 368, 5)):
    c = Point(px(x, y)); islands.append(c.buffer(r, resolution=6))
print("marsh %.0f m2, water %.0f m2, %d reed islands" % (marsh.area, water.intersection(marsh).area, len(islands)))

# ---- pilings: long rows of old log-boom piles in the open bay NE of the marsh, plus 3-pile dolphins --------------------------------------
P0 = ll(47.6668, -116.8262)                    # open water off the marsh mouth (zoomed imagery)
brg = math.radians(22.0); ax = (math.sin(brg), math.cos(brg)); sd = (math.cos(brg), -math.sin(brg))
piles, dolphins = [], []
for r in range(-3, 4):                          # 7 rows, 34 m apart, 160-300 m long, a pile every ~7 m with rotted gaps
    L = 160 + 140 * rng.random(); off = (rng.random() - 0.5) * 60
    base = (P0[0] + sd[0] * r * 34, P0[1] + sd[1] * r * 34)
    t = -L / 2 + off
    while t < L / 2 + off:
        if rng.random() > 0.18:
            piles.append((base[0] + ax[0] * t + rng.normal(0, 0.25), base[1] + ax[1] * t + rng.normal(0, 0.25)))
        if rng.random() < 0.12:
            dolphins.append((base[0] + ax[0] * t + sd[0] * 2.5, base[1] + ax[1] * t + sd[1] * 2.5))
        t += 6.0 + rng.random() * 2.5
# a second, older field closer to the marsh edge (shorter rows, more missing)
P1 = px(560, 60)
for r in range(-2, 3):
    base = (P1[0] + sd[0] * r * 28, P1[1] + sd[1] * r * 28); L = 90 + 60 * rng.random(); t = -L / 2
    while t < L / 2:
        if rng.random() > 0.35: piles.append((base[0] + ax[0] * t, base[1] + ax[1] * t))
        t += 7.0 + rng.random() * 3

# game water mask check (mid DEM, web frame): drop anything that lands on game land or inside the reeds
from PIL import Image; import io
FL = HERE.parent.parent.parent
mid = np.array(Image.open(io.BytesIO(open(FL / "Assets/FoilLab/Data/Baked/cda-mid.png.bytes", "rb").read())).convert("RGBA")).astype(int)
WAT = mid[..., 2] > 127; HALF = 8000 * 0.7; PXW = 2 * HALF / 1024


def game_water(e, n):
    wx, wz = web(e, n); c = int((wx + HALF) / PXW); r = int((wz + HALF) / PXW)
    return 0 <= r < 1024 and 0 <= c < 1024 and bool(WAT[r, c])


carve_area = marsh.buffer(6)
ok = lambda p: (game_water(*p) or carve_area.contains(Point(p))) and not any(i.buffer(2).contains(Point(p)) for i in islands)
n0 = len(piles); piles = [p for p in piles if ok(p)]; dolphins = [p for p in dolphins if ok(p)]
print("pilings %d kept of %d, dolphins %d" % (len(piles), n0, len(dolphins)))

# ---- deadwood: floating logs (along reed walls, in the lagoon, jammed against piling rows), snags and root-wad stumps ---------------------
def edge_points(k, inset):
    out = []
    for _ in range(k):
        isl = islands[rng.integers(0, len(islands))]
        if isl.area < 400: continue
        ring = isl.exterior; p = ring.interpolate(rng.random() * ring.length)
        q = ring.interpolate((ring.project(p) + 1.0) % ring.length); tx, ty = q.x - p.x, q.y - p.y; l = math.hypot(tx, ty) + 1e-9
        cand = (p.x + ty / l * inset, p.y - tx / l * inset)        # CCW ring: (ty, -tx) points outward
        probe = Point(p.x + ty / l * 6, p.y - tx / l * 6)            # only reed edges that face open water (not the marsh's land-side rim)
        if inset > 0 and not (water.contains(probe) or (game_water(probe.x, probe.y) and not marsh.contains(probe))): continue
        out.append((cand[0], cand[1], math.atan2(ty, tx)))
    return out

logs = []
for (x, y, a) in edge_points(600, 2.5):
    logs.append(dict(e=x, n=y, yaw=a + rng.normal(0, 0.35), L=float(5 + 9 * rng.random()), r=float(0.22 + 0.25 * rng.random()), sink=float(0.35 + 0.4 * rng.random())))
for p in rng.choice(len(piles), size=min(45, len(piles)), replace=False):
    x, y = piles[p]; logs.append(dict(e=x + rng.normal(0, 3), n=y + rng.normal(0, 3), yaw=float(brg + rng.normal(math.pi / 2, 0.5)), L=float(6 + 8 * rng.random()), r=float(0.25 + 0.2 * rng.random()), sink=float(0.4 + 0.3 * rng.random())))
snags = [dict(e=x, n=y, h=float(3 + 9 * rng.random()), r=float(0.18 + 0.2 * rng.random()), lean=float(rng.normal(0, 0.12)), yaw=float(rng.random() * 6.28))
         for (x, y, _) in edge_points(45, -3.0)]
stumps = [dict(e=x, n=y, r=float(0.35 + 0.3 * rng.random()), yaw=float(rng.random() * 6.28)) for (x, y, _) in edge_points(200, 1.2)]

# ---- tall grass clumps (Grant's Grass+Set.blend pampas clump): along every reed edge that faces water, straddling the reed wall, plus loose
# clumps standing in the shallows just off it. Each: (e, n, yaw, height m).
grass = []
from shapely.geometry.polygon import orient
for isl in islands:
    ring = orient(isl, 1.0).exterior; L = ring.length; t = rng.random() * 5   # CCW: (ty, -tx) is the outward normal
    while t < L:
        p = ring.interpolate(t); q = ring.interpolate((t + 1.0) % L); tx, ty = q.x - p.x, q.y - p.y; l = math.hypot(tx, ty) + 1e-9
        probe = Point(p.x + ty / l * 6, p.y - tx / l * 6)
        if water.contains(probe) or (game_water(probe.x, probe.y) and not marsh.contains(probe)):
            o = rng.uniform(0.2, 1.8); grass.append([round(p.x + ty / l * o, 2), round(p.y - tx / l * o, 2), round(rng.random() * 6.283, 3), round(rng.uniform(1.7, 2.8), 2)])
            if rng.random() < 0.0:
                o = rng.uniform(-2.5, -0.8); grass.append([round(p.x + ty / l * o, 2), round(p.y - tx / l * o, 2), round(rng.random() * 6.283, 3), round(rng.uniform(1.9, 2.9), 2)])
            if rng.random() < 0.15:
                o = rng.uniform(3.0, 7.0); grass.append([round(p.x + ty / l * o, 2), round(p.y - tx / l * o, 2), round(rng.random() * 6.283, 3), round(rng.uniform(1.2, 2.0), 2)])
        t += rng.uniform(4.0, 6.0)
print("grass clumps", len(grass))

wpoly = lambda g: [[round(v, 2) for v in web(x, y)] for (x, y) in list(g.exterior.coords)[:-1]]
out = dict(
    marsh=[list(map(lambda v: round(v, 2), p)) for p in list(marsh.exterior.coords)[:-1]],
    islands=[dict(outer=[[round(a, 2), round(b, 2)] for a, b in list(g.exterior.coords)[:-1]],
                  holes=[[[round(a, 2), round(b, 2)] for a, b in list(h.coords)[:-1]] for h in g.interiors]) for g in islands],
    piles=[[round(a, 2), round(b, 2)] for a, b in piles], dolphins=[[round(a, 2), round(b, 2)] for a, b in dolphins],
    logs=logs, snags=snags, stumps=stumps, grass=grass,
    # web frame, for the game's carve (ground under the marsh lowered, DEM marked water, shore field rewritten from these)
    carve=dict(marsh=[v for q in wpoly(marsh.buffer(8)) for v in q], reeds=[dict(p=[v for q in wpoly(g) for v in q]) for g in islands]),   # flat x,z lists (Unity JsonUtility)
)
(HERE / "data").mkdir(exist_ok=True)
json.dump(out, open(HERE / "data" / "cougar.json", "w"))
print("wrote data/cougar.json: %d islands, %d piles, %d dolphins, %d logs, %d snags, %d stumps" % (len(islands), len(piles), len(dolphins), len(logs), len(snags), len(stumps)))

if "--plot" in sys.argv:
    import matplotlib; matplotlib.use("Agg"); import matplotlib.pyplot as plt
    f, ax_ = plt.subplots(figsize=(10, 10))
    sat = Image.open(HERE / "data" / "sat_z17_47.6643_-116.8288.jpg"); c0, c1 = px(0, 600), px(800, 0)
    ax_.imshow(sat, extent=(c0[0], c1[0], c0[1], c1[1]))
    for g in islands: ax_.fill(*g.exterior.xy, color=(0.55, 0.7, 0.3, 0.55), lw=0.5, ec="k")
    ax_.plot(*marsh.exterior.xy, "y-", lw=1)
    if piles: ax_.plot(*zip(*piles), "r.", ms=2)
    if dolphins: ax_.plot(*zip(*dolphins), "m^", ms=4)
    for l in logs: ax_.plot([l["e"] - math.cos(l["yaw"]) * l["L"] / 2, l["e"] + math.cos(l["yaw"]) * l["L"] / 2], [l["n"] - math.sin(l["yaw"]) * l["L"] / 2, l["n"] + math.sin(l["yaw"]) * l["L"] / 2], "-", color="saddlebrown", lw=1.5)
    ax_.set_aspect("equal"); ax_.set_xlim(c0[0] - 50, c1[0] + 300); ax_.set_ylim(c0[1] - 50, c1[1] + 400)
    f.savefig(HERE.parent.parent / "captures" / "cougar-bay" / "plan.png", dpi=110, bbox_inches="tight")
    print("plot saved")
