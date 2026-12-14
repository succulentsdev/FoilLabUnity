"""Synthetic tests for compare_masked. Run: python -m unittest Tools/VenueCapture/test_compare_masked.py"""
import json, sys, tempfile, unittest
from pathlib import Path
import numpy as np
from PIL import Image
sys.path.insert(0, str(Path(__file__).resolve().parent))
import compare_masked as cm

W, H = 160, 120


def meta(**over):
    # identity-ish camera looking down -z, level: up_cam = (0,1,0) -> horizon at image centre (row 60)
    w2c = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
    proj = [1.0, 0, 0, 0, 0, 1.7778, 0, 0, 0, 0, -1, -0.6, 0, 0, -1, 0]
    m = dict(venue="v", requestedSun="7", requestedTimes="12", requestedSky="G", width=W, height=H, warmRenders=24,
             fieldOfView=50.0, cameraPosition=dict(x=0, y=3, z=0), cameraRotation=dict(x=0, y=0, z=0, w=1),
             worldToCamera=w2c, projection=proj, skyPreset="G", profile="P", climate="Bay", actualSunElevation=7.0,
             waterClarity=8.0, waterSss=1.1, skyShown="G", exposureMode="Fixed", requestedFixedEv100=9.83, presetEv100=9.83)
    m.update(over)
    return m


def scene(rng, water_phase=0.0):
    """Sky (pink-white) above row 60, a textured static building block, blue noisy water below."""
    img = np.zeros((H, W, 3))
    img[:60] = (235, 215, 225)
    img[20:60, 40:90] = (90, 80, 70) + (np.arange(50) % 8 * 6)[None, :, None]   # textured building above horizon, vertical stripes
    yy, xx = np.mgrid[60:H, 0:W]
    wave = 40 * np.sin(xx / 5.0 + yy / 3.0 + water_phase)
    img[60:] = np.stack([90 + wave, 100 + wave, 190 + wave], axis=2)
    return np.clip(img, 0, 255)


def save(folder, stem, img, m):
    folder.mkdir(parents=True, exist_ok=True)
    Image.fromarray(img.astype(np.uint8)).save(folder / f"{stem}.png")
    (folder / f"{stem}.json").write_text(json.dumps(m))


class Horizon(unittest.TestCase):
    def test_level_camera_horizon_at_centre(self):
        r = cm.horizon_rows(meta(), W, H)
        self.assertTrue(np.allclose(r, H / 2))

    def test_pitched_down_moves_horizon_up(self):
        t = np.radians(-10)  # camera pitched down 10 deg (up_cam tilts toward +z... sign checked vs real look0 horizon) -> horizon rises
        c, s = np.cos(t), np.sin(t)
        w2c = [1, 0, 0, 0, 0, c, s, 0, 0, -s, c, 0, 0, 0, 0, 1]
        r = cm.horizon_rows(meta(worldToCamera=w2c), W, H)
        self.assertLess(r[W // 2], H / 2 - 5)

    def test_missing_matrix(self):
        self.assertIsNone(cm.horizon_rows({}, W, H))


class Mask(unittest.TestCase):
    def test_water_excluded_land_sky_kept(self):
        a, b = scene(None, 0.0), scene(None, 1.3)
        mask, _ = cm.build_static_mask(a, b, meta())
        self.assertGreater(mask[:55].mean(), 0.99)       # sky + building
        self.assertLess(mask[66:].mean(), 0.02)          # animated water gone
        m = cm.static_metrics(a, b, mask)
        self.assertLess(m["mae_rgb"], 1e-9)

    def test_static_blue_water_removed_by_colour(self):
        a = scene(None, 0.0)
        mask, parts = cm.build_static_mask(a, a.copy(), meta())  # identical frames: temporal test sees nothing
        self.assertLess(mask[66:].mean(), 0.02)
        self.assertTrue(parts["water_colour"][70:].all())


class Metrics(unittest.TestCase):
    def test_identical_is_perfect(self):
        a = scene(None)
        mask = np.ones((H, W), bool)
        m = cm.static_metrics(a, a, mask)
        self.assertEqual(m["mae_rgb"], 0)
        self.assertIsNone(m["psnr_db"])
        self.assertAlmostEqual(m["ssim"], 1.0, places=9)
        self.assertEqual(m["ev_drift"], 0)

    def test_ev_drift(self):
        a = np.full((H, W, 3), 100.0)
        m = cm.static_metrics(a, a * 2 ** 0.1, np.ones((H, W), bool))
        self.assertAlmostEqual(m["ev_drift"], 0.1, places=6)

    def test_ssim_and_psnr_drop_with_noise(self):
        a = scene(None)
        n = np.clip(a + np.random.default_rng(1).normal(0, 6, a.shape), 0, 255)
        m = cm.static_metrics(a, n, np.ones((H, W), bool))
        self.assertLess(m["ssim"], 0.99)
        self.assertLess(m["psnr_db"], 40)

    def test_edge_offset_detects_shift(self):
        rng = np.random.default_rng(2)
        a = np.repeat(np.kron(rng.integers(0, 255, (12, 16)), np.ones((10, 10)))[..., None], 3, axis=2).astype(float)
        b = np.roll(a, 2, axis=1)  # B content moved right by 2 px
        e = cm.static_metrics(a, b, np.ones((H, W), bool))["edge_offset"]
        self.assertAlmostEqual(abs(e["dx"]), 2, delta=0.3)
        self.assertAlmostEqual(e["dy"], 0, delta=0.3)

    def test_edge_offset_none_when_featureless(self):
        a = np.full((H, W, 3), 50.0)
        self.assertIsNone(cm.static_metrics(a, a, np.ones((H, W), bool))["edge_offset"]["magnitude_px"])


class Sidecars(unittest.TestCase):
    def test_mismatches(self):
        self.assertEqual(cm.sidecar_mismatches(meta(), meta()), [])
        self.assertIn("skyShown", cm.sidecar_mismatches(meta(), meta(skyShown="Night")))
        self.assertIn("requestedFixedEv100", cm.sidecar_mismatches(meta(), meta(requestedFixedEv100=10.5)))
        self.assertIn("cameraPosition", cm.sidecar_mismatches(meta(), meta(cameraPosition=dict(x=1, y=3, z=0))))
        self.assertIn("actualSunElevation", cm.sidecar_mismatches(meta(), meta(actualSunElevation=9.0)))


class Pipeline(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())
        t = self.tmp
        self.rng = np.random.default_rng(5)
        for stem in ("look0", "look1"):
            save(t / "A1", stem, scene(None, 0.0), meta())
            save(t / "A2", stem, scene(None, 1.1), meta())
        self.rep = cm.run_noise(t / "A1", t / "A2", t / "aa", accept_cfg=dict(min_coverage=0.1, max_edge_offset_px=0.5))

    def test_noise_report_and_outputs(self):
        self.assertEqual(self.rep["summary"]["views_pass"], 2)
        for stem in ("look0", "look1"):
            self.assertTrue((self.tmp / "aa" / f"{stem}_heatmap.png").is_file())
            self.assertTrue((self.tmp / "aa" / f"{stem}_mask.png").is_file())
        self.assertTrue((self.tmp / "aa" / "noise_floor.json").is_file())

    def test_noise_excludes_mismatched_sidecar(self):
        save(self.tmp / "A1", "boat", scene(None), meta())
        save(self.tmp / "A2", "boat", scene(None), meta(cameraPosition=dict(x=5, y=3, z=0)))
        rep = cm.run_noise(self.tmp / "A1", self.tmp / "A2", self.tmp / "aa2")
        self.assertEqual([x["view"] for x in rep["excluded_views"]], ["boat"])

    def test_water_only_change_is_within_noise(self):
        for stem in ("look0", "look1"):
            save(self.tmp / "C", stem, scene(None, 2.7), meta())  # different wave phase, land unchanged
        rep = cm.run_evaluate(self.tmp / "A1", self.tmp / "C", self.tmp / "aa", self.tmp / "ev")
        self.assertTrue(rep["pass_"])
        self.assertEqual(rep["counts"]["within_noise"], 2)

    def test_tiny_change_below_noise_not_reported(self):
        for stem in ("look0", "look1"):
            c = scene(None, 0.0)
            c[20:60, 40:90] += 0.4  # sub-level brightening, below guard thresholds
            save(self.tmp / "C", stem, c, meta())
        rep = cm.run_evaluate(self.tmp / "A1", self.tmp / "C", self.tmp / "aa", self.tmp / "ev")
        self.assertEqual(rep["counts"]["significant_change"], 0)

    def test_real_static_change_is_reported(self):
        for stem in ("look0", "look1"):
            c = scene(None, 0.0)
            c[25:55, 45:85] = (200, 60, 60)  # new geometry
            save(self.tmp / "C", stem, c, meta())
        rep = cm.run_evaluate(self.tmp / "A1", self.tmp / "C", self.tmp / "aa", self.tmp / "ev")
        self.assertEqual(rep["counts"]["significant_change"], 2)
        self.assertFalse(rep["pass_"])
        self.assertTrue(cm.run_evaluate(self.tmp / "A1", self.tmp / "C", self.tmp / "aa", self.tmp / "ev2", expect="any")["pass_"])
        self.assertTrue((self.tmp / "ev" / "look0_heatmap.png").is_file())

    def test_sidecar_mismatch_invalidates(self):
        for stem in ("look0", "look1"):
            save(self.tmp / "C", stem, scene(None, 0.0), meta(skyShown="Night"))
        rep = cm.run_evaluate(self.tmp / "A1", self.tmp / "C", self.tmp / "aa", self.tmp / "ev")
        self.assertEqual(rep["counts"]["invalid"], 2)
        self.assertFalse(rep["pass_"])


if __name__ == "__main__":
    unittest.main()
