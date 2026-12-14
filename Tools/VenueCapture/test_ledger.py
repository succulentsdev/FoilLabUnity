import csv, tempfile, unittest
from pathlib import Path
import ledger as L

GOOD = dict(source_id="s1", role="reconstruction_input", creator="Owner", provider="self",
            stable_id_or_url="IMG_0001", filename="a.jpg", sha256="a" * 64, captured_at="2026-01-01",
            location="32.7,-117.1", optical_data="24mm", conditions="overcast",
            training_rights="cleared", distribution_rights="cleared", attribution="none required",
            derivative_obligations="none", review_status="cleared", notes="")


class LedgerTests(unittest.TestCase):
    def test_good_row_releases(self):
        self.assertEqual(L.release_blockers(GOOD), [])

    def test_uncleared_rows_rejected_from_release(self):
        for k, v in [("review_status", "pending"), ("distribution_rights", "pending"),
                     ("derivative_obligations", ""), ("attribution", "")]:
            r = dict(GOOD, **{k: v})
            ok, rej = L.release([GOOD, r])
            self.assertEqual(len(ok), 1, k); self.assertEqual(len(rej), 1, k)

    def test_old_column_names_are_aliases(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "old.csv"
            inv = {v: k for k, v in L.ALIASES.items()}
            row = {inv.get(k, k): v for k, v in GOOD.items()}
            self.assertIn("rights_for_game", row)
            with p.open("w", newline="") as f:
                w = csv.DictWriter(f, fieldnames=list(row)); w.writeheader(); w.writerow(row)
            rows = L.read_ledger(p)
            self.assertEqual(rows[0]["distribution_rights"], "cleared")
            self.assertEqual(L.release_blockers(rows[0]), [])
            row["rights_for_game"] = "no"
            with p.open("w", newline="") as f:
                w = csv.DictWriter(f, fieldnames=list(row)); w.writeheader(); w.writerow(row)
            self.assertTrue(L.release_blockers(L.read_ledger(p)[0]))

    def test_cleared_review_needs_rights(self):
        self.assertTrue(L.row_errors(dict(GOOD, training_rights="pending")))

    def test_reference_only_cannot_train(self):
        r = dict(GOOD, review_status="reference_only")
        self.assertTrue(L.row_errors(r))
        r = dict(GOOD, review_status="reference_only", training_rights="no", role="material_reference")
        self.assertEqual(L.row_errors(r), [])
        self.assertTrue(L.release_blockers(r))

    def test_validate_structure(self):
        self.assertTrue(L.validate([]))
        self.assertTrue(any("duplicate" in e for e in L.validate([GOOD, dict(GOOD)])))
        self.assertTrue(L.validate([dict(GOOD, sha256="xyz")]))
        self.assertTrue(L.validate([dict(GOOD, role="bogus")]))
        self.assertEqual(L.validate([GOOD]), [])

    def test_hash_check_and_roundtrip(self):
        with tempfile.TemporaryDirectory() as d:
            d = Path(d); (d / "a.jpg").write_bytes(b"hello")
            r = dict(GOOD, sha256=L.sha256_file(d / "a.jpg"))
            L.write_ledger(d / "raw" / "sources.csv", [r])
            rows = L.read_ledger(d / "raw" / "sources.csv")
            self.assertEqual(L.validate(rows, d), [])
            (d / "a.jpg").write_bytes(b"tampered")
            self.assertTrue(any("mismatch" in e for e in L.validate(rows, d)))
            self.assertTrue(any("missing" in e for e in L.validate(rows, d / "x")))

    def test_seed_is_reference_only(self):
        with tempfile.TemporaryDirectory() as d:
            d = Path(d); p = d / "PP"; p.mkdir()
            (p / "hyatt.jpg").write_bytes(b"img")
            (p / "hyatt.json").write_text('{"width":1,"height":2,"descriptionurl":"https://x/y",'
                                          '"extmetadata":{"DateTime":{"value":"2013-05-03 17:53:00"}}}')
            rows = L.seed_photopilot(p)
            self.assertEqual(len(rows), 1)
            self.assertEqual(L.validate(rows, p.parent), [])
            self.assertEqual(rows[0]["training_rights"], "no")
            ok, rej = L.release(rows); self.assertEqual((len(ok), len(rej)), (0, 1))
            out = d / "rel.csv"; src = d / "s.csv"; L.write_ledger(src, rows)
            self.assertEqual(L.main(["release", str(src), "--out", str(out)]), 0)
            self.assertEqual(L.main(["release", str(src), "--out", str(out), "--strict"]), 2)
            self.assertEqual(list(csv.DictReader(out.open())), [])


if __name__ == "__main__":
    unittest.main()
