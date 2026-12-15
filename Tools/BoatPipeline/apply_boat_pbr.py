#!/usr/bin/env python3
"""Apply the BoatPBR scanned detail sets to a boat .blend master.

The Unity side (BoatLitPbrPacker.cs / BoatMaterialDetails.cs) packs each scan
as <name>_BoatDetail.png: RG slope (0.5-centred, p99 = 1), B roughness offset
about the scan mean, A cavity. This tool reconstructs glTF-compatible maps
from that packing (see workspace/boatpbr/PACKING.md for evidence/assumptions)
and wires them into each material's Principled BSDF:

  TexCoord(UV0) -> Mapping(scale) -> Normal image -> Normal Map -> Normal
                                  -> ORM image -> SeparateColor
                                       G -> Roughness, B -> Metallic,
                                       R -> glTF Material Output "Occlusion"
                                            (+ Multiply into Base Color when
                                             the base is an image, so cavity
                                             also shows in Blender renders)

Base Color (livery/carbon/net image or flat tint) is preserved, except flat
solar materials which take the scan albedo (tramp/rope tints are intentional
— orange Hobie tramp, black PBO — so their scan albedo is not imposed). Nodes created here are
named BoatPBR_* and materials are tagged with boatpbr_* custom properties, so
re-running replaces the previous wiring instead of stacking it (idempotent).

Usage:
  python3 Tools/BoatPipeline/apply_boat_pbr.py hobie-16 --dry-run
  python3 Tools/BoatPipeline/apply_boat_pbr.py hobie-16            # in place
  python3 Tools/BoatPipeline/apply_boat_pbr.py --master path/to/x_master.blend \
      --out /tmp/x_pbr.blend --report /tmp/x_pbr.json

Derived textures go to ArtSource/blend/_pbr/ (shared, --pbr-dir to override)
and are referenced relative to the output .blend. Source scans are read from
Tools/BoatPipeline/workspace/boatpbr/ (--pbr-src). No commit/push is done.
"""
from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import statistics
import subprocess
import sys
from pathlib import Path

PIPE_DIR = Path(__file__).resolve().parent
REPO_ROOT = PIPE_DIR.parent.parent
DEFAULT_SRC = PIPE_DIR / "workspace" / "boatpbr"
DEFAULT_PBR_DIR = REPO_ROOT / "ArtSource" / "blend" / "_pbr"
VERSION = 1

# class -> (default set, tiles/m, normal strength, roughness amp, cavity w,
#           albedo replaces flat base?)
CLASSES = {
    "gelcoat": ("fiberglass", 1.8, 0.25, 0.8, 0.0, False),
    "carbon": ("weavepatterntrampolinefabric", 8.0, 0.35, 0.8, 0.15, False),
    "metal": ("mattemetal", 5.0, 0.5, 1.5, 0.2, False),
    "nonskid": ("diamondshapedgriptexture", 12.0, 0.8, 1.0, 0.4, False),
    "tramp": ("alttrampolinefabric", 14.0, 0.9, 1.5, 0.5, False),
    "rope": ("standardrope", 20.0, 0.9, 1.5, 0.35, False),
    "solar": ("solarpaneltexture", 1.2, 0.3, 1.0, 0.2, True),
    # teak/wood: no BoatPBR set exists; classified "keep" below.
}

SCALE_CAP = {"gelcoat": 40.0, "carbon": 32.0, "metal": 32.0,
             "nonskid": 48.0, "tramp": 48.0, "rope": 48.0, "solar": 8.0}

KEEP_RE = re.compile(
    r"sail|glass|window|screen|decal|interior|antifoul|teak|wood|mahogany|"
    r"sock|chute|footstrap|hiking|batten|comptip|visor|tint|cove_gold|"
    r"launcher|jib_window|jib_yellow|accent|crew|helmet|skin|wing_livery|wing_etnz|jib_etnz")


def classify(name: str, base_image: str | None, base_rgb, metallic: float):
    """Return (class, set_name or None, reason). Pure; unit-testable."""
    n = name.lower()
    img = (base_image or "").lower()
    lum = max(base_rgb[:3]) if base_rgb else 0.0

    if KEEP_RE.search(n):
        return "keep", None, "keep-list (sail/glass/teak/wood/decal/…)"
    if "solar" in n:
        return "solar", "solarpaneltexture", "name"
    if "lacing" in n or "strap" in n:
        return "rope", "standardrope", "lacing/strap"
    if "tramp" in n or re.search(r"(^|_)net(_|$)|net_", n):
        return "tramp", "alttrampolinefabric", "tramp/net"
    if re.search(r"wire|shroud|stay|lifeline|rigging", n):
        return "rope", "steelcable", "wire/rigging"
    if re.search(r"line|rope|braid|pbo|sheet", n):
        return "rope", "standardrope", "line/rope"
    if re.search(r"nonskid|non_skid|non-skid", n):
        return "nonskid", "diamondshapedgriptexture", "moulded nonskid"
    if re.search(r"eva|deckpad|deck_pad|grip_pad|_pad", n):
        return "nonskid", "foamornonslipmaterial", "EVA/pad"
    if "grip" in n:
        return "nonskid", "gripmaterial_0020_2k_FMNYNn", "grip"
    if "carbon" in img:
        return "carbon", CLASSES["carbon"][0], "carbon basecolor image"
    if re.search(r"foil|rudder|dagger|centerboard|keel|appendage", n) and lum > 0.5 \
            and not base_image:
        return "gelcoat", "fiberglass", "white foil/blade"
    if re.search(r"carbon|foil|rudder|blade|flap_panel|jib_panel|wing_rib|wing_lower|"
                 r"wing_tip|gloss_black|trim", n):
        return "carbon", CLASSES["carbon"][0], "carbon/foil"
    if re.search(r"stainless|polished|titanium|chrome|(^|_)steel(_|$)", n):
        return "metal", "polishedaluminum", "polished/stainless"
    if "scratched" in n:
        return "metal", "scratchedaluminum", "scratched"
    if re.search(r"metal|anodized|aluminum|aluminium|hardware|winch|steel|"
                 r"spar|beam_aluminum|stanchion|cleat|block", n):
        return "metal", "mattemetal", "metal/anodized"
    if re.search(r"gelcoat|livery|hull|deck|stripe|beam_white|gloss|paint|"
                 r"composite|coach|cabin|topside|transom|appendage|black|red|teal|wing_flap", n):
        return "gelcoat", "fiberglass", "gelcoat/paint/livery"
    if metallic >= 0.5:
        return "metal", "mattemetal", "metallic signature"
    return "keep", None, "unmatched"


# ---------------------------------------------------------------- derived maps
def _mode(arr):
    import numpy as np
    vals, counts = np.unique(arr, return_counts=True)
    return float(vals[counts.argmax()])


def derive_maps(src: Path, pbr_dir: Path, plan: list[dict], size: int) -> None:
    """Write normal / ORM-variant / albedo PNGs the plan needs (skip existing)."""
    from PIL import Image
    import numpy as np

    pbr_dir.mkdir(parents=True, exist_ok=True)
    cache: dict[str, np.ndarray] = {}

    def detail(set_name: str) -> np.ndarray:
        if set_name not in cache:
            im = Image.open(src / f"{set_name}_BoatDetail.png").convert("RGBA")
            if im.size != (size, size):
                im = im.resize((size, size), Image.LANCZOS)
            cache[set_name] = np.asarray(im).astype(np.float32)
        return cache[set_name]

    for e in plan:
        if e["class"] == "keep":
            continue
        s = e["set"]
        nrm_path = pbr_dir / e["normal_file"]
        if not nrm_path.exists():
            a = detail(s)
            gx = (a[..., 0] - _mode(a[..., 0].astype(np.uint8))) / 127.5
            gy = (a[..., 1] - _mode(a[..., 1].astype(np.uint8))) / 127.5
            inv = 1.0 / np.sqrt(gx * gx + gy * gy + 1.0)
            n = np.stack([-gx * inv, -gy * inv, inv], axis=-1)
            Image.fromarray(((n * 0.5 + 0.5) * 255).round().astype(np.uint8)).save(nrm_path)
        orm_path = pbr_dir / e["orm_file"]
        if not orm_path.exists():
            a = detail(s)
            r = 1.0 - e["cavity"] + e["cavity"] * (a[..., 3] / 255.0)
            g = np.clip(e["rough_base"] + e["rough_amp"] * (a[..., 2] / 127.5 - 1.0), 0.02, 1.0)
            b = np.full_like(r, e["metallic"])
            Image.fromarray((np.stack([r, g, b], axis=-1) * 255).round().astype(np.uint8)).save(orm_path)
        if e.get("albedo_file"):
            alb_path = pbr_dir / e["albedo_file"]
            if not alb_path.exists():
                im = Image.open(src / f"{s}_Albedo.png").convert("RGB")
                if im.size != (size, size):
                    im = im.resize((size, size), Image.LANCZOS)
                im.save(alb_path)


def plan_entries(materials: list[dict], scale_mult: float) -> list[dict]:
    plan = []
    for m in materials:
        cls, set_name, reason = classify(m["name"], m.get("base_image"),
                                         m.get("base_rgb"), m.get("metallic", 0.0))
        e = {"material": m["name"], "class": cls, "set": set_name, "reason": reason,
             "objects": m.get("objects", []), "base_image": m.get("base_image")}
        if cls != "keep":
            _, tiles, bump, ramp, cavity, alb = CLASSES[cls]
            ref = statistics.median(m["ref_dims"]) if m.get("ref_dims") else 2.0
            e.update(
                tiles_per_m=tiles, ref_m=round(ref, 2),
                scale=round(min(SCALE_CAP[cls], max(2.0, tiles * ref)) * scale_mult, 2),
                normal_strength=bump, rough_amp=ramp, cavity=cavity,
                rough_base=round(m.get("roughness", 0.5), 2),
                metallic=round(m["metallic"] if m.get("metallic", 0) > 0
                               else (0.9 if cls == "metal" else 0.0), 2),
                rough_linked=bool(m.get("rough_linked")),
                metal_linked=bool(m.get("metal_linked")),
                normal_file=f"{set_name}_normal.png",
                albedo_file=(f"{set_name}_albedo.png"
                             if alb and not m.get("base_image") else None),
            )
            e["orm_file"] = (f"{set_name}_orm_r{int(e['rough_base']*100):02d}"
                             f"_m{int(e['metallic']*100):02d}"
                             f"_a{int(ramp*10):02d}_c{int(cavity*100):02d}.png")
        plan.append(e)
    return plan


# ---------------------------------------------------------------- blender side
def blender_inspect() -> None:
    import bpy
    out = []
    for m in bpy.data.materials:
        if not m.use_nodes or not m.node_tree:
            continue
        pr = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if pr is None:
            continue
        objs = [o for o in bpy.data.objects if o.type == "MESH"
                and any(s.material == m for s in o.material_slots)]
        if not objs:
            continue
        bc = pr.inputs["Base Color"]
        base_image, base_rgb = None, list(bc.default_value)
        for link in bc.links:
            node = link.from_node
            if node.name.startswith("BoatPBR_"):
                base_rgb = list(m.get("boatpbr_orig_basecolor", base_rgb))
            elif node.type == "TEX_IMAGE" and node.image:
                base_image = node.image.name
            elif node.type == "MIX_RGB":  # our cavity multiply over an image
                for sub in node.inputs["Color1"].links:
                    if sub.from_node.type == "TEX_IMAGE" and sub.from_node.image:
                        base_image = sub.from_node.image.name
        # On re-run, roughness/metallic factors are 1.0 and the real base
        # values live in the ORM filename / custom props.
        rough = float(m.get("boatpbr_rough_base", pr.inputs["Roughness"].default_value))
        metal = float(m.get("boatpbr_metallic", pr.inputs["Metallic"].default_value))
        out.append({
            "name": m.name, "objects": [o.name for o in objs],
            "ref_dims": [max(o.dimensions) for o in objs],
            "base_image": base_image, "base_rgb": base_rgb,
            "roughness": rough, "metallic": metal,
            "rough_linked": bool(pr.inputs["Roughness"].links)
                            and not pr.inputs["Roughness"].links[0].from_node.name.startswith("BoatPBR_"),
            "metal_linked": bool(pr.inputs["Metallic"].links)
                            and not pr.inputs["Metallic"].links[0].from_node.name.startswith("BoatPBR_"),
        })
    print("@@JSON" + json.dumps(out))


def blender_apply(plan_path: str, out_path: str, rel_pbr: str) -> None:
    import bpy

    plan = {e["material"]: e for e in json.loads(Path(plan_path).read_text())}
    applied = []
    for m in bpy.data.materials:
        e = plan.get(m.name)
        if not e or e["class"] == "keep" or not m.use_nodes or not m.node_tree:
            continue
        nt = m.node_tree
        pr = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if pr is None:
            continue
        # remember the pre-PBR flat colour once (for albedo replacement)
        if "boatpbr_orig_basecolor" not in m:
            m["boatpbr_orig_basecolor"] = list(pr.inputs["Base Color"].default_value)
        # strip previous BoatPBR wiring (idempotent re-run)
        bc_link = None
        for link in list(pr.inputs["Base Color"].links):
            if link.from_node.name.startswith("BoatPBR_"):
                if link.from_node.type == "MIX_RGB":  # restore image under multiply
                    inner = link.from_node.inputs["Color1"].links
                    if inner:
                        bc_link = inner[0].from_socket
                nt.links.remove(link)
        for node in [n for n in nt.nodes if n.name.startswith("BoatPBR_")]:
            nt.nodes.remove(node)
        if bc_link is not None:
            nt.links.new(bc_link, pr.inputs["Base Color"])

        def tex(file_name, colorspace, label):
            node = nt.nodes.new("ShaderNodeTexImage")
            node.name = label
            node.label = label
            path = os.path.join(rel_pbr, file_name)
            img = bpy.data.images.get(file_name)
            if img is None:
                img = bpy.data.images.load(bpy.path.abspath(path))
                img.name = file_name
            img.filepath = path  # relative to the .blend (//…)
            img.colorspace_settings.name = colorspace
            node.image = img
            node.extension = "REPEAT"
            return node

        tc = nt.nodes.new("ShaderNodeTexCoord"); tc.name = "BoatPBR_TexCoord"
        mp = nt.nodes.new("ShaderNodeMapping"); mp.name = "BoatPBR_Mapping"
        mp.inputs["Scale"].default_value = (e["scale"], e["scale"], e["scale"])
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])

        nrm = tex(e["normal_file"], "Non-Color", "BoatPBR_NormalTex")
        nt.links.new(mp.outputs["Vector"], nrm.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap"); nmap.name = "BoatPBR_NormalMap"
        nmap.inputs["Strength"].default_value = e["normal_strength"]
        nt.links.new(nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], pr.inputs["Normal"])

        orm = tex(e["orm_file"], "Non-Color", "BoatPBR_OrmTex")
        nt.links.new(mp.outputs["Vector"], orm.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor"); sep.name = "BoatPBR_OrmSplit"
        nt.links.new(orm.outputs["Color"], sep.inputs["Color"])
        if not e["rough_linked"]:
            nt.links.new(sep.outputs["Green"], pr.inputs["Roughness"])
            pr.inputs["Roughness"].default_value = 1.0
        if not e["metal_linked"]:
            nt.links.new(sep.outputs["Blue"], pr.inputs["Metallic"])
            pr.inputs["Metallic"].default_value = 1.0

        # glTF occlusion: exporter reads the "Occlusion" socket of a
        # "glTF Material Output" group node.
        grp = bpy.data.node_groups.get("glTF Material Output")
        if grp is None:
            grp = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
            grp.interface.new_socket("Occlusion", in_out="INPUT",
                                     socket_type="NodeSocketFloat")
        gout = nt.nodes.new("ShaderNodeGroup"); gout.name = "BoatPBR_GltfOut"
        gout.node_tree = grp
        nt.links.new(sep.outputs["Red"], gout.inputs["Occlusion"])

        if e.get("albedo_file"):
            alb = tex(e["albedo_file"], "sRGB", "BoatPBR_AlbedoTex")
            nt.links.new(mp.outputs["Vector"], alb.inputs["Vector"])
            for link in list(pr.inputs["Base Color"].links):
                nt.links.remove(link)
            nt.links.new(alb.outputs["Color"], pr.inputs["Base Color"])
            pr.inputs["Base Color"].default_value = (1, 1, 1, 1)
        elif e["cavity"] > 0 and pr.inputs["Base Color"].links:
            src_socket = pr.inputs["Base Color"].links[0].from_socket
            mix = nt.nodes.new("ShaderNodeMixRGB"); mix.name = "BoatPBR_Cavity"
            mix.blend_type = "MULTIPLY"
            mix.inputs["Fac"].default_value = 1.0  # weight already baked in ORM R
            nt.links.new(src_socket, mix.inputs["Color1"])
            nt.links.new(sep.outputs["Red"], mix.inputs["Color2"])
            nt.links.new(mix.outputs["Color"], pr.inputs["Base Color"])

        m["boatpbr_class"] = e["class"]
        m["boatpbr_set"] = e["set"]
        m["boatpbr_version"] = VERSION
        m["boatpbr_rough_base"] = e["rough_base"]
        m["boatpbr_metallic"] = e["metallic"]
        m["boatpbr_scale"] = e["scale"]
        applied.append(m.name)

    bpy.ops.wm.save_as_mainfile(filepath=out_path)
    print("@@JSON" + json.dumps({"applied": applied, "saved": out_path}))


# ---------------------------------------------------------------- host side
def find_blender(explicit: str | None) -> str:
    cands = [explicit, os.environ.get("BLENDER_PATH"), shutil.which("blender")]
    cands += [str(p) for p in sorted(Path.home().glob("workspace/.boat-tools/blender-*/blender"),
                                     reverse=True)]
    for c in cands:
        if c and Path(c).is_file():
            return c
    raise SystemExit("Blender not found; pass --blender or set BLENDER_PATH")


def run_blender(blender: str, blend: Path, mode: str, extra: list[str]) -> dict:
    cmd = [blender, "-b", str(blend), "--python", str(Path(__file__).resolve()),
           "--", "--inside-blender", mode, *extra]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=900)
    for line in proc.stdout.splitlines():
        if line.startswith("@@JSON"):
            return json.JSONDecoder().raw_decode(line[6:])[0]
    raise SystemExit(f"blender {mode} failed:\n{proc.stdout[-3000:]}\n{proc.stderr[-3000:]}")


def resolve_master(slug: str | None, master: str | None) -> Path:
    if master:
        p = Path(master).expanduser()
        if not p.is_file():
            raise SystemExit(f"master not found: {p}")
        return p.resolve()
    art = REPO_ROOT / "ArtSource" / "blend" / slug
    masters = sorted(art.glob("*master*.blend")) if art.is_dir() else []
    if not masters:
        raise SystemExit(f"no master for slug {slug!r} under {art}")
    return masters[0].resolve()


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("slug", nargs="?", help="boat slug under ArtSource/blend/")
    ap.add_argument("--master", help="explicit master .blend path")
    ap.add_argument("--out", help="output .blend (default: overwrite master)")
    ap.add_argument("--dry-run", action="store_true", help="report only, write nothing")
    ap.add_argument("--report", help="write JSON report here")
    ap.add_argument("--pbr-src", default=str(DEFAULT_SRC), help="BoatPBR source PNG dir")
    ap.add_argument("--pbr-dir", default=str(DEFAULT_PBR_DIR), help="derived texture dir")
    ap.add_argument("--size", type=int, default=512, help="derived texture size (512 keeps GLBs sane; maps tile many times)")
    ap.add_argument("--scale-mult", type=float, default=1.0)
    ap.add_argument("--blender")
    ap.add_argument("--inside-blender", choices=["inspect", "apply"], help=argparse.SUPPRESS)
    ap.add_argument("--plan", help=argparse.SUPPRESS)
    ap.add_argument("--rel-pbr", help=argparse.SUPPRESS)
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    args = ap.parse_args(argv)

    if args.inside_blender == "inspect":
        blender_inspect()
        return 0
    if args.inside_blender == "apply":
        blender_apply(args.plan, args.out, args.rel_pbr)
        return 0
    if not args.slug and not args.master:
        ap.error("give a slug or --master")

    master = resolve_master(args.slug, args.master)
    out = Path(args.out).expanduser().resolve() if args.out else master
    src, pbr_dir = Path(args.pbr_src), Path(args.pbr_dir).resolve()
    if not src.is_dir() or not any(src.glob("*_BoatDetail.png")):
        raise SystemExit(f"BoatPBR sources missing in {src} (see PACKING.md)")

    blender = find_blender(args.blender)
    materials = run_blender(blender, master, "inspect", [])
    plan = plan_entries(materials, args.scale_mult)

    print(f"master: {master}\nout:    {out}{' (dry-run)' if args.dry_run else ''}")
    for e in plan:
        if e["class"] == "keep":
            print(f"  keep     {e['material']:<32} {e['reason']}")
        else:
            print(f"  {e['class']:<8} {e['material']:<32} set={e['set']} "
                  f"scale={e['scale']} (ref {e['ref_m']}m) rough={e['rough_base']} "
                  f"metal={e['metallic']} bump={e['normal_strength']}"
                  f"{' albedo' if e.get('albedo_file') else ''}"
                  f"{' rough-linked!' if e['rough_linked'] else ''}")
    report = {"master": str(master), "out": str(out), "dry_run": args.dry_run,
              "pbr_dir": str(pbr_dir), "plan": plan}
    if args.report:
        Path(args.report).write_text(json.dumps(report, indent=2) + "\n")

    if args.dry_run:
        return 0
    derive_maps(src, pbr_dir, plan, args.size)
    rel = "//" + os.path.relpath(pbr_dir, out.parent).replace(os.sep, "/")
    import tempfile
    with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as fh:
        json.dump(plan, fh)
        plan_file = Path(fh.name)
    result = run_blender(blender, master, "apply",
                         ["--plan", str(plan_file), "--out", str(out),
                          "--rel-pbr", rel])
    print(f"applied to {len(result['applied'])} materials; saved {result['saved']}")
    print(f"textures: {rel}/ ({pbr_dir})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
