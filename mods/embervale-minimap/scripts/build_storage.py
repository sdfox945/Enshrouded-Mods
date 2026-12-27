# SPDX-License-Identifier: MIT
"""Offline Embervale checks. Only successful jobs may release their explicitly recorded copies."""
import argparse
import hashlib
import io
import json
import os
import platform
import subprocess
import sys
import time
import uuid
import zipfile
from contextlib import ExitStack, contextmanager
from pathlib import Path

MOD = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(MOD.parents[1] / "tools/test-manager"))
import test_manager as storage

OUT = MOD / ".out"
PYTHON_SHA = "52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964"
KFC_FILES = ("__init__", "archive", "blob", "mapmarkers", "pe", "refl", "util", "voxeltile", "voxelworld")


def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True).encode()).hexdigest()


def hashes(paths):
    return {str(path): storage.sha(path) for path in sorted(paths)}


def inventory(root):
    """Only a previously successful, unchanged, independent tree can become writable again."""
    entries = {}
    pending = [storage.clean_path(root)]
    while pending:
        for path in pending.pop().iterdir():
            storage.identity(path)
            if path.is_dir():
                pending.append(path)
            else:
                storage.independent(path)
                entries[path.relative_to(root).as_posix()] = storage.sha(path)
    return entries


@contextmanager
def exclusive(path):
    # Separate OS locks for offline build lanes. Never acquire or modify the runtime pair marker.
    deadline = time.monotonic() + 180
    with ExitStack() as locks:
        while True:
            storage.clean_path(path)
            if path.exists():
                storage.independent(path)
            try:
                locks.enter_context(storage.Lease(path))
                break
            except storage.Blocked:
                if time.monotonic() >= deadline:
                    raise TimeoutError(f"Build cache busy: {path}")
                time.sleep(0.25)
        yield


class Job:
    def __init__(self, mode, keep):
        self.root = storage.clean_path(OUT / "jobs" / (mode + "-" + uuid.uuid4().hex))
        self.root.mkdir(parents=True)
        self.owner = storage.identity(self.root)
        self.keep = keep
        self.report = {"mode": mode, "started": storage.utc(), "inputs": {}, "cache": {}}
        self.copies = {}
        print(f"Embervale job: {self.root}", flush=True)

    def run(self, command, env=None):
        self.report.setdefault("commands", []).append(list(map(str, command)))
        storage.write(self.root / "inputs.json", self.report)
        with (self.root / "build.log").open("ab") as log:
            with subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env) as process:
                with process.stdout as stream:
                    for line in stream:
                        log.write(line)
                        print(line.decode(errors="replace").rstrip(), flush=True)
                if process.wait():
                    raise subprocess.CalledProcessError(process.returncode, command)

    def record(self, path, expected):
        storage.require(path.is_relative_to(self.root), "Unexpected staging path")
        self.copies[path] = storage._checked_copy(path, expected), expected

    def finish(self):
        report = self.report
        report.update(passed=True, completed=storage.utc(), keep_generated=self.keep)
        report["staging"] = {str(p.relative_to(self.root)): sha for p, (_, sha) in self.copies.items()}
        storage.require(storage.identity(storage.clean_path(self.root)) == self.owner, "Job root replaced")
        storage.write(self.root / "result.json", report)
        summary = {"removed": 0, "bytes": 0, "held": []}
        try:
            if not self.keep:
                storage.require(storage.identity(storage.clean_path(self.root)) == self.owner, "Job root replaced")
                storage.require(report == storage.read(self.root / "result.json"), "Evidence changed")
                plan = [storage._checked_copy(path, sha, original[1])
                        for path, (original, sha) in self.copies.items()]
                storage._release_files(self.root, plan, summary)
        except Exception as error:
            summary["held"].append(str(error))
        try:
            storage.write(self.root / "housekeeping.json", summary)
        except OSError as error:
            summary["held"].append(str(error))
        if summary["held"]:
            print(f"Build passed. Housekeeping held in {self.root}: {summary['held']}", file=sys.stderr)


def compile_inputs(args, host):
    info = {
        "configuration": "Release/net10.0", "machine": platform.machine(),
        "platform": os.environ.get("Platform", ""), "os": platform.platform(),
        "dotnet": str(args.dotnet), "version": subprocess.check_output([args.dotnet, "--version"], text=True).strip(),
        "tool_sha256": storage.sha(args.dotnet), "host": str(host),
        "assemblies": hashes(host.glob("*.dll")), "props": storage.sha(MOD / "Directory.Build.props"),
    }
    storage.require(str(host / "Kiln.Api.dll") in info["assemblies"], f"Missing host assemblies: {host}")
    return info


@contextmanager
def lane(job, role, inputs):
    # One writer, including the interval between compilation and package verification.
    key = role + "-" + digest(inputs)[:24]
    parent = storage.clean_path(OUT / "incremental")
    parent.mkdir(parents=True, exist_ok=True)
    with exclusive(parent / (key + ".lock")):
        slot = 0
        while True:
            base = storage.clean_path(parent / f"{key}-{slot}")
            tree = base / "build"
            ready = base / "verified.json"
            if not base.exists():
                tree.mkdir(parents=True)
                previous = None
                break
            if storage.clean_path(ready).is_file():
                storage.independent(ready)
                try:
                    previous = storage.read(ready)
                    valid = previous["key"] == digest(inputs) and inventory(tree) == previous["files"]
                except (OSError, ValueError, TypeError, KeyError, storage.Blocked):
                    valid = False
                if valid:
                    # Losing the process at any point after this leaves the entire slot reserved for diagnosis.
                    ready.rename(job.root / (role + "-previous.json"))
                    break
                print(f"Retaining changed cache {base}", file=sys.stderr)
            slot += 1
        record = {"path": str(base), "reused": previous is not None, "identity": inputs}
        job.report["cache"][role] = record
        storage.write(job.root / "inputs.json", job.report)
        yield tree, previous, record
        files = inventory(tree)
        storage.write(ready, {"key": digest(inputs), "files": files, "source": record["source"]})


def record_extracted_tools(job, package):
    # Only the offline tests' fresh cold/warm caches qualify. Layouts and diagnostic fixtures remain.
    with zipfile.ZipFile(package) as outer:
        archive = outer.read("dungeon-tool/python-3.14.11-embed-amd64.zip")
        storage.require(hashlib.sha256(archive).hexdigest() == PYTHON_SHA, "Unknown test Python payload")
        with zipfile.ZipFile(io.BytesIO(archive)) as embedded:
            tools = {entry.filename: hashlib.sha256(embedded.read(entry)).hexdigest()
                     for entry in embedded.infolist() if not entry.is_dir()}
        for name in ["Generate-DungeonFloors.py", *(f"kfc/{stem}.py" for stem in KFC_FILES)]:
            tools[name] = hashlib.sha256(outer.read("dungeon-tool/" + name)).hexdigest()
    for mode in ("cold", "warm"):
        cache = job.root / "fixtures" / f"{mode}-floor-cache" / "dungeon-floor-cache"
        root = storage.clean_path(cache / "tools-20261218-2")
        if not root.is_dir():
            continue
        for name, sha in tools.items():
            job.record(storage.scoped(root, name), sha)


def checks(job, args):
    project = MOD / "tests/EmbervaleMinimap.Checks.csproj"
    inputs = compile_inputs(args, args.client_host)
    inputs["project"] = storage.sha(project)
    sources = hashes([project, *(MOD / "client").glob("*.cs"), *(MOD / "tests").glob("*.cs"),
                      *(p for p in (MOD / "client/art").rglob("*") if p.is_file()), MOD / "client/kiln.programs.json"])
    job.report["inputs"].update(sources)
    params = [job.root / "terrain.rgba", job.root / "fixtures"]
    params[0].write_bytes(bytes([144]) * (1280 * 1280 * 4))
    job.record(params[0], storage.sha(params[0]))
    job.report["atlas"] = "1280 x 1280 RGBA, every byte 144"
    for path in [args.catalog, args.support]:
        if path:
            job.report["inputs"][str(path)] = storage.sha(path)
            params.append(path)
    for name in ("EMBERVALE_TEST_DUNGEON_PACKAGE", "EMBERVALE_TEST_GAME", "EMBERVALE_HALL_TEST_LAYOUT"):
        if os.getenv(name):
            path = Path(os.environ[name])
            if name == "EMBERVALE_TEST_GAME":
                path = path / "enshrouded.kfc"
            job.report["inputs"][str(path)] = storage.sha(path)
    with lane(job, "checks", inputs) as (tree, previous, record):
        record["source"] = digest(sources)
        command = [args.dotnet, "build", project, "-c", "Release", "--artifacts-path", tree,
                   f"-p:KilnHostDir={args.client_host}", "--disable-build-servers"]
        if previous:
            command.append("--no-restore" if previous["source"] == record["source"] else "--no-incremental")
        job.run(command)
        dll = tree / "bin/EmbervaleMinimap.Checks/release/EmbervaleMinimap.Checks.dll"
        record["compiled_mtime_ns"] = dll.stat().st_mtime_ns
        record["assembly"] = storage.sha(dll)
        job.run([args.dotnet, dll, *params])
        storage.require(job.report["inputs"] == hashes(map(Path, job.report["inputs"])),
                        "Check inputs changed during verification")
        storage.require(compile_inputs(args, args.client_host) == {k: v for k, v in inputs.items() if k != "project"},
                        "Check dependencies changed during verification")
    if os.getenv("EMBERVALE_TEST_DUNGEON_PACKAGE") and os.getenv("EMBERVALE_TEST_GAME") and not job.keep:
        try:
            record_extracted_tools(job, Path(os.environ["EMBERVALE_TEST_DUNGEON_PACKAGE"]))
        except (OSError, ValueError, KeyError, storage.Blocked, zipfile.BadZipFile) as error:
            job.keep = True
            job.report["extraction_hold"] = str(error)
            print(f"Preserved test extraction for review: {error}", file=sys.stderr)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=("checks",))
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--client-host", type=Path, required=True)
    parser.add_argument("--catalog", type=Path)
    parser.add_argument("--support", type=Path)
    parser.add_argument("--keep-generated", action="store_true")
    args = parser.parse_args()
    if args.support and not args.catalog:
        parser.error("--support requires --catalog")
    job = Job(args.mode, args.keep_generated)
    try:
        checks(job, args)
    except Exception as error:
        job.report.update(passed=False, error=str(error))
        if storage.identity(storage.clean_path(job.root)) == job.owner:
            storage.write(job.root / "result.json", job.report)
        raise
    job.finish()


if __name__ == "__main__":
    main()
