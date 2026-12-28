# SPDX-License-Identifier: MIT
"""Offline Embervale builds. Only successful jobs may release their explicitly recorded copies."""
import argparse
import ctypes
import hashlib
import io
import json
import os
import platform
import re
import shutil
import subprocess
import sys
import time
import uuid
import zipfile
from contextlib import ExitStack, contextmanager
from pathlib import Path
from xml.sax.saxutils import quoteattr

MOD = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(MOD.parents[1] / "tools/test-manager"))
import test_manager as storage

OUT = MOD / ".out"
CLIENT_SDK = "0.2.0-dev.33.26"
RELAY_SDK = "0.2.0-dev.32.37"
PYTHON_SHA = "52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964"
RELAY_FILES = ("MinimapRoster", "WorldLootChest", "WorldLootChestRelay", "DungeonPickupRelay",
               "AnimalMarkerRelay", "QuestMarkers", "ExplorationRelay")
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
        self.report = {"mode": mode, "started": storage.utc(), "inputs": {}, "cache": {}, "outputs": {}}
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
                for name, sha in report["outputs"].items():
                    storage.require(storage.sha(storage.clean_path(Path(name))) == sha, "Final archive changed")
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


def compile_inputs(args, host, sdk=None):
    info = {
        "configuration": "Release/net10.0", "machine": platform.machine(),
        "platform": os.environ.get("Platform", ""), "os": platform.platform(),
        "dotnet": str(args.dotnet), "version": subprocess.check_output([args.dotnet, "--version"], text=True).strip(),
        "tool_sha256": storage.sha(args.dotnet), "host": str(host),
        "assemblies": hashes(host.glob("*.dll")), "props": storage.sha(MOD / "Directory.Build.props"),
    }
    storage.require(str(host / "Kiln.Api.dll") in info["assemblies"], f"Missing host assemblies: {host}")
    if sdk:
        info.update(sdk=sdk, feed=str(args.feed), packages=hashes(args.feed.rglob("*.nupkg")),
                    template=storage.sha(MOD / "scripts/Edition.csproj.in"))
        storage.require(info["packages"], "Empty Kiln feed")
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


def sync(path, data):
    if not path.exists() or path.read_bytes() != data:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)


def package_inputs(role, args):
    files = {"mod-icon.png": MOD / "client/mod-icon.png", "LICENSE.txt": MOD / "LICENSE.txt",
             "THIRD-PARTY-NOTICES.txt": MOD / "THIRD-PARTY-NOTICES.txt"}
    if role == "client":
        files["kiln.programs.json"] = MOD / "client/kiln.programs.json"
        art = MOD / "client/art"
        for path in art.rglob("*"):
            storage.identity(path)
            if path.is_file():
                files[path.relative_to(art.parent).as_posix()] = path
        files["dungeon-tool/Generate-DungeonFloors.py"] = MOD / "scripts/Generate-DungeonFloors.py"
        files["dungeon-tool/python-3.14.11-embed-amd64.zip"] = args.python_archive
        files["dungeon-tool/kfc/KILN-LICENSE.txt"] = args.kfc.parents[1] / "LICENSE"
        for stem in KFC_FILES:
            files[f"dungeon-tool/kfc/{stem}.py"] = args.kfc / "kfc" / (stem + ".py")
    return files


def check_zip(archive, expected):
    with zipfile.ZipFile(archive) as z:
        storage.require(len(z.namelist()) == len(expected) and set(z.namelist()) == set(expected),
                        f"Unexpected package contents: {z.namelist()}")
        for name, sha in expected.items():
            storage.require(hashlib.sha256(z.read(name)).hexdigest() == sha, f"Package mismatch: {name}")


def managed(job, args, role):
    client = role == "client"
    host = args.client_host if client else args.server_host
    sdk = CLIENT_SDK if client else RELAY_SDK
    version = args.client_version if client else args.relay_version
    manifest = storage.read(MOD / role / "kiln.mod.json")
    assembly = "EmbervaleMinimap.dll" if client else "EmbervaleMinimap.Server.dll"
    storage.require(manifest["entryAssembly"] == assembly and manifest["side"] == role, "Unexpected edition manifest")
    project_name = Path(assembly).stem + ".csproj"
    api = manifest["apiVersion"]
    mod_id = "kiln-fog-minimap" if client else "embervale-minimap-server"
    storage.require(manifest["id"] == mod_id, "Unexpected minimap ID")
    services = ("Client;Content;Creatures;Gameplay;Map;Markers;Network;Time;Players;Quests;Spawn;Taming;World;Ui"
                if client else "Client;Creatures;Gameplay;Network;Time;Players;Quests;Spawn;Taming;World")
    description = ("A customizable minimap with native exploration fog, loot chest markers and optional multiplayer player tracking."
                   if client else "Optional dedicated-server relay for player and animal markers, pickup status, and opt-in shared exploration.")
    template = (MOD / "scripts/Edition.csproj.in").read_text(encoding="utf-8")
    project = template.format(sdk, version, mod_id, manifest["name"], description, role, services, api)
    files = package_inputs(role, args)
    sources = list((MOD / "client").glob("*.cs")) if client else [
        *(MOD / "client" / (stem + ".cs") for stem in RELAY_FILES), MOD / "server/EmbervaleMinimapRelayMod.cs"]
    inputs = compile_inputs(args, host, sdk)
    inputs["members"] = sorted([*files, *(p.name for p in sources)])
    original = hashes([*sources, *files.values(), MOD / role / "kiln.mod.json"])
    job.report["inputs"].update(original)
    stage = job.root / role
    stage.mkdir()
    packages = job.root / "packages"
    package = packages / f"{mod_id}-{version}.kiln"
    with lane(job, role, inputs) as (tree, previous, record):
        config = ('<configuration><config><add key="globalPackagesFolder" value=' + quoteattr(str(tree / "nuget")) +
                  '/></config><packageSources><clear/><add key="kiln-sdk" value=' + quoteattr(str(args.feed)) +
                  '/></packageSources></configuration>')
        sync(tree / "NuGet.Config", config.encode())
        src = tree / role
        sync(src / project_name, project.encode())
        for file in sources:
            sync(src / file.name, file.read_bytes())
        for name, file in files.items():
            sync(src / name, file.read_bytes())
        record["source"] = digest([original, project])
        env = dict(os.environ, NUGET_PACKAGES=str(tree / "nuget"))
        command = [args.dotnet, "build", src / project_name, "-c", "Release", "-t:KilnPack",
                   f"-p:KilnPackageOutputPath={packages}", f"-p:EditionKilnHostDir={host}", "--disable-build-servers"]
        if previous and previous["source"] == record["source"]:
            command.append("--no-restore")
        job.run(command, env)
        # Check the actual restored bytes even when an SDK resolver found a global fallback.
        for name in ("kiln.sdk", "kiln.api"):
            restored = tree / "nuget" / name / sdk / f"{name}.{sdk}.nupkg"
            storage.require(storage.sha(restored) in inputs["packages"].values(), f"Unexpected {name} package")
        storage.require(original == hashes(map(Path, original)) and
                        compile_inputs(args, host, sdk) == {k: v for k, v in inputs.items() if k != "members"},
                        "Edition inputs changed while compiling")
        binaries = list((src / "bin").rglob(assembly))
        storage.require(len(binaries) == 1, "Expected one compiled assembly")
        binary = binaries[0]
        record["compiled_mtime_ns"] = binary.stat().st_mtime_ns
        expected = {name: original[str(path)] for name, path in files.items()}
        expected[assembly] = storage.sha(binary)
        expected["kiln.mod.json"] = storage.sha(binary.with_name("kiln.mod.json"))
        if client:
            # KilnPrograms rewrites the JSON formatting even without generated declarations.
            programs = binary.with_name("kiln.programs.json")
            storage.require(storage.read(programs) == storage.read(files[programs.name]), "Changed client programs")
            expected[programs.name] = storage.sha(programs)
        check_zip(package, expected)
        meta = storage.read(binary.with_name("kiln.mod.json"))
        storage.require((meta["id"], meta["version"], meta["side"], meta["clients"], meta["apiVersion"],
                         meta["entryAssembly"]) == (mod_id, version, role, "none", api, assembly), "Wrong Kiln manifest")
        record["manifest"] = meta
        # KilnPack privately sets its stage inside obj and clears it on the next run.
        # Detach this exact, fully verified stage before returning the lane to another writer.
        pack = src / "obj" / binary.parent.relative_to(src / "bin") / "kilnpack"
        storage.require(inventory(pack) == expected, "Unexpected SDK staging files")
        pack.rename(storage.clean_path(stage / "pack"))
        for name, sha in expected.items():
            job.record(stage / "pack" / name, sha)
        package_sha = storage.sha(package)
        check_zip(package.with_suffix(".zip"), {package.name: package_sha})
        job.record(package, package_sha)
        job.record(package.with_suffix(".zip"), storage.sha(package.with_suffix(".zip")))
        return package


def native_bundle(job, args, package):
    native = MOD / "native"
    meta = storage.read(native / "native.json")
    if args.support_version:
        meta["version"] = args.support_version
    folder = job.root / "native"
    folder.mkdir()
    dll = folder / meta["dlls"][0]
    storage.require(dll.parent == folder and dll.name == "EmbervaleMinimap.ClientSupport.dll", "Invalid companion path")
    script = MOD / "scripts/Build-ClientSupport.ps1"
    inputs = hashes([script, args.compiler, *native.glob("*.*"), *(p for p in args.abi.rglob("*") if p.is_file())])
    job.report["inputs"].update(inputs)
    job.run([args.pwsh, "-NoProfile", "-File", script, "-KilnNativeAbi", args.abi,
             "-OutputDirectory", folder, "-Compiler", args.compiler])
    storage.require(hashes(map(Path, inputs)) == inputs, "Native inputs changed while compiling")
    # Resolve exports without invoking the mod or initializing a game session.
    library = ctypes.WinDLL(str(dll), winmode=1)
    try:
        for symbol in [meta["init"], "minimap_character_name", "minimap_weather", "minimap_read_game_terrain",
                       "minimap_read_detail_heights", "minimap_read_map_icon", "minimap_lore_progress"]:
            getattr(library, symbol)
    finally:
        ctypes.windll.kernel32.FreeLibrary(ctypes.c_void_p(library._handle))
    job.report["support"] = meta["version"]
    for name in [dll.name, "client_support.obj", "game_terrain.obj", "lore_progress.obj",
                 "client_support.exp", "client_support.lib"]:
        path = folder / name
        if path.exists():
            job.record(path, storage.sha(path))
    support = "embervale-minimap-client-support/"
    payload = {package.name: package}
    for name, path in package_inputs("server", args).items():
        payload[support + name] = path
    payload[support + dll.name] = dll
    manifest = json.dumps(meta, indent=2).encode() if args.support_version else (native / "native.json").read_bytes()
    archive = job.root / f"Embervale-Minimap-{args.client_version}-Kiln-Client.zip"
    expected = {name: storage.sha(path) for name, path in payload.items()}
    expected[support + "native.json"] = hashlib.sha256(manifest).hexdigest()
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED) as z:
        for name, path in payload.items():
            z.write(path, name)
        z.writestr(support + "native.json", manifest)
    check_zip(archive, expected)
    job.record(archive, storage.sha(archive))
    return archive


def edition(job, args):
    storage.require(storage.sha(args.python_archive) == PYTHON_SHA,
                    "Provide the verified official Python 3.14.11 Windows x64 embeddable archive.")
    for version in [args.client_version, args.relay_version, args.support_version]:
        if version:
            storage.require(re.fullmatch(r"\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?", version),
                            "Invalid version")
    output = storage.clean_path(args.output)
    storage.require(not any(output.is_relative_to(OUT / name) for name in ("incremental", "jobs")),
                    "Choose an output outside the private cache and staging folders")
    targets = [output / f"Embervale-Minimap-{args.client_version}-Kiln-Client.zip"]
    if args.server_host:
        targets.append(output / f"Embervale-Minimap-{args.relay_version}-Kiln-Dedicated-Server.zip")
    for path in targets:
        storage.require(not storage.clean_path(path).exists(), f"An archive already exists at {path}")
    client = managed(job, args, "client")
    relay = managed(job, args, "server") if args.server_host else None
    archives = [native_bundle(job, args, client)]
    if relay:
        archives.append(relay.with_suffix(".zip"))
    storage.require(hashes(map(Path, job.report["inputs"])) == job.report["inputs"],
                    "Build inputs changed before delivery")
    output.mkdir(parents=True, exist_ok=True)
    with exclusive(OUT / ("delivery-" + digest(str(output).casefold())[:24] + ".lock")):
        deliver(job, archives, targets)


def deliver(job, archives, targets):
    for path in targets:
        storage.require(not storage.clean_path(path).exists(), f"An archive already exists at {path}")
    # Stage on the destination volume. Windows rename refuses an existing file, even in a competing build.
    staged = []
    for source, target in zip(archives, targets, strict=True):
        temp = target.with_name(f".{target.name}.{job.root.name}.tmp")
        with source.open("rb") as src, temp.open("xb") as dst:
            shutil.copyfileobj(src, dst)
        sha = job.copies[source][1]
        storage.require(storage.sha(temp) == sha, f"Copy mismatch: {target}")
        staged.append((temp, target, sha))
    for temp, target, sha in staged:
        temp.rename(target)
        storage.require(storage.sha(target) == sha, f"Final archive mismatch: {target}")
        job.report["outputs"][str(target)] = sha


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
    parser.add_argument("mode", choices=("edition", "checks"))
    parser.add_argument("--dotnet", type=Path, required=True)
    parser.add_argument("--client-host", type=Path, required=True)
    for path in ("server-host", "feed", "abi", "kfc", "python-archive",
                 "compiler", "pwsh", "output", "catalog", "support"):
        parser.add_argument("--" + path, type=Path)
    for role in ("client", "relay", "support"):
        parser.add_argument("--" + role + "-version")
    parser.add_argument("--keep-generated", action="store_true")
    args = parser.parse_args()
    if args.support and not args.catalog:
        parser.error("--support requires --catalog")
    job = Job(args.mode, args.keep_generated)
    try:
        if args.mode == "edition":
            edition(job, args)
        else:
            checks(job, args)
    except Exception as error:
        job.report.update(passed=False, error=str(error))
        if storage.identity(storage.clean_path(job.root)) == job.owner:
            storage.write(job.root / "result.json", job.report)
        raise
    job.finish()


if __name__ == "__main__":
    main()
