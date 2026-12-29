"""Unit coverage for the read-only Kiln backup receipt scan."""
from contextlib import redirect_stderr, redirect_stdout
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
import struct
import sys
from tempfile import TemporaryDirectory
import unittest
from uuid import UUID


sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
from check_legacy_orders import main


WORLD = UUID("cd5a4312-51ea-4a33-b6bc-38e7dc52bdb1")
ORDER = "82f2d5ed-3693-4b40-bedd-fa54f1809c27"


class BackupFixture:
    def __init__(self, root, scopes, staging=False):
        self.root = root
        self.rows = []
        self.pins = {}
        epoch = 1790010021
        revision = 23
        self.save = self.store("savegame/world0.ksd",
                               struct.pack("<4s8x16sII", b"SV2C", WORLD.bytes_le, revision, epoch))
        sidecar = f"worlds/{WORLD}"
        bundles = {}
        self.blobs = {}
        for scope, entities in scopes.items():
            blob = json.dumps({"format": 1, "scope": scope, "entities": entities}).encode()
            digest = sha256(blob).hexdigest()
            self.blobs[scope] = self.store(f"{sidecar}/blobs/{digest[:2]}/{digest}.json", blob)
            bundles[scope] = self.pins[f"{sidecar}/blobs/{digest[:2]}/{digest}.json"]
        name = f"{revision:010}.pending.json" if staging else f"{revision:010}-{epoch}.json"
        manifest = {"format": 1, "world": str(WORLD), "revision": revision,
                    "state": "pending" if staging else "committed", "bundles": bundles}
        if not staging:
            manifest["worldUnix"] = epoch
        self.manifest = self.store(f"{sidecar}/manifests/{name}", json.dumps(manifest).encode())
        self.index = {"format": 1, "worldId": str(WORLD), "revision": revision, "worldUnix": epoch,
                      "saveFiles": ["world0.ksd"], "dataManifest": name,
                      "dataBundles": len(bundles), "files": self.rows}
        self.write_index()

    def store(self, relative, data):
        path = self.root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        pin = {"sha256": sha256(data).hexdigest(), "size": len(data)}
        self.rows.append({"path": relative, **pin})
        self.pins[relative] = pin
        return path

    def write_index(self):
        (self.root / "backup.json").write_text(json.dumps(self.index), encoding="utf-8")


def order(paid=True):
    return {"pos": [12, 35, 80], "waiting": "outside streamed area",
            "keys": {"crucible-work": {"Id": ORDER, "From": 7, "Paid": paid, "Ticket": 34}}}


class OrderScanTests(unittest.TestCase):
    def run_scan(self, root):
        output, errors = StringIO(), StringIO()
        with redirect_stdout(output), redirect_stderr(errors):
            result = main([str(root)])
        return result, output.getvalue(), errors.getvalue()

    def test_flags_paid_and_uncertain_orders_in_saved_scope(self):
        with TemporaryDirectory() as d:
            first = order()
            second = order(False)
            second["keys"]["crucible-work"]["Id"] = "73edc1da-9388-4b17-b891-9215b58df7d5"
            BackupFixture(Path(d), {"entity/loot-overhaul": [first, second]}, staging=True)
            result, out, error = self.run_scan(d)
        self.assertEqual(result, 1, error)
        self.assertIn("tier 7", out)
        self.assertIn("paid; replacement still pending", out)
        self.assertIn("payment outcome needs reconciliation", out)

    def test_other_mods_do_not_count_as_old_orders(self):
        with TemporaryDirectory() as d:
            BackupFixture(Path(d), {"entity/embervale-reforged": [order()]})
            result, out, error = self.run_scan(d)
        self.assertEqual(result, 0, error)
        self.assertIn("no pending Loot Overhaul", out)

    def test_missing_receipt_bundle_cannot_report_clear(self):
        with TemporaryDirectory() as d:
            fixture = BackupFixture(Path(d), {"entity/loot-overhaul": [order()]})
            fixture.blobs["entity/loot-overhaul"].unlink()
            result, out, error = self.run_scan(d)
        self.assertEqual(result, 2)
        self.assertEqual(out, "")
        self.assertIn("Missing backup member", error)

    def test_changed_save_header_even_with_updated_checksum_is_refused(self):
        with TemporaryDirectory() as d:
            fixture = BackupFixture(Path(d), {})
            data = fixture.save.read_bytes()[:-4] + struct.pack("<I", 3)
            fixture.save.write_bytes(data)
            fixture.rows[0]["sha256"] = sha256(data).hexdigest()
            fixture.write_index()
            result, out, error = self.run_scan(d)
        self.assertEqual(result, 2)
        self.assertEqual(out, "")
        self.assertIn("World save header differs", error)

    def test_invalid_paid_value_is_inconclusive(self):
        with TemporaryDirectory() as d:
            row = order()
            row["keys"]["crucible-work"]["Paid"] = "true"
            BackupFixture(Path(d), {"entity/loot-overhaul": [row]})
            result, _, error = self.run_scan(d)
        self.assertEqual(result, 2)
        self.assertIn("Invalid legacy Crucible order", error)


if __name__ == "__main__":
    unittest.main()
