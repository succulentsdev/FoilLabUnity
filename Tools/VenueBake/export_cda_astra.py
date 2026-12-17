"""Astra's Sailborne-CDA.blend -> Assets/StreamingAssets/landmarks/cda-astra/ (CdaAstra.cs loads it).

  python -I Tools/VenueBake/export_cda_astra.py [path/to/Sailborne-CDA.blend]

Needs pyproj (the CDA pipeline's) and Blender (D:/Blender/blender.exe). The pipeline-local frame (E, N from config.json's origin) maps to the
CDA web frame the same way export_sim_dem.py / export_sim_buildings.py do: lat / lon, then areas.js's frame (origin 47.67251, -116.80418,
bearing 100) x 0.7. The affine is written to the manifest and baked into the glb vertices by blender_cda_astra.py.
"""
import json, math, os, subprocess, sys, tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
PIPE = Path(r"C:\Users\Grant\Desktop\CDABlenderProject")
BLEND = Path(sys.argv[1]) if len(sys.argv) > 1 else PIPE / "exports" / "Sailborne-CDA-20261217" / "Sailborne-CDA.blend"
BLENDER = os.environ.get("BLENDER", r"D:\Blender\blender.exe")
OUT = ROOT / "Assets" / "StreamingAssets" / "landmarks" / "cda-astra"

sys.path.insert(0, str(PIPE / "pipeline"))
from geo import Geo, load_config  # noqa: E402

cfg = load_config(PIPE / "config.json"); geo = Geo(cfg)
R, B, LAT0, LON0, S = 6371000.0, math.radians(100.0), 47.67251, -116.80418, 0.7


def web(E, N):
    lon, lat = geo.local_to_lonlat(E, N)
    e = math.radians(lon - LON0) * R * math.cos(math.radians(LAT0)); n = math.radians(lat - LAT0) * R
    return (e * math.sin(B) + n * math.cos(B)) * S, (e * math.cos(B) - n * math.sin(B)) * S


# the affine is a similarity to ~0.3 %; fit it at the waterfront (resort / NIC / Independence Point), where the heroes are
cx, cn = 350.0, -150.0
x0, z0 = web(cx, cn); x1, z1 = web(cx + 1000, cn); x2, z2 = web(cx, cn + 1000)
a, c = (x1 - x0) / 1000, (z1 - z0) / 1000; b, d = (x2 - x0) / 1000, (z2 - z0) / 1000
aff = dict(a=a, b=b, c=c, d=d, tx=x0 - a * cx - b * cn, tz=z0 - c * cx - d * cn)
OUT.mkdir(parents=True, exist_ok=True)
affp = Path(tempfile.gettempdir()) / "cda_astra_affine.json"; affp.write_text(json.dumps(aff))
print("affine", aff)
subprocess.run([BLENDER, "-b", str(BLEND), "--python", str(HERE / "blender_cda_astra.py"), "--", str(affp), str(OUT)], check=True)


def mask_foliage(path, cutoff=0.4):
    """Leaf cards export as BLEND (sorted, no shadows, a mess instanced): make them alpha-tested like every other foliage in the game."""
    b = path.read_bytes(); jl = int.from_bytes(b[12:16], "little"); j = json.loads(b[20:20 + jl])
    n = 0
    for m in j.get("materials", []):
        if m.get("alphaMode") == "BLEND": m["alphaMode"] = "MASK"; m["alphaCutoff"] = cutoff; n += 1
    js = json.dumps(j, separators=(",", ":")).encode(); js += b" " * (-len(js) % 4)
    rest = b[20 + jl:]
    path.write_bytes(b[:8] + (len(rest) + len(js) + 20).to_bytes(4, "little") + len(js).to_bytes(4, "little") + b"JSON" + js + rest)
    print("alpha-tested", n, "materials in", path.name)


for f in ("cda-astra-trees.glb", "cda-astra-protos.glb"):
    if (OUT / f).exists(): mask_foliage(OUT / f)
