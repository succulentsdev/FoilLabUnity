# preview_sandiego_waterfront.py: boat-height Blender renders of the North Embarcadero for a San Diego hero bake (before / after checks
# without Unity). Loads an FLHS file (blender_sandiego_heroes.py), the near DEM's land mask and heights (Assets/FoilLab/Data/Baked/areas),
# and the cached OpenFreeMap building footprints (Tools/VenueBake/cache/mvt, never fetched here) minus those under a hero keep-out, as the
# game does. Also checks that every hero vertex lies inside its keep-out (SanDiegoHeroTests) and prints per-hero triangle counts.
# Run: blender -b --factory-startup -P preview_sandiego_waterfront.py -- <heroes.bytes> <out_dir>
import bpy, math, os, struct, sys

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, HERE)
import mvt

R = 6371000.0; LAT0, LON0 = 32.7190, -117.1745                     # preview origin (Blender x east, y north, metres)
MLAT = R * math.pi / 180; MLON = MLAT * math.cos(math.radians(LAT0))
def xy(lat, lon): return ((lon - LON0) * MLON, (lat - LAT0) * MLAT)
BOX = (32.7085, 32.7285, -117.1800, -117.1660)                      # lat0, lat1, lon0, lon1

# ---- hero bake ----------------------------------------------------------------------------------------------------------------------------
def read_flhs(p):
    b = open(p, "rb").read(); o = 0
    assert b[:4] == b"FLHS"; o = 4; ver, n = struct.unpack_from("<IH" if struct.unpack_from("<I", b, o)[0] == 2 else "<IB", b, o); o += 6 if ver == 2 else 5
    hs = []
    for _ in range(n):
        ln, = struct.unpack_from("<H", b, o); o += 2; name = b[o:o + ln].decode(); o += ln
        lat, lon, hd, kx, ky, wat = struct.unpack_from("<ddfffB", b, o); o += struct.calcsize("<ddfffB")
        ng, = struct.unpack_from("<B", b, o); o += 1; groups = []
        for _ in range(ng):
            ln, = struct.unpack_from("<H", b, o); o += 2; g = b[o:o + ln].decode(); o += ln
            nv, = struct.unpack_from("<I", b, o); o += 4; V = [struct.unpack_from("<6f", b, o + 24 * i) for i in range(nv)]; o += 24 * nv
            ni, = struct.unpack_from("<I", b, o); o += 4; I = struct.unpack_from("<%dI" % ni, b, o); o += 4 * ni
            groups.append((g, V, I))
        hs.append(dict(name=name, lat=lat, lon=lon, heading=hd, kx=kx, ky=ky, water=bool(wat), groups=groups))
    assert o == len(b), "trailing bytes"
    return hs

heroes = read_flhs(SRC)
for h in heroes:
    tris = sum(len(I) // 3 for _, _, I in h["groups"]); bad = 0
    for _, V, I in h["groups"]:
        for v in V:
            if abs(v[0]) > h["kx"] + 1 or abs(v[1]) > h["ky"] + 1 or v[2] >= 170: bad += 1
        assert all(i < len(V) for i in I)
    print("HERO %-40s tris %6d  keep-out violations %d" % (h["name"], tris, bad))
print("HERO total tris", sum(len(I) // 3 for h in heroes for _, _, I in h["groups"]))

def keep_contains(lat, lon):
    for h in heroes:
        ex, ny = (lon - h["lon"]) * MLON, (lat - h["lat"]) * MLAT; a = math.radians(h["heading"])
        u = (math.sin(a), math.cos(a)); v = (math.sin(a - math.pi / 2), math.cos(a - math.pi / 2))
        if abs(ex * u[0] + ny * u[1]) < h["kx"] and abs(ex * v[0] + ny * v[1]) < h["ky"]: return True
    return False

# ---- near DEM (Tools/VenueBake frame: 32.709, -117.182, bearing 202.5, world scale 0.7, geo half 1600 m) ---------------------------------
img = bpy.data.images.load(os.path.join(ROOT, "Assets", "FoilLab", "Data", "Baked", "areas", "sandiego-near.png.bytes"))
img.colorspace_settings.name = "Non-Color"
W, H = img.size; PX = list(img.pixels)
def dem(lat, lon):
    """(is water, real height m) from the near level, as TerrainQueries reads it."""
    b = math.radians(202.5); e = math.radians(lon + 117.182) * R * math.cos(math.radians(32.709)); n = math.radians(lat - 32.709) * R
    x, z = (e * math.sin(b) + n * math.cos(b)) * 0.7, (e * math.cos(b) - n * math.sin(b)) * 0.7
    half = 1600 * 0.7; P = 2 * half / W
    i = min(W - 1, max(0, int((x + half) // P))); j = min(H - 1, max(0, int((z + half) // P)))
    k = ((H - 1 - j) * W + i) * 4                                   # Blender rows are bottom-up
    r, g, bl = (round(PX[k + c] * 255) for c in range(3))
    return bl > 127, (r * 256 + g) / 10 - 200

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
def mat(name, rgb, rough=0.8, metal=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True; p = m.node_tree.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = (*rgb, 1); p.inputs["Roughness"].default_value = rough; p.inputs["Metallic"].default_value = metal
    return m
def obj(name, verts, faces, m):
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces); me.validate(); me.materials.append(m)
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob); return ob

# land: top quads on a 5 m grid with a seawall face wherever a land cell borders water
step = 5.0; lat_n = int((BOX[1] - BOX[0]) * MLAT / step); lon_n = int((BOX[3] - BOX[2]) * MLON / step)
grid = [[dem(BOX[0] + (j + 0.5) * step / MLAT, BOX[2] + (i + 0.5) * step / MLON) for i in range(lon_n)] for j in range(lat_n)]
V, F = [], []
x0, y0 = xy(BOX[0], BOX[2])
for j in range(lat_n):
    for i in range(lon_n):
        wet, hh = grid[j][i]
        if wet: continue
        z = max(hh, 1.8); xa, ya = x0 + i * step, y0 + j * step; b = len(V)
        V += [(xa, ya, z), (xa + step, ya, z), (xa + step, ya + step, z), (xa, ya + step, z)]; F.append((b, b + 1, b + 2, b + 3))
        for di, dj, e in ((1, 0, (1, 2)), (-1, 0, (3, 0)), (0, 1, (2, 3)), (0, -1, (0, 1))):
            ii, jj = i + di, j + dj
            if 0 <= ii < lon_n and 0 <= jj < lat_n and grid[jj][ii][0]:
                p, q = V[b + e[0]], V[b + e[1]]; c = len(V); V += [p, q, (q[0], q[1], -2), (p[0], p[1], -2)]; F.append((c + 1, c, c + 3, c + 2))
obj("land", V, F, mat("land", (0.30, 0.29, 0.26), 0.9))
obj("water", [(-4000, -4000, 0), (4000, -4000, 0), (4000, 4000, 0), (-4000, 4000, 0)], [(0, 1, 2, 3)], mat("water", (0.02, 0.05, 0.06), 0.12))

# OSM building boxes (the skyline the game draws), minus footprints under a hero keep-out
V, F = [], []; z = 14; n2 = 2 ** z; dropped = 0
def tile(lat, lon): return int((lon + 180) / 360 * n2), int((1 - math.asinh(math.tan(math.radians(lat))) / math.pi) / 2 * n2)
tx0, ty1 = tile(BOX[0], BOX[2]); tx1, ty0 = tile(BOX[1], BOX[3])
for tx in range(tx0, tx1 + 1):
    for ty in range(ty0, ty1 + 1):
        if not (mvt.CACHE / str(z) / str(tx) / f"{ty}.pbf").exists(): continue
        L = mvt.layers(mvt.fetch(z, tx, ty), {"building"})
        if "building" not in L: continue
        ext, fl = L["building"]
        for props, gt, parts in fl:
            for ring in parts:
                if len(ring) < 4 or mvt.ring_area(ring) <= 0: continue
                ll = [(math.degrees(math.atan(math.sinh(math.pi * (1 - 2 * (ty + py / ext) / n2)))), (tx + px / ext) / n2 * 360 - 180) for px, py in ring[:-1]]
                cl = sum(p[0] for p in ll) / len(ll); co = sum(p[1] for p in ll) / len(ll)
                if not (BOX[0] < cl < BOX[1] and BOX[2] < co < BOX[3]): continue
                if keep_contains(cl, co): dropped += 1; continue
                wet, hh = dem(cl, co); base = 0.0 if wet else max(hh, 1.8); top = base + float(props.get("render_height", 5))
                pts = [xy(*p) for p in ll]
                if sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts))) < 0: pts.reverse()
                b = len(V); k = len(pts)
                V += [(p[0], p[1], base - 1) for p in pts] + [(p[0], p[1], top) for p in pts]
                F.append(tuple(range(b + k, b + 2 * k)))
                for i in range(k): F.append((b + i, b + (i + 1) % k, b + k + (i + 1) % k, b + k + i))
print("OSM building faces", len(F), "; footprints under keep-outs dropped:", dropped)
obj("osm buildings", V, F, mat("osm", (0.36, 0.35, 0.33), 0.85))

# heroes: the linear vertex-colour albedos of VenueHeroes.Flat
FLAT = {"stone": (.45, .40, .33), "metal": (.017, .020, .024), "concrete": (.323, .305, .270), "steel": (.069, .080, .098), "deck": (.027, .032, .039),
        "paint": (.40, .39, .35), "fabric": (.62, .62, .60), "darkglass": (.012, .016, .021), "roof": (.147, .144, .136), "glass": (.06, .08, .10),
        "precast": (.45, .40, .33), "sand": (.578, .412, .254), "window": (.030, .020, .014), "terracotta": (.515, .162, .080), "stucco": (.871, .807, .681), "wood": (.061, .034, .021)}
mats = {g: mat("FL_" + g, c, 0.12 if g in ("glass", "darkglass") else 0.45 if g in ("metal", "steel") else 0.75, 0.6 if g in ("metal", "steel") else 0.0) for g, c in FLAT.items()}
for h in heroes:
    if h["name"] == "USS Midway": continue                           # VenueProps draws the Midway glb, not this hero
    cx, cy = xy(h["lat"], h["lon"]); a = math.radians(90 - h["heading"]); c, s = math.cos(a), math.sin(a)
    base = 0.0 if h["water"] else max(dem(h["lat"], h["lon"])[1], 1.8)
    for g, Vg, I in h["groups"]:
        verts = [(cx + c * v[0] - s * v[1], cy + s * v[0] + c * v[1], base + v[2]) for v in Vg]
        obj(h["name"] + " " + g, verts, [tuple(I[k:k + 3]) for k in range(0, len(I), 3)], mats.get(g, mats["concrete"]))

# ---- light, cameras (2.5 m above the water: a boat's cockpit) and renders ---------------------------------------------------------------------
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.50, 0.64, 0.82, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.45
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 3.5; sc.collection.objects.link(sun); sun.rotation_euler = (math.radians(50), 0, math.radians(200))
engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "CYCLES"
sc.render.resolution_x, sc.render.resolution_y = 1600, 900
sc.view_settings.view_transform = "Standard"
os.makedirs(OUT, exist_ok=True)
for name, (la, lo), (tla, tlo), lens in (("museum_from_bay", (32.71930, -117.17830), (32.72070, -117.17420), 40),
                                         ("embarcadero_from_bstreet", (32.71640, -117.17860), (32.72250, -117.17380), 32),
                                         ("star_of_india_close", (32.71965, -117.17560), (32.72060, -117.17380), 28)):
    cam = bpy.data.objects.new(name, bpy.data.cameras.new(name)); sc.collection.objects.link(cam); sc.camera = cam
    px, py = xy(la, lo); tx, ty = xy(tla, tlo); cam.location = (px, py, 2.5); cam.data.lens = lens; cam.data.clip_end = 20000
    cam.rotation_euler = (math.radians(88), 0, math.atan2(ty - py, tx - px) - math.pi / 2)
    sc.render.filepath = os.path.join(OUT, name + ".png"); bpy.ops.render.render(write_still=True)
    print("RENDER", sc.render.filepath)
