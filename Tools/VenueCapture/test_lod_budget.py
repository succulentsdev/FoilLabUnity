"""Plan section 3/7 worked numbers. Run: python -m unittest Tools/VenueCapture/test_lod_budget.py"""
import sys, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import lod_budget as lb


class PlanNumbers(unittest.TestCase):
    def test_floor_1080p(self):
        for d, want in zip(lb.DISTANCES, [28, 11, 5.6, 2.8, 1.4]):
            self.assertAlmostEqual(lb.projected_px(1080, 3, d, 60), want, delta=want * 0.03 + 0.05, msg=d)

    def test_tower_at_2km(self):
        self.assertAlmostEqual(lb.projected_px(1080, 100, 2000, 60), 47, delta=1)

    def test_wall_935(self):
        self.assertAlmostEqual(lb.texels_for_wall(1080, 100, 100, 60), 935, delta=1)
        self.assertEqual(lb.pow2_ceil(935), 1024)

    def test_parallax_16(self):
        self.assertAlmostEqual(lb.parallax_px(1080, 60, 100, 1000, 1200), 16, delta=0.5)

    def test_4k_scales_linearly(self):
        self.assertAlmostEqual(lb.projected_px(2160, 3, 100, 60), 2 * lb.projected_px(1080, 3, 100, 60))

    def test_inverse_and_hfov(self):
        self.assertAlmostEqual(lb.projected_px(1080, 50, lb.distance_for_px(1080, 50, 2, 45), 45), 2)
        self.assertAlmostEqual(lb.vfov_from_hfov(90, 16, 9), 58.7, delta=0.1)

    def test_markdown_has_both_resolutions(self):
        md = lb.render_markdown(60)
        self.assertIn("1080p", md); self.assertIn("4K", md); self.assertIn("935 px", md)


if __name__ == "__main__":
    unittest.main()
