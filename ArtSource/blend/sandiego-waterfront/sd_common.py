"""Shared helpers for the Blender-modelled San Diego landmarks (runs inside Blender, D:/Blender/blender.exe).

Contract (Assets/FoilLab/Runtime/Landmarks/SanDiegoAssets.cs reads it):
  - one landmark per <id>.glb + <id>.json in Assets/StreamingAssets/landmarks/sandiego-assets/
  - model in REAL metres: X east, Y north, Z up, origin at the manifest anchor (lat, lon), Z = 0 = the bay's water line (DEM datum).
    Ground, quay and seawall heights come from dem() so the asset sits on the game's terrain.
  - the game scales by 0.7 and places the anchor; "replaces" lists hero names (Tools/VenueBake hero bake) that stop drawing.
  - glTF only carries image textures: every material needs Principled BSDF inputs fed by images (or flat values), no procedural nodes.

Use:
  import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from sd_common import *
  A = Anchor(32.70866, -117.17007)            # landmark origin
  x, y = A.xy(32.7090, -117.1702)              # lat / lon -> local metres
  wet, h = dem(32.7090, -117.1702)             # terrain: water flag, real height (m) above the water line
  ... model ...
  export("seaport-village", A, ["Seaport Village", "Seaport Village East Shops"], objects)
  preview("seaport-village", cam_latlon=(32.7080, -117.1730), look_latlon=(32.7088, -117.1705), out_png=...)
"""
import bpy, json, math, os

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "StreamingAssets", "landmarks", "sandiego-assets")
AREAS = os.path.join(ROOT, "Assets", "FoilLab", "Data", "Baked", "areas")
R = 6371000.0
F_LAT, F_LON, F_BEAR, S = 32.709, -117.182, 202.5, 0.7      # VenueCatalog sandiego frame (GeoFrame), world scale


class Anchor:
    def __init__(self, lat, lon): self.lat, self.lon = lat, lon
    def xy(self, lat, lon):
        """Local metres (east, north) of a lat / lon from this anchor."""
        return (math.radians(lon - self.lon) * R * math.cos(math.radians(self.lat)), math.radians(lat - self.lat) * R)
    def latlon(self, x, y):
        return (self.lat + math.degrees(y / R), self.lon + math.degrees(x / (R * math.cos(math.radians(self.lat)))))


# ---- DEM (same decode as Tools/VenueBake/preview_sandiego_waterfront.py and TerrainQueries): near level, half 1600 m; mid level fallback ----
_dems = {}
def _load(name, half):
    if name in _dems: return _dems[name]
    p = os.path.join(AREAS, name)
    if not os.path.exists(p): _dems[name] = None; return None
    img = bpy.data.images.load(p, check_existing=True); img.colorspace_settings.name = "Non-Color"
    _dems[name] = (img.size[0], img.size[1], list(img.pixels), half); return _dems[name]

def _web(lat, lon):
    b = math.radians(F_BEAR); e = math.radians(lon - F_LON) * R * math.cos(math.radians(F_LAT)); n = math.radians(lat - F_LAT) * R
    return (e * math.sin(b) + n * math.cos(b)) * S, (e * math.cos(b) - n * math.sin(b)) * S

def dem(lat, lon):
    """(is_water, real height m above the water line) as the game's terrain reads it. Uses the near DEM, else the mid DEM if present."""
    x, z = _web(lat, lon)
    for name, half in (("sandiego-near.png.bytes", 1600 * S), ("sandiego-mid.png.bytes", 8000 * S)):   # bake_venue_dem.py LEVELS: near 1600 geo m / 1024 px (3.1 m), mid 8000 / 1024 (15.6 m)
        d = _load(name, half)
        if d is None: continue
        W, H, PX, hf = d
        if abs(x) > hf or abs(z) > hf: continue
        P = 2 * hf / W; i = min(W - 1, max(0, int((x + hf) // P))); j = min(H - 1, max(0, int((z + hf) // P)))
        k = ((H - 1 - j) * W + i) * 4
        r, g, bl = (round(PX[k + c] * 255) for c in range(3))
        return bl > 127, (r * 256 + g) / 10 - 200
    return True, 0.0


# ---- export -----------------------------------------------------------------------------------------------------------------------------
def export(asset_id, anchor, replaces, objects, blend_path=None):
    """Writes <OUT>/<asset_id>.glb (selected objects, Y-up glTF, modifiers applied) and <asset_id>.json; saves the master .blend if given."""
    os.makedirs(OUT, exist_ok=True)
    if blend_path: bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects: o.select_set(True)
    glb = os.path.join(OUT, asset_id + ".glb")
    bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", use_selection=True, export_yup=True, export_apply=True,
                              export_texcoords=True, export_normals=True, export_materials="EXPORT", export_image_format="AUTO")
    with open(os.path.join(OUT, asset_id + ".json"), "w") as f:
        json.dump({"version": 1, "lat": anchor.lat, "lon": anchor.lon, "replaces": list(replaces)}, f, indent=1)
    tris = sum(len(o.data.loop_triangles) if (o.type == "MESH" and (o.data.calc_loop_triangles() or True)) else 0 for o in objects)
    print("EXPORT", asset_id, glb, "objects", len(objects), "tris", tris)
    return glb


# ---- preview: boat-eye render (3 m) like the game's 100 m-offshore check -------------------------------------------------------------------
def preview(anchor, cam_latlon, look_latlon, out_png, cam_h=3.0, look_h=15.0, sun_elev=10.0, sun_az=250.0, lens=32, res=(1920, 1080)):
    sc = bpy.context.scene
    cx, cy = anchor.xy(*cam_latlon); lx, ly = anchor.xy(*look_latlon)
    cam = bpy.data.objects.new("preview_cam", bpy.data.cameras.new("preview_cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = (cx, cy, cam_h); cam.data.lens = lens; cam.data.clip_end = 20000
    d = (lx - cx, ly - cy, look_h - cam_h); L = math.sqrt(sum(c * c for c in d))
    cam.rotation_euler = (math.acos(-d[2] / L), 0.0, math.atan2(d[1], d[0]) - math.pi / 2)   # a Blender camera looks down -Z: pitch 0 = straight down, 90 deg = level
    sun = bpy.data.objects.new("preview_sun", bpy.data.lights.new("preview_sun", "SUN")); sun.data.energy = 4.0; sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(90 - sun_elev), 0, math.radians(180 - sun_az))
    w = bpy.data.worlds.new("preview_world"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.42, 0.58, 0.8, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    if "preview_water" not in bpy.data.objects:   # flat water plane at z = 0
        me = bpy.data.meshes.new("preview_water"); s = 3000
        me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
        wo = bpy.data.objects.new("preview_water", me); sc.collection.objects.link(wo)
        m = bpy.data.materials.new("preview_water"); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (0.02, 0.05, 0.08, 1); b.inputs["Roughness"].default_value = 0.08; me.materials.append(m)
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else ("BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "CYCLES")
    sc.render.resolution_x, sc.render.resolution_y = res; sc.render.filepath = out_png
    bpy.ops.render.render(write_still=True)
    for o in (cam, sun): bpy.data.objects.remove(o, do_unlink=True)
    print("PREVIEW", out_png)
