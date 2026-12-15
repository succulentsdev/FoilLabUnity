"""End-to-end tests for FoilLab BoatPipeline (spec, CAD build, inspect, render, blueprint, patch, compare, export, register)."""
from __future__ import annotations

import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

from PIL import Image, ImageDraw

PIPE_DIR = Path(__file__).resolve().parents[1]
if str(PIPE_DIR) not in sys.path:
    sys.path.insert(0, str(PIPE_DIR))

from bp_blueprint import generate_model_blueprint, generate_spec_envelope_blueprint  # noqa: E402
from bp_common import blender_to_gltf, gltf_to_blender, read_json, run_blender, run_python_script, write_json  # noqa: E402
from bp_compare import compare_drawing_pair, run_comparison  # noqa: E402
from bp_common import boat_workspace, find_master_blend  # noqa: E402
from bp_gate import run_gate, validate_export_roundtrip  # noqa: E402
from bp_register import RegisterDriftError, register_unity  # noqa: E402
from bp_spec import _BAD_REF_RE, build_refs_manifest, infer_ref_role, resolve_spec  # noqa: E402


PROCEDURAL_CAD_TEST_SCRIPT = """
import json, os, sys
from pathlib import Path
import bpy

sys.path.insert(0, os.environ["BOAT_BLENDER_DIR"])
import boat_cad

argv = sys.argv[sys.argv.index("--") + 1:]
out_blend = argv[0]
spec = json.loads(Path(argv[1]).read_text(encoding="utf-8"))

bpy.ops.wm.read_factory_settings(use_empty=True)
hull_mat = boat_cad.mat_gelcoat("Hull_Gelcoat", (0.94, 0.95, 0.97))
carb_mat = boat_cad.mat_carbon_fiber("Foil_Carbon")
sail_mat = boat_cad.mat_sailcloth("Main_Sail")

stations = {
    "u":              [-1.0,  -0.75, -0.45, -0.15,  0.15,  0.45,  0.75,  0.95,  1.0],
    "halfBreadth":    [0.65,   1.20,  1.58,  1.69,  1.64,  1.32,  0.78,  0.22,  0.02],
    "keel":           [0.24,   0.06,  0.00,  0.00,  0.02,  0.09,  0.22,  0.42,  0.58],
    "sheer":          [1.02,   1.12,  1.24,  1.36,  1.45,  1.50,  1.53,  1.55,  1.56],
    "chineBreadthFrac":[0.88,  0.90,  0.92,  0.92,  0.91,  0.88,  0.84,  0.78,  0.70],
    "bustleWidth":    [0.14,   0.18,  0.22,  0.24,  0.22,  0.17,  0.10,  0.03,  0.01],
    "crown":          [0.03,   0.04,  0.05,  0.06,  0.06,  0.05,  0.03,  0.01,  0.00],
}
hull = boat_cad.build_lofted_hull("Hull", spec["loa"], stations, n_u=44, mat=hull_mat)

# Port & Stbd canting foils + bulbs + wings (draft = 3.5 m)
for side, sy in (("Port", 1.0), ("Stbd", -1.0)):
    arm_pts = [(-0.05, sy * 1.17, 0.56), (-0.05, sy * 1.65, -0.40), (-0.05, sy * 1.95, -2.50), (-0.05, sy * 1.90, -3.42)]
    boat_cad.build_swept_foil(f"FoilArm_{side}", arm_pts, [0.45, 0.42, 0.36, 0.32], 0.14, mat=carb_mat)
    boat_cad.build_torpedo_bulb(f"FoilBulb_{side}", (-0.05, sy * 1.90, -3.45), length=1.4, radius=0.075, mat=carb_mat)
    wing_pts = [(-0.18, sy * 0.80, -3.46), (-0.05, sy * 1.90, -3.48), (-0.18, sy * 2.95, -3.46)]
    boat_cad.build_swept_foil(f"FoilWing_{side}", wing_pts, [0.24, 0.42, 0.22], 0.11, mat=carb_mat)

# Rudder + T-elevator
boat_cad.build_swept_foil("Rudder_Blade", [(-5.85, 0.0, 0.70), (-6.05, 0.0, -2.80)], [0.34, 0.22], 0.11, mat=carb_mat)
boat_cad.build_swept_foil("Rudder_Elevator", [(-6.12, -0.70, -2.78), (-6.05, 0.0, -2.80), (-6.12, 0.70, -2.78)], [0.16, 0.24, 0.16], 0.10, mat=carb_mat)

# Rig + bowsprit
boat_cad.build_bowsprit("Bowsprit", 5.2, 1.48, 0.08, 7.2, 1.44, 0.04, mat=carb_mat)
boat_cad.build_mast("Mast", [0.40, 0.0, 1.22], 16.7, chord_base=0.30, chord_top=0.16, mat=carb_mat)
boat_cad.build_sail("Mainsail", [0.25, 0.0, 1.6], [-0.25, 0.0, 17.8], [-4.8, 0.0, 1.8], head_aft=[-1.8, 0.0, 17.7], twin_skin=True, mat=sail_mat)

boat_cad.place_pivots(spec["pivots"], parent=hull, loa=spec["loa"])
bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
"""


DISTORTED_BLEND_SCRIPT = """
import os, sys, math
import bpy, bmesh
from mathutils import Matrix

sys.path.insert(0, os.environ["BOAT_BLENDER_DIR"])
import boat_cad

out_blend = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
mat = boat_cad.mat_gelcoat("Hull_Mat", (0.85, 0.85, 0.85))
# Flat tabletop sheer + wrong scale + wrong bow (-X)
stations = {
    "u": [-1.0, -0.5, 0.0, 0.5, 1.0],
    "halfBreadth": [0.45, 0.90, 1.00, 0.75, 0.04],
    "keel": [0.0, 0.0, 0.0, 0.0, 0.0],
    "sheer": [0.80, 0.80, 0.80, 0.80, 0.80],
    "crown": [0.0, 0.0, 0.0, 0.0, 0.0],
}
hull = boat_cad.build_lofted_hull("Hull", 7.0, stations, n_u=32, mat=mat)
# Add asymmetric dent on starboard (-Y)
for v in hull.data.vertices:
    if v.co.y < -0.3 and -1.0 < v.co.x < 1.0:
        v.co.y -= 0.35
hull.data.update()
# Rotate bow to -X and shift off-center
hull.data.transform(Matrix.Translation((2.5, -1.2, 0.8)) @ Matrix.Rotation(math.radians(180.0), 4, "Z"))
bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
"""


class BoatPipelineTests(unittest.TestCase):
    def test_spec_resolution_and_coordinate_roundtrip(self) -> None:
        spec = resolve_spec("America's Cup 40", overrides={"mastHeight": 18.0}, web=False)
        self.assertEqual(spec["slug"], "ac40")
        self.assertAlmostEqual(spec["loa"], 11.8)
        self.assertAlmostEqual(spec["mastHeight"], 18.0)

        p_bl = [1.25, -2.35, 0.85]
        p_gl = blender_to_gltf(p_bl)
        self.assertEqual(p_gl, [1.25, 0.85, 2.35])
        self.assertEqual(gltf_to_blender(p_gl), p_bl)

    def test_end_to_end_procedural_build_inspect_render_blueprint_compare_export(self) -> None:
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_cad_"))
        try:
            spec = resolve_spec("ac40", web=False, workspace_spec_path=tmp / "no_ws_spec.json")
            spec_p = tmp / "spec.json"
            write_json(spec_p, spec)

            script_p = tmp / "build_test.py"
            script_p.write_text(PROCEDURAL_CAD_TEST_SCRIPT, encoding="utf-8")
            blend_p = tmp / "master.blend"
            run_python_script(script_p, [str(blend_p), str(spec_p)], log_path=tmp / "build.log")
            self.assertTrue(blend_p.is_file())

            insp_p = tmp / "inspection.json"
            res = run_blender("inspect_model.py", ["--input", str(blend_p), "--spec", str(spec_p), "--output", str(insp_p)])
            self.assertTrue(res["dim_passed"], f"Expected dimensions pass, got: {res}")
            self.assertEqual(res["symmetry_status"], "PASS")
            self.assertEqual(res["inverted_objects"], [])
            self.assertEqual(res["missing_pivots"], [])

            insp = read_json(insp_p)
            self.assertEqual(len(insp["cross_sections"]), 9)
            self.assertFalse(insp["longitudinal_curves"]["is_flat_sheer"])

            rdir = tmp / "renders"
            run_blender(
                "render_views.py",
                ["--input", str(blend_p), "--out-dir", str(rdir), "--views", "blueprint", "--quality", "fast", "--transparent"],
            )
            self.assertTrue((rdir / "side.png").is_file())
            self.assertTrue((rdir / "render_meta.json").is_file())

            env_bp = generate_spec_envelope_blueprint(spec, tmp / "env_bp.png")
            mod_bp = generate_model_blueprint(spec, insp, rdir, tmp / "model_bp.png", iteration=1)
            with Image.open(env_bp) as im_e:
                self.assertEqual(im_e.size, (2400, 1500))
            with Image.open(mod_bp) as im_m:
                self.assertEqual(im_m.size, (2400, 1600))

            # Reference comparison test using rendered side view as synthetic noisy reference
            refs_dir = tmp / "refs"
            refs_dir.mkdir()
            with Image.open(rdir / "side.png") as raw_side:
                side_im = raw_side.convert("RGBA")
            bg = Image.new("RGB", side_im.size, (190, 215, 235))
            bg.paste(side_im, (0, 0), side_im)
            bg.save(refs_dir / "test_side_photo.png")

            comp = run_comparison(refs_dir, rdir, tmp / "comparisons")
            self.assertTrue((tmp / "comparisons" / "comparison_board.png").is_file())
            self.assertGreater(comp["mean_iou"], 0.45)

            # Export GLB + Unity registration into temp dir
            glb_p = tmp / "exports" / "model.glb"
            exp = run_blender(
                "export_boat.py",
                ["--input", str(blend_p), "--output-glb", str(glb_p), "--spec", str(spec_p), "--tri-budget", "30000"],
            )
            self.assertTrue(glb_p.is_file())
            self.assertEqual(glb_p.read_bytes()[:4], b"glTF")
            self.assertGreater(exp["tris_out"], 100)
            # Hull-only is the default contract: rig meshes stripped, pivots kept.
            self.assertTrue(exp["hull_only"])
            self.assertIn("Mast", exp["stripped_rig_objects"])
            self.assertGreaterEqual(len(exp["pivots_gltf"]), 4)
            rt_p = tmp / "roundtrip_inspection.json"
            run_blender("inspect_model.py",
                        ["--input", str(glb_p), "--spec", str(spec_p), "--output", str(rt_p)])
            rt = read_json(rt_p)
            rig_meshes = [o["name"] for o in rt["topology"]["objects"] if o.get("category") == "rig"]
            self.assertEqual(rig_meshes, [])
            from bp_gate import validate_export_roundtrip as _validate
            self.assertTrue(_validate(exp, rt, tri_budget=30000)["passed"])

            s_dir = tmp / "StreamingAssets" / "boats"
            man_p = tmp / "glb-boats.json"
            reg = register_unity(spec, glb_p, pivots_gltf=exp["pivots_gltf"], streaming_dir=s_dir, manifest_path=man_p)
            self.assertTrue(Path(reg["dest_glb"]).is_file())
            man = read_json(man_p)
            self.assertEqual(man["boats"][0]["slug"], "ac40")
            self.assertGreaterEqual(len(man["boats"][0]["pivots"]), 4)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_hull_only_export_pivot_named_spar_meshes(self) -> None:
        # Regression: Pivot_Mast/Pivot_Boom as spar *meshes* (Hobie 16 master)
        # crashed hull-only export at empty.name = ob.name after removal
        # (ReferenceError: StructRNA of type Object has been removed).
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_pivot_spar_"))
        try:
            script_p = tmp / "make_pivot_spars.py"
            script_p.write_text(
                """
import sys
import bpy

out_blend = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)

def cube(name, loc, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_cube_add(location=loc)
    ob = bpy.context.object
    ob.name = name
    ob.scale = scale
    return ob

cube("Hull", (0, 0, 0.3), (2.5, 1.2, 0.3))
mast = cube("Pivot_Mast", (0.5, 0, 4.0), (0.05, 0.05, 4.0))
boom = cube("Pivot_Boom", (-0.8, 0, 1.0), (1.4, 0.04, 0.04))
tiller = cube("Tiller", (-2.2, 0, 0.6), (0.6, 0.03, 0.03))
tiller.parent = boom
bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
""",
                encoding="utf-8",
            )
            blend_p = tmp / "master.blend"
            run_python_script(script_p, [str(blend_p)], log_path=tmp / "build.log")
            glb_p = tmp / "exports" / "model.glb"
            exp = run_blender(
                "export_boat.py",
                ["--input", str(blend_p), "--output-glb", str(glb_p), "--hull-only"],
            )
            self.assertTrue(exp["hull_only"])
            self.assertIn("Pivot_Mast", exp["stripped_rig_objects"])
            self.assertIn("Pivot_Boom", exp["stripped_rig_objects"])
            self.assertIn("Pivot_Mast", exp["preserved_pivots"])
            self.assertIn("Pivot_Boom", exp["preserved_pivots"])
            # Pivot empties renamed back to the spar names, hardware child kept.
            self.assertIn("Pivot_Mast", exp["node_names"])
            self.assertIn("Pivot_Boom", exp["node_names"])
            self.assertIn("Pivot_Mast", exp["pivots_gltf"])
            self.assertIn("Pivot_Boom", exp["pivots_gltf"])
            self.assertIn("Tiller", exp["driven_nodes"])
            self.assertTrue(glb_p.is_file())
            self.assertEqual(glb_p.read_bytes()[:4], b"glTF")
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_existing_blend_surgery_patch_model(self) -> None:
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_patch_"))
        try:
            spec = resolve_spec("ac40", web=False, workspace_spec_path=tmp / "no_ws_spec.json")
            spec_p = tmp / "spec.json"
            write_json(spec_p, spec)

            bad_script = tmp / "make_bad.py"
            bad_script.write_text(DISTORTED_BLEND_SCRIPT, encoding="utf-8")
            bad_blend = tmp / "bad.blend"
            run_python_script(bad_script, [str(bad_blend)])

            insp_bad_p = tmp / "insp_bad.json"
            res_bad = run_blender("inspect_model.py", ["--input", str(bad_blend), "--spec", str(spec_p), "--output", str(insp_bad_p)])
            self.assertFalse(res_bad["dim_passed"])
            self.assertEqual(res_bad["symmetry_status"], "FAIL")
            self.assertTrue(len(res_bad["missing_pivots"]) > 0)

            patch_p = tmp / "fix.json"
            write_json(patch_p, {
                "operations": [
                    {"op": "align_frame", "bow": "auto", "waterline_to_zero": True},
                    {"op": "symmetrize", "objects": ["Hull"], "direction": "+Y_TO_-Y"},
                    {"op": "scale_to_spec", "objects": ["Hull"], "from_spec": True},
                    {
                        "op": "deform_hull_stations",
                        "objects": ["Hull"],
                        "sheer_dz_u": [[-1.0, -0.35], [0.0, 0.0], [1.0, 0.25]],
                        "keel_dz_u": [[-1.0, 0.20], [0.0, -0.05], [1.0, 0.45]],
                    },
                    {
                        "op": "replace_part",
                        "kind": "rudder_tfoil",
                        "name": "Rudder",
                        "params": {"x": -5.9, "z_top": 0.7, "z_tip": -3.5, "elevator_span": 1.3},
                    },
                    {"op": "clean_mesh", "objects": ["*"]},
                    {"op": "sync_pivots"},
                ]
            })
            fixed_blend = tmp / "fixed.blend"
            run_blender("patch_model.py", ["--input", str(bad_blend), "--patch", str(patch_p), "--output", str(fixed_blend), "--spec", str(spec_p)])

            insp_fix_p = tmp / "insp_fix.json"
            res_fix = run_blender("inspect_model.py", ["--input", str(fixed_blend), "--spec", str(spec_p), "--output", str(insp_fix_p)])
            insp_fix = read_json(insp_fix_p)

            self.assertEqual(res_fix["symmetry_status"], "PASS", f"Symmetry should pass after fix: {res_fix}")
            self.assertEqual(res_fix["missing_pivots"], [])
            self.assertEqual(res_fix["inverted_objects"], [])
            self.assertEqual(insp_fix["dimension_audit"]["checks"]["loa"]["status"], "PASS")
            self.assertEqual(insp_fix["dimension_audit"]["checks"]["beam"]["status"], "PASS")
            self.assertEqual(insp_fix["dimension_audit"]["checks"]["draft"]["status"], "PASS")
            self.assertFalse(insp_fix["longitudinal_curves"]["is_flat_sheer"])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


class PipelineQATests(unittest.TestCase):
    def test_drawing_roles_allowed_and_manifest_preserves_calibration(self) -> None:
        self.assertEqual(infer_ref_role("drawing_side_profile.png"), "drawing_side")
        self.assertEqual(infer_ref_role("official_drawing_plan.png"), "drawing_plan")
        self.assertEqual(infer_ref_role("hobie16_line_drawing.jpg"), "drawing_side")
        self.assertIsNone(_BAD_REF_RE.search("Hobie 16 line drawing plan diagram"))
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_manifest_"))
        try:
            refs = tmp / "refs"
            refs.mkdir()
            Image.new("RGB", (64, 32), "white").save(refs / "drawing_side.png")
            cal = {"p1_px": [0, 0], "p2_px": [500, 0], "distance_m": 5.0,
                   "origin_px": [320, 200], "waterline_y_px": 200}
            write_json(refs / "refs_manifest.json", {
                "boat": "test", "usage_note": "reference only",
                "refs": [{"file": "drawing_side.png", "role": "drawing_side",
                          "source_url": "https://example.invalid/drawing",
                          "license": "reference only", "calibration": cal}],
            })
            manifest = build_refs_manifest(refs)
            entry = manifest["references"][0]
            self.assertEqual(entry["calibration"], cal)
            self.assertEqual(entry["source_url"], "https://example.invalid/drawing")
            self.assertEqual(manifest["usage_note"], "reference only")
            self.assertEqual(manifest["refs"], manifest["references"])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def _drawing_fixture(self, tmp: Path, model_len_px: int):
        # Drawing: 1000x400, hull silhouette x 250..750 (5 m at 100 px/m),
        # waterline y=300, origin (x=0) at px 500. Line-art rectangle.
        drawing = Image.new("RGB", (1000, 400), "white")
        d = ImageDraw.Draw(drawing)
        d.rectangle([250, 200, 750, 300], outline="black", width=3)
        d.line([(250, 320), (750, 320)], fill="black", width=2)  # scale bar
        drawing_p = tmp / "drawing_side.png"
        drawing.save(drawing_p)
        # Render: transparent, silhouette centred, same 100 px/m.
        render = Image.new("RGBA", (1000, 200), (0, 0, 0, 0))
        rd = ImageDraw.Draw(render)
        x0 = 500 - model_len_px // 2
        rd.rectangle([x0, 50, x0 + model_len_px, 150], fill=(200, 200, 200, 255))
        render_p = tmp / "side_full.png"
        render.save(render_p)
        entry = {"filename": drawing_p.name, "role": "drawing_side", "calibration": {
            "p1_px": [250, 320], "p2_px": [750, 320], "distance_m": 5.0,
            "origin_px": [500, 300], "waterline_y_px": 300, "view": "side_full",
        }}
        meta = {"px_per_m": 100.0, "center": [0.0, 0.0, 0.5]}
        return drawing_p, render_p, entry, meta

    def test_drawing_overlay_true_scale_catches_scale_error(self) -> None:
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_drawing_"))
        try:
            drawing_p, render_p, entry, meta = self._drawing_fixture(tmp, 500)
            ok = compare_drawing_pair(drawing_p, render_p, "drawing_side",
                                      tmp / "ov_ok.png", entry=entry, render_meta=meta)
            self.assertEqual(ok["status"], "ok")
            self.assertGreater(ok["silhouette_iou"], 0.9)
            self.assertAlmostEqual(ok["length_err_pct"], 0.0, delta=1.0)

            # 10% too long at the same px/m must NOT auto-fit away.
            _, render_big, _, _ = self._drawing_fixture(tmp, 550)
            big = compare_drawing_pair(drawing_p, render_big, "drawing_side",
                                       tmp / "ov_big.png", entry=entry, render_meta=meta)
            self.assertLess(big["silhouette_iou"], ok["silhouette_iou"] - 0.05)
            self.assertAlmostEqual(big["length_err_pct"], 10.0, delta=1.5)

            uncal = compare_drawing_pair(drawing_p, render_p, "drawing_side",
                                         tmp / "ov_uncal.png", entry={}, render_meta=meta)
            self.assertEqual(uncal["status"], "calibration_missing")
            self.assertIsNone(uncal["silhouette_iou"])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_register_drift_blocks_until_accepted(self) -> None:
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_drift_"))
        try:
            glb = tmp / "model.glb"
            glb.write_bytes(b"glTF-test")
            spec = {"slug": "hobie-16", "name": "Hobie 16", "classId": "hobie16",
                    "replace": ["hull_hobie16"], "waterlineOffsetY": 0.245,
                    "pivots": {"Pivot_Mast": [0.49, 0.5683, 0.0]}}
            man = tmp / "glb-boats.json"
            reg = register_unity(spec, glb, streaming_dir=tmp / "boats", manifest_path=man)
            self.assertEqual(reg["drift"], [])

            drifted = dict(spec, waterlineOffsetY=0.30, replace=[],
                           pivots={"Pivot_Mast": [0.49, 0.6545, 0.0]})
            with self.assertRaises(RegisterDriftError) as ctx:
                register_unity(drifted, glb, streaming_dir=tmp / "boats", manifest_path=man)
            fields = {d["field"] for d in ctx.exception.drift}
            self.assertEqual(fields, {"waterlineY", "replace", "pivots.Pivot_Mast"})
            # Manifest untouched by the blocked registration.
            self.assertEqual(read_json(man)["boats"][0]["waterlineY"], 0.245)

            reg2 = register_unity(drifted, glb, streaming_dir=tmp / "boats",
                                  manifest_path=man, accept_drift=True)
            self.assertTrue(reg2["drift_accepted"])
            self.assertEqual(read_json(man)["boats"][0]["waterlineY"], 0.30)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_gate_and_status_section(self) -> None:
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_gate_"))
        try:
            ws = boat_workspace("gate-test-boat")
            # Redirect workspace into tmp (boat_workspace is path-only).
            ws = {k: (tmp / v.name if isinstance(v, Path) and v.parent == ws["root"]
                      else tmp if k == "root" else v) for k, v in ws.items()}
            for k in ("root", "exports"):
                ws[k].mkdir(parents=True, exist_ok=True)
            write_json(ws["inspection_path"], {
                "measured": {"loa_basis": "hull", "beam_basis": "hull_deck"},
                "dimension_audit": {"passed": True, "fail_count": 0, "warn_count": 0},
                "symmetry": {"status": "PASS", "rms_m": 0.01, "tolerance_m": 0.03},
                "topology": {"inverted_objects": []},
                "clearances": [],
                "pivots": {"passed": True, "missing": [], "failed": [],
                           "max_diff_m": 0.005, "tolerance_m": 0.02},
                "waterline_audit": {"passed": True, "delta_m": 0.0,
                                    "tolerance_m": 0.02, "status": "PASS"},
                "orientation_audit": {"passed": True, "bow_axis": "+x"},
            })
            write_json(ws["comparison_path"], {
                "pairs": [], "drawing_pairs": [
                    {"kind": "drawing", "role": "drawing_side", "status": "ok",
                     "ref_file": "drawing_side.png", "silhouette_iou": 0.9,
                     "length_err_pct": 0.5},
                    {"kind": "drawing", "role": "drawing_plan", "status": "ok",
                     "ref_file": "drawing_plan.png", "silhouette_iou": 0.88,
                     "length_err_pct": -0.4},
                ],
            })
            (ws["root"] / "review.md").write_text(
                "# Review\nReviewer: independent\nVerdict: PASS\nDefects: none blocking.\n",
                encoding="utf-8")
            status = tmp / "BOAT_AUDIT_STATUS.md"
            status.write_text("# Boat Audit Status\n\nExisting notes.\n", encoding="utf-8")
            result = run_gate("gate-test-boat", ws, spec={"name": "Gate Test"},
                              status_path=status, require_drawings="both")
            self.assertTrue(result["passed"], result["checks"])
            text = status.read_text(encoding="utf-8")
            self.assertIn("Existing notes.", text)
            self.assertIn("Gate: Gate Test", text)
            # Idempotent: second run replaces, not duplicates, the section.
            run_gate("gate-test-boat", ws, spec={"name": "Gate Test"},
                     status_path=status, require_drawings="both")
            self.assertEqual(status.read_text(encoding="utf-8").count("boat-gate:gate-test-boat:start"), 1)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_export_roundtrip_validator(self) -> None:
        export_info = {"size_gltf": [5.04, 8.6, 2.41], "draco_requested": True,
                       "draco_used": True,
                       "pivots_gltf": {"Pivot_Mast": [0.49, 0.57, 0.0]}}
        inspection = {
            "topology": {"total_tris": 22000, "inverted_objects": []},
            "bounds": {"full": {"size": [5.04, 2.41, 8.6]}},
            "pivots": {"found": {"Pivot_Mast": {"gltf": [0.49, 0.57, 0.0]}}},
        }
        ok = validate_export_roundtrip(export_info, inspection, tri_budget=50000)
        self.assertTrue(ok["passed"], ok["checks"])
        bad = validate_export_roundtrip(
            export_info,
            {**inspection, "topology": {"total_tris": 60000, "inverted_objects": ["Hull"]},
             "pivots": {"found": {}}},
            tri_budget=50000)
        self.assertFalse(bad["passed"])

    def test_master_discovery_and_hull_only_default(self) -> None:
        tmp = Path(tempfile.mkdtemp(prefix="bp_test_master_"))
        try:
            ws = boat_workspace("corsair-f27")
            ws = {k: (tmp / "ws" / v.name if isinstance(v, Path) and v.parent == ws["root"]
                      else tmp / "ws" if k == "root" else v) for k, v in ws.items()}
            art = tmp / "ArtSource" / "blend" / "corsair-f27"
            art.mkdir(parents=True)
            (art / "F27_master.blend").write_bytes(b"blend")
            (art / "F27_master.blend1").write_bytes(b"backup")
            found = find_master_blend("corsair-f27", ws, repo_root=tmp)
            self.assertEqual(found.name, "F27_master.blend")
            import boat_pipeline
            args = boat_pipeline.build_parser().parse_args(["export", "corsair-f27"])
            self.assertTrue(args.hull_only)
            args = boat_pipeline.build_parser().parse_args(
                ["export", "corsair-f27", "--no-hull-only"])
            self.assertFalse(args.hull_only)
            args = boat_pipeline.build_parser().parse_args(
                ["export", "corsair-f27", "--hull-only"])
            self.assertTrue(args.hull_only)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_dimension_bases_explicit(self) -> None:
        skiff = resolve_spec("18ft Skiff", web=False,
                             workspace_spec_path=Path("/nonexistent/spec.json"))
        self.assertEqual(skiff["loaIncludes"], "sprit")
        hobie = resolve_spec("Hobie 16", web=False,
                             workspace_spec_path=Path("/nonexistent/spec.json"))
        self.assertEqual(hobie["loaIncludes"], "hull")
        self.assertEqual(hobie["tolerances"]["pivot_m"], 0.02)


if __name__ == "__main__":
    unittest.main()
