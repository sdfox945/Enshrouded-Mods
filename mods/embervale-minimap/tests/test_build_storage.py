# SPDX-License-Identifier: MIT
"""Exercise only fresh, miniature offline fixtures. No runtime lease or game is involved."""
import os
from pathlib import Path
import sys
import tempfile
import unittest
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import build_storage as build


class StorageTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="minimap-storage-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()
        self.enterContext(patch.object(build, "OUT", self.root / "private"))

    def test_cache_identity(self):
        host = self.root / "host"
        host.mkdir()
        dll = host / "Kiln.Api.dll"
        dll.write_bytes(b"api")
        args = SimpleNamespace(dotnet=Path(sys.executable))
        first = build.digest(build.compile_inputs(args, host))
        self.assertEqual(first, build.digest(build.compile_inputs(args, host)))
        previous = dll.stat()
        dll.write_bytes(b"new")
        os.utime(dll, ns=(previous.st_atime_ns, previous.st_mtime_ns))
        self.assertNotEqual(first, build.digest(build.compile_inputs(args, host)))

    def test_reuse_and_failed_slot(self):
        inputs = {"version": "test"}
        with build.lane(build.Job("fixture", False), "checks", inputs) as (tree, old, record):
            self.assertIsNone(old)
            record["source"] = "v1"
            (tree / "incremental").write_bytes(b"compiled")
        with self.assertRaisesRegex(RuntimeError, "deliberate"):
            with build.lane(build.Job("fixture", False), "checks", inputs) as (again, old, record):
                self.assertEqual(tree, again)
                self.assertEqual(old["source"], "v1")
                (again / "trace").write_bytes(b"investigate")
                raise RuntimeError("deliberate failure")
        with build.lane(build.Job("fixture", False), "checks", inputs) as (new, old, record):
            self.assertNotEqual(tree, new)
            self.assertIsNone(old)
            record["source"] = "v2"
        self.assertEqual((tree / "trace").read_bytes(), b"investigate")

    def test_changed_cache_is_preserved(self):
        with build.lane(build.Job("fixture", False), "client", {}) as (tree, _, record):
            record["source"] = "test"
        (tree / "unknown").write_bytes(b"hold")
        with build.lane(build.Job("fixture", False), "client", {}) as (new, _, record):
            self.assertNotEqual(tree, new)
            record["source"] = "test"
        self.assertEqual((tree / "unknown").read_bytes(), b"hold")

    def test_release_only_unchanged_owned_files(self):
        for case in ("normal", "modified", "linked", "replacement", "keep"):
            with self.subTest(case=case):
                job = build.Job("fixture", case == "keep")
                outside = self.root / (case + ".evidence")
                outside.write_bytes(b"outside")
                trace = job.root / "evidence"
                trace.write_bytes(b"hold")
                copy = job.root / "copy"
                copy.write_bytes(b"atlas")
                job.record(copy, build.storage.sha(copy))
                if case == "modified":
                    copy.write_bytes(b"changed")
                elif case == "linked":
                    (self.root / "other").hardlink_to(copy)
                elif case == "replacement":
                    copy.rename(job.root / "original")
                    copy.write_bytes(b"atlas")
                job.finish()
                self.assertEqual(copy.exists(), case != "normal")
                self.assertTrue(build.storage.read(job.root / "result.json")["passed"])
                self.assertEqual(trace.read_bytes(), b"hold")
                with self.assertRaises(build.storage.Blocked):
                    job.record(outside, build.storage.sha(outside))
                self.assertEqual(outside.read_bytes(), b"outside")


if __name__ == "__main__":
    unittest.main()
