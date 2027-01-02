"""Outer operation coordination for the shared test manager. Python 3.11+."""

import argparse
from collections import defaultdict
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import uuid
import zipfile

import storage_accounting as accounting
import test_manager as manager
from generated_outputs import GeneratedOutputs

API_VERSION = 1
FEATURES = frozenset({"generated-output-v1"})
STATE = "lifecycle.json"
RECIPE = "housekeeping.json"
KINDS = {"shared", "incremental", "deliverable", "diagnostic", "historical", "manual"}


def _path(path):
    return manager.clean_path(Path(path).absolute())


def _atomic_record(path, data):
    temp = path.with_name(path.name + "-" + uuid.uuid4().hex + ".tmp")
    accounting.new_record(temp, data)
    temp.replace(path)


def _label(value):
    manager.require(re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9_-]{0,79}", value), f"Invalid label: {value}")
    return value


def _pin(value):
    manager.require(re.fullmatch("[0-9a-f]{64}", value), "Expected a lowercase SHA-256 digest")
    return value


def _root(parent):
    parent = _path(parent)
    manager.require(parent.is_dir(), f"Operation parent does not exist: {parent}")
    _outside_job(parent)
    return parent / ("job-" + uuid.uuid4().hex)


def _outside_job(path):
    for ancestor in (path, *path.parents):
        if re.fullmatch(r"job-[0-9a-f]{32}", ancestor.name, re.IGNORECASE):
            manager.require(not (ancestor / STATE).exists(),
                            "Use a group in the outer operation and a recovery source outside lifecycle jobs")


class Lifecycle:
    """Use operation(), paired_operation(), or continue_operation() to obtain a session."""

    def __init__(self, root, lock, state, usage, *, storage=None, guard=None):
        self.root, self.owner, self.lock = root, tuple(state["root_identity"]), lock
        self.state, self.usage, self.storage, self.guard = state, usage, storage, guard
        self.transactions = {}
        self.receipt = None
        self.generated = GeneratedOutputs(root, state, self._protected)
        if storage is not None:
            storage.lifecycle = self

    @property
    def operation_id(self):
        return self.usage.data["id"]

    def _check(self):
        manager.require(not self.lock.file.closed and manager.identity(_path(self.root)) == self.owner,
                        "Operation lock or root is no longer valid")
        manager.require(manager.read(manager.scoped(self.root, STATE)) == self.state, "Operation state changed")
        manager.require(self.state["id"] == self.operation_id, "Operation identity differs from receipt")

    def _save(self):
        _atomic_record(manager.scoped(self.root, STATE), self.state)

    def _save_failure(self):
        try:
            self._save()
        except (OSError, manager.Blocked) as error:
            print(f"Could not persist failure state for {self.root}: {error}", file=sys.stderr)

    def _active(self):
        self._check()
        manager.require(self.state["phase"] == "active" and not (self.root / RECIPE).exists(),
                        "Operation closeout has already started")

    def phase(self, step):
        """Record the step named in failure and interruption evidence."""
        self._active()
        manager.require(step in ("preparation", "execution", "verification"), "Invalid operation step")
        self.state["step"] = step
        self._save()

    def sample(self):
        self._active()
        point = self.usage.sample()
        self.state["sampled_peak"] = self.usage.data["observed_peak"]
        self._save()
        return point

    def outcome(self, *, executed, verified, reason=None):
        self._active()
        manager.require(type(executed) is bool and type(verified) is bool and (executed or not verified),
                        "Verification requires successful execution")
        manager.require(verified or reason, "Explain unsuccessful verification")
        manager.require(self.state["outcome"] is None, "The operation already recorded its outer outcome")
        self.state["outcome"] = dict(executed=executed, verified=verified, reason=reason)
        self._save()

    def hold(self, reason, *, review):
        self._active()
        manager.require(reason and review, "A hold needs a reason and a review condition")
        self.state["manual"] = dict(reason=reason, review=review)
        self._save()

    def protect(self, path, *, kind, reason, review=None):
        self._active()
        manager.require(kind in KINDS and reason, "Use a known retained resource kind and provide a reason")
        self.state["protected"].append(dict(path=str(_path(path)), kind=kind, reason=reason, review=review))
        self._save()

    def incremental(self, parent, family, role, pins, *, sources=None):
        """Borrow a verified build slot with one writer. Caller exits before finalizing."""
        self._active()
        return self._incremental(_path(parent), family, role, pins, sources)

    @contextmanager
    def _incremental(self, parent, family, role, pins, sources):
        manager.require(not parent.is_relative_to(self.root), "Keep incremental state outside disposable output")
        with accounting.incremental(parent, family, role, pins, sources=sources) as slot:
            self.protect(slot, kind="incremental", reason="Pinned warm build slot", review="Review when inputs change")
            yield slot

    def copy(self, group, source, relative, sha256, *, space_approved=False):
        """Stage one independently writable file from a pinned retained input."""
        return self._stage(group, source, sha256, {relative: None}, space_approved)[0]

    def produce(self, group, source, relative, sha256, writer, *, space_approved=False):
        """Write a fresh generated leaf with an independently retained exact recovery copy."""
        manager.require(callable(writer), "Provide a producer that writes to the supplied binary stream")
        return self._stage(group, source, sha256, {relative: None}, space_approved, writer=writer)[0]

    def extract(self, group, archive, sha256, members, *, space_approved=False):
        """Stage explicit ZIP member-to-relative-path mappings from a pinned archive."""
        manager.require(members and len(set(members.values())) == len(members), "Use unique extraction destinations")
        return self._stage(group, archive, sha256, {dest: name for name, dest in members.items()}, space_approved)

    def plan_generated(self, group, producer, paths):
        """Create a fresh output scope and persist exact file intents before running a producer."""
        self._active()
        scope = self.generated.reserve(_label(group), producer, paths)
        self._save()
        return scope

    def register_generated(self, group, outputs):
        """Observe planned files and verify independent recovery bytes or record a hold."""
        self._active()
        observed = self.generated.observe(group, outputs)
        self._save()
        return observed

    def _stage(self, group, source, sha256, files, space_approved, *, writer=None):
        self._active()
        group = _label(group)
        source = _path(source)
        sha256 = _pin(sha256)
        manager.require(not source.is_relative_to(self.root), "Use an independently retained input outside the operation")
        _outside_job(source)
        destinations = [manager.scoped(self.root, f"payloads/{group}/{relative}") for relative in files]
        manager.require(len(set(destinations)) == len(destinations) and not any(p.exists() for p in destinations),
                        "Destination already exists or appears more than once")
        item = dict(group=group, source=str(source), sha256=sha256, state="preparing", files=[])
        self.state["stages"].append(item)
        self._save()  # A lost process leaves an incomplete registration and no disposal authority.
        try:
            with accounting.RetainedInputs() as retained:
                stream = retained.open(source, sha256)
                if any(member is not None for member in files.values()):
                    with zipfile.ZipFile(stream) as bundle:
                        selected = []
                        names = defaultdict(int)
                        for member in bundle.namelist():
                            names[member] += 1
                        for member in files.values():
                            manager.require(names[member] == 1 and not bundle.getinfo(member).is_dir(),
                                            f"Ambiguous or missing member: {member}")
                            selected.append(bundle.getinfo(member))
                        manager.check_space(self.root, sum(member.file_size for member in selected), approved=space_approved)
                        for member, dest in zip(selected, destinations, strict=True):
                            with bundle.open(member) as contents:
                                self._stage_leaf(dest, item, lambda output: shutil.copyfileobj(contents, output))
                else:
                    manager.check_space(self.root, os.fstat(stream.fileno()).st_size, approved=space_approved)
                    if writer is None:
                        def writer(output):
                            shutil.copyfileobj(stream, output)
                    self._stage_leaf(destinations[0], item, writer, expected=sha256)
        except BaseException as error:
            item.update(state="failed", error=str(error) or type(error).__name__)
            self._save_failure()
            raise
        item["state"] = "registered"
        self._save()
        return destinations

    def _stage_leaf(self, dest, item, writer, *, expected=None):
        manager.clean_path(dest.parent).mkdir(parents=True, exist_ok=True)
        with manager.clean_path(dest).open("x+b") as output:
            writer(output)
            output.flush()
            info = os.fstat(output.fileno())
            output.seek(0)
            digest = hashlib.file_digest(output, "sha256").hexdigest()
        index = manager.independent(dest)
        manager.require(index == (info.st_dev, info.st_ino) and (expected is None or digest == expected),
                        f"Staged bytes or identity changed: {dest}")
        item["files"].append(dict(path=dest.relative_to(self.root).as_posix(), identity=list(index), sha256=digest,
                                  size=info.st_size, modified=info.st_mtime_ns))

    def borrow(self, role, root, paths):
        """Prepare one borrowed role after the caller's target/process/lease preflight."""
        self._active()
        manager.require(self.storage is not None, "Borrowing requires paired_operation and the existing testing lease")
        self._lease_active()
        role = _label(role)
        root = _path(root)
        _outside_job(root)
        roles = self.state["roles"]
        manager.require(root.is_dir() and root.stat().st_dev == self.root.stat().st_dev,
                        "Borrowed role must exist on the operation volume")
        manager.require(role not in roles and not root.is_relative_to(self.root) and not self.root.is_relative_to(root)
                        and all(not (root.is_relative_to(Path(r["root"])) or Path(r["root"]).is_relative_to(root))
                                for r in roles.values()), "Borrowed roles must be distinct and disjoint")
        paths = tuple(paths)
        leaves = [manager.scoped(root, p) for p in paths]
        manager.require(leaves and not any(a.is_relative_to(b) for i, a in enumerate(leaves)
                                           for j, b in enumerate(leaves) if i != j), "Use disjoint borrowed paths")
        manager.require(self.guard(role, root) is not False, f"Role guard refused: {role}")
        self._mark_pair()
        job = manager.scoped(self.root, "roles/" + role)
        job.mkdir(parents=True)
        tx = manager.Transaction(root, job)
        self.transactions[role] = tx
        record = roles[role] = dict(root=str(root), identity=list(manager.identity(root)), paths=list(paths),
                                    status="preparing")
        self.usage.borrowed.add(job / "baseline")
        self._save()
        try:
            def pin_journal():
                record["transaction_sha256"] = manager.sha(manager.clean_path(tx.record))
                self._save()

            tx.prepare(paths, before_move=pin_journal)
            self.storage.borrowed(tx)
        except BaseException as error:
            record.update(status="preparation failed", error=str(error) or type(error).__name__)
            self._save_failure()
            raise
        record["status"] = "prepared"
        self._save()
        return tx

    def _lease_active(self):
        manager.require(not self.storage.lock.closed, "The original testing lease must remain active")

    def _mark_pair(self):
        marker = self.storage.marker
        state = manager.read(marker) if marker.exists() else {}
        manager.require(not state.get("active") or state.get("lifecycle") == self.operation_id,
                        "Another testing operation owns the recovery marker")
        if not state.get("active"):
            manager.write(marker, dict(active=True, lifecycle=self.operation_id, run=str(self.root),
                                       owner_pid=os.getpid(), acquired=accounting.now()))

    def installed(self, role, archive, *, game=None):
        self._active()
        self._lease_active()
        manager.require("kiln" in self.state["roles"][role]["paths"], "The role must own the prepared kiln path")
        archive = _path(archive)
        _outside_job(archive)
        if game is not None:
            _outside_job(_path(game[0]))
        self.storage.installed(self.transactions[role], archive, game=game)

    def deployed(self, role, source, destination, pin):
        self._active()
        self._lease_active()
        tx = self.transactions[role]
        destination = _path(destination)
        manager.require(any(destination.is_relative_to(manager.scoped(tx.root, name))
                            for name in self.state["roles"][role]["paths"]), "Deployment outside borrowed paths")
        source = _path(source)
        _outside_job(source)
        self.storage.copied(tx, source, destination, pin)

    def _restore(self):
        if not self.state["roles"]:
            return
        self.state["step"] = "restoration"
        self._save()
        self._lease_active()
        marker = self.storage.marker
        lock_state = manager.read(marker)
        manager.require(lock_state.get("active") and lock_state.get("lifecycle") == self.operation_id,
                        "The operation no longer owns its recovery marker")
        for role, record in reversed(tuple(self.state["roles"].items())):
            _restore_role(self.root, role, record, self.guard, self.transactions[role])
            self._save()
        if all(r["restoration"] in ("verified", "not needed") for r in self.state["roles"].values()):
            manager.write(marker, {**lock_state, "active": False, "closed": accounting.now()})

    def _protected(self, target):
        return any(target.is_relative_to(Path(r["path"])) for r in self.state["protected"])

    def plan(self, summary, retained):
        plan = []
        registered = {self.root / row["path"] for s in self.state["stages"] for row in s["files"]}
        payloads = manager.scoped(self.root, "payloads")
        if payloads.exists() and not payloads.is_dir():
            summary["held"].append("Unexpected file at the staging directory")
        if payloads.is_dir():
            def report(error):
                summary["held"].append(str(error))

            for directory, folders, files in os.walk(payloads, onerror=report):
                current = Path(directory)
                for name in folders[:]:
                    try:
                        manager.identity(current / name)
                    except (manager.Blocked, OSError) as error:
                        folders.remove(name)
                        report(error)
                for name in files:
                    path = current / name
                    if path not in registered and not self._protected(path):
                        report(f"Unregistered staging output: {path.relative_to(self.root)}")
        for item in self.state["stages"]:
            source = Path(item["source"])
            try:
                _outside_job(source)
                retained.open(source, item["sha256"])
            except (OSError, ValueError, manager.Blocked) as error:
                summary["held"].append(str(error))
                continue
            for row in item["files"]:
                try:
                    dest = manager.scoped(self.root, row["path"])
                    if not self._protected(dest):
                        leaf = manager._checked_copy(dest, row["sha256"], tuple(row["identity"]))
                        manager.require(leaf[2:4] == (row["size"], row["modified"]), f"Modified since staging: {dest}")
                        plan.append(leaf)
                except (OSError, manager.Blocked) as error:
                    summary["held"].append(f"{row['path']}: {error}")
        plan.extend(self.generated.release_plan(summary, retained))
        return plan

    def filter_plan(self, plan):
        return [leaf for leaf in plan if not self._protected(leaf[0])]

    def describe(self, summary, released, release_holds=None):
        groups = defaultdict(set)
        dependencies = set()
        for stage in self.state["stages"]:
            groups[stage["group"]].update(self.root / r["path"] for r in stage["files"])
            dependencies.add(stage["source"])
        if self.storage is not None:
            for tx, base, source, files, *_ in self.storage.groups:
                groups[tx.run.relative_to(self.root).as_posix()].update(base / p for p in files)
                dependencies.add(str(source))
        roles = self.state["roles"]
        if roles:
            summary["restored"] = all(r.get("restoration") in ("verified", "not needed") for r in roles.values())
        summary["lifecycle"] = dict(schema=API_VERSION, caller=self.state["caller"], milestone=self.state["milestone"],
            kind=self.state["kind"], outcome=self.state["outcome"], failure=self.state["failure"],
            restoration_error=self.state.get("restoration_error"),
            stages={name: dict(registered=len(paths), retired=sum(p in released for p in paths),
                               retained=sum(p not in released for p in paths),
                               released_bytes=sum(released.get(p, 0) for p in paths))
                    for name, paths in groups.items()},
            roles=roles, retained=self.state["protected"], manual=self.state["manual"],
            dependencies=sorted(dependencies), evidence="outcome recorded")
        if self.generated.groups:
            generated, donors = self.generated.describe(released, release_holds or {})
            summary["lifecycle"]["generated_outputs"] = generated
            summary["lifecycle"]["dependencies"] = sorted(dependencies | donors)

    def closeout_receipt(self):
        self._check()
        receipt_path = manager.scoped(self.root, RECIPE)
        if receipt_path.exists():
            try:
                receipt = manager.read(receipt_path)
            except (OSError, ValueError):
                manager.require(self.state["phase"] == "closing", "Unexpected unreadable terminal receipt")
            else:
                manager.require(receipt.get("accounting", {}).get("id") == self.operation_id,
                                "Terminal receipt belongs to another operation")
                return receipt
        if self.state["phase"] == "closing":
            # A crash may have occurred after an unlink. Never retry or infer a byte credit.
            return {"status": "interrupted closeout", "operation_id": self.operation_id, "physical_released": None,
                    "held": ["Inspect the original state and evidence. Recover borrowed roles if the marker is active."]}
        return None

    def finish(self, *, interruption=None):
        receipt = self.closeout_receipt()
        if receipt is not None:
            return receipt
        self.state["phase"] = "closing"
        if interruption is not None:
            self.state["failure"] = interruption
        self._save()
        try:
            self._restore()
        except Exception as error:
            self.state["restoration_error"] = str(error)
            self._save()
        outcome = self.state["outcome"]
        roles = self.state["roles"].values()
        ready = (outcome is not None and outcome["executed"] and outcome["verified"] and not self.state["failure"]
                 and not self.state.get("restoration_error")
                 and all(r["status"] == "prepared" and r["restoration"] == "verified" for r in roles)
                 and all(s["state"] == "registered" for s in self.state["stages"]))
        manual = self.state["manual"]
        if manual:
            status, reason, review = "manual pending", manual["reason"], manual["review"]
        elif not ready:
            failure = self.state["failure"]
            interrupted = (outcome is None and failure is None) or (failure and failure.get("interrupted"))
            status = "interrupted" if interrupted else "failed or incomplete"
            failures = [f"{name}: {row.get('restoration_error', row['status'])}"
                        for name, row in self.state["roles"].items() if row.get("restoration") == "failed"]
            reason = "Outer verification, role restoration or staging incomplete"
            if self.state.get("restoration_error"):
                failures.append(self.state["restoration_error"])
            if failures:
                reason += ". " + " | ".join(failures)
            review = "Inspect lifecycle state, original outcomes and any active recovery marker"
        else:
            status, reason, review = "complete", None, None
        test_status = "passed" if outcome and outcome["executed"] and outcome["verified"] else "unverified"
        evidence = self.root / "result.json"
        # The caller keeps functional evidence separately. This verdict belongs to the outer coordinator.
        accounting.new_record(manager.scoped(self.root, evidence.name),
                              dict(passed=ready, execution=outcome, roles=self.state["roles"], failure=self.state["failure"]))
        if self.storage is not None:
            self.receipt = (self.storage.finish(evidence, passed=True) if status == "complete"
                            else self.storage.retain(status, reason, review=review, test_status=test_status))
        else:
            summary = dict(removed=0, bytes=0, physical_released=0, held=[reason] if reason else [],
                           restored=None, test_status=test_status, review=review)
            released = {}
            release_holds = {}
            if status == "complete":
                self.usage.sample()
                with accounting.RetainedInputs() as retained:
                    manager._release_files(self.root, self.plan(summary, retained), summary,
                                           released=released, release_holds=release_holds)
                if summary["held"]:
                    status = "partial"
            self.describe(summary, released, release_holds)
            self.receipt = manager.terminal(self, summary, status)
        return self.receipt


def _restore_role(job, name, role, guard, tx):
    try:
        root = _path(role["root"])
        manager.require(manager.identity(root) == tuple(role["identity"]), "Borrowed root was replaced")
        manager.require(guard(name, root) is not False, f"Role guard refused: {name}")
        expected = role["paths"]
        record = manager.scoped(tx.run, "transaction.json")
        pin = role.get("transaction_sha256")
        if not pin:
            manager.require(role["status"] != "prepared" and not manager.scoped(tx.run, "baseline").exists(),
                            "Borrowed role is missing its pinned transaction journal")
            role["restoration"] = "not needed"
            role.pop("restoration_error", None)
            return
        manager.require(record.is_file() and manager.sha(record) == pin, "Transaction journal missing or changed")
        if role.get("restoration") == "verified":
            rows = manager.read(record)
            manager.require([row["path"] for row in rows] == expected, "Recovery scope differs")
            for row in rows:
                manager.require(manager.fingerprint(manager.scoped(root, row["path"]), independent=True)
                                == row["baseline"], f"Restored baseline differs: {row['path']}")
        else:
            manager.require(tx.run.is_relative_to(job), "Role evidence outside operation")
            tx.restore(expected)
            manager.require(tx.baseline_verified, "Baseline verification did not finish")
        role["restoration"] = "verified"
        role.pop("restoration_error", None)
    except Exception as error:
        role.update(restoration="failed", restoration_error=str(error))


def _initialize(root, usage, project, milestone, kind, caller, paired):
    manager.require(project and milestone and kind and caller, "Provide project, milestone, kind and caller")
    state = dict(schema=API_VERSION, id=usage.data["id"], root_identity=list(manager.identity(root)), paired=paired,
                 milestone=milestone, kind=kind, caller=caller, phase="active", step="preparation", outcome=None,
                 failure=None, roles={}, stages=[], protected=[], manual=None)
    accounting.new_record(root / STATE, state)
    return state


def begin(parent, *, project, milestone, kind, caller, inputs=None):
    """Create a fresh standalone job for Python or cross-process CLI use."""
    manager.require(project and milestone and kind and caller, "Provide project, milestone, kind and caller")
    root = _root(parent)
    root.mkdir()
    usage = accounting.Operation(project, milestone, [root], inputs=inputs)
    accounting.new_record(root / "storage-open.json", usage.data)
    _initialize(root, usage, project, milestone, kind, caller, False)
    return root


@contextmanager
def continue_operation(root):
    """Hold the per-job writer lock while working with a standalone operation."""
    root = _path(root)
    manager.require(re.fullmatch(r"job-[0-9a-f]{32}", root.name), "Use the job path returned by begin")
    state = manager.read(manager.scoped(root, STATE))
    manager.require(state["schema"] == API_VERSION and not state["paired"], "Incompatible job or borrowed-role job")
    manager.require(manager.identity(root) == tuple(state["root_identity"]), "Operation root was replaced")
    lock_path = manager.scoped(root, "operation.lock")
    if lock_path.exists():
        manager.independent(lock_path)
    with manager.Lease(lock_path) as lock:
        state = manager.read(manager.scoped(root, STATE))
        opened = manager.read(manager.scoped(root, "storage-open.json"))
        usage = accounting.Operation.resume(opened, [root])
        usage.data["observed_peak"] = max(usage.data["observed_peak"], state.get("sampled_peak", 0))
        op = Lifecycle(root, lock, state, usage)
        op._check()
        yield op


@contextmanager
def _finish_on_exit(op):
    try:
        yield op
    except BaseException as original:
        try:
            op.finish(interruption=dict(step=op.state["step"], type=type(original).__name__, error=str(original),
                                        interrupted=isinstance(original, (KeyboardInterrupt, SystemExit))))
        except Exception as error:
            print(f"Closeout interrupted at {op.root}: {error}", file=sys.stderr)
        raise
    else:
        op.finish()


@contextmanager
def operation(parent, **metadata):
    """Fresh standalone Python operation with context-managed closeout."""
    with continue_operation(begin(parent, **metadata)) as op, _finish_on_exit(op):
        yield op


@contextmanager
def paired_operation(lease, workspace, *, project, milestone, kind, caller, guard, inputs=None):
    """Borrow existing lease authority. guard(role, root) must raise unless idle and authorized."""
    workspace = _path(workspace)
    manager.require(callable(guard), "Provide an independent role and process-idle guard")
    root = _root(workspace / "testing/results")
    storage = lease.results(workspace, root, owner=project, operation=milestone, inputs=inputs)
    state = _initialize(root, storage.usage, project, milestone, kind, caller, True)
    op = Lifecycle(root, lease, state, storage.usage, storage=storage, guard=guard)
    with _finish_on_exit(op):
        yield op


def recover_roles(lease, workspace, root, *, targets, guard):
    """Restore only. Caller independently supplies original role (absolute root, relative paths) pins."""
    workspace, root = _path(workspace), _path(root)
    marker = manager.scoped(workspace, "testing/leases/active.json")
    manager.require(not lease.file.closed and Path(lease.file.name) == marker.with_name("pair.lock"),
                    "Acquire the original testing lease before recovery")
    state = manager.read(manager.scoped(root, STATE))
    current = manager.read(marker)
    manager.require(root.parent == workspace / "testing/results" and state["schema"] == API_VERSION
                    and state["paired"] and tuple(state["root_identity"]) == manager.identity(root)
                    and current.get("active") and current.get("lifecycle") == state["id"] and current["run"] == str(root),
                    "No matching interrupted operation")
    roles = state["roles"]
    manager.require(set(targets) == set(roles) and callable(guard), "Provide the exact original role pins and idle guard")
    for name, row in roles.items():
        path, allowed = targets[name]
        manager.require((_path(path), list(allowed)) == (Path(row["root"]), row["paths"]), "Recovery pins differ")
    for name, row in reversed(tuple(roles.items())):
        tx = manager.Transaction(Path(row["root"]), manager.scoped(root, "roles/" + _label(name)))
        _restore_role(root, name, row, guard, tx)
        _atomic_record(manager.scoped(root, STATE), state)
    verified = all(r["restoration"] in ("verified", "not needed") for r in roles.values())
    receipt = dict(restored=verified, roles=roles, status="recovered, evidence held" if verified else "restoration failed",
                   review="Retain the interrupted inputs and verdict for review", time=accounting.now())
    accounting.new_record(root / ("restoration-" + uuid.uuid4().hex + ".json"), receipt)
    if verified:
        manager.write(marker, {**current, "active": False, "recovered": accounting.now()})
    return receipt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--api", required=True, type=int)
    parser.add_argument("command", choices=("capabilities", "begin", "copy", "extract", "plan-generated",
                                             "register-generated", "protect", "phase", "sample",
                                             "outcome", "hold", "finish", "status"))
    parser.add_argument("--job", type=Path)
    parser.add_argument("--json", type=Path, help="UTF-8 JSON argument object")
    args = parser.parse_args()
    manager.require(args.api == API_VERSION, f"Lifecycle API {args.api} unavailable. Use canonical API {API_VERSION}")
    data = manager.read(_path(args.json)) if args.json else {}
    if args.command == "capabilities":
        result = dict(api=API_VERSION, manager=str(Path(manager.__file__)), paired_python=True, features=sorted(FEATURES))
    elif args.command == "begin":
        root = begin(**data)
        result = dict(job=str(root), id=manager.read(root / STATE)["id"])
    else:
        manager.require(args.job is not None, "Use --job from the begin result")
        with continue_operation(args.job) as op:
            if args.command == "status":
                result = (op.closeout_receipt() or dict(id=op.operation_id, phase=op.state["phase"], step=op.state["step"],
                                    outcome=op.state["outcome"], manual=op.state["manual"]))
            else:
                result = getattr(op, args.command.replace("-", "_"))(**data)
            if result is None:
                result = dict(id=op.operation_id, step=op.state["step"])
    print(json.dumps(result, default=str))
    return 2 if args.command == "finish" and result["status"] != "complete" else 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (manager.Blocked, OSError, ValueError, KeyError, TypeError, zipfile.BadZipFile) as error:
        print(f"Lifecycle blocked: {error}", file=sys.stderr)
        raise SystemExit(1)
