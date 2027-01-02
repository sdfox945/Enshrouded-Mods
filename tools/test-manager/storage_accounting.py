"""Bounded storage measurements and read-only receipt/reconstruction reports."""
import argparse
from collections import Counter
from contextlib import contextmanager, ExitStack
import ctypes
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import stat
import uuid
import zipfile

GIB = 1024 ** 3


def now():
    return datetime.now(timezone.utc).isoformat()


def new_record(path, data):
    with path.open("x", encoding="utf-8") as f:
        json.dump(data, f, separators=(",", ":"))
        f.flush()
        os.fsync(f.fileno())


def digest(path):
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def plain(path):
    if not path.is_absolute() or ".." in path.parts:
        raise ValueError(f"Expected a confined absolute path: {path}")
    for part in (path, *path.parents):
        try:
            info = part.lstat()
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
            raise ValueError(f"Redirected storage path: {part}")
    return path


if os.name == "nt":
    import msvcrt

    class StandardInfo(ctypes.Structure):
        _fields_ = [("allocation", ctypes.c_longlong), ("length", ctypes.c_longlong),
                    ("links", ctypes.c_uint32), ("pending", ctypes.c_ubyte), ("directory", ctypes.c_ubyte)]

    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    _info = kernel.GetFileInformationByHandleEx
    _info.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_void_p, ctypes.c_uint32]
    _info.restype = ctypes.c_int
    _open = kernel.CreateFileW
    _open.argtypes = [ctypes.c_wchar_p, ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p,
                      ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p]
    _open.restype = ctypes.c_void_p
    kernel.CloseHandle.argtypes = [ctypes.c_void_p]
    _final_path = kernel.GetFinalPathNameByHandleW
    _final_path.argtypes = [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_uint32, ctypes.c_uint32]
    _final_path.restype = ctypes.c_uint32
    _set_info = kernel.SetFileInformationByHandle
    _set_info.argtypes = _info.argtypes
    _set_info.restype = ctypes.c_int

    def standard_info(handle):
        info = StandardInfo()
        if not _info(handle, 1, ctypes.byref(info), ctypes.sizeof(info)):
            raise ctypes.WinError(ctypes.get_last_error())
        return info

    @contextmanager
    def held_output(path, *, delete=True):
        # Share readers only and open the leaf without following redirects.
        access = 0x80000000 | (0x10000 if delete else 0)
        handle = _open(str(path), access, 1, None, 3, 0x00200000, None)
        if handle == ctypes.c_void_p(-1).value:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            buffer = ctypes.create_unicode_buffer(32768)
            length = _final_path(handle, buffer, len(buffer), 0)
            actual = buffer.value
            prefix = "\\\\?\\"
            if actual.startswith(prefix + "UNC\\"):
                actual = "\\\\" + actual[len(prefix + "UNC\\"):]
            else:
                actual = actual.removeprefix(prefix)
            if not 0 < length < len(buffer) or Path(actual) != path:
                raise OSError(f"Output path redirected: {path}")
            fd = msvcrt.open_osfhandle(handle, os.O_RDONLY | os.O_BINARY)
        except BaseException:
            kernel.CloseHandle(handle)
            raise
        with os.fdopen(fd, "rb") as stream:
            yield stream, handle


class RetainedInputs(ExitStack):
    """Verify inputs once and keep their Windows handles open through release."""

    def __init__(self):
        super().__init__()
        self._verified = {}
        self._archives = {}
        self._members = {}

    def open(self, path, expected):
        path = plain(path)
        if path not in self._verified:
            if os.name == "nt":
                stream, _ = self.enter_context(held_output(path, delete=False))
            else:
                stream = self.enter_context(path.open("rb"))
            self._verified[path] = stream, hashlib.file_digest(stream, "sha256").hexdigest()
        stream, actual = self._verified[path]
        if actual != expected:
            raise ValueError(f"Retained input differs: {path}")
        stream.seek(0)
        return stream

    def member_digest(self, path, expected, name):
        """Hash an unambiguous ordinary member of a verified held archive."""
        stream = self.open(path, expected)
        if path not in self._archives:
            bundle = self.enter_context(zipfile.ZipFile(stream))
            self._archives[path] = bundle, Counter(bundle.namelist())
        bundle, names = self._archives[path]
        key = path, name
        if key not in self._members:
            if names[name] != 1:
                raise ValueError(f"Missing or ambiguous recovery archive member: {name}")
            info = bundle.getinfo(name)
            mode = stat.S_IFMT(info.external_attr >> 16)
            if info.is_dir() or mode not in (0, stat.S_IFREG):
                raise ValueError(f"Recovery archive member is not an ordinary file: {name}")
            with bundle.open(info) as entry:
                self._members[key] = hashlib.file_digest(entry, "sha256").hexdigest()
        return self._members[key]


def release_copy(path, index, size, modified, sha256):
    """Verify the planned bytes and release the same open file on Windows."""
    if os.name == "nt":
        with held_output(plain(path)) as (stream, handle):
            current = os.fstat(stream.fileno())
            if not os.path.samestat(current, path.lstat()):
                raise OSError(f"Output replaced: {path}")
            info = standard_info(handle)
            if info.directory or info.pending or info.links != 1 or info.length != size:
                raise OSError(f"Output shared or changed: {path}")
            _verify_copy(stream, current, path, index, size, modified, sha256)
            disposition = ctypes.c_int(1)
            if not _set_info(handle, 4, ctypes.byref(disposition), ctypes.sizeof(disposition)):
                raise ctypes.WinError(ctypes.get_last_error())
            return info.allocation
    # Non-Windows development fixtures use the cooperative operation ownership.
    with plain(path).open("rb") as stream:
        current = os.fstat(stream.fileno())
        _verify_copy(stream, current, path, index, size, modified, sha256)
        if not os.path.samestat(current, plain(path).lstat()):
            raise OSError(f"Output replaced: {path}")
        path.unlink()
        return allocation(path, current)


def _verify_copy(stream, current, path, index, size, modified, sha256):
    if (not stat.S_ISREG(current.st_mode) or current.st_nlink != 1
            or getattr(current, "st_file_attributes", 0) & 0x400
            or (current.st_dev, current.st_ino, current.st_size, current.st_mtime_ns) != (*index, size, modified)
            or hashlib.file_digest(stream, "sha256").hexdigest() != sha256):
        raise OSError(f"Output identity or contents changed: {path}")


def allocation(path, expected):
    if os.name != "nt":
        return expected.st_blocks * 512
    # FILE_READ_ATTRIBUTES, share read/write/delete, open existing, never follow a leaf link.
    handle = _open(str(path), 0x80, 7, None, 3, 0x00200000, None)
    if handle == ctypes.c_void_p(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        info = standard_info(handle)
        file_id = (ctypes.c_ubyte * 24)()
        if not _info(handle, 18, ctypes.byref(file_id), ctypes.sizeof(file_id)):
            raise ctypes.WinError(ctypes.get_last_error())
        opened_identity = int.from_bytes(file_id[:8], "little"), int.from_bytes(file_id[8:], "little")
        if (info.pending or info.directory or info.length != expected.st_size or info.links != expected.st_nlink
                or opened_identity != (expected.st_dev, expected.st_ino)
                or not os.path.samestat(path.lstat(), expected)):
            raise OSError(f"Unstable measurement: {path}")
        return info.allocation
    finally:
        kernel.CloseHandle(handle)


def snapshot(roots, *, exclude=()):
    """Read only declared output roots. Distinct identity accounting across them."""
    data = dict(files=0, logical=0, allocated=0, independent=0, shared_paths=0, unknown=0)
    seen = set()
    pending = list(roots)
    while pending:
        path = pending.pop()
        if path in exclude:
            continue
        try:
            info = path.lstat()
            if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400:
                data["unknown"] += 1
                continue
            if stat.S_ISDIR(info.st_mode):
                pending.extend(path.iterdir())
            elif stat.S_ISREG(info.st_mode):
                data["files"] += 1
                data["logical"] += info.st_size
                key = info.st_dev, info.st_ino
                if info.st_nlink > 1:
                    data["shared_paths"] += 1
                if key in seen:
                    continue
                size = allocation(path, info)
                seen.add(key)
                data["allocated"] += size
                if info.st_nlink == 1:
                    data["independent"] += size
        except OSError:
            data["unknown"] += 1
    return data


def indicators(retained, free=None, workspace=None, *, report=GIB, explain=5*GIB,
               workspace_review=525*GIB, free_review=150*GIB):
    flags = []
    if retained is not None and retained >= report:
        flags.append("explain retention" if retained >= explain else "review generated allocation")
    if workspace is not None and workspace >= workspace_review:
        flags.append("review workspace")
    if free is not None and free < free_review:
        flags.append("review free space")
    return flags


class Operation:
    """Measure a fresh job or the net change to named incremental outputs."""

    def __init__(self, owner, operation, roots, *, inputs=None, thresholds=None):
        self.roots = tuple(plain(path) for path in roots)
        self.borrowed = set()
        if not self.roots or any(a.is_relative_to(b) for i, a in enumerate(self.roots)
                                 for j, b in enumerate(self.roots) if i != j):
            raise ValueError("Use distinct, non-overlapping operation output roots")
        self.thresholds = thresholds or {}
        self.data = dict(id=uuid.uuid4().hex, owner=owner, operation=operation, started=now(),
                         inputs=inputs or {}, scopes=list(map(str, self.roots)), observed_peak=0,
                         measurement="Scoped file metadata at sample boundaries, excluding the final receipt")
        self.data["start"] = self.sample()

    @classmethod
    def resume(cls, opened, roots, *, thresholds=None):
        """Continue a recorded operation without overwriting the starting sample."""
        roots = tuple(plain(path) for path in roots)
        if opened.get("scopes") != list(map(str, roots)) or "end" in opened or not opened.get("id"):
            raise ValueError("Opening receipt does not describe these scopes")
        op = cls.__new__(cls)
        op.roots, op.borrowed, op.thresholds = roots, set(), thresholds or {}
        op.data = dict(opened)
        return op

    def sample(self):
        present = []
        errors = 0
        for path in self.roots:
            try:
                plain(path).lstat()
                present.append(path)
            except FileNotFoundError:
                continue
            except (ValueError, OSError):
                errors += 1
        point = snapshot(present, exclude=self.borrowed)
        point["unknown"] += errors
        self.data["observed_peak"] = max(self.data["observed_peak"], point["allocated"])
        return point

    def close(self, reason, review, *, recovered=0):
        if "end" in self.data:
            return self.data
        start = self.data["start"]
        end = self.sample()
        delta = None if start["unknown"] or end["unknown"] else end["allocated"] - start["allocated"]
        independent = None if delta is None else end["independent"] - start["independent"]
        try:
            free = shutil.disk_usage(self.roots[0].anchor).free
        except OSError:
            free = None
        self.data.update(completed=now(), end=end, net_allocated=delta, net_independent=independent,
                         physical_released=recovered,
                         net_files=end["files"]-start["files"],
                         borrowed_exclusions=[str(p) for p in sorted(self.borrowed)],
                         free=free, reason=reason, review=review,
                         indicators=indicators(independent, free, **self.thresholds))
        return self.data


def build_slot(parent, family, role, pins):
    """Return a reusable location for this exact immutable input set and role."""
    if not pins or not all(re.fullmatch(r"[0-9a-f]{64}", value) for value in pins.values()):
        raise ValueError("Supply SHA-256 input identities")
    for name in (family, role):
        if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9._-]*", name) or name.endswith("."):
            raise ValueError("Unsafe family or role")
    key = hashlib.sha256(json.dumps(pins, sort_keys=True).encode()).hexdigest()
    path = plain(parent / family / role / key[:20])
    path.parent.mkdir(parents=True, exist_ok=True)
    manifest = path / "build-inputs.json"
    try:
        path.mkdir()
    except FileExistsError:
        if json.loads(plain(manifest).read_bytes()) != pins:
            raise ValueError("Build slot inputs differ")
    else:
        new_record(manifest, pins)
    return path


def verify_inputs(paths, pins):
    """Confirm a pinned source archive, patch set or selected offline feed packages."""
    if paths.keys() != pins.keys() or not pins:
        raise ValueError("Expected exactly the pinned inputs")
    for name, path in paths.items():
        if digest(plain(path)) != pins[name]:
            raise ValueError(f"Changed input: {name}")


@contextmanager
def incremental(parent, family, role, pins, *, sources=None):
    """Coordinate cooperative users of one input/role slot without blocking other roles."""
    if sources is not None:
        verify_inputs(sources, pins)
    slot = build_slot(parent, family, role, pins)
    lock = plain(slot / "writer.lock")
    with lock.open("a+b", buffering=0) as stream:
        if os.name == "nt":
            stream.seek(0)
            msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield slot


def replay(plan, replacements):
    """Check all pinned files, external dependencies and archive members without executing tests."""
    checked = {}
    keys = set()
    members = set()
    problems = []

    def check(name, original, expected):
        keys.add(original)
        path = Path(replacements.get(original, original))
        try:
            if path not in checked:
                checked[path] = digest(plain(path))
            if checked[path] != expected:
                raise ValueError("SHA-256 differs")
        except (OSError, ValueError) as error:
            problems.append(f"{name}: {original}: {error}")
            return None
        return path

    for name, suite in plan["suites"].items():
        external = {label: check(f"{name}/{label}", item["path"], item["sha256"])
                    for label, item in suite.get("external", {}).items()}
        for item in suite["files"]:
            if "source" in item:
                check(name, item["source"], item["sha256"])
            elif "archive" in item and "member" in item:
                label, member = item["archive"], item["member"]
                path = external.get(label)
                if label not in external:
                    problems.append(f"{name}: archive {label} is not pinned for {member}")
                elif path is not None:
                    key = path, member, item["sha256"]
                    if key not in members:
                        try:
                            with zipfile.ZipFile(path) as archive, archive.open(member) as entry:
                                if hashlib.file_digest(entry, "sha256").hexdigest() != item["sha256"]:
                                    raise ValueError("member SHA-256 differs")
                            members.add(key)
                        except (OSError, ValueError, KeyError, RuntimeError, zipfile.BadZipFile) as error:
                            problems.append(f"{name}: {label}/{member}: {error}")
            else:
                problems.append(f"{name}: missing pinned source or archive member")
    if not keys or set(replacements) - keys:
        raise ValueError("Empty plan or mapping outside the sealed file set")
    if problems:
        examples = "\n".join(problems[:10])
        raise ValueError(f"{len(problems)} unresolved qualification inputs:\n{examples}")
    return {"matched_paths": len(checked), "matched_archive_members": len(members), "mode": "planning only"}


def summarize(roots):
    """Read explicit receipts or one level of job directories, never the payload trees."""
    records = {}
    for root in roots:
        root = plain(root.absolute())
        if root.is_file():
            paths = [root]
        elif (root / "storage-open.json").exists() or (root / "housekeeping.json").exists():
            paths = [root / "housekeeping.json"]
        else:
            paths = [entry / "housekeeping.json" for entry in root.iterdir()
                     if entry.is_dir() and not entry.is_symlink()]
        for path in paths:
            try:
                if not plain(path).exists():
                    path = plain(path.with_name("storage-open.json"))
                    if not path.exists():
                        continue
                row = json.loads(path.read_bytes())
                item = row.get("accounting", row)
                if "id" not in item:
                    if "held" in row and "removed" in row:
                        records[str(path)] = {"path": str(path), "status": "legacy holds" if row["held"]
                                              else "legacy logical receipt", "logical_released": row.get("bytes")}
                    continue
                if item["id"] in records and "end" not in item:
                    continue
                restoration = row.get("restored")
                lifecycle = row.get("lifecycle", {})
                incomplete_closeout = False
                if "end" not in item:
                    progress = plain(path.with_name("lifecycle.json"))
                    if progress.is_file():
                        lifecycle = json.loads(progress.read_bytes())
                        if lifecycle.get("id") != item["id"]:
                            raise ValueError("Lifecycle progress belongs to another operation")
                        incomplete_closeout = lifecycle.get("phase") == "closing"
                if restoration is not True:
                    for marker in path.parent.glob("restoration-*.json"):
                        if json.loads(plain(marker).read_bytes()).get("restored") is True:
                            restoration = "verified by later recovery"
                            break
                records[item["id"]] = dict(path=str(path), owner=item["owner"], operation=item["operation"],
                    status=row.get("status", "closed" if "end" in item else
                                   "interrupted closeout" if incomplete_closeout else "open or interrupted"),
                    retained_delta=item.get("net_independent", item.get("net_allocated")),
                    scoped_delta=item.get("net_allocated"),
                    released=None if incomplete_closeout else item.get("physical_released", 0),
                    restored=restoration, test_status=row.get("test_status"), reason=item.get("reason"),
                    completed=item.get("completed"), roles={name: role.get("restoration")
                        for name, role in lifecycle.get("roles", {}).items()},
                    manual=lifecycle.get("manual"), dependencies=lifecycle.get("dependencies", []),
                    review=item.get("review"), indicators=item.get("indicators", []))
            except (ValueError, KeyError, OSError, TypeError, AttributeError) as error:
                records[str(path)] = {"path": str(path), "status": "unreadable", "error": str(error)}
    totals = {}
    for entry in records.values():
        if entry.get("retained_delta") is not None:
            owner = entry["owner"]
            totals[owner] = totals.get(owner, 0) + entry["retained_delta"]
    return {"net_by_owner": totals, "operations": sorted(records.values(),
            key=lambda r: -(r.get("retained_delta") or 0))}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("paths", type=Path, nargs="+")
    parser.add_argument("--workspace-gib", type=float, help="Supply an existing measurement if available")
    parser.add_argument("--review-gib", type=float, default=1)
    parser.add_argument("--explain-gib", type=float, default=5)
    parser.add_argument("--workspace-review-gib", type=float, default=525)
    parser.add_argument("--free-review-gib", type=float, default=150)
    parser.add_argument("--replay-map", type=Path, help="Check a JSON source-path mapping against one historical plan")
    args = parser.parse_args()
    if args.replay_map:
        if len(args.paths) != 1:
            parser.error("Specify exactly one plan for --replay-map")
        print(json.dumps(replay(json.loads(args.paths[0].read_bytes()), json.loads(args.replay_map.read_bytes()))))
        raise SystemExit(0)
    report = summarize(args.paths)
    report["review"] = {owner: indicators(size, report=args.review_gib*GIB, explain=args.explain_gib*GIB)
                        for owner, size in report["net_by_owner"].items()}
    report["volume"] = indicators(None, shutil.disk_usage(args.paths[0].absolute().anchor).free,
        None if args.workspace_gib is None else args.workspace_gib*GIB,
        workspace_review=args.workspace_review_gib*GIB, free_review=args.free_review_gib*GIB)
    print(json.dumps(report, indent=2))
