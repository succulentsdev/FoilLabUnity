"""Tests for bake_projection.py (bake B). SYNTHETIC fixture data only.

Run: python -m unittest discover -s Tools/VenueCapture/tests -p "test_bake_projection.py" -v

A textured ground-truth scene is rendered with an independent analytic ray caster (not the bake's
rasterizer) from known cameras, so the bake's recovered atlas can be compared with the known pattern.
"""
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import bake_projection as bp  # noqa: E402
import venue_capture as vc  # noqa: E402

W, H = 480, 270
SENTINEL = np.array([0, 255, 255], np.uint8)  # colour of the occluding block; never produced by the wall texture


def texture(face_idx, s, t):
    """Known unique pattern: (s, t) gradients plus a per-face checker. s, t arrays in [0,1]."""
    chk = ((np.floor(s * 8) + np.floor(t * 8) + face_idx) % 2).astype(np.float32)
    return np.stack([s * 255, t * 255, 30 + 120 * chk], -1)


def render_truth(scene, surfaces, cam):
    """Analytic ray cast. Returns (rgb uint8 HxWx3, exclusion mask HxW)."""
    k = cam["intrinsics_px"]
    pos, r, u, f = bp.cam_vectors(cam)
    gx, gy = np.meshgrid(np.arange(W) + 0.5, np.arange(H) + 0.5)
    d = (f[None] + ((gx.reshape(-1) - k["cx"]) / k["fx"])[:, None] * r[None]
         - ((gy.reshape(-1) - k["cy"]) / k["fy"])[:, None] * u[None])
    tbest = np.full(len(d), np.inf)
    rgb = np.tile(np.array([177, 208, 222], np.float32), (len(d), 1))
    water = np.zeros(len(d), bool)
    for fi, s in enumerate(surfaces):
        den = d @ s.normal
        with np.errstate(divide="ignore", invalid="ignore"):
            t = ((s.origin - pos) @ s.normal) / den
        ok = (den < 0) & (t > 0.01) & (t < tbest)
        if not ok.any():
            continue
        P = pos + t[ok, None] * d[ok]
        a = (P - s.origin) @ s.U / (s.U @ s.U)
        b = (P - s.origin) @ s.V / (s.V @ s.V)
        inside = (a >= 0) & (a <= 1) & (b >= 0) & (b <= 1)
        idx = np.nonzero(ok)[0][inside]
        tbest[idx] = t[idx]
        if scene["objects"][s.obj_index]["id"] == "occluding_foreground_block":
            rgb[idx] = SENTINEL
        else:
            rgb[idx] = texture(fi, a[inside], b[inside])
        water[idx] = s.obj_id == "water_excluded"
    return (np.clip(rgb, 0, 255).round().astype(np.uint8).reshape(H, W, 3),
            (water.reshape(H, W) * 255).astype(np.uint8))


def analytic_occluded(scene, P, cam_pos, eps=0.25):
    """Independent slab test: is the segment cam->P blocked by any box before P (by more than eps = 0.25 m, so contact seams do not count)?

    Boxes that contain P (own building, or fixture boxes that interpenetrate) are not occluders of P.
    """
    d = P - cam_pos
    dist = np.linalg.norm(d, axis=1)
    d = d / dist[:, None]
    hit = np.zeros(len(P), bool)
    for o in scene["objects"]:
        lo = np.array(o["center"]) - np.array(o["size"]) / 2
        hi = np.array(o["center"]) + np.array(o["size"]) / 2
        inside = ((P >= lo - 1e-3) & (P <= hi + 1e-3)).all(1)
        with np.errstate(divide="ignore", invalid="ignore"):
            a, b = (lo - cam_pos) / d, (hi - cam_pos) / d
        tmin = np.nanmax(np.minimum(a, b), axis=1)
        tmax = np.nanmin(np.maximum(a, b), axis=1)
        hit |= (tmax >= np.maximum(tmin, 0)) & (tmin > 0) & (tmin < dist - eps) & ~inside
    return hit


def make_scene(extra_cams=()):
    scene = vc.make_scene()
    poses = [("train_000", (-58, 5, -48), (-5, 35, 18)), ("train_001", (-28, 5, -48), (-2, 39, 19)),
             ("train_002", (8, 5, -48), (2, 38, 19)), ("train_003", (38, 5, -48), (8, 36, 21))]
    cams = []
    for cid, p, t in list(poses) + list(extra_cams):
        c = vc.camera(p, t, W, H)
        c.update(camera_id=cid, split="train")
        cams.append(c)
    for cid, p, t in (("holdout_000", (-43, 6, -55), (0, 38, 22)),):
        c = vc.camera(p, t, W, H)
        c.update(camera_id=cid, split="holdout", image="does/not/exist.png", excluded_mask="does/not/exist.png")
        cams.append(c)
    return {"objects": scene, "cameras": cams}


def synth_images(doc):
    surfaces = bp.build_surfaces(doc["objects"])
    return {c["camera_id"]: render_truth(doc, surfaces, c) for c in doc["cameras"] if c["split"] == "train"}


def wall_sel(res):
    ids = [i for i in res.bake_surfaces if res.surfaces[i].obj_id == "recessed_test_wall"]
    return np.isin(res.tex_surface, ids)


def tile_of(res, sid):
    i = [k for k, s in enumerate(res.surfaces) if s.sid == sid][0]
    return res.tex_surface == i


class RoundTrip(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.doc = make_scene()
        cls.images = synth_images(cls.doc)
        cls.res = bp.bake(cls.doc, images=cls.images)

    def test_only_train_cameras_and_holdout_never_read(self):
        self.assertEqual(self.res.camera_ids, ["train_000", "train_001", "train_002", "train_003"])
        # holdout paths do not exist; reaching them would have raised in setUpClass
        rep = bp.report_metrics(self.res)
        self.assertEqual(rep["holdout_cameras_used"], [])

    def test_round_trip_reproduces_unique_pattern(self):
        res = self.res
        owners = [i for i in res.bake_surfaces if res.surfaces[i].obj_id != "occluding_foreground_block"]
        T = res.cfg.tile
        ed = lambda x: np.abs(x * 8 - np.round(x * 8)) * T / 8 < 1.5

        def metrics(min_conf):
            sel = ~res.fallback & (res.confidence >= min_conf) & np.isin(res.tex_surface, owners)
            pos = np.nonzero(sel)[0] % (T * T)
            s, t = ((pos % T) + 0.5) / T, ((pos // T) + 0.5) / T
            truth = texture(res.tex_surface[sel].astype(np.float32), s, t)
            got = bp.linear_to_srgb(res.color_lin[sel]) * 255
            # Skip texels within 1.5 texels of a checker edge: a sharp edge resampled at another scale blurs.
            sm = ~(ed(s) | ed(t))
            err = np.abs(got - truth)[sm]
            return (int(sel.sum()), float(err.mean()), float(np.corrcoef(got[sm].ravel(), truth[sm].ravel())[0, 1]),
                    float(np.abs(got[sm][:, :2] - truth[sm][:, :2]).mean()))
        all_n, all_mae, all_corr, _ = metrics(0.0)
        hi_n, hi_mae, hi_corr, hi_grad = metrics(0.7)
        print(f"\n[round trip] all covered: n={all_n} MAE={all_mae:.2f}/255 corr={all_corr:.4f}; "
              f"confidence>=0.7: n={hi_n} MAE={hi_mae:.2f}/255 gradient MAE={hi_grad:.2f}/255 corr={hi_corr:.4f}")
        self.assertGreater(all_n, 10000)
        self.assertGreater(hi_n, 5000)
        self.assertLess(all_mae, 3.0)
        self.assertGreater(all_corr, 0.98)
        self.assertLess(hi_mae, 1.5)
        self.assertGreater(hi_corr, 0.995)

    def test_no_accepted_observation_is_analytically_occluded(self):
        res = self.res
        bad = 0
        total = 0
        for ci, cid in enumerate(res.camera_ids):
            cam = next(c for c in self.doc["cameras"] if c["camera_id"] == cid)
            idx = np.nonzero(res.valid[ci])[0]
            occ = analytic_occluded(self.doc, res.points[idx], np.array(cam["position_enu_m"]))
            bad += int(occ.sum())
            total += len(idx)
        print(f"\n[occlusion audit] accepted observations={total} analytically occluded={bad}")
        self.assertEqual(bad, 0)

    def test_occluded_wall_shows_no_block_bleed(self):
        res = self.res
        wall = wall_sel(res)
        covered = wall & ~res.fallback
        self.assertGreater(covered.sum(), 1000)
        got = (bp.linear_to_srgb(res.color_lin[covered]) * 255)
        dist = np.abs(got - SENTINEL[None].astype(np.float32)).max(1)
        print(f"\n[wall bleed] wall covered texels={covered.sum()} min max-channel distance to block colour={dist.min():.1f}")
        self.assertGreater(dist.min(), 60.0)
        # and every wall observation that was accepted is analytically unobstructed
        for ci, cid in enumerate(res.camera_ids):
            cam = next(c for c in self.doc["cameras"] if c["camera_id"] == cid)
            idx = np.nonzero(res.valid[ci] & wall)[0]
            self.assertFalse(analytic_occluded(self.doc, res.points[idx], np.array(cam["position_enu_m"])).any())

    def test_deterministic(self):
        again = bp.bake(self.doc, images=self.images)
        self.assertTrue(np.array_equal(again.color_lin, self.res.color_lin))
        self.assertTrue(np.array_equal(again.confidence, self.res.confidence))


class OccludedWall(unittest.TestCase):
    """A camera sitting straight behind the foreground block cannot see part of the recessed wall."""

    @classmethod
    def setUpClass(cls):
        cls.doc = make_scene()
        cls.doc["cameras"] = [c for c in cls.doc["cameras"] if c["split"] == "holdout"]
        c = vc.camera((4, 18, -40), (8, 18, 22), W, H)
        c.update(camera_id="train_occ", split="train")
        cls.doc["cameras"].insert(0, c)
        cls.images = synth_images(cls.doc)
        cls.res = bp.bake(cls.doc, images=cls.images)

    def test_blocked_wall_texels_rejected_and_fall_back(self):
        res = self.res
        wall = wall_sel(res)
        cam = self.doc["cameras"][0]
        face = np.array([res.surfaces[i].face == "south" for i in res.tex_surface])
        pos = np.array(cam["position_enu_m"])
        to = pos - res.points
        cosi = (res.normals * to).sum(1) / np.linalg.norm(to, axis=1)
        px, py, z = bp.project_points(res.points, cam)
        inview = (z > 0) & (px >= 4) & (px < W - 4) & (py >= 4) & (py < H - 4)
        cand = np.nonzero(wall & face & (cosi > res.cfg.min_cos) & inview)[0]
        truth_occ = np.zeros(len(res.points), bool)
        truth_occ[cand] = analytic_occluded(self.doc, res.points[cand], pos)
        self.assertGreater(truth_occ.sum(), 500, "test camera must actually be blocked from part of the wall")
        accepted_blocked = int((res.valid[0] & truth_occ).sum())
        rejected = int((res.reject["occluded"][0] & truth_occ).sum())
        print(f"\n[blocked wall] truly occluded wall texels={truth_occ.sum()} accepted={accepted_blocked} rejected as occluded={rejected} ({rejected / truth_occ.sum():.1%})")
        self.assertEqual(accepted_blocked, 0)
        self.assertGreater(rejected / truth_occ.sum(), 0.9)
        # no evidence -> flat material fallback colour, never the block's colour
        self.assertTrue(res.fallback[truth_occ & ~res.valid[0]].all())
        got = bp.linear_to_srgb(res.color_lin[truth_occ]) * 255
        self.assertGreater(np.abs(got - SENTINEL[None].astype(np.float32)).max(1).min(), 60.0)
        fb = bp._fallback_color(self.doc["objects"][5], "south")
        self.assertTrue(np.allclose(res.color_lin[truth_occ & res.fallback], fb, atol=1e-6))
        self.assertTrue(np.all(res.flags[truth_occ & res.fallback] & bp.FLAG_FALLBACK))


class RejectionTests(unittest.TestCase):
    def setUp(self):
        self.doc = make_scene()
        self.images = synth_images(self.doc)

    def test_behind_camera_and_out_of_crop(self):
        res = bp.bake(self.doc, images=self.images)
        self.assertGreater(res.reject["out_of_crop"].sum(), 0)
        # a camera facing away sees nothing: everything is behind or out of crop
        doc = make_scene([("train_away", (0, 5, -48), (0, 5, -100))])
        away = bp.bake(doc, images=synth_images(doc))
        i = away.camera_ids.index("train_away")
        self.assertEqual(int(away.valid[i].sum()), 0)
        self.assertGreater(int(away.reject["behind"][i].sum()), 0)

    def test_masked_pixels_rejected(self):
        imgs = {k: (v[0], v[1].copy()) for k, v in self.images.items()}
        imgs["train_001"][1][:, :] = 255  # whole view excluded
        res = bp.bake(self.doc, images=imgs)
        i = res.camera_ids.index("train_001")
        self.assertEqual(int(res.valid[i].sum()), 0)
        self.assertGreater(int(res.reject["masked"][i].sum()), 0)

    def test_backfacing_and_grazing_counted(self):
        res = bp.bake(self.doc, images=self.images)
        self.assertGreater(res.reject["backfacing"].sum(), 0)
        self.assertGreater(res.reject["grazing"].sum(), 0)
        # accepted observations obey the incidence limit
        for ci, cid in enumerate(res.camera_ids):
            cam = next(c for c in self.doc["cameras"] if c["camera_id"] == cid)
            v = np.nonzero(res.valid[ci])[0]
            to = np.array(cam["position_enu_m"]) - res.points[v]
            cosi = (res.normals[v] * to).sum(1) / np.linalg.norm(to, axis=1)
            self.assertGreaterEqual(cosi.min(), res.cfg.min_cos - 1e-6)

    def test_bright_outlier_rejected(self):
        # one view carries a bright wrong colour on the first train image only; with 4 views the median wins
        imgs = {k: (v[0].copy(), v[1]) for k, v in self.images.items()}
        imgs["train_000"][0][:, :] = (255, 255, 255)
        res = bp.bake(self.doc, images=imgs)
        multi = res.valid.sum(0) >= 3
        self.assertGreater(multi.sum(), 100)
        self.assertGreater(((res.flags & bp.FLAG_OUTLIER) > 0).sum(), 0)
        used_white = res.used[0] & multi
        self.assertEqual(int(used_white.sum()), 0)

    def test_holdout_image_content_cannot_change_output(self):
        a = bp.bake(self.doc, images=self.images)
        junk = dict(self.images)
        junk["holdout_000"] = (np.full((H, W, 3), 255, np.uint8), np.zeros((H, W), np.uint8))
        b = bp.bake(self.doc, images=junk)
        self.assertTrue(np.array_equal(a.color_lin, b.color_lin))
        self.assertNotIn("holdout_000", b.camera_ids)


class FixtureCli(unittest.TestCase):
    def test_repeatable_command_on_real_fixture_outputs_labelled(self):
        with tempfile.TemporaryDirectory() as td:
            td = Path(td)
            vc.fixture(td / "fx")
            rc = bp.main(["--fixture", str(td / "fx"), "--output", str(td / "bake")])
            self.assertEqual(rc, 0)
            out = td / "bake"
            rep = json.loads((out / "synthetic_bake_report.json").read_text())
            self.assertTrue(rep["synthetic"])
            self.assertEqual(rep["holdout_cameras_used"], [])
            self.assertTrue(all(p.name.startswith("synthetic_") or p.name.startswith("SYNTHETIC") for p in out.iterdir()))
            for p in out.glob("*.png"):
                self.assertIn("SYNTHETIC", Image.open(p).text["label"])
            print(f"\n[fixture bake] covered={rep['covered_fraction']} fallback={rep['fallback_fraction']} mean_obs={rep['mean_observations_covered']}")
            self.assertGreater(rep["covered_fraction"], 0.2)
            # fixture images: every accepted wall observation is analytically unobstructed
            scene, _ = bp.load_scene(td / "fx")
            res = bp.bake(scene, td / "fx")
            wall = wall_sel(res)
            for ci, cid in enumerate(res.camera_ids):
                cam = next(c for c in scene["cameras"] if c["camera_id"] == cid)
                idx = np.nonzero(res.valid[ci] & wall)[0]
                self.assertFalse(analytic_occluded(scene, res.points[idx], np.array(cam["position_enu_m"])).any())


if __name__ == "__main__":
    unittest.main()
