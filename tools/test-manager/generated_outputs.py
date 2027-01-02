"""Prospective external output registration. Retirement remains with the shared manager."""

import os
from pathlib import Path
import re
import stat
import uuid
import zipfile

import storage_accounting as accounting
import test_manager as manager

UNVERIFIED = (OSError, ValueError, TypeError, KeyError, NotImplementedError, RuntimeError, zipfile.BadZipFile)


def _birth(info):
    # Before Python 3.12 Windows exposed creation time as st_ctime.
    return getattr(info, "st_birthtime_ns", info.st_ctime_ns if os.name == "nt" else None)


def _pin(value):
    manager.require(isinstance(value, str) and re.fullmatch("[0-9a-f]{64}", value), "Expected a lowercase SHA-256 pin")
    return value


def _identity(info):
    return [info.st_dev, info.st_ino]


def _ordinary_file(info, path):
    manager.require(stat.S_ISREG(info.st_mode) and info.st_ino and info.st_nlink == 1
                    and not getattr(info, "st_file_attributes", 0) & 0x400,
                    f"Expected an independent, ordinary file: {path}")


class GeneratedOutputs:
    def __init__(self, root, state, protected):
        self.root, self.state, self.protected = root, state, protected
        self.closeout_holds = {}

    @property
    def groups(self):
        return self.state.get("generated_outputs", {})

    def reserve(self, group, producer, paths):
        manager.require(isinstance(producer, str) and producer.strip(), "Identify the external producer")
        manager.require(group not in self.groups, "Generated output group already planned")
        manager.require(isinstance(paths, (list, tuple)) and paths, "Provide exact relative output paths")
        scope = manager.scoped(self.root, "external-" + uuid.uuid4().hex)
        targets = [manager.scoped(scope, relative) for relative in paths]
        manager.require(len(set(targets)) == len(targets), "Repeated output paths")
        parents = {parent for target in targets for parent in target.parents if parent.is_relative_to(scope)}
        manager.require(not parents.intersection(targets), "Planned file paths overlap as file and directory")
        scope.mkdir()
        info = scope.lstat()
        manager.require(info.st_ino and not getattr(info, "st_file_attributes", 0) & 0x400,
                        "No stable identity for fresh external output scope")
        manager.require(not any(target.exists() for target in targets), "Planned output already exists")
        self.state.setdefault("generated_outputs", {})[group] = dict(
            scope=scope.name, identity=_identity(info), birth=_birth(info), producer=producer, planned=accounting.now(),
            files={p: dict(status="planned") for p in paths})
        return scope

    def _scope(self, entry):
        scope = manager.scoped(self.root, entry["scope"])
        info = scope.lstat()
        manager.require(stat.S_ISDIR(info.st_mode) and _identity(info) == entry["identity"] and _birth(info) == entry["birth"],
                        f"Generated output scope was replaced: {scope}")
        return scope

    def _output(self, scope, relative, entry):
        path = manager.scoped(scope, relative)
        info = path.lstat()
        _ordinary_file(info, path)
        birth = _birth(info)
        manager.require(os.name == "nt" and entry["birth"] is not None and birth is not None,
                        "Generated output release requires Windows creation and file identity metadata")
        manager.require(info.st_dev == entry["identity"][0] and birth >= entry["birth"],
                        f"Output predates its owned scope or is on another volume: {path}")
        parents = [list(manager.identity(p)) for p in path.parents if p.is_relative_to(scope)]
        return path, info, dict(identity=_identity(info), size=info.st_size, modified=info.st_mtime_ns,
                                birth=birth, parents=parents)

    def _recovery(self, row, retained):
        path = manager.clean_path(Path(row["source"]).absolute())
        roots = [self.root, *(Path(role["root"]) for role in self.state["roles"].values())]
        manager.require(not any(path.is_relative_to(root) for root in roots),
                        f"Recovery source must be outside the operation and borrowed roles: {path}")
        manager.require(not any((ancestor / marker).exists() for ancestor in path.parents
                                for marker in ("lifecycle.json", "storage-open.json")),
                        f"Recovery source belongs to another managed operation: {path}")
        before = path.lstat()
        _ordinary_file(before, path)
        digest = _pin(row.get("sha256"))
        stream = retained.open(path, digest)
        actual = os.fstat(stream.fileno())
        _ordinary_file(actual, path)
        pin = dict(identity=_identity(actual), size=actual.st_size, modified=actual.st_mtime_ns, birth=_birth(actual))
        manager.require(os.path.samestat(before, actual), f"Recovery source was replaced: {path}")
        manager.require(not row.get("identity_pin") or row["identity_pin"] == pin,
                        f"Recovery identity changed after registration: {path}")
        member = row.get("member")
        if member is not None:
            expected = _pin(row.get("member_sha256"))
            manager.require(isinstance(member, str) and member, "Provide a named archive member")
            manager.require(retained.member_digest(path, digest, member) == expected,
                            f"Recovery archive member differs: {member}")
        else:
            manager.require("member_sha256" not in row, "Specify the archive member for its digest")
            expected = digest
        return {**row, "identity_pin": pin}, expected

    def observe(self, group, outputs):
        manager.require(group in self.groups and isinstance(outputs, dict) and outputs,
                        "Provide a planned generated group and its observed outputs")
        entry = self.groups[group]
        for relative, definition in outputs.items():
            manager.require(relative in entry["files"], f"Output is outside the declared paths: {relative}")
            manager.require(entry["files"][relative]["status"] == "planned", f"Output already observed: {relative}")
            manager.require(isinstance(definition, dict), "Provide a retained source or a hold reason")
        scope = self._scope(entry)
        observed = {}
        with accounting.RetainedInputs() as retained:
            for relative, definition in outputs.items():
                row = dict(status="held", observed=accounting.now())
                try:
                    path, info, pin = self._output(scope, relative, entry)
                    row.update(pin=pin, allocated=accounting.allocation(path, info))
                    if "source" not in definition:
                        manager.require(definition.get("reason"), "Provide a reason to retain output without an exact donor")
                        row["reason"] = str(definition["reason"])
                    else:
                        recovery = dict(definition, source=str(Path(definition["source"]).absolute()))
                        donor, expected = self._recovery(recovery, retained)
                        manager.require(accounting.digest(path) == expected, f"Generated bytes differ from retained input: {path}")
                        manager.require(self._output(scope, relative, entry)[2] == pin,
                                        f"Generated output changed during verification: {path}")
                        row.update(status="verified", recovery=donor, sha256=expected)
                except UNVERIFIED as error:
                    row["reason"] = str(error)
                observed[relative] = row
        entry["files"].update(observed)
        return observed

    def release_plan(self, summary, retained):
        plan = []
        for label, entry in self.groups.items():
            try:
                scope = self._scope(entry)
                self._check_scope_contents(scope, entry["files"], summary)
            except UNVERIFIED as error:
                summary["held"].append(f"Generated output group {label}: {error}")
                self.closeout_holds.update(((label, relative), str(error)) for relative in entry["files"])
                continue
            for relative, row in entry["files"].items():
                key = label, relative
                try:
                    if self.protected(manager.scoped(scope, relative)):
                        self.closeout_holds[key] = "Explicitly protected"
                        continue
                    manager.require(row["status"] == "verified", row.get("reason", "Planned output was not verified"))
                    path, _, pin = self._output(scope, relative, entry)
                    manager.require(pin == row["pin"], f"Generated output changed after registration: {path}")
                    self._recovery(row["recovery"], retained)
                    plan.append((path, tuple(pin["identity"]), pin["size"], pin["modified"], row["sha256"]))
                except UNVERIFIED as error:
                    self.closeout_holds[key] = str(error)
                    summary["held"].append(f"Generated output {label}/{relative}: {error}")
        return plan

    def _check_scope_contents(self, scope, files, summary):
        planned = {manager.scoped(scope, p) for p in files}
        directories = {d for p in planned for d in p.parents if d.is_relative_to(scope)}
        for directory in directories:
            if directory.is_dir():
                for sibling in manager.clean_path(directory).iterdir():
                    if sibling not in planned and sibling not in directories and not self.protected(sibling):
                        summary["held"].append(f"Unplanned generated output retained: {sibling.relative_to(scope)}")

    def describe(self, released, release_holds):
        groups, dependencies = {}, set()
        for label, entry in self.groups.items():
            dispositions = {}
            for relative, row in entry["files"].items():
                path = self.root / entry["scope"] / relative
                if path in released:
                    dispositions[relative] = dict(disposition="released", physical_released=released[path])
                else:
                    reason = release_holds.get(path) or self.closeout_holds.get((label, relative)) or row.get("reason")
                    if reason is None:
                        reason = "Release gate did not complete"
                    dispositions[relative] = dict(disposition="retained", reason=reason)
                if "recovery" in row:
                    dependencies.add(row["recovery"]["source"])
            groups[label] = dict(scope=entry["scope"], producer=entry["producer"], files=dispositions)
        return groups, dependencies
