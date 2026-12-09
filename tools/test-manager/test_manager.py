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
        self.file.close()


class Transaction:
    def __init__(self, root, run):
        self.root, self.run = root, run
        self.record = run / "transaction.json"

    def prepare(self, rels):
        rows = [{"path": rel, "baseline": fingerprint(scoped(self.root, rel), independent=True)}
                for rel in rels]
        write(self.record, rows)
        for row in rows:
            orig = scoped(self.root, row["path"])
            saved = scoped(self.run / "baseline", row["path"])
            if row["baseline"] is not None:
                saved.parent.mkdir(parents=True, exist_ok=True)
                orig.rename(saved)

    def restore(self, allowed=None):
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
                if saved.exists():
                    require(fingerprint(saved, independent=True) == row["baseline"],
                            f"Original baseline changed: {saved}")
                    saved.rename(orig)
            require(fingerprint(orig, independent=True) == row["baseline"],
                    f"Baseline restoration differs at {orig}")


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


def run_server(workspace, config, profile, root, exe, run, result_root):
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
        write(root / "enshrouded_server.json", settings)
        admin = run / "baseline/kiln/mods/kiln-admin"
        if admin.is_dir():
            copy(admin, root / "kiln/mods/kiln-admin")
        for source, destination in chosen:
            copy(source, scoped(root, destination))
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
        output["baseline_restored"] = True
        write(run / "summary.json", output)
    return output


def run_cook(workspace, config, profile, root, run):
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
        output["baseline_restored"] = True
        write(run / "summary.json", output)
    return output


def suite(workspace, config, testing, names, profiles, marker):
    server, root, exe = environment(workspace, config, "server")
    require(server["runtime_qualified"], "Server deployment is not authorized in configuration")
    require(root.stat().st_dev == testing.stat().st_dev, "Recovery must be on the same volume")
    assert_targets_idle(workspace, config)
    for name in names:
        profile = profiles[name]
        require(profile["mode"] in {"server", "cook"}, f"Profile needs separate client qualification: {name}")
        target, target_root, _ = environment(workspace, config, "cook") if profile["mode"] == "cook" else (server, root, exe)
        require(profile["runtime"] == target["runtime"] and target_root.stat().st_dev == testing.stat().st_dev,
                f"Runtime pin or volume differs: {name}")
    verify_files(root, server["immutable"])
    results_root = testing / "results"
    batch = results_root / (datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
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
            records[name] = run_cook(workspace, config, profile, target_root, run)
            verify_files(target_root, target["immutable"])
        else:
            records[name] = run_server(workspace, config, profile, root, exe, run, batch)
    verify_files(root, server["immutable"])
    write(batch / "suite.json", records)
    write(marker, {**read(marker), "active": False, "closed": utc()})
    print(json.dumps({"run": str(batch), "results": records}, indent=2))
    for name, result in records.items():
        if result.get("error"):
            return True
        if profiles[name]["mode"] == "server" and (
            not result["startup"] or result["registration_findings"]
            or any(y["exit"] or y["failed"] or not y["passed"] for y in result["tests"])
            or not set(profiles[name].get("expected_loaded", [])) <= set(result["loaded"])
            or not set(profiles[name].get("expected_native", [])) <= set(result["native_loaded"])
        ):
            return True
    return False


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, required=True)
    parser.add_argument("--execute", action="store_true")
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
    with Lease(scoped(lease_dir, "pair.lock")):
        state = read(marker) if marker.exists() else {}
        if args.command == "recover":
            require(state.get("active"), "There is no interrupted run to restore")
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
            print("Scoped baseline restored and verified")
            return 0
        require(not state.get("active"), "An interrupted run needs explicit recovery")
        require(bool(args.profiles) and len(args.profiles) == len(set(args.profiles)), "Provide unique explicit profiles")
        return int(suite(workspace, config, testing, args.profiles, profiles, marker))


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (Blocked, OSError, KeyError, ValueError, subprocess.SubprocessError) as error:
        print(f"Blocked: {error}", file=sys.stderr)
        raise SystemExit(1)
