"""Tests for register.py. Run: python -m unittest Tools/VenueCapture/test_register.py  (from the FoilLab-hdrp folder)."""
import json, math, sys, tempfile, unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import register as rg
import camera_manifest as cm

BEARING = 202.5


def rot(axis, deg):
    a = np.array(axis, float); a /= np.linalg.norm(a); th = math.radians(deg)
    k = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + math.sin(th) * k + (1 - math.cos(th)) * k @ k


TRUE_S, TRUE_R, TRUE_T = 3.7, rot([0.3, -0.5, 0.8], 41.0), np.array([120.0, -340.0, 7.5])


def make_points(n=12, noise_m=0.08, outliers=(2,), holdout=(9, 10, 11), seed=3, units_scale=1.0):
    rng = np.random.default_rng(seed)
    enu = np.column_stack([rng.uniform(-400, 400, n), rng.uniform(-400, 400, n), rng.uniform(0, 60, n)])
    recon = ((enu - TRUE_T) @ TRUE_R) / TRUE_S  # inverse of enu = s R x + t
    enu_obs = enu + rng.normal(0, noise_m, enu.shape)
    for i in outliers: enu_obs[i] += np.array([35.0, -50.0, 12.0])
    return [{"id": f"p{i}", "recon": recon[i].tolist(), "enu": (enu_obs[i] * units_scale).tolist(), "holdout": i in holdout} for i in range(n)], enu


def reg(points, **kw):
    kw.setdefault("crs", "local ENU, origin = venue origin"); kw.setdefault("height_datum", "MLLW"); kw.setdefault("water_level_m", 0.0)
    return rg.register(points, **kw)


class FitTests(unittest.TestCase):
    def test_recovers_known_transform_with_outlier(self):
        pts, _ = make_points()
        r = reg(pts, range_m=100.0)
        self.assertAlmostEqual(r["scale"], TRUE_S, delta=0.01 * TRUE_S)
        self.assertLess(np.abs(np.array(r["rotation"]) - TRUE_R).max(), 2e-3)
        self.assertLess(np.linalg.norm(np.array(r["translation"]) - TRUE_T), 1.0)
        self.assertEqual(r["outliers"], ["p2"])
        self.assertLess(r["fit"]["rms_m"], 0.5)
        self.assertLess(r["holdout"]["max_m"], 0.6)
        self.assertTrue(r["holdout_pass"])
        print(f"\n[measured] scale {r['scale']:.5f} (true {TRUE_S}); fit rms {r['fit']['rms_m']:.3f} m; "
              f"holdout rms {r['holdout']['rms_m']:.3f} m max {r['holdout']['max_m']:.3f} m = {r['holdout']['max_px']:.2f} px @100 m; "
              f"outlier residual {[q['residual_m'] for q in r['residuals'] if q['role']=='outlier'][0]:.1f} m")

    def test_multiple_outliers(self):
        pts, _ = make_points(n=15, outliers=(0, 4, 6), holdout=(12, 13, 14))
        r = reg(pts)
        self.assertEqual(sorted(r["outliers"]), ["p0", "p4", "p6"])
        self.assertAlmostEqual(r["scale"], TRUE_S, delta=0.01 * TRUE_S)

    def test_pixels_at_range(self):
        self.assertAlmostEqual(rg.px_per_m(100.0, 60.0), 9.35, delta=0.05)  # plan: ~9 px per m at 100 m
        pts, _ = make_points()
        r1, r2 = reg(pts, range_m=100.0), reg(pts, range_m=200.0)
        for a, b in zip(r1["residuals"], r2["residuals"]):
            self.assertAlmostEqual(a["residual_px_1080p"], 2 * b["residual_px_1080p"], places=6)
            self.assertAlmostEqual(a["residual_px_1080p"], a["residual_m"] * r1["pixels"]["px_per_m"], places=6)

    def test_holdout_gate_fails_on_bad_holdout(self):
        pts, _ = make_points(outliers=())
        pts[10]["enu"] = (np.array(pts[10]["enu"]) + [4.0, 0, 0]).tolist()  # 4 m ~ 37 px at 100 m
        r = reg(pts)
        self.assertFalse(r["holdout_pass"])
        self.assertGreater(r["holdout"]["max_px"], 30)

    def test_units_feet(self):
        pts, _ = make_points(units_scale=1 / 0.3048)
        r = reg(pts, units="ft")
        self.assertAlmostEqual(r["scale"], TRUE_S, delta=0.01 * TRUE_S)

    def test_json_forward_inverse_roundtrip(self):
        pts, _ = make_points()
        r = reg(pts)
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "reg.json"; rg.save_registration(r, p); r2 = json.loads(p.read_text())
        s, R, t = rg.load_registration(r2)
        inv = r2["inverse"]; si, Ri, ti = inv["scale"], np.array(inv["rotation"]), np.array(inv["translation"])
        x = np.random.default_rng(1).normal(size=(20, 3)) * 100
        back = rg.apply_sim(si, Ri, ti, rg.apply_sim(s, R, t, x))
        self.assertLess(np.abs(back - x).max(), 1e-8)
        self.assertLess(np.abs(np.array(r2["forward_matrix4"]) @ np.array(r2["inverse_matrix4"]) - np.eye(4)).max(), 1e-9)


class RejectionTests(unittest.TestCase):
    def test_too_few_or_many_points(self):
        pts, _ = make_points(n=15, outliers=(), holdout=(12, 13, 14))
        with self.assertRaises(rg.RegistrationError): reg(pts[:7])
        with self.assertRaises(rg.RegistrationError): reg(pts + pts[:1])

    def test_needs_three_holdouts(self):
        pts, _ = make_points(holdout=(10, 11))
        with self.assertRaisesRegex(rg.RegistrationError, "held-out"): reg(pts)

    def test_collinear_rejected(self):
        pts, _ = make_points(outliers=())
        for i, p in enumerate(pts):  # all fit points on a line in both spaces
            if not p["holdout"]: p["recon"] = [float(i), 0.0, 0.0]; p["enu"] = [2.0 * i, 1.0 * i, 0.0]
        with self.assertRaisesRegex(rg.RegistrationError, "collinear"): reg(pts)

    def test_unknown_units(self):
        pts, _ = make_points()
        with self.assertRaisesRegex(rg.RegistrationError, "unknown units"): reg(pts, units="parsecs")

    def test_undeclared_datum_or_crs(self):
        pts, _ = make_points()
        with self.assertRaises(rg.RegistrationError): rg.register(pts, crs=None, height_datum="MLLW")
        with self.assertRaises(rg.RegistrationError): rg.register(pts, crs="x", height_datum="")

    def test_singular_transform_rejected(self):
        with self.assertRaises(rg.RegistrationError): rg.check_similarity(0.0, np.eye(3), np.zeros(3))
        with self.assertRaises(rg.RegistrationError): rg.check_similarity(1.0, np.diag([1, 1, -1.0]), np.zeros(3))  # reflection
        with self.assertRaises(rg.RegistrationError): rg.check_similarity(1.0, np.zeros((3, 3)), np.zeros(3))
        with self.assertRaises(rg.RegistrationError): rg.check_similarity(float("nan"), np.eye(3), np.zeros(3))

    def test_degenerate_coincident_recon(self):
        pts, _ = make_points(outliers=())
        for p in pts: p["recon"] = [1.0, 1.0, 1.0]
        with self.assertRaises(rg.RegistrationError): reg(pts)

    def test_no_consensus(self):
        rng = np.random.default_rng(5)
        pts, _ = make_points(outliers=())
        for p in pts: p["enu"] = (rng.uniform(-400, 400, 3)).tolist()
        with self.assertRaises(rg.RegistrationError): reg(pts)


class CameraTests(unittest.TestCase):
    def test_camera_convention_centre_and_viewpoint(self):
        R = rot([0, 1, 0], 25) @ rot([1, 0, 0], -70)
        C = np.array([4.0, -2.0, 9.0]); t = -R @ C
        np.testing.assert_allclose(-R.T @ t, C, atol=1e-12)
        Rp, tp, c_enu = rg.camera_to_enu(R, t, TRUE_S, TRUE_R, TRUE_T)
        np.testing.assert_allclose(c_enu, rg.apply_sim(TRUE_S, TRUE_R, TRUE_T, C), atol=1e-9)
        # a recon-space point and its ENU image project to the same camera-frame direction; depth scaled by s
        X = np.array([1.0, 5.0, 3.0]); xc = R @ X + t
        np.testing.assert_allclose(Rp @ rg.apply_sim(TRUE_S, TRUE_R, TRUE_T, X) + tp, TRUE_S * xc, atol=1e-9)
        np.testing.assert_allclose(Rp @ Rp.T, np.eye(3), atol=1e-12)


class VenueFrameTests(unittest.TestCase):
    def setUp(self):
        self.f = cm.GeoFrame(32.709, -117.182, BEARING)

    def enu_of(self, lat, lon):
        return np.array([math.radians(lon - self.f.lon) * cm.R_EARTH * math.cos(math.radians(self.f.lat)),
                         math.radians(lat - self.f.lat) * cm.R_EARTH, 0.0])

    def test_matches_geoframe_and_simtounity_once(self):
        for lat, lon, h in [(32.710, -117.182, 0), (32.709, -117.181, 5), (32.7126, -117.1719, 152)]:
            x, z = self.f.to_web(lat, lon)
            want = cm.sim_to_unity(x, h, z)
            e = self.enu_of(lat, lon); e[2] = h
            np.testing.assert_allclose(rg.enu_to_venue(e, BEARING), want, atol=1e-6)

    def test_round_trip(self):
        p = np.random.default_rng(2).normal(size=(10, 3)) * 500
        np.testing.assert_allclose(rg.venue_to_enu(rg.enu_to_venue(p, BEARING), BEARING), p, atol=1e-9)
        # full chain: recon -> ENU -> venue -> ENU -> recon
        s, R, t = TRUE_S, TRUE_R, TRUE_T
        x = np.random.default_rng(4).normal(size=(10, 3)) * 50
        v = rg.apply_sim(s, R, t, x) @ rg.venue_matrix(BEARING).T
        m4 = rg.recon_to_venue_matrix4(s, R, t, BEARING)
        np.testing.assert_allclose(x @ m4[:3, :3].T + m4[:3, 3], v, atol=1e-8)
        back = rg.apply_sim(*rg._inv_tuple(s, R, t), rg.venue_to_enu(v, BEARING))
        np.testing.assert_allclose(back, x, atol=1e-8)

    def test_north_direction(self):
        # +1 m north must land on GeoFrame.north() (unity x, -z of web) times S; east must be perpendicular
        n = rg.enu_to_venue([0, 1, 0], BEARING)
        wx, wz = self.f.north()
        np.testing.assert_allclose(n, [wx * cm.S, 0, -wz * cm.S], atol=1e-12)
        e = rg.enu_to_venue([1, 0, 0], BEARING)
        self.assertAlmostEqual(float(n @ e), 0.0, places=12)

    def test_scale_bar_applied_once(self):
        a = rg.enu_to_venue([0, 0, 0], BEARING); b = rg.enu_to_venue([100, 0, 0], BEARING)
        self.assertAlmostEqual(float(np.linalg.norm(b - a)), 100 * cm.S, places=9)  # 70, not 49 (twice) or 100 (none)
        up = rg.enu_to_venue([0, 0, 50], BEARING)
        self.assertAlmostEqual(float(up[1]), 50.0, places=12)  # heights stay world metres, as in camera_manifest.py

    def test_handedness_flipped_exactly_once(self):
        self.assertLess(np.linalg.det(rg.venue_matrix(BEARING)), 0)
        np.testing.assert_allclose(np.linalg.det(rg.venue_matrix(BEARING)), -cm.S ** 2, atol=1e-12)
        # east x north = up in ENU; in the venue frame the same triple has opposite orientation (left-handed)
        e, n, u = (rg.enu_to_venue(v, BEARING) for v in ([1, 0, 0], [0, 1, 0], [0, 0, 1]))
        self.assertLess(float(np.cross(e, n) @ u), 0)

    def test_triangle_winding_and_normal(self):
        tri = np.array([[0, 0, 0], [10, 0, 0], [0, 10, 0]], float)  # CCW from above: normal +up (right-handed cross)
        self.assertGreater(np.cross(tri[1] - tri[0], tri[2] - tri[0])[2], 0)
        v = rg.triangle_to_venue(tri, BEARING)
        # Unity front face = clockwise as seen by the viewer; numeric cross(v1-v0, v2-v0) is the Unity normal; must be +y (up)
        un = np.cross(v[1] - v[0], v[2] - v[0])
        self.assertGreater(un[1], 0)
        naive = rg.enu_to_venue(tri, BEARING)
        self.assertLess(np.cross(naive[1] - naive[0], naive[2] - naive[0])[1], 0)  # without the reversal the face would point down
        np.testing.assert_allclose(rg.normal_to_venue([0, 0, 1], BEARING), [0, 1, 0], atol=1e-12)
        # sloped face: normal stays perpendicular to the mapped edges
        tri2 = np.array([[0, 0, 0], [10, 0, 3], [0, 10, 1]], float)
        v2 = rg.enu_to_venue(tri2, BEARING)
        nn = rg.normal_to_venue(np.cross(tri2[1] - tri2[0], tri2[2] - tri2[0]), BEARING)
        self.assertAlmostEqual(float(nn @ (v2[1] - v2[0])), 0.0, places=9)
        self.assertAlmostEqual(float(nn @ (v2[2] - v2[0])), 0.0, places=9)


if __name__ == "__main__":
    unittest.main(verbosity=2)
