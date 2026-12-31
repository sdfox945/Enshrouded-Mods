"""Real coordinator tests with small, disposable installation and packaging fixtures."""

from contextlib import contextmanager
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import lifecycle

tm = lifecycle.manager


def put(path, contents=b"fixture"):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(contents)
    return path


class LifecycleTests(unittest.TestCase):
    def setUp(self):
        scratch = self.enterContext(tempfile.TemporaryDirectory())
        self.root = Path(scratch).resolve()
        self.results = self.root / "testing/results"
        self.results.mkdir(parents=True)
        self.marker = put(self.root / "testing/leases/active.json", b'{"active":false}')
        self.lock = self.marker.with_name("pair.lock")
        self.options = dict(project="fixture", milestone="test", kind="qualification", caller="unittest")
        self.contents = b"payload" * 8192
        self.input = put(self.root / "archive input.bin", self.contents)
        self.digest = tm.sha(self.input)
        self.member = "kiln/host/shared.dll"
        self.archive = self.root / "runtime.zip"
        self.manifest = {"files": [{"path": self.member, "sha256": self.digest, "config": False}]}
        with zipfile.ZipFile(self.archive, "w") as bundle:
            bundle.writestr(self.member, self.contents)
            bundle.writestr("kiln-runtime.json", json.dumps(self.manifest))
        self.archive_hash = tm.sha(self.archive)
        self.targets = {name: self.root / name for name in ("client", "server")}
        for target in self.targets.values():
            put(target / "kiln/original.txt")
        self.guarded = []

    def guard(self, role, root):
        self.assertEqual(self.targets[role], root)
        self.guarded.append(role)

    @contextmanager
    def pair(self, lease, *, guard=None):
        with lifecycle.paired_operation(lease, self.root, **self.options, guard=guard or self.guard) as op:
            yield op

    def install(self, op, role):
        tx = op.borrow(role, self.targets[role], ["kiln"])
        put(tx.root / self.member, self.contents)
        tm.write(tx.root / "kiln/.install.json", {"runtime": {"sha256": self.archive_hash}, **self.manifest})
        op.installed(role, self.archive)
        return tx

    def test_repeated_packaging_releases_both_groups_once(self):
        releases = []
        for index in range(2):
            with lifecycle.operation(self.results, **self.options) as op:
                a = op.copy("library", self.input, "input.bin", self.digest)
                (b,) = op.extract("stock", self.archive, self.archive_hash, {self.member: "reference.dll"})
                produced = self.root / f"deliverable-{index}.zip"
                with zipfile.ZipFile(produced, "x") as zip_file:
                    zip_file.write(a, "library.bin")
                    zip_file.write(b, "reference.dll")
                with zipfile.ZipFile(produced) as zip_file:
                    self.assertIsNone(zip_file.testzip())
                    self.assertEqual(zip_file.read("reference.dll"), self.contents)
                op.protect(produced, kind="deliverable", reason="Verified package")
                unknown = put(op.root / "useful-log.txt")
                expected = sum(tm.accounting.allocation(p, p.stat()) for p in (a, b))
                op.outcome(executed=True, verified=True)
            receipt = op.receipt
            self.assertEqual(receipt["status"], "complete", receipt)
            self.assertEqual(receipt["physical_released"], expected)
            self.assertEqual(receipt["lifecycle"]["stages"]["stock"]["retired"], 1)
            self.assertGreater(receipt["accounting"]["observed_peak"], 0)
            self.assertTrue(unknown.exists() and produced.exists())
            self.assertFalse(a.exists() or b.exists())
            with lifecycle.continue_operation(op.root) as resumed:
                self.assertEqual(resumed.finish(), receipt)
            releases.append(expected)
        report = tm.accounting.summarize([self.results, op.root])
        self.assertEqual(sum(r["released"] for r in report["operations"]), sum(releases))
        self.assertEqual(len(report["operations"]), 2)

    def test_unregistered_and_protected_content_is_never_released(self):
        with lifecycle.operation(self.results, **self.options) as op:
            stage = op.copy("model", self.input, "keep.bin", self.digest)
            op.protect(stage, kind="diagnostic", reason="Selected unique model control", review="Owner review")
            unknown = put(stage.with_name("other.bin"))
            with self.assertRaises(tm.Blocked):
                op.copy("model", self.input, "other.bin", self.digest)
            op.outcome(executed=True, verified=True)
        self.assertTrue(stage.exists() and unknown.exists())
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertEqual(op.receipt["status"], "held")
        self.assertIn("Unregistered", op.receipt["held"][0])
        self.assertEqual(op.receipt["lifecycle"]["retained"][0]["review"], "Owner review")

    def test_changed_identity_hardlink_and_locked_leaves_hold_partial(self):
        with lifecycle.operation(self.results, **self.options) as op:
            moved, linked, locked, good = [
                op.copy("payload", self.input, name, self.digest) for name in ("moved", "linked", "locked", "good")]
            moved.rename(moved.with_suffix(".old"))
            put(moved, self.contents)
            try:
                os.link(linked, self.root / "other-link")
            except PermissionError:
                self.skipTest("Fixture filesystem cannot create hardlinks")
            expected = tm.accounting.allocation(good, good.stat())
            op.outcome(executed=True, verified=True)
            normal = tm.accounting.release_copy

            def release(path, *args):
                if path == locked:
                    raise PermissionError("test lock")
                return normal(path, *args)

            with patch.object(tm.accounting, "release_copy", release):
                receipt = op.finish()
        self.assertEqual(receipt["status"], "partial")
        self.assertEqual(receipt["physical_released"], expected)
        self.assertTrue(all(p.exists() for p in (moved, linked, locked)))
        self.assertFalse(good.exists())
        self.assertTrue(any("test lock" in message for message in receipt["held"]))

    def test_early_return_and_failed_outcome_hold_registered_inputs(self):
        with lifecycle.operation(self.results, **self.options) as early:
            copy = early.copy("prep", self.input, "a", self.digest)
        self.assertTrue(copy.exists())
        self.assertEqual(early.receipt["status"], "interrupted")
        with lifecycle.operation(self.results, **self.options) as failed:
            second = failed.copy("prep", self.input, "a", self.digest)
            failed.phase("verification")
            failed.outcome(executed=True, verified=False, reason="Wrong package manifest")
        self.assertTrue(second.exists())
        self.assertEqual(failed.receipt["status"], "failed or incomplete")
        self.assertEqual(failed.receipt["lifecycle"]["outcome"]["reason"], "Wrong package manifest")

    def test_verified_producer_releases_only_the_owned_leaf(self):
        with lifecycle.operation(self.results, **self.options) as op:
            generated = op.produce("model", self.input, "generated.bin", self.digest,
                                   lambda output: output.write(self.contents))
            op.outcome(executed=True, verified=True)
        self.assertFalse(generated.exists())
        self.assertTrue(self.input.is_file())
        with lifecycle.operation(self.results, **self.options) as op:
            with self.assertRaisesRegex(tm.Blocked, "Staged bytes"):
                op.produce("model", self.input, "generated.bin", self.digest,
                           lambda output: output.write(b"unique modified model"))
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["status"], "failed or incomplete")
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue((op.root / "payloads/model/generated.bin").exists())

    @unittest.skipUnless(os.name == "nt", "Windows file-sharing contract")
    def test_real_handle_lock_blocks_only_its_leaf(self):
        with lifecycle.operation(self.results, **self.options) as op:
            busy = op.copy("references", self.input, "busy.bin", self.digest)
            free = op.copy("references", self.input, "free.bin", self.digest)
            op.outcome(executed=True, verified=True)
            with tm.accounting.held_output(busy, delete=False):
                receipt = op.finish()
        self.assertEqual(receipt["status"], "partial")
        self.assertTrue(busy.exists())
        self.assertFalse(free.exists())

    def test_original_error_survives_finalization_failure(self):
        with patch.object(lifecycle, "_restore_role", side_effect=OSError("restoration diagnostic")):
            with tm.Lease(self.lock) as lease, self.assertRaisesRegex(RuntimeError, "original"):
                with self.pair(lease) as op:
                    tx = self.install(op, "client")
                    raise RuntimeError("original")
        self.assertTrue(tm.read(self.marker)["active"])
        self.assertTrue((tx.root / self.member).exists())
        self.assertEqual(op.receipt["lifecycle"]["failure"]["error"], "original")
        self.assertFalse(op.receipt["restored"])
        self.assertEqual(op.receipt["physical_released"], 0)

    def test_original_preparation_error_survives_failed_evidence_write(self):
        real_write = lifecycle._atomic_record

        def save(path, state):
            if any(row["state"] == "failed" for row in state["stages"]):
                raise OSError("cannot persist diagnostics")
            real_write(path, state)

        with patch.object(lifecycle, "_atomic_record", save), self.assertRaisesRegex(OSError, "producer failed"):
            with lifecycle.operation(self.results, **self.options) as op:
                def produce(_):
                    raise OSError("producer failed")

                op.produce("model", self.input, "a", self.digest, produce)
        with lifecycle.continue_operation(op.root) as continued:
            self.assertEqual(continued.finish()["status"], "interrupted")

    def test_interrupted_closeout_without_receipt_does_not_retry(self):
        job = lifecycle.begin(self.results, **self.options)
        with lifecycle.continue_operation(job) as op:
            copy = op.copy("prep", self.input, "a", self.digest)
            op.outcome(executed=True, verified=True)
            original = tm.accounting.new_record

            def write(path, data):
                if path.name == lifecycle.RECIPE:
                    raise OSError("disk full")
                original(path, data)

            with patch.object(tm.accounting, "new_record", write):
                self.assertEqual(op.finish()["status"], "receipt incomplete")
        self.assertFalse(copy.exists())
        with lifecycle.continue_operation(job) as op:
            receipt = op.finish()
        self.assertEqual(receipt["status"], "interrupted closeout")
        self.assertIsNone(receipt["physical_released"])
        summary = tm.accounting.summarize([job])["operations"][0]
        self.assertEqual(summary["status"], "interrupted closeout")
        self.assertIsNone(summary["released"])

    def test_keyboard_interrupt_retains_staging_and_original_exception(self):
        with self.assertRaises(KeyboardInterrupt):
            with lifecycle.operation(self.results, **self.options) as op:
                copy = op.copy("prep", self.input, "a", self.digest)
                op.phase("execution")
                raise KeyboardInterrupt
        self.assertTrue(copy.exists())
        self.assertEqual(op.receipt["status"], "interrupted")
        self.assertEqual(op.receipt["lifecycle"]["failure"]["step"], "execution")

    def test_paired_restoration_and_secondary_payload(self):
        with tm.Lease(self.lock) as lease:
            with self.pair(lease) as op:
                server = self.install(op, "server")
                client = self.install(op, "client")
                (extra,) = op.extract("stock", self.archive, self.archive_hash, {self.member: "copy.dll"})
                op.outcome(executed=True, verified=True)
            self.assertFalse(lease.file.closed)
            self.assertFalse(tm.read(self.marker)["active"])
        self.assertEqual(self.guarded, ["server", "client", "client", "server"])
        self.assertEqual(op.receipt["status"], "complete", op.receipt)
        self.assertEqual(op.receipt["removed"], 3)
        self.assertTrue(all(r["restoration"] == "verified" for r in op.receipt["lifecycle"]["roles"].values()))
        self.assertFalse(extra.exists())
        for tx in (client, server):
            self.assertTrue((tx.root / "kiln/original.txt").is_file())
            self.assertFalse((tx.run / "generated" / self.member).exists())

    def test_both_single_role_and_manual_pending(self):
        for role in ("client", "server"):
            with tm.Lease(self.lock) as lease, self.pair(lease) as op:
                tx = self.install(op, role)
                op.hold("Pending supervised check", review="Owner decision")
                op.outcome(executed=True, verified=True)
            self.assertEqual(op.receipt["status"], "manual pending")
            self.assertEqual(list(op.receipt["lifecycle"]["roles"]), [role])
            self.assertTrue(op.receipt["restored"])
            self.assertTrue((tx.run / "generated" / self.member).exists())

    def test_second_role_preparation_failure_restores_first_role(self):
        with tm.Lease(self.lock) as lease, self.assertRaisesRegex(OSError, "prepare failed"):
            with self.pair(lease) as op:
                tx = self.install(op, "server")
                with patch.object(tm.Transaction, "prepare", side_effect=OSError("prepare failed")):
                    self.install(op, "client")
        self.assertEqual(op.receipt["lifecycle"]["roles"]["server"]["restoration"], "verified")
        self.assertEqual(op.receipt["lifecycle"]["roles"]["client"]["restoration"], "not needed")
        self.assertTrue((tx.root / "kiln/original.txt").exists())
        self.assertTrue((tx.run / "generated" / self.member).exists())
        self.assertFalse(tm.read(self.marker)["active"])

    def test_failed_restoration_keeps_marker_and_recovery_has_no_credit(self):
        def blocked(role, root):
            if role == "server" and "client" in self.guarded:
                raise tm.Blocked("fixture process still running")
            self.guard(role, root)

        with tm.Lease(self.lock) as lease, self.pair(lease, guard=blocked) as op:
            server = self.install(op, "server")
            client = self.install(op, "client")
            op.outcome(executed=True, verified=True)
        self.assertEqual(op.receipt["test_status"], "passed")
        self.assertFalse(op.receipt["restored"])
        self.assertTrue(tm.read(self.marker)["active"])
        receipt_before = tm.sha(op.root / lifecycle.RECIPE)
        with tm.Lease(self.lock) as lease:
            with self.assertRaises(tm.Blocked):
                lifecycle.recover_roles(lease, self.root, op.root, targets={}, guard=self.guard)
            recovered = lifecycle.recover_roles(lease, self.root, op.root,
                targets={role: (root, ["kiln"]) for role, root in self.targets.items()}, guard=self.guard)
        self.assertTrue(recovered["restored"])
        self.assertTrue((client.run / "generated" / self.member).exists())
        self.assertTrue((server.run / "generated" / self.member).exists())
        self.assertEqual(tm.sha(op.root / lifecycle.RECIPE), receipt_before)
        self.assertFalse(tm.read(self.marker)["active"])

    def test_cli_cross_process_version_and_concurrent_writer(self):
        def cli(command, data=None, job=None, api="1"):
            args = [sys.executable, "-B", lifecycle.__file__, "--api", api, command]
            if data is not None:
                request = self.root / "request.json"
                request.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
                args.extend(("--json", str(request)))
            if job is not None:
                args.extend(("--job", str(job)))
            return subprocess.run(args, capture_output=True, check=False, timeout=30)

        self.assertEqual(cli("capabilities", api="2").returncode, 1)
        job = json.loads(cli("begin", {**self.options, "parent": str(self.results)}).stdout)["job"]
        result = cli("copy", {"source": str(self.input), "group": "library",
                              "relative": "résumé data.dll", "sha256": self.digest}, job)
        self.assertEqual(result.returncode, 0, result.stderr)
        leaf = Path(json.loads(result.stdout))
        self.assertTrue(leaf.exists())
        with lifecycle.continue_operation(job):
            self.assertEqual(cli("finish", job=job).returncode, 1)
        self.assertEqual(cli("outcome", dict(executed=True, verified=True), job).returncode, 0)
        final = cli("finish", job=job)
        self.assertEqual(final.returncode, 0, final.stderr)
        self.assertEqual(json.loads(final.stdout)["removed"], 1)
        self.assertFalse(leaf.exists())

    def test_warm_incremental_slot_and_independent_operations(self):
        pins = {"input": self.digest}
        paths = {"input": self.input}
        records = []
        for _ in range(2):
            with lifecycle.operation(self.results, **self.options) as op:
                with op.incremental(self.root / "cache", "family", "client", pins, sources=paths) as slot:
                    product = slot / "kept.dll"
                    if not product.exists():
                        put(product, self.contents)
                    records.append(tm.identity(product))
                op.outcome(executed=True, verified=True)
        self.assertEqual(records[0], records[1])

    def test_nested_operation_and_disposable_donor_are_refused(self):
        with lifecycle.operation(self.results, **self.options) as outer:
            copy = outer.copy("prep", self.input, "a", self.digest)
            with self.assertRaisesRegex(tm.Blocked, "group in the outer operation"):
                lifecycle.begin(outer.root, **self.options)
            with lifecycle.operation(self.results, **self.options) as unrelated:
                with self.assertRaisesRegex(tm.Blocked, "recovery source outside lifecycle jobs"):
                    unrelated.copy("prep", copy, "b", self.digest)
            self.assertTrue(copy.exists())
            outer.outcome(executed=True, verified=True)
        self.assertFalse(copy.exists())

    def test_lost_journal_after_preparation_keeps_recovery_marker(self):
        prepare = tm.Transaction.prepare

        def lose_journal(tx, paths, **options):
            prepare(tx, paths, **options)
            tx.record.rename(tx.record.with_suffix(".held"))
            raise OSError("lost journal after moves")

        with tm.Lease(self.lock) as lease, self.assertRaisesRegex(OSError, "lost journal"):
            with self.pair(lease) as op:
                with patch.object(tm.Transaction, "prepare", lose_journal):
                    op.borrow("client", self.targets["client"], ["kiln"])
        recorded = op.receipt["lifecycle"]["roles"]["client"]
        self.assertEqual(recorded["restoration"], "failed")
        self.assertTrue(tm.read(self.marker)["active"])
        self.assertFalse(op.receipt["restored"])
        self.assertTrue((op.root / "roles/client/baseline/kiln/original.txt").exists())

    def test_retained_archive_must_contain_exact_member_bytes(self):
        with zipfile.ZipFile(self.archive, "w") as bundle:
            bundle.writestr(self.member, b"wrong retained bytes")
            bundle.writestr("kiln-runtime.json", json.dumps(self.manifest))
        self.archive_hash = tm.sha(self.archive)
        with tm.Lease(self.lock) as lease, self.pair(lease) as op:
            tx = self.install(op, "client")
            op.outcome(executed=True, verified=True)
        self.assertTrue(op.receipt["restored"])
        self.assertEqual(op.receipt["status"], "held")
        self.assertIn("Runtime recovery member differs", " ".join(op.receipt["held"]))
        self.assertEqual(op.receipt["physical_released"], 0)
        self.assertTrue((tx.run / "generated" / self.member).exists())

    def test_partial_terminal_receipt_reports_unknown_without_retry(self):
        with lifecycle.operation(self.results, **self.options) as op:
            copy = op.copy("prep", self.input, "a", self.digest)
            op.outcome(executed=True, verified=True)
            self.assertEqual(op.finish()["status"], "complete")
        path = op.root / lifecycle.RECIPE
        path.write_text("{", encoding="utf-8")
        with lifecycle.continue_operation(op.root) as resumed:
            self.assertEqual(resumed.finish()["status"], "interrupted closeout")
            self.assertIsNone(resumed.closeout_receipt()["physical_released"])
        self.assertEqual(path.read_text(), "{")
        self.assertFalse(copy.exists())


if __name__ == "__main__":
    unittest.main()
