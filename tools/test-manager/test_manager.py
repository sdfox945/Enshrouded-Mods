"""Private Enshrouded test-pair manager. Server runs require explicit execution."""
import argparse
import ctypes as c
from ctypes import wintypes as w
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import socket
import stat
import subprocess
import sys
import time
import uuid
import zipfile

import storage_accounting as accounting


class Blocked(RuntimeError):
    pass


def require(value, message):
    if not value:
        raise Blocked(message)


def utc():
    return datetime.now(timezone.utc).isoformat()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    temp = path.with_name(path.name + ".tmp")
    with temp.open("w", encoding="utf-8") as file:
        json.dump(value, file, indent=2)
        file.write("\n")
        file.flush()
        os.fsync(file.fileno())
    temp.replace(path)


def sha(path):
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def scoped(root, value):
    require(isinstance(value, str) and value and
            not re.search(r'[\\:\x00]|(^|/)(?:\.{1,2}|)(/|$)', value), "Invalid relative input path")
    parts = PurePosixPath(value).parts
    require(parts and not PurePosixPath(value).is_absolute(), "Absolute input path rejected")
    path = root
    for part in parts:
        require(not part.endswith((".", " ")) and not re.search(r'[<>|?*"]', part), "Unsafe path component")
        path = path / part
        try:
            info = path.lstat()
        except FileNotFoundError:
            continue
        require(not (stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400),
                f"Filesystem reference rejected: {path}")
    return path


def fingerprint(path, independent=False):
    if not path.exists():
        return None
    if path.is_file():
        info = path.stat()
        require(not independent or info.st_nlink == 1, f"Linked writable input: {path}")
        return {"type": "file", "sha256": sha(path), "bytes": info.st_size}
    require(path.is_dir(), f"Unsupported file type: {path}")
    entries = []
    for child in sorted(path.iterdir(), key=lambda p: p.name.casefold()):
        scoped(path, child.name)
        entries.append([child.name, fingerprint(child, independent)])
    return {"type": "directory", "entries": entries}


class Lease:
    """A single OS byte lock for the pair, with an independent recovery marker."""

    def __init__(self, path):
        self.path = path

    def __enter__(self):
        self.operations = []
        self.file = self.path.open("a+b", buffering=0)
        try:
            if os.fstat(self.file.fileno()).st_size == 0:
                self.file.write(b"\0")
            self.file.seek(0)
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(self.file.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(self.file, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            self.file.close()
            raise Blocked("The shared testing pair is already leased or unavailable") from None
        return self

    def __exit__(self, *args):
        try:
            for op in self.operations:
                if not op.finished:
                    op.retain("interrupted", "Lease ended before explicit closeout")
        finally:
            self.file.close()

    def results(self, workspace, run, *, owner=None, operation=None, inputs=None):
        """Only a newly created result directory, never a recovery or an old run."""
        op = RunStorage(self, workspace, run, owner=owner, operation=operation, inputs=inputs)
        self.operations.append(op)
        return op


class Transaction:
    def __init__(self, root, run):
        self.root, self.run = root, run
        self.record = run / "transaction.json"
        self.prepared = self.restored = self.baseline_verified = False
        self.parked = set()

    def prepare(self, rels, *, before_move=None):
        require(not self.prepared and not self.record.exists(), "Transaction already exists")
        rows = [{"path": rel, "baseline": fingerprint(scoped(self.root, rel), independent=True)}
                for rel in rels]
        write(self.record, rows)
        if before_move is not None:
            before_move()
        for row in rows:
            orig = scoped(self.root, row["path"])
            saved = scoped(self.run / "baseline", row["path"])
            if row["baseline"] is not None:
                saved.parent.mkdir(parents=True, exist_ok=True)
                orig.rename(saved)
        self.prepared = True

    def restore(self, allowed=None):
        self.restored = self.baseline_verified = False
        if not self.record.exists():
            return
        rows = read(self.record)
        if allowed is not None:
            require([row["path"] for row in rows] == list(allowed), "Unexpected recovery file scope")
        for row in reversed(rows):
            orig = scoped(self.root, row["path"])
            saved = scoped(self.run / "baseline", row["path"])
            if saved.exists() or row["baseline"] is None:
                if orig.exists():
                    # Never recurse through or delete generated paths during restoration.
                    dest = scoped(self.run / "generated", row["path"])
                    require(not dest.exists(), f"Preserved output already exists: {dest}")
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    orig.rename(dest)
                    self.parked.add(row["path"])
                if saved.exists():
                    require(fingerprint(saved, independent=True) == row["baseline"],
                            f"Original baseline changed: {saved}")
                    saved.rename(orig)
            require(fingerprint(orig, independent=True) == row["baseline"],
                    f"Baseline restoration differs at {orig}")
        self.baseline_verified = True
        self.restored = self.prepared  # Reopened transactions are recovery-only.


GIB = 1024**3


def check_space(destination, estimate, *, installation=False, approved=False):
    """One preflight per substantial operation, on the destination volume."""
    if estimate < 2 * GIB and not installation:
        return
    free = shutil.disk_usage(destination).free
    remaining = free - estimate
    report = f"{estimate / GIB:.1f} GiB estimated, {remaining / GIB:.1f} GiB projected free"
    require(remaining > 0, "Insufficient space: " + report)
    require(remaining >= 100 * GIB or approved, "Explicit low-space approval required: " + report)
    if remaining < 150 * GIB:
        print("Low disk space: " + report, file=sys.stderr)
    elif remaining <= 250 * GIB:
        print("Prefer existing isolated inputs: " + report, file=sys.stderr)


def identity(path):
    info = path.lstat()
    require(not (stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400),
            f"Unexpected filesystem reference: {path}")
    return info.st_dev, info.st_ino


def independent(path):
    info = path.lstat()
    require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1, f"Shared or non-file output: {path}")
    return identity(path)


def clean_path(path):
    """Check every existing ancestor, including junctions above the run root."""
    require(path.is_absolute() and ".." not in path.parts, "Unsafe absolute path")
    return scoped(Path(path.anchor), path.relative_to(path.anchor).as_posix())


def _disposable_runtime(name):
    parts = name.split("/")
    return (len(parts) >= 3 and parts[0] == "kiln" and parts[1] in {
        "host", "dotnet", "services", "plugins", "locales", "sigdb", "regmap", "tools", "assets"
    }) or name in ("kiln/kiln-core.dll", "dinput8.dll")


def _checked_copy(path, digest, index=None):
    current = independent(clean_path(path))
    require(index is None or index == current, f"File replaced: {path.name}")
    before = path.stat()
    require(sha(path) == digest, f"Copy changed: {path.name}")
    return path, current, before.st_size, before.st_mtime_ns, digest


def _release_files(root, plan, summary, *, released=None, release_holds=None):
    # Release only verified leaves. Empty parents and unknown siblings are outside the plan.
    summary["physical_released"] = 0
    for target, index, size, modified, digest in dict.fromkeys(plan):
        try:
            require(target.is_relative_to(root), "Output outside operation")
            allocated = accounting.release_copy(clean_path(target), index, size, modified, digest)
            try:
                target.lstat()
            except FileNotFoundError:
                pass
            else:
                raise Blocked(f"Output still present: {target}")
            summary["physical_released"] += allocated
            summary["removed"] += 1
            summary["bytes"] += size
            if released is not None:
                released[target] = allocated
        except (OSError, Blocked) as error:
            summary["held"].append(str(error))
            if release_holds is not None:
                release_holds[target] = str(error)


class BuildStage:
    """Own one new scratch scope. Only copies made by this object can be released."""

    def __init__(self, parent, owner, operation, *, inputs=None):
        self.root = clean_path(parent) / ("stage-" + uuid.uuid4().hex)
        self.root.mkdir()
        self.owner = identity(self.root)
        self.finished = False
        self.copies = {}
        self.usage = accounting.Operation(owner, operation, [self.root], inputs=inputs)
        accounting.new_record(self.root / "storage-open.json", self.usage.data)

    def stage_copy(self, source, relative, digest):
        require(not self.finished and identity(clean_path(self.root)) == self.owner, "Inactive stage")
        require(not source.is_relative_to(self.root) and sha(clean_path(source)) == digest, "Input differs")
        dest = scoped(self.root, "copies/" + relative)
        dest.parent.mkdir(parents=True, exist_ok=True)
        with source.open("rb") as reader, dest.open("xb") as writer:
            shutil.copyfileobj(reader, writer)
        self.copies[dest] = source, digest, independent(dest)
        return dest

    def finish(self, evidence, *, passed):
        if self.finished:
            return
        self.finished = True
        summary = dict(removed=0, bytes=0, held=[], test_status="unverified")
        try:
            require(identity(clean_path(self.root)) == self.owner, "Replaced build stage")
            require(passed is True and evidence not in self.copies, "Keep failed or incomplete build")
            proof = read(clean_path(evidence))
            require(proof.get("verified") is True and not any(proof.get(k) for k in ("error", "failed", "errors"))
                    and proof.get("passed") is not False, "Build verification missing or failed")
            summary["test_status"] = "verified"
            self.usage.sample()
            plan = []
            ledger = []
            for dest, (source, digest, index) in self.copies.items():
                ledger.append(dict(path=str(dest.relative_to(self.root)), source=str(source), sha256=digest))
                try:
                    require(sha(clean_path(source)) == digest, "Missing or changed build input")
                    plan.append(_checked_copy(dest, digest, index))
                except (OSError, Blocked) as error:
                    summary["held"].append(str(error))
            accounting.new_record(self.root / "storage.json", ledger)
            _release_files(self.root, plan, summary)
        except Exception as error:
            summary["held"].append(str(error))
        return terminal(self, summary, "partial" if summary["held"] else "complete")


class BundleScratch:
    """A fresh packaging or installer rehearsal. No reopen or cleanup-by-path operation."""

    def __init__(self, workspace, parent, prefix):
        require(parent.is_relative_to(workspace / "KilnPrototypes") and prefix in ("run-", "pair-", "pack-"),
                "Unsupported bundle workspace")
        self.root = clean_path(parent) / (prefix + uuid.uuid4().hex)
        self.root.mkdir()
        self.owner = identity(self.root)
        self.finished = False
        self.usage = accounting.Operation(parent.name, self.root.name, [self.root])
        accounting.new_record(self.root / "storage-open.json", self.usage.data)

    def finish(self, evidence, *, stage=None, installed=None):
        """After verification, retain receipts, templates, sentinels, reports and all unknown files."""
        if self.finished:
            return
        self.finished = True
        summary = {"removed": 0, "bytes": 0, "held": [], "sources": []}
        try:
            require(identity(clean_path(self.root)) == self.owner, "Replaced root")
            self.usage.sample()
            proof = read(clean_path(evidence))
            require(proof and isinstance(proof, dict) and not any(proof.get(k) for k in ("error", "failed", "errors"))
                    and all(proof.get(k) is not False for k in ("passed", "verified", "restored", "complete"))
                    and (stage or installed), "Missing or unsuccessful packaging evidence")
            plan = []
            if stage:
                archive, digest = stage
                require(not archive.is_relative_to(self.root) and sha(clean_path(archive)) == digest,
                        "Permanent bundle unavailable")
                with zipfile.ZipFile(archive) as z:
                    for item in json.loads(z.read("kiln-runtime.json"))["files"]:
                        name = item["path"]
                        require(name in z.NameToInfo, "Missing archive member")
                        dest = scoped(self.root, f"stage/{item['component']}/{name}")
                        plan.append(_checked_copy(dest, item["sha256"]))
                duplicate = scoped(self.root, archive.name)
                if duplicate.exists():
                    plan.append(_checked_copy(duplicate, digest))
                summary["sources"].append([str(archive), digest])
            for side, (archive, exe) in (installed or {}).items():
                require(side in ("client", "server") and exe.name in ("enshrouded.exe", "enshrouded_server.exe"),
                        "Unexpected installer side or image")
                dest = scoped(self.root, side)
                receipt = read(scoped(dest, "kiln/.install.json"))
                digest = receipt["runtime"]["sha256"]
                require(receipt["side"] == side and not archive.is_relative_to(self.root)
                        and sha(clean_path(archive)) == digest, "Missing rollback bundle")
                with zipfile.ZipFile(archive) as z:
                    rows = json.loads(z.read("kiln-runtime.json"))["files"]
                    components = receipt["runtime"]["components"]
                    require(receipt["files"] == [r for r in rows if r["component"] in components],
                            "Unexpected installed content")
                    for item in receipt["files"]:
                        name = item["path"]
                        if not item["config"] and _disposable_runtime(name):
                            require(name in z.NameToInfo, "Missing installed member")
                            plan.append(_checked_copy(scoped(dest, name), item["sha256"]))
                require(not exe.is_relative_to(self.root) and sha(clean_path(exe)) == receipt["game"]["sha256"],
                        "Missing executable fixture")
                plan.append(_checked_copy(dest / exe.name, receipt["game"]["sha256"]))
                summary["sources"].extend([[str(archive), digest], [str(exe), receipt["game"]["sha256"]]])
            with (self.root / "storage.json").open("x", encoding="utf-8") as out:
                json.dump(summary["sources"], out)
            _release_files(self.root, plan, summary)
        except Exception as error:
            summary["held"].append(str(error))
        return terminal(self, summary, "partial" if summary["held"] else "complete")


def terminal(operation, summary, status):
    """Create a separate terminal receipt. Never rewrite a test verdict."""
    try:
        require(identity(clean_path(operation.root)) == operation.owner, "Replaced operation root")
        if summary["held"] and not summary["removed"] and status == "partial":
            status = "held"
        summary["status"] = status
        reason = "; ".join(summary["held"]) or "Verified registered copies released. Preserve evidence and unknown files."
        review = summary.get("review") or ("Owner review before any later retirement" if status != "complete"
                                           else "Normal retention review")
        summary["accounting"] = operation.usage.close(reason, review, recovered=summary.get("physical_released", 0))
        if "explain retention" in summary["accounting"]["indicators"]:
            summary["review_required"] = True
            print(f"Review retained outputs and record the continuing requirement: {operation.root}", file=sys.stderr)
        if summary["accounting"]["net_allocated"] is None and status == "complete":
            summary["status"] = "measurement incomplete"
        accounting.new_record(operation.root / "housekeeping.json", summary)
        if summary["status"] != "complete":
            print(f"Housekeeping {summary['status']}: {operation.root}", file=sys.stderr)
    except Exception as error:
        summary["status"] = "receipt incomplete"
        print(f"Housekeeping receipt unavailable: {operation.root}: {error}", file=sys.stderr)
    return summary


class RunStorage:
    """In-memory ownership for one new, leased run. No discovery or retroactive sweep."""

    def __init__(self, lease, workspace, run, *, owner=None, operation=None, inputs=None):
        self.lock, self.root = lease.file, clean_path(run)
        self.marker = scoped(workspace, "testing/leases/active.json")
        require(not lease.file.closed and Path(lease.file.name) == self.marker.with_name("pair.lock"),
                "Wrong testing lease")
        require(run.is_relative_to(workspace / "testing/results") and run != workspace / "testing/results",
                "Expected a fresh test result path")
        require(not self.marker.exists() or not read(self.marker)["active"], "Unresolved test lease")
        run.mkdir()
        self.owner = identity(run)
        self.groups = []
        self.transactions = set()
        self.receipts = {}
        self.holds = []
        self.finished = False
        self.lifecycle = None
        self.usage = accounting.Operation(owner or re.sub(r"-[a-f0-9]{8,}$", "", run.name),
                                          operation or run.name, [run], inputs=inputs)
        accounting.new_record(run / "storage-open.json", self.usage.data)

    def retain(self, status, reason, *, review="Owner review before any later retirement", test_status=None):
        if self.finished:
            return
        require(status in ("interrupted", "manual pending", "failed or incomplete", "kept comparison"),
                "Expected a retained-run status")
        self.finished = True
        summary = {"removed": 0, "bytes": 0, "physical_released": 0,
            "held": [*self.holds, reason], "registered_groups": len(self.groups),
            "review": review,
            "restored": all(tx.restored for tx in self.transactions) if self.transactions else None,
            "test_status": test_status or status}
        if self.lifecycle is not None:
            self.lifecycle.describe(summary, {})
        return terminal(self, summary, status)

    def _check_coverage(self):
        # Discover unregistered installer receipts for review only.
        known = {tx.run / "generated/kiln/.install.json" for tx in self.receipts}
        for directory, folders, files in os.walk(self.root, onerror=self._walk_error):
            current = Path(directory)
            folders[:] = [name for name in folders if name not in ("baseline", "world", "savegame", "characters")
                          and not (getattr((current / name).lstat(), "st_file_attributes", 0) & 0x400)]
            if ".install.json" in files and current.name == "kiln" and current.parent.name == "generated":
                if current / ".install.json" not in known:
                    self.holds.append(f"Unregistered installer scope: {current.relative_to(self.root)}")

    def _walk_error(self, error):
        self.holds.append(f"Unverified scope: {error}")

    def borrowed(self, tx):
        """Enroll a prepared transaction, including lanes with no copied packages."""
        require(not self.finished and not self.lock.closed and tx.prepared and not tx.restored and tx.run.is_relative_to(self.root)
                and not self.root.is_relative_to(tx.root) and not tx.root.is_relative_to(self.root),
                "Unowned or completed transaction")
        self.transactions.add(tx)
        self.usage.borrowed.add(tx.run / "baseline")

    def _record(self, tx, dest, source, hashes, *, bundle=None, tools=False, package=None):
        self.borrowed(tx)
        # Capture the actual staged file identity before starting the test.
        files = {}
        for name, digest in hashes.items():
            path = scoped(dest, name)
            files[name] = (digest, independent(path))
        require(files, "No eligible registered leaves")
        base = tx.run / ("kiln-data/cooktools" if tools else "generated")
        journal = clean_path(self.root / "storage-groups.jsonl")
        if self.groups:
            require(independent(journal) == self.journal_id, "Changed registration journal")
        with journal.open("a" if self.groups else "x", encoding="utf-8") as stream:
            self.journal_id = independent(journal)
            stream.write(json.dumps({"group": len(self.groups)+1, "under": str(base.relative_to(self.root)),
                "source": str(source), "files": len(files), "bundle": bundle, "package": package,
                "registered": utc()}) + "\n")
        self.groups.append((tx, base, clean_path(source), files, bundle, tools, package))

    def installed(self, tx, archive, *, game=None):
        """Call just after the pinned installer, before launch or other writes."""
        try:
            receipt_file = scoped(tx.root, "kiln/.install.json")
            receipt = read(receipt_file)
            self.receipts[tx] = sha(receipt_file)
            bundle = receipt["runtime"]["sha256"]
            hashes = {e["path"]: e["sha256"] for e in receipt["files"]
                      if e.get("config") is False and _disposable_runtime(e["path"])}
            self._record(tx, tx.root, archive, hashes, bundle=bundle)
            if game:
                source, qualified = game
                files = {n: h for n, h in qualified.items() if re.fullmatch(
                    r"enshrouded(?:_server)?\.(?:exe|kfc|kfc_resources)|enshrouded_(?:016|054)\.dat|nvngx_dlss\.dll|libxess\.dll", n)}
                if files:
                    self._record(tx, tx.root, source, files)
        except (OSError, Blocked, KeyError, TypeError, ValueError) as error:
            self.holds.append(str(error))
            print(f"Retaining unconfirmed test inputs: {error}", file=sys.stderr)

    def copied(self, tx, source, destination, pin, *, tools=False):
        """Capture only exact package and tool inputs. Keep any additional state."""
        def entries(rel, item):
            if item["type"] == "file":
                yield rel, item["sha256"]
            else:
                for child, entry in item["entries"]:
                    yield from entries(rel + "/" + child if rel else child, entry)
        try:
            if tools:
                require(destination == tx.run / "kiln-data/cooktools", "Not the local tool copy")
                self._record(tx, destination, source, dict(entries("", pin)), tools=True)
            else:
                rel = destination.relative_to(tx.root).as_posix()
                require(rel.startswith(("kiln/mods/", "kiln/native/")), "Not a deployment")
                self._record(tx, tx.root, source, dict(entries(rel, pin)), package=rel)
        except (OSError, Blocked, KeyError, TypeError, ValueError) as error:
            self.holds.append(str(error))
            print(f"Retaining unconfirmed deployment: {error}", file=sys.stderr)

    def _verified(self, group, retained, verified_members):
        tx, base, source, files, bundle, tools, package = group
        require(tx.restored, "Restoration has not been verified")
        require(base.is_relative_to(self.root), "Output outside owned run")
        clean_path(base)
        clean_path(source)
        require(not source.is_relative_to(self.root), "Recovery source inside run")
        if bundle:
            with zipfile.ZipFile(retained.open(source, bundle)) as z:
                manifest = read(scoped(base, "kiln/.install.json"))
                require(manifest["runtime"]["sha256"] == bundle, "Installation receipt changed")
                members = {r["path"]: r["sha256"] for r in json.loads(z.read("kiln-runtime.json"))["files"]}
                for name, (digest, _) in files.items():
                    require(name in z.NameToInfo and members.get(name) == digest, "Unmatched archive entry")
                    key = source, name, digest
                    if key not in verified_members:
                        with z.open(name) as member:
                            require(hashlib.file_digest(member, "sha256").hexdigest() == digest,
                                    f"Runtime recovery member differs: {name}")
                        verified_members.add(key)
        checked = []
        for name, (digest, index) in files.items():
            target = scoped(base, name)
            require(tools or any(name == n or name.startswith(n + "/") for n in tx.parked)
                    or (name in ("enshrouded_016.dat", "enshrouded_054.dat")
                        and name in read(tx.run / "payload-intent.json")), "Unverified parking")
            checked.append(_checked_copy(target, digest, index))
            if not bundle:
                original = source / name
                if package:
                    original = source / Path(name).relative_to(package)
                clean_path(original)
                require(not original.is_relative_to(self.root), f"Recovery source inside run: {name}")
                retained.open(original, digest)
        return checked

    def finish(self, evidence, *, passed):
        """Invoke after the final verdict and baseline checks, still inside the same lease."""
        if self.finished:
            return
        if passed is not True:
            return self.retain("failed or incomplete", "Whole-operation success was not established")
        self.finished = True
        released = {}
        release_holds = {}
        retained = accounting.RetainedInputs()
        verified_members = set()
        summary = {"removed": 0, "bytes": 0, "held": self.holds, "inputs": [],
                   "registered_groups": len(self.groups), "test_status": "unverified", "restored": None}
        try:
            require(not self.lock.closed and not read(clean_path(self.marker))["active"], "Lease or recovery pending")
            require(identity(clean_path(self.root)) == self.owner, "Replaced run root")
            require(not (self.root / "housekeeping.json").exists(), "Unexpected terminal receipt")
            require(evidence.parent == self.root and evidence.name in ("suite.json", "result.json"),
                    "Missing final evidence")
            verdict = read(clean_path(evidence))
            require(isinstance(verdict, dict) and verdict, "Empty final evidence")
            self.usage.sample()
            results = [verdict, *(v for v in verdict.values() if isinstance(v, dict))]
            require(any(result.get(k) is True for result in results for k in
                        ("restored", "baseline_restored", "baseline_verified", "overlay_restored", "passed")),
                    "Missing positive completion evidence")
            summary["restored"] = all(t.restored for t in self.transactions) if self.transactions else None
            for result in results:
                require(not any(result.get(k) for k in ("error", "errors", "failed", "registration_findings", "severe"))
                        and all(result.get(k) is not False for k in
                                ("passed", "complete", "functional", "restored", "baseline_verified", "baseline_restored", "overlay_restored"))
                        and result.get("manual_review") in (None, True, "passed", "accepted", "approved")
                        and result.get("exit") in (None, 0)
                        and (result.get("startup") is not False or result.get("cooks"))
                        and all(c.get("exit") == 0 for c in result.get("cooks", []))
                        and not any(t.get("exit") != 0 or t.get("failed") or t.get("skipped") or not t.get("passed")
                                    for t in result.get("tests", [])), "Unresolved test evidence")
            summary["test_status"] = "passed"
            require(all(t.restored for t in self.transactions), "Incomplete restoration")
            self._check_coverage()
            for tx, digest in self.receipts.items():
                require(tx.restored and "kiln" in tx.parked
                        and sha(clean_path(tx.run / "generated/kiln/.install.json")) == digest,
                        "Missing or changed runtime receipt")
            plan = []
            for group in self.groups:
                tx, base, source, files, bundle, _, package = group
                try:
                    plan.extend(self._verified(group, retained, verified_members))
                    item = {"under": base.relative_to(self.root).as_posix(),
                            "from": str(source), "environment": str(tx.root)}
                    if package:
                        item["deployment"] = package
                    if bundle:
                        item["bundle_sha256"] = bundle  # Per-member hashes remain in .install.json.
                    else:
                        item["files"] = {k: v[0] for k, v in files.items()}
                    summary["inputs"].append(item)
                except (OSError, Blocked, ValueError, KeyError, zipfile.BadZipFile) as error:
                    summary["held"].append(str(error))
            ledger = self.root / "storage.json"
            # A separate, create-only receipt protects the original result even on I/O failure.
            with ledger.open("x", encoding="utf-8") as out:
                json.dump(summary["inputs"], out, indent=2)
                out.flush()
                os.fsync(out.fileno())
            if self.lifecycle is not None:
                plan.extend(self.lifecycle.plan(summary, retained))
                plan = self.lifecycle.filter_plan(plan)
            _release_files(self.root, plan, summary, released=released,
                           release_holds=release_holds if self.lifecycle is not None else None)
            del summary["inputs"]
        except Exception as error:
            summary["held"].append(str(error))
        finally:
            retained.close()
        if self.lifecycle is not None:
            self.lifecycle.describe(summary, released, release_holds)
        return terminal(self, summary, "partial" if summary["held"] else "complete")


def processes_stopped(paths):
    require(os.name == "nt", "Runtime qualification currently supports Windows")
    names = sorted({path.stem for path in paths})
    require(all(re.fullmatch(r"[A-Za-z0-9_.-]+", name) for name in names), "Unsafe process image name")
    named = ",".join("'" + name + "'" for name in names)
    command = f"$p=@(Get-Process -Name {named} -ErrorAction SilentlyContinue|Select-Object Id,Path); ConvertTo-Json -InputObject $p -Compress"
    system_ps = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    result = subprocess.run([str(system_ps), "-NoProfile", "-NonInteractive", "-Command", command],
                            capture_output=True, text=True, timeout=15, check=True)
    for item in json.loads(result.stdout):
        require(item["Path"] and Path(item["Path"]).resolve() not in paths,
                f"Cannot safely reserve a target image while PID {item['Id']} is active")


class IOCounts(c.Structure):
    _fields_ = [(name, c.c_ulonglong) for name in ("read", "write", "other", "read_bytes", "write_bytes", "other_bytes")]


class BasicLimits(c.Structure):
    _fields_ = [("process_time", c.c_longlong), ("job_time", c.c_longlong), ("flags", w.DWORD),
                ("min_ws", c.c_size_t), ("max_ws", c.c_size_t), ("active", w.DWORD),
                ("affinity", c.c_size_t), ("priority", w.DWORD), ("scheduling", w.DWORD)]


class JobLimits(c.Structure):
    _fields_ = [("basic", BasicLimits), ("io", IOCounts), ("process_memory", c.c_size_t),
                ("job_memory", c.c_size_t), ("peak_process", c.c_size_t), ("peak_job", c.c_size_t)]


class OwnedJob:
    """The handle closes on interruption and Windows terminates only job members."""

    def __enter__(self):
        k = self.api = c.WinDLL("kernel32", use_last_error=True)
        k.CreateJobObjectW.restype = w.HANDLE
        k.SetInformationJobObject.argtypes = [w.HANDLE, c.c_int, c.c_void_p, w.DWORD]
        k.AssignProcessToJobObject.argtypes = [w.HANDLE, w.HANDLE]
        k.CloseHandle.argtypes = [w.HANDLE]
        k.GetProcessTimes.argtypes = [w.HANDLE] + [c.POINTER(w.FILETIME)] * 4
        self.handle = k.CreateJobObjectW(None, None)
        require(self.handle, "Cannot create owned Windows Job")
        limits = JobLimits()
        limits.basic.flags = 0x2000  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if not k.SetInformationJobObject(self.handle, 9, c.byref(limits), c.sizeof(limits)):
            k.CloseHandle(self.handle)
            raise Blocked("Cannot set job process ownership")
        return self

    def start(self, argv, cwd, env, stdout, stderr):
        proc = subprocess.Popen([str(a) for a in argv], cwd=cwd, env=env, stdout=stdout, stderr=stderr,
                                stdin=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
        times = [w.FILETIME() for _ in range(4)]
        if not self.api.AssignProcessToJobObject(self.handle, int(proc._handle)) or not self.api.GetProcessTimes(
                int(proc._handle), *(c.byref(t) for t in times)):
            proc.kill()
            proc.wait(timeout=10)
            raise Blocked("Could not enroll and identify the process in the test job")
        created = times[0].dwLowDateTime | times[0].dwHighDateTime << 32
        return proc, {"pid": proc.pid, "creation_filetime": created, "image": str(argv[0])}

    def __exit__(self, *args):
        self.api.CloseHandle(self.handle)


SERVER_STATE = ("enshrouded_server.json", "appcache", "config", "logs", "mods", "shroudforge",
                ".kiln-eml.lock", "kiln/config", "kiln/data", "kiln/logs", "kiln/state",
                "kiln/control", "kiln/mods", "kiln/native")
COOK_STATE = ("kiln/data", "kiln/state")


def verify_files(root, rows):
    for name, expected in rows.items():
        p = scoped(root, name)
        require(p.is_file() and sha(p) == expected, f"Pinned input differs: {p}")


def manifest_for(path):
    if path.is_dir():
        filename = "native.json" if (path / "native.json").is_file() else "kiln.mod.json"
        return read(scoped(path, filename))
    require(path.suffix.lower() == ".kiln", f"Expected an installable Kiln package: {path}")
    with zipfile.ZipFile(path) as archive:
        for entry in archive.infolist():
            clean = entry.filename.rstrip("/")
            require(clean and not PurePosixPath(clean).is_absolute() and
                    not re.search(r'[\\:]|(^|/)\.\.?(/|$)|//', clean) and
                    not stat.S_ISLNK(entry.external_attr >> 16), f"Unsafe archive member: {path}")
        require(archive.getinfo("kiln.mod.json").file_size <= 1024**2, "Oversized Kiln manifest")
        return json.loads(archive.read("kiln.mod.json"))


def selection(config, workspace, profile):
    names = profile.get("packages", [])
    require(isinstance(names, list) and len(names) == len(set(names)), "Duplicate or invalid package list")
    out = []
    targets = set()
    mod_ids = set()
    for name in names:
        row = config["packages"][name]
        source = scoped(workspace, row["path"])
        require(source.exists() and fingerprint(source) == row["fingerprint"], f"Package differs: {source}")
        m = manifest_for(source)
        require(m.get("id") == row["id"] and str(m.get("version")) == row["version"], f"Wrong manifest: {source}")
        require(re.fullmatch(r"[a-zA-Z0-9_-]+", row["id"]), "Invalid package id")
        native = source.is_dir() and (source / "native.json").is_file()
        folder = "native" if native else "mods"
        target = row["id"] if source.is_dir() else source.name
        require((folder, target.casefold()) not in targets and row["id"].casefold() not in mod_ids,
                "Duplicate target mod")
        mod_ids.add(row["id"].casefold())
        targets.add((folder, target.casefold()))
        out.append((source, f"kiln/{folder}/{target}"))
    for mod, test in profile.get("tests", []):
        require(mod in mod_ids and (not test or re.fullmatch(r"[A-Za-z0-9_]+", test)), "Invalid fixture selector")
    return out


def copy(source, dest):
    dest.parent.mkdir(parents=True, exist_ok=True)
    if source.is_dir():
        shutil.copytree(source, dest)
    else:
        shutil.copy2(source, dest)


def cli_tests(job, cli, profile, root, run, env):
    results = []
    for index, (mod, test) in enumerate(profile.get("tests", []), 1):
        out = run / f"{index:02}-{mod}-{test or 'all'}.json"
        with out.open("wb") as stdout, out.with_suffix(".stderr").open("wb") as stderr:
            args = [cli, "test", mod] + ([test] if test else []) + ["--server", root, "--timeout", "48", "--json"]
            proc, identity = job.start(args, root, env, stdout, stderr)
            write(out.with_suffix(".process.json"), identity)
            code = proc.wait(timeout=65)
        item = read(out)
        results.append({"mod": mod, "test": test, "exit": code, "passed": item.get("passed"),
                        "failed": item.get("failed"), "skipped": item.get("skipped")})
    return results


def environment(workspace, config, name):
    row = config[name]
    root = scoped(workspace, row["root"])
    require(root.is_dir() and not root.is_relative_to(workspace / "Enshrouded-Mods"), "Unapproved installation location")
    exe = scoped(root, row["exe"])
    require(exe.is_file(), "Game executable missing")
    return row, root, exe


def assert_targets_idle(workspace, config):
    images = {environment(workspace, config, name)[2] for name in ("client", "server")}
    if "cook" in config:
        images.add(environment(workspace, config, "cook")[2])
    processes_stopped(images)


def assert_port_free(port):
    require(type(port) is int and 1024 <= port <= 65535, "Invalid loopback test port")
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
        if hasattr(socket, "SO_EXCLUSIVEADDRUSE"):
            probe.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        probe.bind(("127.0.0.1", port))


def isolated_env(run):
    env = {**os.environ}
    for key, folder in {"LOCALAPPDATA": "local", "APPDATA": "roaming", "TEMP": "temp",
                        "TMP": "temp", "KILN_DATA_DIR": "kiln-data"}.items():
        path = run / folder
        path.mkdir(exist_ok=True)
        env[key] = str(path)
    # Never inherit a caller's alternate profile or Steam routing overrides.
    for key in list(env):
        if key != "KILN_DATA_DIR" and (key.upper().startswith(("KILN_", "STEAM_"))
                                      or key.upper() in {"STEAMAPPID", "STEAMGAMEID"}):
            env.pop(key)
    return env


def run_server(workspace, config, profile, root, exe, run, result_root, *, storage=None):
    chosen = selection(config, workspace, profile)
    cli = scoped(workspace, config["cli"]["path"])
    require(sha(cli) == config["cli"]["sha256"], "Fixture CLI differs from its pin")
    env = isolated_env(run)
    env["KILN_SERVER"] = str(root)
    require(profile.get("world", "fresh") in {"fresh", "inherit"}, "Unsupported world selection")
    world = run / "world"
    if profile.get("world") == "inherit":
        previous = scoped(result_root, profile["world_from"])
        source = scoped(previous, "world")
        require(source.is_dir() and any(source.glob("*.ksd")), "Saved world fixture is missing")
        fingerprint(source, independent=True)
        copy(source, world)
    else:
        world.mkdir()
    settings = {
        "name": "Kelaren isolated QA", "ip": "127.0.0.1", "queryPort": config["port"], "slotCount": 2,
        "saveDirectory": str(world), "logDirectory": str(run / "game-logs"), "gameSettingsPreset": "Default",
        "tags": [], "enableVoiceChat": False, "enableTextChat": False,
        "userGroups": [{"name": "Local QA", "password": uuid.uuid4().hex, "canKickBan": True,
                       "canAccessInventories": True, "canEditBase": True, "canExtendBase": True, "reservedSlots": 0}],
        "bannedAccounts": [],
    }
    assert_port_free(config["port"])
    assert_targets_idle(workspace, config)
    tx = Transaction(root, run)
    output = {"startup": False, "tests": [], "baseline_restored": False, "runtime": profile["runtime"]}
    proc = None
    try:
        tx.prepare(SERVER_STATE)
        if storage:
            storage.borrowed(tx)
        write(root / "enshrouded_server.json", settings)
        admin = run / "baseline/kiln/mods/kiln-admin"
        if admin.is_dir():
            copy(admin, root / "kiln/mods/kiln-admin")
        for key, (source, destination) in zip(profile.get("packages", []), chosen, strict=True):
            deployed = scoped(root, destination)
            copy(source, deployed)
            if storage:
                storage.copied(tx, source, deployed, config["packages"][key]["fingerprint"])
        for name, value in profile.get("configs", {}).items():
            require(re.fullmatch(r"[a-z0-9-]+", name), "Unsafe config fixture name")
            directory = scoped(root, "kiln/config")
            directory.mkdir(exist_ok=True)
            write(scoped(directory, name + ".json"), value)
        log = root / "kiln/logs/kiln.log"
        with OwnedJob() as job, (run / "server.stdout.log").open("wb") as out, (run / "server.stderr.log").open("wb") as err:
            proc, identity = job.start([exe], root, env, out, err)
            write(run / "server-process.json", identity)
            deadline = time.monotonic() + 55
            while time.monotonic() < deadline and proc.poll() is None:
                if log.exists() and "lifecycle: server started" in log.read_text(encoding="utf-8", errors="replace"):
                    output["startup"] = True
                    break
                time.sleep(0.3)
            require(output["startup"], f"Server did not reach ready state (exit={proc.poll()})")
            output["tests"] = cli_tests(job, cli, profile, root, run, env)
            content = log.read_text(encoding="utf-8", errors="replace")
            output["loaded"] = re.findall(r"\bmod ([a-z0-9-]+) \S+ loaded in", content)
            output["native_loaded"] = re.findall(r"\bnative mod ([a-z0-9-]+) \S+ loaded", content)
            output["registration_findings"] = [line for line in content.splitlines()
                                                if re.search(r"no memory near|not in the item registry|not registered in the server world", line)]
        proc.wait(timeout=12)
    except Exception as error:
        output["error"] = str(error)
        if proc is not None:
            proc.wait(timeout=12)  # Owned Job has closed before restoration.
    finally:
        assert_targets_idle(workspace, config)
        tx.restore(SERVER_STATE)
        output["baseline_restored"] = tx.restored
        write(run / "summary.json", output)
    return output


def run_cook(workspace, config, profile, root, run, *, storage=None):
    require(config["cook"].get("cook_allowed") is True, "Cook-only target has not been approved")
    chosen = selection(config, workspace, profile)
    cli = scoped(workspace, config["cli"]["path"])
    require(sha(cli) == config["cli"]["sha256"], "Cook CLI differs from its pin")
    tools = scoped(workspace, config["cook_tools"])
    python = scoped(workspace, config["cook_python"])
    require(tools.is_dir() and python.is_file(), "Pinned local cook tools are unavailable")
    require(fingerprint(tools, independent=True) == config["cook_tools_fingerprint"]
            and sha(python) == config["cook_python_sha256"], "Local cook-tool pins differ")
    env = isolated_env(run)
    env["PATH"] = str(python.parent) + os.pathsep + env["PATH"]
    copy(tools, run / "kiln-data/cooktools")
    tx = Transaction(root, run)
    output = {"startup": False, "baseline_restored": False, "cooks": []}
    try:
        assert_targets_idle(workspace, config)
        tx.prepare(COOK_STATE)
        if storage:
            storage.borrowed(tx)
            storage.copied(tx, tools, run / "kiln-data/cooktools", config["cook_tools_fingerprint"], tools=True)
        with OwnedJob() as job:
            for package, _ in chosen:
                require(package.is_file(), "Cook requires an installable package")
                for stage, flag in (("cook", "--force"), ("check", "--check")):
                    logfile = run / (package.stem + "-" + stage + ".json")
                    with logfile.open("wb") as out, logfile.with_suffix(".stderr").open("wb") as err:
                        proc, identity = job.start([cli, "cook", package, "--game", root, flag, "--json"],
                                                   run, env, out, err)
                        write(logfile.with_suffix(".process.json"), identity)
                        code = proc.wait(timeout=150)
                    output["cooks"].append({"package": package.name, "stage": stage, "exit": code})
                    require(code == 0, f"{stage} failed for {package.name}, see {logfile.name}")
    except Exception as error:
        output["error"] = str(error)
    finally:
        assert_targets_idle(workspace, config)
        tx.restore(COOK_STATE)
        output["baseline_restored"] = tx.restored
        write(run / "summary.json", output)
    return output


def passed(result, profile):
    if result.get("error") or not result.get("baseline_restored"):
        return False
    if profile["mode"] == "cook":
        cooks = result.get("cooks", [])
        return bool(cooks) and len(cooks) == 2 * len(profile["packages"]) and all(c["exit"] == 0 for c in cooks)
    return (result.get("startup") and not result["registration_findings"]
            and len(result["tests"]) == len(profile.get("tests", []))
            and all(t["exit"] == 0 and t["failed"] == 0 and t["passed"] for t in result["tests"])
            and set(profile.get("expected_loaded", [])) <= set(result["loaded"])
            and set(profile.get("expected_native", [])) <= set(result["native_loaded"]))


def _pinned_bytes(pin):
    if pin["type"] == "file":
        return pin["bytes"]
    return sum(_pinned_bytes(child) for _, child in pin["entries"])


def suite(workspace, config, testing, names, profiles, marker, *, lease=None, keep=False, space_approved=False):
    server, root, exe = environment(workspace, config, "server")
    require(server["runtime_qualified"], "Server deployment is not authorized in configuration")
    require(root.stat().st_dev == testing.stat().st_dev, "Recovery must be on the same volume")
    assert_targets_idle(workspace, config)
    estimate = 0
    for name in names:
        profile = profiles[name]
        require(profile["mode"] in {"server", "cook"}, f"Profile needs separate client qualification: {name}")
        target, target_root, _ = environment(workspace, config, "cook") if profile["mode"] == "cook" else (server, root, exe)
        require(profile["runtime"] == target["runtime"] and target_root.stat().st_dev == testing.stat().st_dev,
                f"Runtime pin or volume differs: {name}")
        if profile["mode"] == "cook":
            estimate += _pinned_bytes(config["cook_tools_fingerprint"])
        estimate += sum(_pinned_bytes(config["packages"][key]["fingerprint"])
                        for key in profile.get("packages", []))
    check_space(testing, estimate, approved=space_approved)
    verify_files(root, server["immutable"])
    results_root = testing / "results"
    batch = results_root / (datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    storage = lease.results(workspace, batch, owner="shared testing", operation=",".join(names),
                            inputs={n: profiles[n]["runtime"] for n in names}) if lease else None
    if not storage:
        batch.mkdir()
    records = {}
    write(marker, {"active": True, "run": str(batch), "owner_pid": os.getpid(), "owner": os.environ.get("USERNAME"),
                   "profiles": names, "acquired": utc(), "server": str(root),
                   "client": str(environment(workspace, config, "client")[1]),
                   "game": server["build"], "kiln": server["runtime"], "lane": None})
    for name in names:
        profile = profiles[name]
        cooking = profile["mode"] == "cook"
        target, target_root, _ = environment(workspace, config, "cook") if cooking else (server, root, exe)
        require(profile["mode"] in {"server", "cook"} and profile["runtime"] == target["runtime"],
                f"Profile needs a separate runtime or client qualification: {name}")
        require(target_root.stat().st_dev == testing.stat().st_dev, "Recovery must be on the same volume")
        if cooking:
            verify_files(target_root, target["immutable"])
        run = scoped(batch, name)
        run.mkdir()
        state = read(marker)
        write(marker, {**state, "lane": name, "target": "cook" if cooking else "server", "lane_root": str(target_root)})
        write(run / "inputs.json", {"profile": profile, "build": target["build"], "runtime": target["runtime"],
                                     "bundle_sha256": target["bundle_sha256"],
                                     "packages": {key: config["packages"][key] for key in profile.get("packages", [])}})
        if cooking:
            records[name] = run_cook(workspace, config, profile, target_root, run, storage=storage)
            verify_files(target_root, target["immutable"])
        else:
            records[name] = run_server(workspace, config, profile, root, exe, run, batch, storage=storage)
    verify_files(root, server["immutable"])
    write(batch / "suite.json", records)
    write(marker, {**read(marker), "active": False, "closed": utc()})
    success = all(passed(records[n], profiles[n]) for n in names)
    closeout = None
    if storage:
        if keep:
            closeout = storage.retain("kept comparison" if success else "failed or incomplete",
                                      "Explicit --keep-generated", test_status="passed" if success else None)
        else:
            closeout = storage.finish(batch / "suite.json", passed=success)
    print(json.dumps({"run": str(batch), "results": records,
                      "housekeeping": closeout["status"] if closeout else "unavailable"}, indent=2))
    return not success


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, required=True)
    parser.add_argument("--execute", action="store_true")
    parser.add_argument("--keep-generated", action="store_true", help="Retain all comparison and diagnostic inputs")
    parser.add_argument("--space-approved", action="store_true", help="Author approved this low-space operation")
    parser.add_argument("command", choices=["inspect", "plan", "run", "recover"])
    parser.add_argument("profiles", nargs="*")
    args = parser.parse_args()
    path = args.config.resolve(strict=True)
    testing = path.parent.parent
    workspace = testing.parent
    require(path == scoped(workspace, "testing/config/environment.json"), "Use the private pair configuration")
    config = read(path)
    profiles = read(scoped(testing, "profiles/profiles.json"))
    lease_dir = scoped(testing, "leases")
    marker = scoped(lease_dir, "active.json")
    if args.command == "inspect":
        for name in ("client", "server", "cook"):
            if name in config:
                target, root, exe = environment(workspace, config, name)
                print(json.dumps({"role": name, "root": str(root), "exe_sha256": sha(exe),
                                  "build": target["build"], "runtime": target["runtime"],
                                  "runtime_qualified": target["runtime_qualified"]}))
        if marker.exists():
            print(marker.read_text(encoding="utf-8"))
        return 0
    if args.command == "plan" or (args.command == "run" and not args.execute):
        for name in args.profiles or profiles:
            profile = profiles[name]
            chosen = selection(config, workspace, profile)
            print(json.dumps({"profile": name, "mode": profile["mode"], "runtime": profile["runtime"],
                              "inputs": [(str(p), d) for p, d in chosen], "fixtures": profile.get("tests", []),
                              "gate": profile.get("gate"), "writes": False}))
        return 0
    require(args.execute, "Recovery requires --execute")
    with Lease(scoped(lease_dir, "pair.lock")) as lease:
        state = read(marker) if marker.exists() else {}
        if args.command == "recover":
            require(state.get("active"), "There is no interrupted run to restore")
            require(not state.get("lifecycle"), "Use lifecycle.recover_roles with the original role pins")
            assert_targets_idle(workspace, config)
            role = state.get("target", "server")
            require(role in {"server", "cook"}, "Unexpected recovery target")
            target, root, _ = environment(workspace, config, role)
            require(str(root) == state.get("lane_root", state["server"]), "Adopted target differs from interrupted run")
            results = scoped(testing, "results")
            saved = Path(state["run"]).resolve(strict=True)
            require(saved.parent == results and saved == scoped(results, saved.name), "Unexpected recovery root")
            if state.get("lane"):
                Transaction(root, scoped(saved, state["lane"])).restore(
                    COOK_STATE if role == "cook" else SERVER_STATE)
            verify_files(root, target["immutable"])
            write(marker, {**state, "active": False, "recovered": utc()})
            if (saved / "storage-open.json").is_file():
                accounting.new_record(saved / ("restoration-" + uuid.uuid4().hex + ".json"),
                    {"restored": True, "time": utc(), "status": "recovered, evidence held",
                     "review": "Inspect original verdict and surviving inputs before any retirement."})
            print("Scoped baseline restored and verified")
            return 0
        require(not state.get("active"), "An interrupted run needs explicit recovery")
        require(bool(args.profiles) and len(args.profiles) == len(set(args.profiles)), "Provide unique explicit profiles")
        return int(suite(workspace, config, testing, args.profiles, profiles, marker,
                         lease=lease, keep=args.keep_generated, space_approved=args.space_approved))


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (Blocked, OSError, KeyError, ValueError, subprocess.SubprocessError) as error:
        print(f"Blocked: {error}", file=sys.stderr)
        raise SystemExit(1)
