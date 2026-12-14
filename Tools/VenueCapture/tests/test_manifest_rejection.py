"""Rejection cases from plan section 10 for `venue_capture.validate`.

Run from the repo root:  python -m unittest discover -s Tools/VenueCapture/tests -v
(or: python -m pytest Tools/VenueCapture/tests)
"""
from __future__ import annotations

import contextlib
import csv
import io
import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import venue_capture as vc  # noqa: E402


def quiet(fn, *a, **k):
    with contextlib.redirect_stdout(io.StringIO()):
        return fn(*a, **k)


class ManifestRejection(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.base_tmp = Path(tempfile.mkdtemp(prefix="venue_fixture_base_"))
        cls.base = cls.base_tmp / "fx"
        quiet(vc.fixture, cls.base)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.base_tmp, ignore_errors=True)

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="venue_fixture_case_"))
        self.root = self.tmp / "fx"
        shutil.copytree(self.base, self.root)
        self.manifest = self.root / "sector.json"
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)

    # helpers
    def edit_manifest(self, fn):
        doc = json.loads(self.manifest.read_text(encoding="utf-8"))
        fn(doc)
        self.manifest.write_text(json.dumps(doc, indent=2), encoding="utf-8")

    def edit_scene(self, fn):
        p = self.root / "control/fixture_scene.json"
        doc = json.loads(p.read_text(encoding="utf-8"))
        fn(doc)
        p.write_text(json.dumps(doc, indent=2), encoding="utf-8")

    def edit_ledger(self, fn):
        p = self.root / "raw/sources.csv"
        with p.open(newline="", encoding="utf-8") as f:
            rd = csv.DictReader(f)
            fields, rows = rd.fieldnames, list(rd)
        fn(rows)
        with p.open("w", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=fields)
            w.writeheader()
            w.writerows(rows)

    def rejects(self, pattern):
        with self.assertRaisesRegex(ValueError, pattern):
            quiet(vc.validate, self.manifest)

    # control
    def test_baseline_fixture_is_accepted(self):
        quiet(vc.validate, self.manifest)

    # unknown units
    def test_unknown_frame_units(self):
        self.edit_manifest(lambda d: d["frame"].update(local="feet"))
        self.rejects("ENU_m|units")

    def test_unknown_scene_units(self):
        self.edit_scene(lambda d: d.update(units="feet"))
        self.rejects("units")

    def test_unknown_distance_basis(self):
        self.edit_manifest(lambda d: d.update(distance_basis="nautical_miles"))
        self.rejects("distance_basis")

    def test_bad_range(self):
        self.edit_manifest(lambda d: d.update(range_m=[2000, 100]))
        self.rejects("range_m")

    # singular transforms
    def test_singular_transform(self):
        self.edit_manifest(lambda d: d["frame"].update(reconstruction_to_enu=[[1, 0, 0, 0], [2, 0, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1]]))
        self.rejects("singular|reconstruction_to_enu")

    def test_zero_scale_transform(self):
        self.edit_manifest(lambda d: d["frame"].update(reconstruction_to_enu=[[0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 1]]))
        self.rejects("singular|reconstruction_to_enu")

    def test_malformed_or_nonfinite_transform(self):
        self.edit_manifest(lambda d: d["frame"].update(reconstruction_to_enu=[[1, 0, 0], [0, 1, 0], [0, 0, 1]]))
        self.rejects("reconstruction_to_enu")
        self.edit_manifest(lambda d: d["frame"].update(reconstruction_to_enu=[[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, "x"]]))
        self.rejects("reconstruction_to_enu")

    # duplicate IDs
    def test_duplicate_surface_ids(self):
        self.edit_manifest(lambda d: d["surface_ids"].append(d["surface_ids"][0]))
        self.rejects("duplicate")

    def test_duplicate_source_ids(self):
        self.edit_ledger(lambda rows: rows[1].update(source_id=rows[0]["source_id"]))
        self.rejects("duplicate")

    def test_duplicate_camera_ids(self):
        self.edit_scene(lambda d: d["cameras"][1].update(camera_id=d["cameras"][0]["camera_id"]))
        self.rejects("camera ID")

    # overlapping ownership
    def test_surface_owned_by_two_owners(self):
        def f(d):
            ids = d["surface_ids"]
            d["ownership"] = {"owner_a": ids[:3], "owner_b": ids[2:5]}
        self.edit_manifest(f)
        self.rejects("owner")

    def test_ownership_of_unknown_surface(self):
        self.edit_manifest(lambda d: d.update(ownership={"owner_a": ["nope:face"]}))
        self.rejects("owner|unknown")

    def test_train_holdout_overlap(self):
        def f(d):
            cams = d["cameras"]
            tr = next(c for c in cams if c["split"] == "train")
            ho = next(c for c in cams if c["split"] == "holdout")
            self.assertNotEqual(tr["camera_id"], ho["camera_id"])
            # same ID in both splits: the duplicate-ID guard or the overlap guard must trip
            ho["camera_id"] = tr["camera_id"]
        self.edit_scene(f)
        self.rejects("camera ID|overlap")

    # missing rights info for release assets
    def _release(self, d):
        (self.root / "bake").mkdir(exist_ok=True)
        (self.root / "bake/hybrid.bin").write_bytes(b"x")
        d["outputs"]["hybrid"] = "bake/hybrid.bin"

    def test_release_asset_with_pending_rights(self):
        def f(d):
            self._release(d)
            d["rights_status"] = "pending"
        self.edit_manifest(f)
        self.rejects("rights")

    def test_release_asset_with_blank_game_rights(self):
        self.edit_manifest(self._release)
        self.edit_ledger(lambda rows: rows[0].update(distribution_rights=""))
        self.rejects("rights")

    def test_release_asset_with_game_rights_no(self):
        self.edit_manifest(self._release)
        self.edit_ledger(lambda rows: rows[0].update(distribution_rights="no"))
        self.rejects("not cleared for release")

    def test_release_asset_with_training_rights_pending(self):
        self.edit_manifest(self._release)
        self.edit_ledger(lambda rows: rows[0].update(training_rights="pending"))
        self.rejects("not cleared for release")

    def test_old_column_names_still_read(self):
        def rename(rows):
            for r in rows:
                r["rights_for_training"] = r.pop("training_rights")
                r["rights_for_game"] = r.pop("distribution_rights")
                r["source_file"] = r.pop("filename")
        p = self.root / "raw/sources.csv"
        with p.open(newline="", encoding="utf-8") as f:
            rows = list(csv.DictReader(f))
        rename(rows)
        with p.open("w", newline="", encoding="utf-8") as f:
            w = csv.DictWriter(f, fieldnames=list(rows[0]))
            w.writeheader(); w.writerows(rows)
        self.edit_manifest(self._release)
        quiet(vc.validate, self.manifest)
        self.edit_ledger(lambda rs: rs[0].update(rights_for_game="no"))
        self.rejects("not cleared for release")

    def test_release_asset_with_restricted_rights(self):
        def f(d):
            self._release(d)
            d["rights_status"] = "restricted"
        self.edit_manifest(f)
        self.rejects("rights")

    def test_release_asset_with_rights_is_accepted(self):
        self.edit_manifest(self._release)
        quiet(vc.validate, self.manifest)

    # missing files
    def test_missing_ledger(self):
        (self.root / "raw/sources.csv").unlink()
        self.rejects("missing")

    def test_missing_source_image(self):
        (self.root / "curated/train/train_000.png").unlink()
        self.rejects("missing")

    def test_missing_mask(self):
        (self.root / "curated/masks/holdout_000_excluded.png").unlink()
        self.rejects("missing")

    def test_missing_release_output_file(self):
        self.edit_manifest(lambda d: d["outputs"].update(hybrid="bake/absent.bin"))
        self.rejects("missing|output")

    def test_path_escape(self):
        self.edit_manifest(lambda d: d.update(source_ledger="../x.csv"))
        self.rejects("inside|escape")

    def test_checksum_mismatch(self):
        (self.root / "curated/train/train_000.png").write_bytes(b"tampered")
        self.rejects("checksum")

    # inconsistent masks
    def test_mask_size_differs_from_image(self):
        Image.new("L", (100, 50), 0).save(self.root / "curated/masks/train_000_excluded.png")
        self.rejects("mask")

    def test_non_binary_mask(self):
        Image.new("L", (vc.WIDTH, vc.HEIGHT), 128).save(self.root / "curated/masks/train_001_excluded.png")
        self.rejects("mask")

    def test_mask_not_matching_intrinsics(self):
        self.edit_scene(lambda d: d["cameras"][0]["intrinsics_px"].update(width=640, height=360))
        self.rejects("mask|size|dimension")

    def test_corrupt_mask(self):
        (self.root / "curated/masks/train_002_excluded.png").write_bytes(b"not a png")
        self.rejects("mask")


if __name__ == "__main__":
    unittest.main()
