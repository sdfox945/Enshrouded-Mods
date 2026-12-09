import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from test_manager import Blocked, Lease, Transaction, fingerprint, scoped, selection, write


class ManagerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.target = self.root / "server"
        self.target.mkdir()
        self.run = self.root / "run"
        self.run.mkdir()

    def test_paths_reject_escape_and_drive(self):
        for name in ("../save", "/save", "C:/save", "lane/../../x", "lane//x", "foo:stream"):
            with self.subTest(name=name), self.assertRaises(Blocked):
                scoped(self.root, name)

    def test_lease_rejects_other_process_and_reopens_after_release(self):
        path = self.root / "pair.lock"
        script = """import sys
sys.path.insert(0, sys.argv[1])
from pathlib import Path
from test_manager import Lease, Blocked
try:
    with Lease(Path(sys.argv[2])):
        pass
except Blocked:
    sys.exit(35)
"""
        argv = [sys.executable, "-B", "-c", script, str(Path(__file__).resolve().parents[1]), str(path)]
        with Lease(path):
            self.assertEqual(subprocess.run(argv, check=False).returncode, 35)
        self.assertEqual(subprocess.run(argv, check=False).returncode, 0)

    def test_interrupted_run_restores_and_preserves_generated(self):
        originals = self.target / "mods"
        originals.mkdir()
        (originals / "keep").write_bytes(b"existing")
        tx = Transaction(self.target, self.run)
        tx.prepare(("mods", "config"))
        originals.mkdir()
        (originals / "new").write_bytes(b"generated")
        (self.target / "config").write_bytes(b"new config")
        recovery = Transaction(self.target, self.run)
        recovery.restore()
        self.assertEqual((originals / "keep").read_bytes(), b"existing")
        self.assertEqual((self.run / "generated/mods/new").read_bytes(), b"generated")
        self.assertFalse((self.target / "config").exists())
        recovery.restore()  # Already restored is idempotent.

    def test_recovery_accepts_interruption_before_baseline_moves(self):
        path = self.target / "config"
        path.write_bytes(b"original")
        write(self.run / "transaction.json", [{"path": "config", "baseline": fingerprint(path)}])
        Transaction(self.target, self.run).restore()
        self.assertEqual(path.read_bytes(), b"original")

    def test_linked_writable_file_is_rejected_before_mutation(self):
        origin = self.target / "config"
        origin.write_bytes(b"immutable")
        stat_path = Path.stat
        def simulated_link(path, *args, **kwargs):
            info = stat_path(path, *args, **kwargs)
            if path == origin:
                return SimpleNamespace(st_nlink=2, st_mode=info.st_mode,
                                       st_file_attributes=getattr(info, "st_file_attributes", 0))
            return info
        with patch.object(Path, "stat", simulated_link), self.assertRaises(Blocked):
            Transaction(self.target, self.run).prepare(("config",))
        self.assertFalse((self.run / "transaction.json").exists())
        self.assertEqual(origin.read_bytes(), b"immutable")

    def test_selection_requires_exact_bytes_and_version(self):
        pkg = self.root / "payload"
        pkg.mkdir()
        write(pkg / "kiln.mod.json", {"id": "example", "version": "1.0.0"})
        config = {"packages": {"a": {"path": "payload", "fingerprint": fingerprint(pkg),
                                     "id": "example", "version": "1.0.0"}}}
        profile = {"packages": ["a"], "tests": [["example", "Fixture"]]}
        self.assertEqual(selection(config, self.root, profile), [(pkg, "kiln/mods/example")])
        write(pkg / "kiln.mod.json", {"id": "example", "version": "2.0.0"})
        with self.assertRaises(Blocked):
            selection(config, self.root, profile)

    def test_modified_baseline_stops_recovery(self):
        (self.target / "config").write_bytes(b"original")
        tx = Transaction(self.target, self.run)
        tx.prepare(("config",))
        (self.run / "baseline/config").write_bytes(b"unexpected modification")
        with self.assertRaises(Blocked):
            tx.restore()


if __name__ == "__main__":
    unittest.main()
