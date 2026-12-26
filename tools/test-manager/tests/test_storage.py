"""No game, launcher, Steam data, private settings or historical lab required."""
import contextlib
import hashlib
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile
import json

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import test_manager as tm


def put(p, data=b"fixture"):
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_bytes(data)
    return p


class StorageTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.ws = Path(temp.name).resolve()
        self.testing = self.ws / "testing"
        self.results = self.testing / "results"
        self.results.mkdir(parents=True)
        self.marker = put(self.testing / "leases/active.json", b'{"active":false}')
        self.lock = self.marker.with_name("pair.lock")
        self.live = self.ws / "production"
        self.baseline = put(self.ws / "isolated/kiln/config/existing.json")
        self.lab = self.ws / "isolated"
        self.sentinel = put(self.live / "kiln/host/test.dll", b"production")
        self.data = b"K" * (1024**2)
        self.game = put(self.ws / "builds/enshrouded.exe", b"G" * (2 * 1024**2))
        self.archive = self.ws / "bundle.zip"
        self.entry = "kiln/host/test.dll"
        self.manifest = dict(version="test", files=[dict(path=self.entry, component="core",
                             sha256=hashlib.sha256(self.data).hexdigest(), config=False, size=len(self.data))])
        with zipfile.ZipFile(self.archive, "w") as z:
            z.writestr("kiln-runtime.json", json.dumps(self.manifest))
            z.writestr(self.entry, self.data)
        self.receipt = dict(runtime=dict(version="test", sha256=tm.sha(self.archive), components=["core"]),
                            files=self.manifest["files"], side="client", game={"sha256": tm.sha(self.game)})
        self.lease = self.enterContext(tm.Lease(self.lock))
        self.run = self.results / "new"
        self.evidence = self.run / "result.json"
        self.dll = self.run / "generated" / self.entry
        self.exe = self.run / "generated" / self.game.name

    def overlay(self, restore=True):
        storage = self.lease.results(self.ws, self.run)
        tx = tm.Transaction(self.lab, self.run)
        tx.prepare(["kiln", self.game.name])
        self.assertFalse(self.baseline.exists())
        put(self.lab / self.entry, self.data)
        tm.write(self.lab / "kiln/.install.json", self.receipt)
        put(self.lab / "kiln/logs/kiln.log")
        put(self.lab / "kiln/config/local.json")
        put(self.lab / "kiln/host/unknown.dll")
        put(self.lab / "kiln/data/worlds/example.ksd")
        tm.copy(self.game, self.lab / self.game.name)
        storage.installed(tx, self.archive, game=(self.game.parent, {self.game.name: tm.sha(self.game)}))
        if restore:
            tx.restore()
            self.assertTrue(self.baseline.exists())
            tm.write(self.evidence, {"restored": True, "startup": True})
        return storage

    def test_three_successful_runs_keep_only_evidence_and_unowned_state(self):
        old = put(self.results / "historical/generated" / self.entry)
        checkpoint = {old: tm.sha(old)}
        for i in range(3):
            self.run = self.results / f"run-{i}"
            self.evidence = self.run / "result.json"
            storage = self.overlay()
            storage.finish(self.evidence, passed=True)
            self.assertEqual(tm.read(self.run / "housekeeping.json")["bytes"], 3 * 1024**2)
            self.assertFalse((self.run / "generated" / self.entry).exists())
            self.assertFalse((self.run / "generated" / self.game.name).exists())
            for f in ("logs/kiln.log", "config/local.json", "host/unknown.dll", "data/worlds/example.ksd", ".install.json"):
                self.assertTrue((self.run / "generated/kiln" / f).is_file())
            self.assertTrue(self.evidence.is_file())
            self.assertEqual(tm.read(self.run / "storage.json")[0]["bundle_sha256"], tm.sha(self.archive))
        self.assertEqual(tm.sha(old), checkpoint[old])
        self.assertEqual(self.sentinel.read_bytes(), b"production")

    def test_failure_cannot_be_retried_as_success(self):
        storage = self.overlay()
        storage.finish(self.evidence, passed=False)
        self.assertTrue(self.exe.exists() and self.dll.exists())
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.exe.exists() and self.dll.exists())

    def test_missing_verdict_holds_all_inputs(self):
        storage = self.overlay()
        self.evidence.unlink()
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.exe.exists() and self.dll.exists())

    def test_unresolved_evidence_overrides_positive_signal(self):
        storage = self.overlay()
        tm.write(self.evidence, {"restored": True, "tests": [{"passed": 1, "failed": 1}]})
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.exe.exists() and self.dll.exists())

    def test_interruption_and_explicit_recovery_do_not_finalize(self):
        storage = self.overlay(False)
        tm.write(self.evidence, {"startup": True})
        storage.finish(self.evidence, passed=True)
        self.assertTrue((self.lab / self.entry).exists())
        tm.Transaction(self.lab, self.run).restore()
        self.assertTrue(self.baseline.exists() and self.dll.exists())

    def test_unavailable_or_modified_donor(self):
        storage = self.overlay()
        self.archive.unlink()
        self.game.write_bytes(b"different")
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.dll.exists() and self.exe.exists())
        self.assertEqual(len(tm.read(self.run / "housekeeping.json")["held"]), 2)

    def test_hardlink_and_changed_copy_preserved(self):
        storage = self.overlay()
        try:
            os.link(self.dll, self.ws / "second")
        except PermissionError:
            self.skipTest("This process cannot create hard links")
        self.exe.write_bytes(b"new diagnosis")
        storage.finish(self.evidence, passed=True)
        self.assertEqual(self.dll.read_bytes(), self.data)
        self.assertEqual(self.exe.read_bytes(), b"new diagnosis")

    def test_junction_cannot_redirect_to_production(self):
        storage = self.overlay()
        directory = self.dll.parent
        directory.rename(directory.with_name("saved-host"))
        if os.name == "nt":
            link = subprocess.run(["powershell.exe", "-NoProfile", "-Command",
                                   "New-Item -ItemType Junction -Path $env:FROM_PATH -Target $env:TO_PATH | Out-Null"],
                                  env=dict(os.environ, FROM_PATH=str(directory), TO_PATH=str(self.sentinel.parent)),
                                  capture_output=True)
            if link.returncode and b"denied" in link.stderr.lower():
                self.skipTest("This process cannot create junctions")
            link.check_returncode()
            self.addCleanup(directory.rmdir)
        else:
            directory.symlink_to(self.sentinel.parent, target_is_directory=True)
        self.assertTrue(directory.samefile(self.sentinel.parent))
        storage.finish(self.evidence, passed=True)
        self.assertEqual(self.sentinel.read_bytes(), b"production")
        self.assertTrue(self.dll.exists())

    def test_wrong_root_existing_run_and_recovery_marker_refused(self):
        with self.assertRaises(tm.Blocked):
            self.lease.results(self.ws, self.live / "stage")
        self.run.mkdir()
        with self.assertRaises(FileExistsError):
            self.lease.results(self.ws, self.run)
        tm.write(self.marker, {"active": True})
        with self.assertRaises(tm.Blocked):
            self.lease.results(self.ws, self.results / "other")

    def test_cleanup_error_does_not_replace_pass_or_remove_logs(self):
        storage = self.overlay()
        with patch.object(Path, "unlink", side_effect=PermissionError("in use")):
            storage.finish(self.evidence, passed=True)
        self.assertEqual(tm.read(self.evidence), {"restored": True, "startup": True})
        self.assertTrue(self.dll.exists() and self.exe.exists())
        self.assertEqual(tm.read(self.run / "housekeeping.json")["removed"], 0)
        self.assertTrue((self.run / "generated/kiln/logs/kiln.log").exists())

    def test_changed_receipt_blocks_finalization(self):
        storage = self.overlay()
        tm.write(self.run / "generated/kiln/.install.json", {**self.receipt, "files": []})
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.dll.exists() and self.exe.exists())

    def test_only_receipted_game_segments_are_released_after_restore(self):
        storage = self.lease.results(self.ws, self.run)
        tx = tm.Transaction(self.lab, self.run)
        tx.prepare(["kiln"])
        put(self.lab / self.entry, self.data)
        tm.write(self.lab / "kiln/.install.json", self.receipt)
        names = ["enshrouded_016.dat", "enshrouded_054.dat", "enshrouded_005.dat"]
        hashes = {}
        for name in names:
            source = put(self.game.parent / name, name.encode())
            hashes[name] = tm.sha(source)
            tm.copy(source, self.lab / name)
        tm.write(self.run / "payload-intent.json", dict.fromkeys(names[:2], {}))
        storage.installed(tx, self.archive, game=(self.game.parent, hashes))
        generated = self.run / "generated"
        generated.mkdir()
        for name in names:
            (self.lab / name).rename(generated / name)
        tx.restore()
        tm.write(self.evidence, {"restored": True})
        storage.finish(self.evidence, passed=True)
        self.assertEqual([p.name for p in generated.glob("*.dat")], [names[-1]])
        self.assertTrue(all((self.game.parent / n).exists() for n in names))

    def test_unknown_files_in_copied_directory(self):
        storage = self.lease.results(self.ws, self.run)
        tx = tm.Transaction(self.lab, self.run)
        tx.prepare(["kiln/native"])
        source = self.ws / "fixture"
        put(source / "native.dll")
        dest = self.lab / "kiln/native/id"
        tm.copy(source, dest)
        storage.copied(tx, source, dest, tm.fingerprint(source))
        put(dest / "local.log")
        tx.restore()
        tm.write(self.evidence, {"restored": True})
        storage.finish(self.evidence, passed=True)
        self.assertFalse((self.run / "generated/kiln/native/id/native.dll").exists())
        self.assertTrue((self.run / "generated/kiln/native/id/local.log").exists())
        self.assertTrue((source / "native.dll").exists())

    def test_cannot_finish_after_lease_or_with_pending_marker(self):
        storage = self.overlay()
        tm.write(self.marker, {"active": True})
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.dll.exists() and self.exe.exists())

    def test_install_and_stage_only_exact_rehearsal_bytes(self):
        home = self.ws / "KilnPrototypes"
        home.mkdir()
        lab = tm.BundleScratch(self.ws, home, "run-")
        copy = put(lab.root / "stage/core" / self.entry, self.data)
        other = put(lab.root / "stage/core/other")
        installed = put(lab.root / "client" / self.entry, self.data)
        exe = put(lab.root / "client/enshrouded.exe", self.game.read_bytes())
        tm.write(lab.root / "client/kiln/.install.json", self.receipt)
        proof = put(home / "bundle.json", b'{"verified":true}')
        lab.finish(proof, stage=(self.archive, tm.sha(self.archive)),
                   installed={"client": (self.archive, self.game)})
        self.assertFalse(any(f.exists() for f in (copy, installed, exe)))
        self.assertTrue(other.exists() and proof.exists() and self.game.exists() and self.archive.exists())

    def test_lost_final_bundle_keeps_packaging_stage(self):
        home = self.ws / "KilnPrototypes"
        home.mkdir()
        lab = tm.BundleScratch(self.ws, home, "pack-")
        copy = put(lab.root / "stage/core" / self.entry, self.data)
        digest = tm.sha(self.archive)
        self.archive.write_bytes(b"changed")
        lab.finish(put(home / "proof.json", b'{"complete":true}'), stage=(self.archive, digest))
        self.assertTrue(copy.exists())

    def test_space_preflight_uses_peak_and_exempts_routine_work(self):
        with patch.object(tm.shutil, "disk_usage") as usage, contextlib.redirect_stderr(io.StringIO()) as err:
            tm.check_space(self.ws, tm.GIB)
            usage.assert_not_called()
            usage.return_value.free = 152 * tm.GIB
            tm.check_space(self.ws, 3 * tm.GIB)
            self.assertEqual(len(err.getvalue().splitlines()), 1)
            usage.return_value.free = 102 * tm.GIB
            with self.assertRaises(tm.Blocked):
                tm.check_space(self.ws, 3 * tm.GIB)
            tm.check_space(self.ws, 3 * tm.GIB, approved=True)
            with self.assertRaises(tm.Blocked):
                tm.check_space(self.ws, 103 * tm.GIB, approved=True)

    def exercise_suite(self, *, failure=False, keep=False):
        """Use the real suite, transaction, marker and deployment code. Fake only the engines."""
        images = {k: put(self.ws / k / "game.exe", k.encode()) for k in ("server", "cook", "client")}
        config = {k: dict(root=k, exe=p.name, runtime_qualified=True, runtime="stock",
                          immutable={p.name: tm.sha(p)}, build="test", bundle_sha256="0" * 64)
                  for k, p in images.items()}
        package = self.ws / "mod.kiln"
        with zipfile.ZipFile(package, "w") as z:
            z.writestr("kiln.mod.json", '{"id":"example","version":"1.0"}')
            z.writestr("mod.dll", self.data)
        tools = put(self.ws / "tools/tool.py")
        cli = put(self.ws / "fake-cli")
        config.update(cli=dict(path=cli.name, sha256=tm.sha(cli)), port=20001,
                      packages={"example": dict(id="example", version="1.0", path=package.name,
                                                fingerprint=tm.fingerprint(package))},
                      cook_tools="tools", cook_tools_fingerprint=tm.fingerprint(tools.parent),
                      cook_python="fake-cli", cook_python_sha256=tm.sha(cli), cook={"cook_allowed": True, **config["cook"]})
        profiles = {k: dict(mode=k, runtime="stock", packages=["example"]) for k in ("server", "cook")}
        profiles["server"]["expected_loaded"] = ["example"]
        existing = put(self.ws / "server/kiln/mods/keep.txt")
        original = existing.read_bytes()

        class FakeJob:
            def __enter__(self):
                return self

            def __exit__(self, *args):
                pass

            def start(self, argv, cwd, env, stdout, stderr):
                if argv[0] == images["server"]:
                    put(cwd / "kiln/logs/kiln.log", b"lifecycle: server started\nmod example 1.0 loaded in 2 ms\n")
                else:
                    stdout.write(b'{"fixture":true}')
                return self, {"pid": 42}

            def poll(self):
                return None

            def wait(self, timeout):
                return 1 if failure else 0

        with patch.object(tm, "OwnedJob", FakeJob), patch.object(tm, "assert_targets_idle"), \
                patch.object(tm, "assert_port_free"), contextlib.redirect_stdout(io.StringIO()):
            failed = tm.suite(self.ws, config, self.testing, list(profiles), profiles, self.marker,
                              lease=self.lease, keep=keep)
        self.assertEqual(failed, failure)
        self.assertEqual(existing.read_bytes(), original)
        state = tm.read(self.marker)
        self.assertFalse(state["active"])
        run = Path(state["run"])
        self.assertTrue((run / "server/generated/kiln/logs/kiln.log").exists())
        self.assertTrue((run / "server/inputs.json").exists())
        self.assertTrue((run / "cook/mod-check.json").exists() or failure)
        self.assertTrue((run / "suite.json").exists())
        self.assertEqual((run / "server/generated/kiln/mods/mod.kiln").exists(), failure or keep)
        self.assertEqual((run / "cook/kiln-data/cooktools/tool.py").exists(), failure or keep)
        self.assertEqual(tm.fingerprint(package), config["packages"]["example"]["fingerprint"])
        self.assertEqual(tools.read_bytes(), b"fixture")

    def test_suite_success_releases_only_verified_inputs(self):
        self.exercise_suite()

    def test_failed_last_lane_holds_whole_suite(self):
        self.exercise_suite(failure=True)

    def test_explicit_keep_retains_successful_suite(self):
        self.exercise_suite(keep=True)

    def test_active_lease_required_until_finish(self):
        storage = self.overlay()
        self.lease.file.close()
        storage.finish(self.evidence, passed=True)
        self.assertTrue(self.dll.exists() and self.exe.exists())

    def test_registration_and_test_failures_hold_successful_startup(self):
        profile = dict(mode="server", tests=[["example", ""]])
        r = dict(startup=True, loaded=["example"], native_loaded=[], baseline_restored=True,
                 tests=[dict(exit=0, passed=1, failed=0)], registration_findings=[])
        self.assertTrue(tm.passed(r, profile))
        self.assertFalse(tm.passed(dict(r, registration_findings=["unresolved"]), profile))
        self.assertFalse(tm.passed(dict(r, tests=[]), profile))
        self.assertFalse(tm.passed(dict(r, baseline_restored=False), profile))
