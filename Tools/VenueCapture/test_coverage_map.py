"""Run: python -m unittest Tools/VenueCapture/test_coverage_map.py"""
import math, sys, tempfile, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import camera_manifest as cm
import coverage_map as cv

try:
    import numpy as np, PIL  # noqa
    HAVE = True
except ImportError:
    HAVE = False


class LocalFrame(unittest.TestCase):
    def setUp(self):
        self.frame, self.venue = cm.load_frame(); self.clat, self.clon = cm.centroid(); self.loc = cv.Local(self.frame, self.clat, self.clon)

    def test_en_matches_offset(self):
        lat, lon = cm.offset(self.clat, self.clon, 90, 500)
        e, n = self.loc.en(lat, lon); self.assertAlmostEqual(e, 500, delta=0.01); self.assertAlmostEqual(n, 0, delta=0.01)
        lat, lon = cm.offset(self.clat, self.clon, 0, 250)
        e, n = self.loc.en(lat, lon); self.assertAlmostEqual(n, 250, delta=0.01)

    def test_affine_matches_to_web(self):
        c, (xa, xb), (za, zb) = self.loc.web_affine()
        lat, lon = self.clat + 0.004, self.clon - 0.006
        x, z = self.frame.to_web(lat, lon)
        self.assertAlmostEqual(c[0] + xa * (lat - self.clat) + xb * (lon - self.clon), x, delta=1e-6)
        self.assertAlmostEqual(c[1] + za * (lat - self.clat) + zb * (lon - self.clon), z, delta=1e-6)

    def test_ring_distance_is_real_metres(self):
        lat, lon = cm.offset(self.clat, self.clon, 205, 1000)
        self.assertAlmostEqual(cm.haversine(self.clat, self.clon, lat, lon), 1000, delta=2)

    def test_hero_circles_are_the_towers(self):
        c = cv.hero_circles(self.venue, self.clat, self.clon)
        self.assertGreaterEqual(len(c), 5); self.assertTrue(all(r in (24, 29) for _, _, r in c))


@unittest.skipUnless(HAVE, "numpy/PIL missing")
class Raster(unittest.TestCase):
    def test_raster_agrees_with_mask_query(self):
        import numpy as np
        frame, _ = cm.load_frame(); mask = cm.WaterMask(frame)
        if not mask.available: self.skipTest("no baked mask")
        clat, clon = cm.centroid(); loc = cv.Local(frame, clat, clon); extent, size = 1500.0, 300
        r = cv.water_raster(np, mask, loc, extent, size); mpp = 2 * extent / size
        bad = 0; tot = 0
        for (e, n) in [(-400, -600), (0, -300), (300, 600), (-1000, 200), (700, -900), (100, 100)]:
            ix, iy = int((e + extent) // mpp), int((extent - n) // mpp)
            lat, lon = loc.latlon((ix + .5) * mpp - extent, extent - (iy + .5) * mpp)
            want = {"water": 2, "land": 1, "unverified": 0}[mask.query(lat, lon)["status"]]
            tot += 1; bad += r[iy, ix] != want
        self.assertEqual(bad, 0, f"{bad}/{tot} sample cells disagree with WaterMask.query")

    def test_render_smoke_and_findings(self):
        with tempfile.TemporaryDirectory() as t:
            out = Path(t) / "m.png"; res = cv.render(out, extent=2200, size=500)
            self.assertTrue(out.exists() and out.stat().st_size > 5000)
            s = res["stats"]
            self.assertEqual(s["nearest_water_m"], 180.0)  # camera-manifest.json nearest_water_ring_m
            self.assertEqual(len(s["ring_land_bearings"][100]), 72)  # no water at 100 m on any bearing
            self.assertEqual(set(s["unreachable_poses"]), {"d100_head-on", "d100_left", "d100_right"})


if __name__ == "__main__":
    unittest.main()
