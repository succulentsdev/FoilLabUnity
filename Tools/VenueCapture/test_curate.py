import json, tempfile, unittest
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

import curate as K


def textured(seed=0, size=(128, 96)):
    rng = np.random.default_rng(seed)
    a = rng.integers(40, 215, size=(size[1], size[0]), dtype=np.uint8)
    return Image.fromarray(a, "L").convert("RGB")


def structured(seed):
    """Image with low-frequency layout that differs per seed (for the perceptual hash)."""
    rng = np.random.default_rng(seed)
    a = np.full((96, 128), 120, np.uint8)
    for _ in range(6):
        x, y = rng.integers(0, 100), rng.integers(0, 70)
        a[y:y + 25, x:x + 28] = rng.integers(20, 230)
    return Image.fromarray(a, "L").convert("RGB")


class Scores(unittest.TestCase):
    def test_blur_ordering(self):
        sharp = textured(1)
        blur = sharp.filter(ImageFilter.GaussianBlur(3))
        ls, lb = K.laplacian_variance(np.asarray(sharp.convert("L"), float)), K.laplacian_variance(np.asarray(blur.convert("L"), float))
        self.assertGreater(ls, 20 * lb)
        self.assertEqual(K.laplacian_variance(np.full((10, 10), 7.0)), 0.0)

    def test_clip_fraction(self):
        a = np.full((10, 10), 128, np.uint8); a[:2] = 255; a[2:3] = 0
        self.assertAlmostEqual(K.clip_fraction(a), 0.3)

    def test_phash_stable_and_discriminating(self):
        a = structured(1)
        self.assertEqual(K.phash(np.asarray(a.convert("L"))), K.phash(np.asarray(a.convert("L"))))
        small = a.resize((64, 48))
        self.assertLessEqual(K.hamming(K.phash(np.asarray(a.convert("L"))), K.phash(np.asarray(small.convert("L")))), 4)
        self.assertGreater(K.hamming(K.phash(np.asarray(structured(1).convert("L"))), K.phash(np.asarray(structured(2).convert("L")))), 8)


class Curate(unittest.TestCase):
    def test_rejection_list(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        d = Path(tmp.name)
        structured_a = structured(1)
        # structured images are flat so give them mild noise to pass the blur gate
        def noisy(im, seed):
            a = np.asarray(im, np.int16) + np.random.default_rng(seed).integers(-12, 13, np.asarray(im).shape)
            return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
        noisy(structured_a, 10).save(d / "a_ok.png")
        noisy(structured_a, 11).save(d / "b_dup_of_a.png")
        noisy(structured(2), 12).save(d / "c_ok.png")
        textured(3).filter(ImageFilter.GaussianBlur(4)).save(d / "d_blur.png")
        Image.fromarray(np.full((96, 128, 3), 255, np.uint8)).save(d / "e_clipped.png")
        res = K.curate(K.list_images(d))
        rej = {r["image"]: r["reasons"] for r in res["rejected"]}
        self.assertEqual(res["kept"], ["a_ok.png", "c_ok.png"])
        self.assertTrue(rej["b_dup_of_a.png"][0].startswith("near_duplicate:of=a_ok.png"))
        self.assertTrue(rej["d_blur.png"][0].startswith("blur"))
        self.assertTrue(any(r.startswith("clipping") for r in rej["e_clipped.png"]))
        out = d / "out" / "rej.json"
        K.write_rejections(res, out, d / "out" / "rej.csv")
        self.assertEqual(len(json.loads(out.read_text())["rejected"]), 3)
        self.assertTrue((d / "out" / "rej.csv").exists())
        self.assertTrue((d / "a_ok.png").exists(), "curation must never delete or move images")

    def test_blurry_image_is_not_a_duplicate_representative(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        d = Path(tmp.name)
        base = Image.fromarray(np.full((96, 128, 3), 100, np.uint8))  # flat => fails blur gate, cannot suppress a copy
        base.save(d / "a_flat.png"); base.save(d / "b_flat.png")
        res = K.curate(K.list_images(d))
        self.assertEqual(len(res["rejected"]), 2)
        self.assertTrue(all(r["reasons"][0].startswith("blur") for r in res["rejected"]))


class MaskPolarity(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        self.d = Path(tmp.name)
        a = np.zeros((20, 30), np.uint8); a[10:, :] = 255          # bottom half white
        Image.fromarray(a, "L").save(self.d / "m.png")
        self.top, self.bottom = (5, 2), (5, 15)                     # (x, y)

    def test_white_valid_matches(self):
        r = K.check_mask(self.d / "m.png", "white_valid", valid_probes=[self.bottom], invalid_probes=[self.top])
        self.assertTrue(r["ok"], r)

    def test_inverted_polarity_detected(self):
        r = K.check_mask(self.d / "m.png", "white_invalid", valid_probes=[self.bottom], invalid_probes=[self.top])
        self.assertFalse(r["ok"]); self.assertIn("polarity inverted", r["problems"][0])

    def test_infer_and_convert(self):
        p = self.d / "m.png"
        self.assertEqual(K.infer_polarity(p, [self.bottom], [self.top]), "white_valid")
        self.assertEqual(K.infer_polarity(p, [self.top], [self.bottom]), "white_invalid")
        self.assertEqual(K.infer_polarity(p, [self.top, self.bottom]), "ambiguous")
        self.assertEqual(K.infer_polarity(p), "ambiguous")
        K.convert_polarity(p, self.d / "inv.png", "white_valid", "white_invalid")
        self.assertTrue(K.check_mask(self.d / "inv.png", "white_invalid", [self.bottom], [self.top])["ok"])
        self.assertTrue(K.to_valid(self.d / "inv.png", "white_invalid")[15, 5])

    def test_degenerate_soft_and_unprobed(self):
        Image.fromarray(np.zeros((20, 30), np.uint8), "L").save(self.d / "black.png")
        self.assertFalse(K.check_mask(self.d / "black.png", "white_valid", [self.bottom])["ok"])
        soft = np.tile(np.linspace(0, 255, 30).astype(np.uint8), (20, 1))
        Image.fromarray(soft, "L").save(self.d / "soft.png")
        self.assertTrue(any("not binary" in p for p in K.check_mask(self.d / "soft.png", "white_valid", [(29, 0)])["problems"]))
        self.assertFalse(K.check_mask(self.d / "m.png", "white_valid")["ok"])
        self.assertTrue(any("size" in p for p in K.check_mask(self.d / "m.png", "white_valid", [self.bottom], size=(10, 10))["problems"]))

    def test_fixture_excluded_masks_are_white_invalid(self):
        import colmap_io_test_helper as H
        fx = H.fixture_dir(self.d)
        for m in sorted((fx / "curated/masks").glob("*_excluded.png")):
            # water strip at the bottom-left corner is invalid in every view; top-left sky is valid
            r = K.check_mask(m, K.MASK_CONVENTIONS["fixture_excluded"], valid_probes=[(5, 5)], invalid_probes=[(5, 539)], size=(960, 540))
            self.assertTrue(r["ok"], r)
            self.assertEqual(K.infer_polarity(m, [(5, 5)], [(5, 539)]), "white_invalid")
        self.assertEqual({K.MASK_CONVENTIONS[k] for k in ("pose", "training", "bake")}, {"white_valid"})


if __name__ == "__main__":
    unittest.main()
