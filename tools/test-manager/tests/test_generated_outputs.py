"""Exercise generated output ownership with disposable files and synthetic roles."""

from contextlib import contextmanager
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import lifecycle

tm = lifecycle.manager
sa = lifecycle.accounting


@unittest.skipUnless(os.name == "nt", "Generated release requires Windows metadata")
class GeneratedOutputTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        self.source = self.root / "retained fixture.kiln"
        self.contents = b"known fixture payload" * 8192
        self.source.write_bytes(self.contents)
        self.keep = {"source": str(self.source), "sha256": tm.sha(self.source)}
        self.options = dict(project="synthetic", milestone="generated", kind="fixture", caller="unittest")

    def run_cli(self, command, job=None, **request):
        args = [sys.executable, "-B", lifecycle.__file__, "--api", "1", command]
        if job is not None:
            args += ["--job", str(job)]
        if request:
            data = self.root / "request.json"
            data.write_text(json.dumps(request, ensure_ascii=False), encoding="utf-8")
            args += ["--json", str(data)]
        return subprocess.run(args, capture_output=True, check=False, timeout=30)

    def put(self, scope, relative, contents=None):
        path = scope / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(self.contents if contents is None else contents)
        return path

    def stage(self, op, label="installer", relative="library/copy.kiln", donor=None):
        scope = op.plan_generated(label, "synthetic external installer", [relative])
        leaf = self.put(scope, relative)
        op.register_generated(label, {relative: self.keep if donor is None else donor})
        return leaf

    def test_external_installer_across_processes(self):
        capabilities = json.loads(self.run_cli("capabilities").stdout)
        self.assertIn("generated-output-v1", capabilities["features"])
        self.assertEqual(capabilities["api"], 1)
        job = lifecycle.begin(self.root, **self.options)
        relative = "library/fixture 雪.kiln"
        begin = self.run_cli("plan-generated", job, group="installer", producer="fixture process", paths=[relative])
        self.assertEqual(begin.returncode, 0, begin.stderr)
        file = Path(json.loads(begin.stdout)) / relative
        subprocess.run([sys.executable, "-B", "-c",
                        "import pathlib,shutil,sys; p=pathlib.Path(sys.argv[2]); p.parent.mkdir(); shutil.copyfile(sys.argv[1],p)",
                        str(self.source), str(file)], capture_output=True, check=True, timeout=30)
        expected = sa.allocation(file, file.stat())
        registration = self.run_cli("register-generated", job, group="installer", outputs={relative: self.keep})
        self.assertEqual(registration.returncode, 0, registration.stderr)
        self.assertEqual(json.loads(registration.stdout)[relative]["status"], "verified")
        self.assertEqual(self.run_cli("outcome", job, executed=True, verified=True).returncode, 0)
        closed = self.run_cli("finish", job)
        self.assertEqual(closed.returncode, 0, closed.stderr)
        receipt = json.loads(closed.stdout)
        self.assertEqual(receipt["physical_released"], expected)
        self.assertEqual(receipt["bytes"], len(self.contents))
        self.assertEqual(receipt["lifecycle"]["generated_outputs"]["installer"]["files"][relative],
                         dict(disposition="released", physical_released=expected))
        self.assertEqual(json.loads(self.run_cli("finish", job).stdout), receipt)
        self.assertTrue(self.source.exists())
        self.assertFalse(file.exists())

    def test_archive_extraction_and_shared_pin_reuse(self):
        archive = self.root / "retained.zip"
        with zipfile.ZipFile(archive, "x") as z:
            z.write(self.source, "sdk/output.bin")
        donor = {"source": str(archive), "sha256": tm.sha(archive),
                 "member": "sdk/output.bin", "member_sha256": self.keep["sha256"]}
        paths = ["client/lib.bin", "relay/lib.bin"]
        opens = []
        real_open = sa.held_output

        @contextmanager
        def tracked(path, **kwargs):
            if path == archive:
                opens.append(path)
            with real_open(path, **kwargs) as held:
                yield held

        with patch.object(sa, "held_output", tracked), lifecycle.operation(self.root, **self.options) as op:
            scope = op.plan_generated("sdk", "external tool extractor", paths)
            for p in paths:
                self.put(scope, p)
            result = op.register_generated("sdk", dict.fromkeys(paths, donor))
            self.assertTrue(all(row["status"] == "verified" for row in result.values()), result)
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["status"], "complete", op.receipt)
        self.assertEqual(len(opens), 2, "Hash/open the archive once per batch and once through closeout")
        self.assertEqual(op.receipt["removed"], 2)

    def test_mixed_outputs_hold_without_independent_bytes(self):
        paths = ["library/exact.kiln", "profile/active.json", "cook/unique.glb", "native/test.pdb", "media/shot.png"]
        with lifecycle.operation(self.root, **self.options) as op:
            scope = op.plan_generated("mixed", "fixture installer, cook and toolchain", paths)
            for p in paths:
                self.put(scope, p)
            op.protect(scope / "native/test.pdb", kind="diagnostic", reason="Required symbols")
            op.register_generated("mixed", {
                paths[0]: self.keep, paths[1]: {"reason": "Active profile"},
                paths[2]: {"reason": "Only the recook recipe survives"}, paths[3]: self.keep,
                paths[4]: {"reason": "Unique selected render"},
            })
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["status"], "partial")
        self.assertFalse((scope / paths[0]).exists())
        rows = op.receipt["lifecycle"]["generated_outputs"]["mixed"]["files"]
        self.assertIn("Only the recook recipe", rows[paths[2]]["reason"])
        self.assertEqual(rows[paths[3]]["reason"], "Explicitly protected")
        self.assertTrue(all((scope / p).exists() for p in paths[1:]))

    def test_missing_outside_preexisting_and_unobserved_outputs(self):
        old = self.put(self.root, "pre-existing")
        time.sleep(0.02)
        with lifecycle.operation(self.root, **self.options) as op:
            scope = op.plan_generated("imports", "producer", ["old", "never", "unobserved"])
            old.rename(scope / "old")
            self.put(scope, "unobserved")
            self.put(scope, "unplanned")
            with self.assertRaisesRegex(tm.Blocked, "outside the declared paths"):
                op.register_generated("imports", {"../outside": self.keep})
            with self.assertRaisesRegex(tm.Blocked, "outside the declared paths"):
                op.register_generated("imports", {"unplanned": self.keep})
            records = op.register_generated("imports", {"old": self.keep, "never": self.keep})
            self.assertIn("predates", records["old"]["reason"])
            self.assertEqual(records["never"]["status"], "held")
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue((scope / "old").exists() and (scope / "unplanned").exists())
        self.assertTrue(any("Planned output was not verified" in msg for msg in op.receipt["held"]))

    def test_repeated_registration_and_other_operation_donor(self):
        with lifecycle.operation(self.root, **self.options) as first:
            src = self.stage(first)
            with self.assertRaisesRegex(tm.Blocked, "already planned"):
                first.plan_generated("installer", "repeat", ["different"])
            with self.assertRaisesRegex(tm.Blocked, "already observed"):
                first.register_generated("installer", {"library/copy.kiln": self.keep})
            with lifecycle.operation(self.root, **self.options) as second:
                copy = self.stage(second, donor={"source": str(src), "sha256": self.keep["sha256"]})
                second.outcome(executed=True, verified=True)
            self.assertTrue(copy.exists() and src.exists())
            self.assertTrue(any("another managed operation" in msg for msg in second.receipt["held"]))
            first.outcome(executed=True, verified=True)
        self.assertFalse(src.exists())

    def test_self_reference_and_temporary_build_donor(self):
        with lifecycle.operation(self.root, **self.options) as op:
            scope = op.plan_generated("import", "producer", ["self"])
            own = self.put(scope, "self")
            result = op.register_generated("import", {"self": {"source": str(own), "sha256": self.keep["sha256"]}})
            self.assertIn("outside the operation", result["self"]["reason"])
            build = tm.BuildStage(self.root, "different owner", "temporary compile")
            source = build.stage_copy(self.source, "candidate.kiln", self.keep["sha256"])
            staged = self.stage(op, donor={"source": str(source), "sha256": self.keep["sha256"]})
            op.outcome(executed=True, verified=True)
        self.assertTrue(own.exists() and staged.exists() and source.exists())
        self.assertEqual(op.receipt["physical_released"], 0)

    def test_changed_output_replaced_identity_and_moved_path(self):
        with lifecycle.operation(self.root, **self.options) as op:
            altered, replaced, moved, relocated = (self.stage(op, name) for name in
                                                   ("altered", "replaced", "moved", "relocated"))
            altered.write_bytes(b"modified output")
            replaced.rename(replaced.with_name("moved-original.kiln"))
            replaced.write_bytes(self.contents)
            moved.rename(moved.with_name("renamed.kiln"))
            parent = relocated.parent.rename(relocated.parent.with_name("old-library"))
            relocated.parent.mkdir()
            (parent / relocated.name).rename(relocated)
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue(altered.exists() and replaced.exists() and relocated.exists())
        self.assertTrue(moved.with_name("renamed.kiln").exists())

    def test_missing_changed_and_replaced_donor(self):
        for scenario in ("missing", "changed", "identical replacement"):
            with self.subTest(scenario=scenario):
                donor = self.put(self.root, scenario)
                with lifecycle.operation(self.root, **self.options) as op:
                    output = self.stage(op, donor={"source": str(donor), "sha256": self.keep["sha256"]})
                    if scenario == "changed":
                        donor.write_bytes(b"changed")
                    else:
                        donor.rename(donor.with_name(scenario + ".old"))
                        if scenario == "identical replacement":
                            donor.write_bytes(self.contents)
                    op.outcome(executed=True, verified=True)
                self.assertEqual(op.receipt["physical_released"], 0)
                self.assertTrue(output.exists())

    def test_wrong_member_corrupt_archive_and_missing_source(self):
        pinned_archive = self.root / "actual.zip"
        corrupt = self.put(self.root, "not-a-zip.zip")
        with zipfile.ZipFile(pinned_archive, "x") as z:
            z.writestr("actual.bin", b"wrong member content")
        for label, source, member in (("missing", self.root / "absent", "actual.bin"),
                                      ("wrong", pinned_archive, "missing.bin"),
                                      ("corrupt", corrupt, "actual.bin"),
                                      ("different", pinned_archive, "actual.bin")):
            with self.subTest(label=label), lifecycle.operation(self.root, **self.options) as op:
                row = {"source": str(source), "sha256": tm.sha(source) if source.exists() else self.keep["sha256"],
                       "member": member, "member_sha256": self.keep["sha256"]}
                target = self.stage(op, donor=row)
                op.outcome(executed=True, verified=True)
            self.assertTrue(target.exists())
            self.assertTrue(op.receipt["held"])
            self.assertEqual(op.receipt["physical_released"], 0)

    def test_shared_output_and_hardlinked_donor_are_held(self):
        with lifecycle.operation(self.root, **self.options) as op:
            scope = op.plan_generated("links", "fixture producer", ["shared", "independent"])
            shared = self.put(scope, "shared")
            os.link(shared, self.root / "linked-output")
            donor = self.put(self.root, "donor")
            os.link(donor, self.root / "linked-donor")
            self.put(scope, "independent")
            observed = op.register_generated("links", {
                "shared": self.keep, "independent": {"source": str(donor), "sha256": self.keep["sha256"]}})
            self.assertEqual({r["status"] for r in observed.values()}, {"held"})
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue(shared.exists() and (scope / "independent").exists())

    def test_junction_cannot_enroll_an_outside_file(self):
        with lifecycle.operation(self.root, **self.options) as op:
            scope = op.plan_generated("reparse", "fixture producer", ["link/payload"])
            outside = self.put(self.root, "outside/payload")
            link = scope / "link"
            env = dict(os.environ, TEST_OUTPUT_LINK=str(link), TEST_OUTPUT_OUTSIDE=str(outside.parent))
            ps = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
            subprocess.run([str(ps), "-NoProfile", "-NonInteractive", "-Command",
                            "New-Item -ItemType Junction -Path $env:TEST_OUTPUT_LINK -Target $env:TEST_OUTPUT_OUTSIDE -ErrorAction Stop"],
                           env=env, capture_output=True, check=True, timeout=30)
            observed = op.register_generated("reparse", {"link/payload": self.keep})
            self.assertEqual(observed["link/payload"]["status"], "held")
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue(outside.exists())

    def test_failed_producer_interruption_and_manual_hold(self):
        for mode in ("failed", "interrupted", "manual"):
            with self.subTest(mode=mode):
                try:
                    with lifecycle.operation(self.root, **self.options) as op:
                        output = self.stage(op)
                        if mode == "interrupted":
                            raise KeyboardInterrupt
                        if mode == "failed":
                            result = subprocess.run([sys.executable, "-B", "-c", "raise SystemExit(3)"], timeout=15)
                            op.outcome(executed=result.returncode == 0, verified=False, reason="Producer exit 3")
                        else:
                            op.hold("Pending owner review", review="Review generated file")
                            op.outcome(executed=True, verified=True)
                except KeyboardInterrupt:
                    self.assertEqual(mode, "interrupted")
                self.assertTrue(output.exists())
                self.assertEqual(op.receipt["physical_released"], 0)
                self.assertNotEqual(op.receipt["status"], "complete")

    def test_one_paired_role_failed_restore_blocks_generated_release(self):
        result_root = self.root / "testing/results"
        result_root.mkdir(parents=True)
        marker = self.root / "testing/leases/active.json"
        marker.parent.mkdir()
        tm.write(marker, {"active": False})
        client = self.put(self.root, "client/config")
        server = self.put(self.root, "server/config")
        seen = set()

        def guard(role, root):
            if role == "client" and role in seen:
                raise tm.Blocked("Fixture client still active")
            seen.add(role)

        with tm.Lease(marker.with_name("pair.lock")) as lease:
            with lifecycle.paired_operation(lease, self.root, guard=guard, **self.options) as op:
                op.borrow("client", client.parent, ["config"])
                op.borrow("server", server.parent, ["config"])
                leaf = self.stage(op)
                op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["lifecycle"]["roles"]["server"]["restoration"], "verified")
        self.assertEqual(op.receipt["lifecycle"]["roles"]["client"]["restoration"], "failed")
        self.assertEqual(op.receipt["test_status"], "passed")
        self.assertFalse(op.receipt["restored"])
        self.assertTrue(tm.read(marker)["active"])
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue(leaf.exists())

    def test_partial_release_and_unavailable_terminal_receipt(self):
        real_release = sa.release_copy
        with lifecycle.operation(self.root, **self.options) as op:
            locked = self.stage(op, "locked")
            free = self.stage(op, "free")
            allocated = sa.allocation(free, free.stat())
            op.outcome(executed=True, verified=True)

            def release(path, *args):
                if path == locked:
                    raise PermissionError("Fixture release blocked")
                return real_release(path, *args)

            with patch.object(sa, "release_copy", release):
                receipt = op.finish()
        self.assertEqual(receipt["physical_released"], allocated)
        self.assertEqual(receipt["status"], "partial")
        self.assertEqual(receipt["lifecycle"]["generated_outputs"]["locked"]["files"]["library/copy.kiln"]["reason"],
                         "Fixture release blocked")
        self.assertTrue(locked.exists())
        self.assertFalse(free.exists())

        job = lifecycle.begin(self.root, **self.options)
        with lifecycle.continue_operation(job) as op:
            leaf = self.stage(op)
            op.outcome(executed=True, verified=True)
            real_record = sa.new_record

            def write(path, value):
                if path.name == lifecycle.RECIPE:
                    path.write_text("{", encoding="utf-8")
                    raise OSError("Interrupted terminal write")
                return real_record(path, value)

            with patch.object(sa, "new_record", write):
                self.assertEqual(op.finish()["status"], "receipt incomplete")
        self.assertFalse(leaf.exists())
        with lifecycle.continue_operation(job) as resumed:
            self.assertIsNone(resumed.finish()["physical_released"])


if __name__ == "__main__":
    unittest.main()
