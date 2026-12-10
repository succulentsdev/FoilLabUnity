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
from bp_compare import run_comparison  # noqa: E402
from bp_register import register_unity  # noqa: E402
from bp_spec import resolve_spec  # noqa: E402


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

            s_dir = tmp / "StreamingAssets" / "boats"
            man_p = tmp / "glb-boats.json"
            reg = register_unity(spec, glb_p, pivots_gltf=exp["pivots_gltf"], streaming_dir=s_dir, manifest_path=man_p)
            self.assertTrue(Path(reg["dest_glb"]).is_file())
            man = read_json(man_p)
            self.assertEqual(man["boats"][0]["slug"], "ac40")
            self.assertGreaterEqual(len(man["boats"][0]["pivots"]), 4)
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


if __name__ == "__main__":
    unittest.main()
