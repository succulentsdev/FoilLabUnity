"""Unit tests for the GeoFrame port in camera_manifest.py. Run: python -m unittest Tools/VenueCapture/test_camera_manifest.py

Expected values are derived by hand from GeoFrame.ToWeb for sandiego (origin 32.709,-117.182, +x bearing 202.5, S = 0.7):
 north 0.001 deg = 111.19493 m;  cos(202.5) = -0.92388, sin(202.5) = -0.38268
   -> x = n*cos(B)*S = -71.9122, z = -n*sin(B)*S = +29.7857
 east 0.001 deg at lat 32.709 = 93.5710 m; x = e*sin(B)*S = -25.0657, z = e*cos(B)*S = -60.5082
"""
import json, math, sys, unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import camera_manifest as cm


class GeoFrameTests(unittest.TestCase):
    def setUp(self):
        self.f = cm.GeoFrame(32.709, -117.182, 202.5)

    def assertXZ(self, got, x, z, tol=0.01):
        self.assertAlmostEqual(got[0], x, delta=tol); self.assertAlmostEqual(got[1], z, delta=tol)

    def test_origin(self):
        self.assertXZ(self.f.to_web(32.709, -117.182), 0, 0, 1e-9)

    def test_due_north_and_east(self):
        self.assertXZ(self.f.to_web(32.710, -117.182), -71.9122, 29.7857)
        self.assertXZ(self.f.to_web(32.709, -117.181), -25.0657, -60.5082)

    def test_scale_applied_once(self):
        a = self.f.to_web(32.710, -117.182); b = cm.GeoFrame(32.709, -117.182, 202.5).to_web(32.710, -117.182)
        self.assertAlmostEqual(math.hypot(*a), 111.19493 * 0.7, delta=0.01)  # not 0.49 (0.7 twice) and not 111.19
        self.assertEqual(a, b)

    def test_north_and_dir_match_to_web(self):
        n = self.f.north()
        self.assertXZ(n, math.cos(math.radians(202.5)), -math.sin(math.radians(202.5)), 1e-12)
        x, z = self.f.to_web(32.710, -117.182)
        self.assertXZ((x / math.hypot(x, z), z / math.hypot(x, z)), *n, tol=1e-6)
        self.assertXZ(self.f.dir(202.5), 1, 0, 1e-12)      # +x is the bearing
        self.assertXZ(self.f.dir(292.5), 0, 1, 1e-12)      # +z is a quarter turn clockwise

    def test_round_trip(self):
        for lat, lon in [(32.7096, -117.1679), (32.69, -117.2), (32.75, -117.1)]:
            x, z = self.f.to_web(lat, lon); la, lo = self.f.from_web(x, z)
            self.assertAlmostEqual(la, lat, places=9); self.assertAlmostEqual(lo, lon, places=9)

    def test_sim_to_unity_flips_z(self):
        self.assertEqual(cm.sim_to_unity(1.5, 3, -2.0), (1.5, 3, 2.0))

    def test_frame_matches_venues_json_and_docs(self):
        f, v = cm.load_frame()
        self.assertEqual((f.lat, f.lon, f.bearing), (32.709, -117.182, 202.5))
        self.assertEqual(cm.S, 0.7)
        # handoff: 100 m - 2 km real = about 70 - 1,400 Unity units
        la, lo = cm.offset(32.709, -117.182, 90, 2000); self.assertAlmostEqual(math.hypot(*f.to_web(la, lo)), 1400, delta=1.5)


class ManifestTests(unittest.TestCase):
    def test_manifest_consistent(self):
        import tempfile
        with tempfile.TemporaryDirectory() as d:
            m = cm.build(Path(d) / "m.json")
        self.assertEqual(len([p for p in m["poses"] if p["kind"] == "seed"]), 3)
        self.assertEqual(len([p for p in m["poses"] if p["kind"] == "range"]), 15)
        for p in m["poses"]:
            c = p["camera_to_target"]
            self.assertAlmostEqual(c["horizontal_unity"] / 0.7, c["horizontal_real_m"], delta=0.2)
            if p["kind"] == "range":
                self.assertAlmostEqual(c["horizontal_real_m_haversine"], p["nominal_distance_m"], delta=p["nominal_distance_m"] * 0.01 + 1)
        if m["water_mask"]["available"]:
            self.assertEqual(m["foillab_shot_look"].count(";") + 1, len(m["poses"]) - len(m["foillab_shot_look_excluded"]))
        else:
            self.assertTrue(all("unverified" in p["flags"] for p in m["poses"]))


if __name__ == "__main__":
    unittest.main()
