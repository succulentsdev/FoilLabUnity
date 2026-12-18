"""Two-tier exporter: clean master.blend + game-ready (Draco) .glb in FoilLab's exact coordinate frame."""
from __future__ import annotations

import argparse
import json
import os
import sys
from pathlib import Path
from typing import Any

import bpy

SCRIPT_DIR = Path(__file__).resolve().parent
if str(SCRIPT_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPT_DIR))
import boat_cad  # noqa: E402
import inspect_model  # noqa: E402


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(description="Export clean master.blend and game-ready GLB.")
    ap.add_argument("--input", required=True, help="Input .blend")
    ap.add_argument("--output-glb", required=True, help="Output .glb path")
    ap.add_argument("--output-master", default=None, help="Optional cleaned master .blend path")
    ap.add_argument("--spec", default=None, help="Optional spec.json path")
    ap.add_argument("--tri-budget", type=int, default=50000, help="Target triangle budget for GLB (0 = no decimation)")
    ap.add_argument("--hull-only", action=argparse.BooleanOptionalAction, default=True,
                    help="Exclude rig meshes from GLB (class bake owns spars/sails); "
                         "--no-hull-only exports the full rig for studio/no-bake use")
    ap.add_argument("--ship-rig", action="store_true",
                    help="Ship the master's own animated rig: export only objects in the EXPORT_HULL, EXPORT_RIG and "
                         "PIVOTS collections (Glb* rig nodes under Pivot_Mast/Pivot_Boom/Pivot_Jib that Unity's "
                         "GlbHardwareDriver swings); RIG_REFERENCE, REFS and SCRATCH are dropped. Implies --no-hull-only.")
    ap.add_argument("--bake-textures", type=int, default=0, help="Optional bake size (e.g. 2048) for procedural shaders")
    ap.add_argument("--no-draco", action="store_true", help="Disable Draco mesh compression")
    return ap.parse_args(argv)


def bake_procedural_materials(mesh_objs: list[bpy.types.Object], tex_size: int) -> int:
    """Bake procedural Cycles BaseColor/Roughness maps onto objects that have UVs and non-image shaders."""
    baked = 0
    if tex_size <= 0:
        return 0
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    scene.cycles.use_denoising = False

    for ob in mesh_objs:
        if len(ob.data.uv_layers) == 0 or len(ob.data.materials) == 0:
            continue
        for idx, mat in enumerate(ob.data.materials):
            if mat is None or not mat.use_nodes:
                continue
            nt = mat.node_tree
            has_procedural = any(
                n.type in ("TEX_CHECKER", "TEX_VORONOI", "TEX_NOISE", "TEX_WAVE", "AMBIENT_OCCLUSION")
                for n in nt.nodes
            )
            if not has_procedural:
                continue
            img_col = bpy.data.images.new(f"{mat.name}_BakedAlbedo", width=tex_size, height=tex_size, alpha=False)
            tex_node = nt.nodes.new("ShaderNodeTexImage")
            tex_node.image = img_col
            nt.nodes.active = tex_node

            bpy.ops.object.select_all(action="DESELECT")
            ob.select_set(True)
            bpy.context.view_layer.objects.active = ob
            try:
                bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, use_clear=True)
                img_col.pack()
                bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
                if bsdf is not None:
                    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
                baked += 1
            except Exception as exc:
                print(f"[export_boat] bake skipped for {ob.name}/{mat.name}: {exc}")
                nt.nodes.remove(tex_node)
                bpy.data.images.remove(img_col)
    return baked


def main() -> None:
    args = parse_args()
    inspect_model.load_scene(args.input)
    spec = json.loads(Path(args.spec).read_text(encoding="utf-8")) if args.spec and Path(args.spec).is_file() else {}

    scene = bpy.context.scene

    # Remove any studio helper objects (lights, cameras, waterplane) before export
    for ob in list(scene.objects):
        if ob.type in ("CAMERA", "LIGHT") or inspect_model.classify_object(ob) == "studio":
            bpy.data.objects.remove(ob, do_unlink=True)

    # Save cleaned master.blend if requested (before any GLB decimation or rig stripping)
    if args.output_master:
        out_m = Path(args.output_master)
        out_m.parent.mkdir(parents=True, exist_ok=True)
        try:
            bpy.ops.file.pack_all()
        except Exception:
            pass
        bpy.ops.wm.save_as_mainfile(filepath=str(out_m), compress=True)

    # Hull-only is the shipping contract: the class bake owns animated
    # mast/boom/sails, so the baked GLB carries hull/platform/appendages/
    # hardware only. Master .blend keeps the full rig for renders/overlays.
    # Pivot-named spar meshes become pivot empties (manifest pivots and
    # hardware parented under them survive); surviving descendants of
    # stripped rig meshes are reparented with world transforms preserved.
    stripped_rig: list[str] = []
    preserved_pivots: list[str] = []
    if args.ship_rig:
        args.hull_only = False
        ship: set[str] = set()   # the three roots and every collection nested under them (e.g. EXPORT_HULL/Hardware)
        def _walk(col) -> None:
            ship.add(col.name)
            for ch in col.children:
                _walk(ch)
        for root in ("EXPORT_HULL", "EXPORT_RIG", "PIVOTS"):
            if root in bpy.data.collections:
                _walk(bpy.data.collections[root])
        def _shipped(ob) -> bool:
            return any(c.name in ship for c in ob.users_collection)
        dropped = [ob.name for ob in scene.objects if not _shipped(ob)]
        for name in dropped:
            ob = bpy.data.objects.get(name)
            if ob is None:
                continue
            for child in list(ob.children):   # a shipped child of a dropped object keeps its world pose
                world = child.matrix_world.copy(); child.parent = None; child.matrix_world = world
            bpy.data.objects.remove(ob, do_unlink=True)
        print(f"[export_boat] ship-rig: dropped {len(dropped)} objects outside EXPORT_HULL/EXPORT_RIG/PIVOTS")
    if args.hull_only:
        rig_meshes = [ob for ob in scene.objects
                      if ob.type == "MESH" and inspect_model.classify_object(ob) == "rig"]
        rig_set = set(rig_meshes)
        # Capture names up front and key replacements by name string:
        # bpy.data.objects.remove() invalidates the Python wrappers, so
        # ob.name raises ReferenceError afterwards and dict lookup by the
        # removed object raises KeyError.
        rig_names = [ob.name for ob in rig_meshes]
        replacement: dict[str, Any] = {}
        for ob, name in zip(rig_meshes, rig_names):
            if name.startswith(("Pivot_", "Daggerboard_", "Mast_Flap_")) or name == "Mast_Pivot":
                empty = bpy.data.objects.new(name + "__pivot_empty", None)
                scene.collection.objects.link(empty)
                empty.matrix_world = ob.matrix_world.copy()
                empty.empty_display_type = "PLAIN_AXES"
                empty.empty_display_size = 0.15
                replacement[name] = empty
                preserved_pivots.append(name)
        for ob, name in zip(rig_meshes, rig_names):
            # Reparent surviving children (hardware/rigging kept by design).
            for child in list(ob.children):
                if child in rig_set:
                    continue
                world = child.matrix_world.copy()
                child.parent = replacement.get(name)
                child.matrix_world = world
            # Parent pivot empties under the nearest surviving/replaced ancestor.
            empty = replacement.get(name)
            if empty is not None:
                world = empty.matrix_world.copy()
                anc = ob.parent
                while anc is not None and anc in rig_set and anc.name not in replacement:
                    anc = anc.parent
                if anc is None:
                    empty.parent = None
                elif anc in rig_set:
                    empty.parent = replacement[anc.name]
                else:
                    empty.parent = anc
                empty.matrix_world = world
        for ob, name in zip(rig_meshes, rig_names):
            stripped_rig.append(name)
            bpy.data.objects.remove(ob, do_unlink=True)
        for name, empty in replacement.items():
            empty.name = name

    mesh_objs = [ob for ob in scene.objects if ob.type == "MESH"]
    tris_in = sum(max(1, len(p.vertices) - 2) for ob in mesh_objs for p in ob.data.polygons)

    if args.bake_textures > 0:
        bake_procedural_materials(mesh_objs, args.bake_textures)

    # Decimate proportionately if above tri_budget
    if args.tri_budget > 0 and tris_in > args.tri_budget:
        ratio = max(0.05, args.tri_budget / float(tris_in))
        for ob in mesh_objs:
            # Small hardware (castings, furler, tiller) keeps its topology;
            # only large meshes absorb the decimation ratio.
            if sum(max(1, len(p.vertices) - 2) for p in ob.data.polygons) < 500:
                continue
            bpy.ops.object.select_all(action="DESELECT")
            ob.select_set(True)
            bpy.context.view_layer.objects.active = ob
            try:
                mod = ob.modifiers.new("ExportDecimate", "DECIMATE")
                mod.decimate_type = "COLLAPSE"
                mod.ratio = ratio
                bpy.ops.object.modifier_apply(modifier=mod.name)
            except Exception as exc:
                print(f"[export_boat] decimate skipped on {ob.name}: {exc}")

    # Apply transforms cleanly or ensure custom property metadata
    hull_objs = [ob for ob in mesh_objs if inspect_model.classify_object(ob) == "hull"]
    if hull_objs and spec:
        hull_objs[0]["boatSpec"] = json.dumps(
            {k: spec[k] for k in ("name", "slug", "classId", "type", "loa", "beam", "waterlineOffsetY") if k in spec}
        )

    tris_out = sum(max(1, len(p.vertices) - 2) for ob in scene.objects if ob.type == "MESH" for p in ob.data.polygons)

    out_glb = Path(args.output_glb)
    out_glb.parent.mkdir(parents=True, exist_ok=True)
    draco_ok = boat_cad.safe_gltf_export(str(out_glb), draco=not args.no_draco, draco_level=6)

    # Collect final exported bounds and pivots in glTF frame
    pts = inspect_model.world_verts([ob for ob in scene.objects if ob.type == "MESH"])
    size_gltf = [0.0, 0.0, 0.0]
    if len(pts) > 0:
        mn, mx = pts.min(axis=0), pts.max(axis=0)
        # Blender (X, Y, Z) -> glTF size (dX, dZ, dY)
        size_gltf = [round(float(mx[0] - mn[0]), 4), round(float(mx[2] - mn[2]), 4), round(float(mx[1] - mn[1]), 4)]

    pivots_gltf: dict[str, list[float]] = {}
    for ob in scene.objects:
        if ob.type in ("EMPTY", "MESH") and (
            ob.name.startswith("Pivot_") or ob.name.startswith("Daggerboard_") or ob.name.startswith("Mast_Flap_")
        ):
            w = ob.matrix_world.translation
            pivots_gltf[ob.name] = boat_cad.blender_to_gltf([w.x, w.y, w.z])

    materials = sorted({m.name for ob in scene.objects if ob.type == "MESH" for m in ob.data.materials if m is not None})
    glb_bytes = out_glb.stat().st_size if out_glb.is_file() else 0

    summary = {
        "output_glb": str(out_glb),
        "output_master": args.output_master,
        "glb_bytes": glb_bytes,
        "draco_requested": not args.no_draco,
        "draco_used": draco_ok,
        "hull_only": bool(args.hull_only),
        "stripped_rig_objects": stripped_rig,
        "preserved_pivots": preserved_pivots,
        "driven_nodes": [n for n in ("Tiller", "Furler_Drum")
                         if any(ob.name == n for ob in scene.objects)],
        "node_names": sorted(ob.name for ob in scene.objects),
        "tris_in": tris_in,
        "tris_out": tris_out,
        "size_gltf": size_gltf,
        "pivots_gltf": pivots_gltf,
        "materials": materials,
    }
    print("@@JSON " + json.dumps(summary), flush=True)


if __name__ == "__main__":
    main()
