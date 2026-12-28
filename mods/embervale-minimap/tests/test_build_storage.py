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
        feed = self.root / "feed"
        host.mkdir()
        feed.mkdir()
        dll = host / "Kiln.Api.dll"
        package = feed / "sample.nupkg"
        dll.write_bytes(b"api")
        package.write_bytes(b"one")
        args = SimpleNamespace(feed=feed, dotnet=Path(sys.executable))

        def key(sdk="sdk1"):
            return build.digest(build.compile_inputs(args, host, sdk))

        first = key()
        checks_first = build.digest(build.compile_inputs(args, host))
        self.assertEqual(first, key())
        self.assertNotEqual(first, key("sdk2"))
        previous = package.stat()
        package.write_bytes(b"two")
        os.utime(package, ns=(previous.st_atime_ns, previous.st_mtime_ns))
        self.assertNotEqual(first, key())
        package.write_bytes(b"one")
        self.assertEqual(first, key())
        previous_host = dll.stat()
        dll.write_bytes(b"new")
        os.utime(dll, ns=(previous_host.st_atime_ns, previous_host.st_mtime_ns))
        self.assertEqual(previous_host.st_mtime_ns, dll.stat().st_mtime_ns)
        self.assertNotEqual(first, key())
        self.assertNotEqual(checks_first, build.digest(build.compile_inputs(args, host)))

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
        for case in ("normal", "modified", "linked", "replacement", "keep", "lost_archive"):
            with self.subTest(case=case):
                job = build.Job("fixture", case == "keep")
                archive = self.root / (case + ".zip")
                archive.write_bytes(b"archive")
                job.report["outputs"][str(archive)] = build.storage.sha(archive)
                outside = self.root / (case + ".evidence")
                outside.write_bytes(b"outside")
                trace = job.root / "evidence"
                trace.write_bytes(b"hold")
                copy = job.root / "copy"
                copy.write_bytes(b"archive")
                job.record(copy, build.storage.sha(copy))
                if case == "modified":
                    copy.write_bytes(b"changed")
                elif case == "linked":
                    (self.root / "other").hardlink_to(copy)
                elif case == "replacement":
                    copy.rename(job.root / "original")
                    copy.write_bytes(b"archive")
                elif case == "lost_archive":
                    archive.rename(self.root / "moved")
                job.finish()
                self.assertEqual(copy.exists(), case != "normal")
                self.assertTrue(build.storage.read(job.root / "result.json")["passed"])
                self.assertEqual(trace.read_bytes(), b"hold")
                with self.assertRaises(build.storage.Blocked):
                    job.record(outside, build.storage.sha(outside))
                self.assertEqual(outside.read_bytes(), b"outside")

    def test_delivery_refuses_existing_relay_before_client(self):
        job = build.Job("fixture", False)
        client, relay = self.root / "client.zip", self.root / "relay.zip"
        relay.write_bytes(b"approved")
        with self.assertRaises(build.storage.Blocked):
            build.deliver(job, [], [client, relay])
        self.assertFalse(client.exists())
        self.assertEqual(relay.read_bytes(), b"approved")


if __name__ == "__main__":
    unittest.main()
