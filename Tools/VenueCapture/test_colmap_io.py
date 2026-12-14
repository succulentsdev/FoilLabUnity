import json, math, tempfile, unittest
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

import colmap_io as C
import venue_capture as V


def quiet_fixture(out):
    import contextlib, io
    with contextlib.redirect_stdout(io.StringIO()):
        V.fixture(out)
    return json.loads((out / "control/fixture_scene.json").read_text(encoding="utf-8"))


class RoundTrip(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        cls.root = Path(cls.tmp.name)
        cls.doc = quiet_fixture(cls.root / "fx")

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def test_quaternion_roundtrip(self):
        rng = np.random.default_rng(1)
        for _ in range(50):
            q = rng.normal(size=4); q /= np.linalg.norm(q)
            R = C.quat_to_rotmat(q)
            self.assertTrue(np.allclose(R @ R.T, np.eye(3), atol=1e-12))
            q2 = C.rotmat_to_quat(R)
            self.assertTrue(np.allclose(C.quat_to_rotmat(q2), R, atol=1e-12))

    def test_pose_is_world_to_camera_and_right_handed(self):
        for cam in self.doc["cameras"]:
            R, t = C.fixture_pose(cam)
            self.assertAlmostEqual(np.linalg.det(R), 1.0, places=9)
            center = -R.T @ t
            self.assertTrue(np.allclose(center, cam["position_enu_m"]))
            # target lies in front on +z, centred on the optical axis
            xc = R @ np.array(cam["target_enu_m"]) + t
            self.assertGreater(xc[2], 0); self.assertAlmostEqual(xc[0], 0, places=6); self.assertAlmostEqual(xc[1], 0, places=6)

    def test_write_read_roundtrip(self):
        for model_name in ("PINHOLE", "SIMPLE_RADIAL"):
            m = C.model_from_fixture(self.doc, model_name)
            d = self.root / f"out_{model_name}"
            C.write_text_model(m, d)
            for f in ("cameras.txt", "images.txt", "points3D.txt"):
                self.assertTrue((d / f).exists())
            r = C.read_text_model(d)
            self.assertEqual(r["cameras"].keys(), m["cameras"].keys())
            self.assertEqual(len(r["images"]), len(self.doc["cameras"]))
            self.assertEqual(len(r["points3d"]), len(m["points3d"]))
            for iid, im in m["images"].items():
                ri = r["images"][iid]
                self.assertEqual(ri["name"], im["name"])
                self.assertEqual(ri["camera_id"], im["camera_id"])
                self.assertTrue(np.allclose(ri["qvec"], im["qvec"], atol=1e-12))
                self.assertTrue(np.allclose(ri["tvec"], im["tvec"], atol=1e-9))
                self.assertEqual(ri["point3d_ids"], im["point3d_ids"])
                self.assertTrue(np.allclose(C.camera_center(ri), self.doc["cameras"][iid - 1]["position_enu_m"], atol=1e-6))
            # identical intrinsics share one camera
            self.assertEqual(len(r["cameras"]), 1)
            # the read model reproduces the exported observations to float precision
            self.assertLess(max(C.reprojection_errors(r)), 1e-6)

    def test_images_txt_with_empty_points_line(self):
        d = self.root / "nopts"
        m = C.model_from_fixture(self.doc, points=False)
        C.write_text_model(m, d)
        r = C.read_text_model(d)
        self.assertEqual(len(r["images"]), 6)
        self.assertEqual(r["points3d"], {})

    def test_header_format(self):
        d = self.root / "fmt"
        C.write_text_model(C.model_from_fixture(self.doc), d)
        line = [l for l in (d / "cameras.txt").read_text().splitlines() if not l.startswith("#")][0].split()
        self.assertEqual(line[1], "PINHOLE"); self.assertEqual(len(line), 8)
        img = [l for l in (d / "images.txt").read_text().splitlines() if not l.startswith("#")][0].split()
        self.assertEqual(len(img), 10)

    def test_projection_matches_fixture_projection(self):
        m = C.model_from_fixture(self.doc, points=False)
        for i, cam in enumerate(self.doc["cameras"], start=1):
            for p in ([0, 30, 20], [-20, 40, 15], [10, 50, 30]):
                u, v, _ = V.project(p, cam)
                cu, cv = C.project(m, i, p)
                self.assertAlmostEqual(cu, u + C.FIXTURE_PIXEL_OFFSET, places=9)
                self.assertAlmostEqual(cv, v + C.FIXTURE_PIXEL_OFFSET, places=9)


class PixelConvention(unittest.TestCase):
    """Pins image origin and pixel-centre convention with marked pixels and a checkerboard."""

    def test_index_centre_helpers(self):
        self.assertEqual(C.pixel_index_to_colmap(0, 0), (0.5, 0.5))
        self.assertEqual(C.colmap_to_pixel_index(0.0, 0.0), (0, 0))
        self.assertEqual(C.colmap_to_pixel_index(0.999, 1.0), (0, 1))
        for ix, iy in ((0, 0), (17, 3), (959, 539)):
            self.assertEqual(C.colmap_to_pixel_index(*C.pixel_index_to_colmap(ix, iy)), (ix, iy))

    def test_pil_polygon_truncates_vertices(self):
        # the raster fact the exporter relies on: vertex u fills pixel floor(u) (not round(u))
        for u in (10.0, 10.4, 10.6, 10.99):
            im = Image.new("L", (40, 40), 0)
            ImageDraw.Draw(im).polygon([(u, 5.7)] * 3, fill=255)
            ys, xs = np.nonzero(np.asarray(im))
            self.assertEqual((list(xs), list(ys)), ([10], [5]), u)
        self.assertEqual(C.FIXTURE_PIXEL_OFFSET, 0.0)
        # fills are inclusive of the far vertex pixel (up to ~1 px growth right/bottom)
        im = Image.new("L", (40, 40), 0)
        ImageDraw.Draw(im).polygon([(10, 10), (20, 10), (20, 20), (10, 20)], fill=255)
        ys, xs = np.nonzero(np.asarray(im))
        self.assertEqual((xs.min(), xs.max(), ys.min(), ys.max()), (10, 20, 10, 20))

    def test_marked_pixel_lands_on_exported_projection(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        doc = quiet_fixture(Path(tmp.name) / "fx")
        m = C.model_from_fixture(doc, points=False)
        cam = doc["cameras"][0]
        for pt in ([-5, 35, 18], [-20, 30, 10], [8, 45, 25], [-15, 25, 12]):
            u, v, _ = V.project(pt, cam)
            # render a one-vertex-wide marker the way venue_capture does (polygon vertices at projected coords)
            im = Image.new("L", (V.WIDTH, V.HEIGHT), 0)
            ImageDraw.Draw(im).polygon([(u, v), (u, v), (u, v)], fill=255)
            ys, xs = np.nonzero(np.asarray(im))
            self.assertEqual(len(xs), 1, "marker should be a single pixel")
            cu, cv = C.project(m, 1, pt)
            self.assertEqual(C.colmap_to_pixel_index(cu, cv), (int(xs[0]), int(ys[0])), pt)

    def test_marked_pixel_backprojection_roundtrip(self):
        """Pixel (ix, iy) centre unprojected through the exported model reprojects to its own centre."""
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        doc = quiet_fixture(Path(tmp.name) / "fx")
        d = Path(tmp.name) / "o"
        C.write_text_model(C.model_from_fixture(doc), d)
        m = C.read_text_model(d)
        cam = m["cameras"][1]; fx, fy, cx, cy = cam["params"]
        R = C.quat_to_rotmat(m["images"][2]["qvec"]); t = m["images"][2]["tvec"]
        for ix, iy in ((0, 0), (479, 269), (480, 270), (959, 539)):
            u, v = C.pixel_index_to_colmap(ix, iy)
            ray = np.array([(u - cx) / fx, (v - cy) / fy, 1.0])
            X = R.T @ (ray * 12.0 - t)  # world point at depth 12
            pu, pv = C.project(m, 2, X)
            self.assertAlmostEqual(pu, u, places=6); self.assertAlmostEqual(pv, v, places=6)
            self.assertEqual(C.colmap_to_pixel_index(pu, pv), (ix, iy))

    def test_checkerboard_edge_is_between_pixels(self):
        """Corner-origin: an edge at continuous x=8.0 separates pixel 7 from pixel 8; centres are at k+0.5."""
        a = np.zeros((16, 16), np.uint8)
        for y in range(16):
            for x in range(16):
                a[y, x] = 255 if ((x // 8) + (y // 8)) % 2 == 0 else 0
        self.assertNotEqual(a[0, 7], a[0, 8])
        self.assertEqual(C.colmap_to_pixel_index(7.999, 0.5)[0], 7)
        self.assertEqual(C.colmap_to_pixel_index(8.0, 0.5)[0], 8)
        # principal point of an image centred on the sensor lies on a pixel EDGE for even widths
        self.assertEqual(C.colmap_to_pixel_index(960 / 2, 540 / 2), (480, 270))


class SplitFile(unittest.TestCase):
    def test_split_from_fixture_and_isolation(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        doc = quiet_fixture(Path(tmp.name) / "fx")
        s = C.make_split(doc)
        self.assertEqual(len(s["train"]), 4); self.assertEqual(len(s["holdout"]), 2)
        self.assertFalse(set(s["train"]) & set(s["holdout"]))
        p = Path(tmp.name) / "split.json"
        C.write_split(s, p)
        self.assertEqual(C.read_split(p), s)
        self.assertEqual((p.parent / "holdout_list.txt").read_text().split(), s["holdout"])
        tm = C.training_model(C.model_from_fixture(doc), s)
        names = {im["name"] for im in tm["images"].values()}
        self.assertFalse(names & set(s["holdout"]))
        for pt in tm["points3d"].values():
            self.assertTrue(all(i in tm["images"] for i, _ in pt["track"]))

    def test_overlap_rejected(self):
        with self.assertRaises(ValueError):
            C.check_split({"train": ["a.png", "b.png"], "holdout": ["b.png"]})
        with self.assertRaises(ValueError):
            C.check_split({"train": ["a.png"], "holdout": []})


class Diagnostics(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        doc = quiet_fixture(Path(tmp.name) / "fx")
        self.split = C.make_split(doc)
        self.model = C.read_text_model(self._write(doc, tmp))
        self.train = self.split["train"]

    def _write(self, doc, tmp):
        d = Path(tmp.name) / "m"; C.write_text_model(C.model_from_fixture(doc), d); return d

    def test_perfect_solve_passes(self):
        r = C.solve_diagnostics(self.model, self.train)
        self.assertEqual(r["registered_pct"], 100.0)
        self.assertLess(r["median_px"], 1e-6)
        self.assertTrue(r["pass"], r)

    def test_unregistered_cameras_fail_gate(self):
        m = dict(self.model); m["images"] = {i: im for i, im in self.model["images"].items() if im["name"] != self.train[0]}
        r = C.solve_diagnostics(m, self.train)
        self.assertEqual(r["registered_pct"], 75.0)
        self.assertFalse(r["checks"]["registered"]); self.assertFalse(r["pass"])
        self.assertEqual(r["missing"], [self.train[0]])
        # 9 of 10 passes the 90% gate exactly
        names = [f"i{k}" for k in range(10)]
        fake = {"images": {k: {"name": n} for k, n in enumerate(names[:9])}, "cameras": {}, "points3d": {}}
        self.assertTrue(C.solve_diagnostics(fake, names, errors=[0.5])["checks"]["registered"])

    def test_error_statistics_and_gates(self):
        errs = [0.5] * 90 + [2.0] * 5 + [2.9] * 5          # median 0.5, p95 ~2.0-2.9
        r = C.solve_diagnostics(self.model, self.train, errors=errs)
        self.assertAlmostEqual(r["median_px"], 0.5); self.assertLessEqual(r["p95_px"], 3.0); self.assertTrue(r["pass"])
        r = C.solve_diagnostics(self.model, self.train, errors=[1.5] * 100)
        self.assertFalse(r["checks"]["median_reproj"])
        r = C.solve_diagnostics(self.model, self.train, errors=[0.5] * 90 + [8.0] * 10)
        self.assertTrue(r["checks"]["median_reproj"]); self.assertFalse(r["checks"]["p95_reproj"])

    def test_perturbed_observations_measured(self):
        m = C.read_text_model  # noqa: just ensure import
        pert = {"cameras": self.model["cameras"], "points3d": self.model["points3d"],
                "images": {i: dict(im, xys=[(u + 2.0, v) for u, v in im["xys"]]) for i, im in self.model["images"].items()}}
        r = C.solve_diagnostics(pert, self.train)
        self.assertAlmostEqual(r["median_px"], 2.0, places=6)
        self.assertFalse(r["checks"]["median_reproj"])

    def test_points_behind_camera_fail(self):
        pts = {1: {"xyz": np.array([0.0, 0.0, 0.0]), "rgb": (0, 0, 0), "error": 0.0, "track": [(1, 0)]}}
        im = dict(self.model["images"][1], xys=[(1.0, 1.0)])
        # put the point behind camera 1
        c = C.camera_center(im); R = C.quat_to_rotmat(im["qvec"])
        pts[1]["xyz"] = c - R.T @ np.array([0, 0, 5.0])
        m = {"cameras": self.model["cameras"], "images": {1: im}, "points3d": pts}
        r = C.solve_diagnostics(m, [im["name"]])
        self.assertEqual(r["behind_camera"], 1); self.assertFalse(r["pass"])


if __name__ == "__main__":
    unittest.main()
