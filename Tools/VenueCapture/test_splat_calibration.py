import tempfile, unittest
from pathlib import Path
import numpy as np
import splat_calibration as sc

SCENE, LM = sc.build_scene(1)
CAMS = {c.name: c for c in sc.standard_cameras()}


def px(cam, name):
    u, v, _ = cam.project(LM[name])
    return int(u), int(v)


def renders(**kw):
    return sc.render(SCENE, CAMS["front_from_-Y"], **kw)[0]


class PlyTests(unittest.TestCase):
    def test_round_trip_exact_float32(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "SYNTHETIC_t.ply"
            sc.write_ply(p, SCENE, comment=True)
            back = sc.read_ply(p)
            for f in ("xyz", "sh", "opacity_logit", "log_scale", "rot_wxyz"):
                a, b = getattr(SCENE, f), getattr(back, f)
                np.testing.assert_array_equal(a.astype(np.float32), b.astype(np.float32), f)
            self.assertIn(b"SYNTHETIC", p.read_bytes()[:400])

    def test_header_layout_inria_order(self):
        names = sc.ply_property_names(1)
        self.assertEqual(names[:9], ["x", "y", "z", "nx", "ny", "nz", "f_dc_0", "f_dc_1", "f_dc_2"])
        self.assertEqual(len(names), 6 + 3 + 9 + 1 + 3 + 4)
        self.assertEqual(names[-8:], ["opacity", "scale_0", "scale_1", "scale_2", "rot_0", "rot_1", "rot_2", "rot_3"])
        for deg, rest in ((0, 0), (1, 9), (2, 24), (3, 45)):
            self.assertEqual(sum(n.startswith("f_rest_") for n in sc.ply_property_names(deg)), rest)

    def test_f_rest_channel_major(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "SYNTHETIC_t.ply"
            sc.write_ply(p, SCENE)
            raw = p.read_bytes()
            end = raw.index(b"end_header\n") + 11
            names = sc.ply_property_names(1)
            row = np.frombuffer(raw, "<f4", count=len(names), offset=end + 4 * len(names) * (SCENE.n - 1))
            # SH marker is the last splat; coefficient 3 = (1,-1,-1) -> rest idx c*3 + 2
            rest = row[names.index("f_rest_0"):names.index("f_rest_0") + 9]
            np.testing.assert_array_equal(rest[[2, 5, 8]], [1, -1, -1])

    def test_forbidden_output_dirs(self):
        for bad in ("Assets/x", "Assets/StreamingAssets/y", "foo/streamingassets"):
            with self.assertRaises(ValueError):
                sc.check_output_dir(Path(tempfile.gettempdir()) / bad)

    def test_all_outputs_marked_synthetic(self):
        with tempfile.TemporaryDirectory() as d:
            sc.generate(d)
            names = [p.name for p in Path(d).iterdir()]
            self.assertTrue(names and all(n.startswith("SYNTHETIC") for n in names), names)
            self.assertIn(b"SYNTHETIC", (Path(d) / "SYNTHETIC_front_from_-Y.png").read_bytes()[:200])
            self.assertIn('"synthetic": true', (Path(d) / "SYNTHETIC_calibration.json").read_text())


class MathTests(unittest.TestCase):
    def test_camera_convention(self):
        c = CAMS["front_from_-Y"]
        self.assertAlmostEqual(np.linalg.det(c.R), 1.0)
        np.testing.assert_allclose(c.center, [0, -9, 2], atol=1e-9)
        u, v, z = c.project((0, 0, 1))  # look-at target is the principal point
        self.assertAlmostEqual(u, 160, 6); self.assertAlmostEqual(v, 120, 6)

    def test_quaternion_rotation(self):
        r = sc.quat_to_rot(sc.quat_axis_angle((0, 0, 1), 90)[None])[0]
        np.testing.assert_allclose(r @ [1, 0, 0], [0, 1, 0], atol=1e-12)

    def test_sh_degree1_direction_sign(self):
        s = SCENE.sh[-1:][:, :4]
        red_from_px = sc.eval_sh(s, np.array([[-1.0, 0, 0]]), 1)[0]   # viewer on +X looks along -X
        cyan_from_nx = sc.eval_sh(s, np.array([[1.0, 0, 0]]), 1)[0]
        self.assertGreater(red_from_px[0], 0.9); self.assertLess(red_from_px[1], 0.1)
        self.assertLess(cyan_from_nx[0], 0.1); self.assertGreater(cyan_from_nx[1], 0.9)


class RenderTests(unittest.TestCase):
    def test_axis_arrows_land_where_projected_with_right_colours(self):
        c = CAMS["front_from_-Y"]; img = renders()
        r = img[px(c, "x_mid")[::-1]]; g = img[px(c, "y_mid")[::-1]]; b = img[px(c, "z_mid")[::-1]]
        self.assertTrue(r[0] > 0.6 and r[0] > 2 * r[1], r)
        # y arrow points away from this camera so it is foreshortened to a dot near the origin; check top view instead
        top = sc.render(SCENE, CAMS["top_down"])[0][px(CAMS["top_down"], "y_mid")[::-1]]
        self.assertTrue(top[1] > 0.5 and top[1] > 2 * top[0], top)
        self.assertTrue(b[2] > 0.5 and b[2] > 1.5 * b[0], b)

    def test_handedness_x_arrow_on_right_and_mirror_detectable(self):
        c = CAMS["front_from_-Y"]; img = renders()
        self.assertGreater(px(c, "x_tip")[0], 160)
        red = (img[:, :, 0] > 0.6) & (img[:, :, 1] < 0.3) & (img[:, :, 2] < 0.3)
        ys, xs = np.nonzero(red)
        self.assertGreater(xs.mean(), 160)
        # a renderer that mirrors x (wrong handedness) is distinguishable
        m = sc.Splats(SCENE.xyz * [-1, 1, 1], SCENE.sh, SCENE.opacity_logit, SCENE.log_scale, SCENE.rot_wxyz)
        mimg = sc.render(m, c)[0]
        mred = (mimg[:, :, 0] > 0.6) & (mimg[:, :, 1] < 0.3) & (mimg[:, :, 2] < 0.3)
        self.assertLess(np.nonzero(mred)[1].mean(), 160)
        self.assertGreater(np.abs(img - img[:, ::-1]).mean(), 0.005)  # scene is not left/right symmetric

    def test_sh_marker_changes_colour_with_view_side(self):
        a = sc.render(SCENE, CAMS["side_from_+X"])[0]; b = sc.render(SCENE, CAMS["side_from_-X"])[0]
        pa = a[px(CAMS["side_from_+X"], "sh_marker")[::-1]]; pb = b[px(CAMS["side_from_-X"], "sh_marker")[::-1]]
        self.assertTrue(pa[0] > pa[1] + 0.3, pa); self.assertTrue(pb[1] > pb[0] + 0.3, pb)
        flat = sc.render(SCENE, CAMS["side_from_+X"], sh_degree=0)[0][px(CAMS["side_from_+X"], "sh_marker")[::-1]]
        self.assertLess(abs(flat[0] - flat[1]), 0.1)  # DC-only is view independent grey

    def test_opacity_ramp_is_monotonic(self):
        c = CAMS["front_from_-Y"]; img = renders(); vals = []
        for o in (0.05, 0.25, 0.5, 0.75, 0.95):
            vals.append(img[px(c, f"opacity_{o}")[::-1]].mean())
        self.assertEqual(vals, sorted(vals)); self.assertGreater(vals[-1] - vals[0], 0.4)
        # reading logit as linear opacity collapses the ramp (negative/greater-than-one alphas)
        wrong = sc.render(SCENE, c, opacity_is_logit=False)[0]
        self.assertGreater(np.abs(wrong - img).mean(), 0.005)

    def test_scale_ramp_sizes_grow_and_log_misread_detected(self):
        c = CAMS["front_from_-Y"]; img = renders()
        widths = []
        for s in (0.05, 0.10, 0.15, 0.20):
            u, v = px(c, f"scale_{s}")
            row = img[v, :, :]; hit = (row[:, 1] > 0.5) & (row[:, 2] > 0.5) & (row[:, 0] < 0.5)
            widths.append(hit[max(u - 28, 0):u + 28].sum())
        self.assertEqual(widths, sorted(widths)); self.assertLess(widths[0], widths[-1])
        self.assertGreater(np.abs(renders(scale_is_log=False) - img).mean(), 0.01)

    def test_quaternion_order_misread_changes_image(self):
        c = CAMS["top_down"]
        good = sc.render(SCENE, c)[0]; bad = sc.render(SCENE, c, quat_order="xyzw")[0]
        self.assertGreater((np.abs(good - bad).max(axis=2) > 0.1).sum(), 40)

    def test_l_cluster_is_anisotropic_with_expected_orientation(self):
        c = CAMS["top_down"]; img = sc.render(SCENE, c)[0]
        orange = (img[:, :, 0] > 0.7) & (abs(img[:, :, 1] - 0.55) < 0.25) & (img[:, :, 2] < 0.3)
        cu, cv = px(c, "L_corner"); win = np.zeros_like(orange); win[max(cv - 45, 0):cv + 45, max(cu - 45, 0):cu + 75] = True
        orange &= win
        ys, xs = np.nonzero(orange); pts = np.stack([xs, ys], 1) - [xs.mean(), ys.mean()]
        ev, evec = np.linalg.eigh(np.cov(pts.T))
        self.assertGreater(ev[1] / ev[0], 4)  # elongated
        ang = np.degrees(np.arctan2(evec[1, 1], evec[0, 1])) % 180
        # world +x rotated 30deg about +Z; top view has +y image-up (v down) so image angle is -30 -> 150
        self.assertLess(min(abs(ang - 150), 180 - abs(ang - 150)), 8, ang)

    def test_mirror_x_equals_mirrored_view(self):
        rng = np.random.default_rng(1)
        n = SCENE.n
        sh = np.concatenate([SCENE.sh, rng.normal(0, 0.4, (n, 12, 3))], axis=1)  # degree 3
        s3 = sc.Splats(SCENE.xyz, sh, SCENE.opacity_logit, SCENE.log_scale, SCENE.rot_wxyz)
        c = CAMS["iso"]
        mc = sc.look_at("m", c.center * [-1, 1, 1], np.array([0, 0, 0.8]), (0, 0, 1))
        a = sc.render(s3, c)[0]
        b = sc.render(sc.mirror_x(s3), mc)[0]
        self.assertLess(np.abs(a[:, ::-1] - b).max(), 1e-6)
        naive = sc.Splats(s3.xyz * [-1, 1, 1], s3.sh, s3.opacity_logit, s3.log_scale, s3.rot_wxyz)
        self.assertGreater(np.abs(a[:, ::-1] - sc.render(naive, mc)[0]).max(), 0.05)  # positions-only flip is wrong

    def test_png_round_trip_and_determinism(self):
        c = CAMS["iso"]; a = sc.render(SCENE, c)[0]; b = sc.render(SCENE, c)[0]
        np.testing.assert_array_equal(a, b)
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "SYNTHETIC_x.png"; sc.write_png(p, a)
            self.assertLess(np.abs(sc.read_png(p) - a).max(), 1 / 255 + 1e-9)
        self.assertGreater(a.std(), 0.05)  # not a blank frame


if __name__ == "__main__":
    unittest.main()
