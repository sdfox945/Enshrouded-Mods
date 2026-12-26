"""Explicit local build and managed validation for the on-hold Embervale HUD project."""
import argparse
import hashlib
import json
import msvcrt
import os
from pathlib import Path
import shutil
import subprocess
import uuid
import xml.etree.ElementTree as ET
import zipfile

PROJECT = Path(__file__).resolve().parents[1]
REPO = PROJECT.parents[1]
SDK = "0.2.0-dev.33.2"
API = "0.2.60"
VERSION = "1.0.0-dev.18+private"
PINNED = {
    f"Kiln.Api.{SDK}.nupkg": "f4c387757f8ef533e851032f60d15c4efb4575a7a0d6f67a77e00887432fe945",
    f"Kiln.Sdk.{SDK}.nupkg": "64865a90ae8fe6525328db9794d318e9bd1978dd182fb0186d876046f8b75ec7",
    f"kiln-runtime-{SDK}.zip": "45dd351f1d5c5c416e78da19cd1030ac926ff1bb0cb53cfb11ad450ed065ea8d",
    "FakeUiTable.cs": "abf4185f448817eb5f73c84e903812c169c972eea8366ca482e35ae091d7481b",
    "FakeHudTypes.cs": "cec016663f25bdbd951ac4a5e9e97b9ee00b8e219f8090d52ddc874234a8f07d",
}


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_pin(path):
    if digest(path) != PINNED[path.name]:
        raise ValueError(f"SHA-256 mismatch for {path.name}")


def check_owned_path(path):
    for item in (path, *path.parents):
        if item.is_symlink() or (item.exists() and
                getattr(item.lstat(), "st_file_attributes", 0) & 0x400):
            raise ValueError(f"Filesystem reference in build path {item}")


def sync_file(source, destination):
    check_owned_path(destination)
    if destination.exists():
        if destination.stat().st_nlink != 1:
            raise ValueError(f"Shared build file {destination}")
        if digest(source) == digest(destination):
            return
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, destination)


def build_inputs():
    files = [PROJECT/name for name in ("EmbervaleHud.csproj", "README.md", "mod-icon.png")]
    for folder in ("src", "tests", "assets"):
        files.extend(p for p in (PROJECT/folder).rglob("*") if p.is_file() and
                     not {"bin", "obj", ".out", "__pycache__"}.intersection(p.relative_to(PROJECT).parts))
    return sorted(files)


def extract_pinned(archive, member, output):
    check_owned_path(output)
    if output.exists() and output.stat().st_nlink != 1:
        raise ValueError(f"Shared dependency {output}")
    data = archive.read(member)
    if not output.exists() or output.read_bytes() != data:
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_bytes(data)


def run_tests(stage, store, log_dir, dll, runtime, kiln_source, sdk_package, command):
    check_pin(runtime)
    source = kiln_source/"managed/tests/Kiln.Ui.Tests"
    for file in ("FakeUiTable.cs", "FakeHudTypes.cs"):
        check_pin(source/file)
    host = store/"host"
    with zipfile.ZipFile(runtime) as archive:
        for member in archive.namelist():
            if member.startswith("kiln/host/") and member.endswith(".dll"):
                extract_pinned(archive, member, host/Path(member).name)
    bake = store/"test-support"
    with zipfile.ZipFile(sdk_package) as archive:
        for file in ("xunit.v3.common.dll", "xunit.v3.core.dll", "Microsoft.Bcl.AsyncInterfaces.dll"):
            extract_pinned(archive, "bake/"+file, bake/file)

    drivers = stage/"tests/managed"
    for name in ("Panel", "Classic"):
        command(["build", f"{name}Tests.csproj", "-c", "Release", "-p:UseSharedCompilation=false",
                 f"-p:KilnHost={host}", f"-p:KilnUiTest={source}", f"-p:KilnBakeTools={bake}"],
                drivers/name, log_dir/f"build-{name}.log")

    panel = drivers/"Panel/bin/Release/net10.0-windows/Kiln.Ui.Tests.dll"
    classic = drivers/"Classic/bin/Release/net10.0/Kiln.Ui.Tests.dll"
    counts = {}
    fixtures = drivers/"Panel/fixtures"

    def invoke(mode, folder):
        result = log_dir/(mode+".log")
        command([panel, log_dir/folder, dll, mode], drivers/"Panel", result)
        counts[mode] = result.read_text(encoding="utf8").count("PASS ")
        if not counts[mode]:
            raise ValueError(f"No assertions in {mode}")

    for mode in ("first","restart","data"):
        invoke(mode,"editor")
    for mode in ("independent","studio","studio-restart","player","player-restart",
                 "effects","transport","presets","objects","combat","bench","gallery"):
        invoke(mode,mode.removesuffix("-restart"))
    for mode, files in (("legacy", ("panel-opacity-v1.json","_hud-layout.json")),
                        ("upgrade", ("layouts-v1.json",))):
        profile = log_dir/mode/"profile"
        profile.mkdir(parents=True)
        for file in files:
            shutil.copyfile(fixtures/file, profile/file)
        invoke(mode,mode)

    out = log_dir/"classic"
    out.mkdir()
    classic_log = log_dir/"classic.log"
    command([classic,host,dll,out], drivers/"Classic", classic_log)
    counts["classic"] = classic_log.read_text(encoding="utf8").count("PASS ")
    for file in ("legacy-schema.json","wire.json","draw.json"):
        if digest(out/file) != digest(drivers/"Classic"/file):
            raise ValueError(f"Classic regression in {file}")
    return counts


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("Build","Lab","Test"))
    parser.add_argument("--sdk-feed", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=PROJECT/".out")
    parser.add_argument("--runtime-bundle", type=Path)
    parser.add_argument("--kiln-source", type=Path)
    args = parser.parse_args()
    feed = args.sdk_feed.resolve(strict=True)
    if args.mode=="Test" and (args.runtime_bundle is None or args.kiln_source is None):
        parser.error("Test requires --runtime-bundle and --kiln-source")
    output = args.output.absolute()
    check_owned_path(output)
    if output == PROJECT or output.is_relative_to(PROJECT) and not output.is_relative_to(PROJECT/".out"):
        raise ValueError("Use .out or a separate build output")
    if (output/"kiln").exists() or (output/".git").exists():
        raise ValueError("Use a dedicated build output directory")

    for name in (f"Kiln.Api.{SDK}.nupkg", f"Kiln.Sdk.{SDK}.nupkg"):
        check_pin(feed/name)
    output.mkdir(parents=True, exist_ok=True)
    signature = output/"embervale-hud-build.json"
    lock = output/"embervale-hud-build.lock"
    check_owned_path(lock)
    check_owned_path(signature)
    if lock.exists() and lock.stat().st_nlink != 1:
        raise ValueError("Shared build lock")
    with lock.open("a+b", buffering=0) as lease:
        if not lock.stat().st_size:
            lease.write(b"\0")
        lease.seek(0)
        msvcrt.locking(lease.fileno(), msvcrt.LK_NBLCK, 1)
        if not signature.exists():
            if set(output.iterdir()) != {lock}:
                raise ValueError("Use a fresh or previously initialized Embervale build output")
            signature.write_text(json.dumps({"id":"embervale-hud","source":str(PROJECT)}), encoding="utf8")
        elif json.loads(signature.read_text(encoding="utf8")) != {"id":"embervale-hud","source":str(PROJECT)}:
            raise ValueError("Build output belongs to another checkout")
        build(args, feed, output)


def build(args, feed, output):
    dotnet = shutil.which("dotnet")
    if dotnet is None:
        raise ValueError("Put the .NET 10 SDK on PATH")
    env = dict(os.environ, DOTNET_CLI_HOME=str(output/"dotnet-home"),
               NUGET_PACKAGES=str(output/"nuget"), DOTNET_NOLOGO="1",
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1")
    env.pop("EMBERVALE_HUD_WIP_ROOT", None)
    version = subprocess.check_output([dotnet,"--version"], cwd=output, env=env, text=True).strip()
    if not version.startswith("10."):
        raise ValueError("Use a .NET 10 SDK")
    sources = build_inputs()
    # Keep incremental files for matching layouts. A changed file list gets a clean compile view.
    identity = "\n".join([version,"Lab" if args.mode == "Lab" else "Build",str(feed),
                          *(p.relative_to(PROJECT).as_posix() for p in sources)])
    stage = output/"incremental"/hashlib.sha256(identity.encode()).hexdigest()[:20]
    mod = stage/"mods/embervale-hud"
    for source in sources:
        sync_file(source, mod/source.relative_to(PROJECT))
    sync_file(REPO/"LICENSE", stage/"LICENSE")
    config_file = mod/"NuGet.Config"
    check_owned_path(config_file)
    if config_file.exists() and config_file.stat().st_nlink != 1:
        raise ValueError("Shared staged NuGet config")
    config = ET.parse(PROJECT/"NuGet.Config")
    config.find("./packageSources/add").set("value",str(feed))
    xml = ET.tostring(config.getroot(),encoding="utf-8")
    if not config_file.exists() or config_file.read_bytes()!=xml:
        config_file.write_bytes(xml)
    all_logs = output/"checks"
    all_logs.mkdir(exist_ok=True)
    check_owned_path(all_logs)
    evidence = all_logs/uuid.uuid4().hex
    evidence.mkdir()
    print(f"Evidence directory {evidence}", flush=True)

    def command(parts, directory, logfile):
        with logfile.open("xb") as stream:
            result = subprocess.run([dotnet,*map(str,parts)], cwd=directory, env=env,
                                    stdout=stream, stderr=subprocess.STDOUT, timeout=180)
        if result.returncode:
            print(logfile.read_text(encoding="utf8",errors="replace")[-6000:])
            raise RuntimeError(f"Build or validation failed. See {logfile}")

    flags = ["-p:EmbervalePrivate=true","-p:UseSharedCompilation=false"]
    if args.mode=="Lab":
        flags.append("-p:EmbervaleHudLabTests=true")
    command(["build","EmbervaleHud.csproj","-c","Release",*flags], mod, evidence/"build.log")
    release = mod/"bin/Release/net10.0"
    manifest = json.loads((release/"kiln.mod.json").read_text(encoding="utf-8-sig"))
    expected = {"id":"embervale-hud", "name":"Embervale HUD", "version":VERSION,
                "apiVersion":API, "side":"both", "entryAssembly":"EmbervaleHud.dll"}
    if any(manifest.get(k)!=v for k,v in expected.items()) or {"clients","updates","dependencies"} & manifest.keys():
        raise ValueError("Independent manifest mismatch")
    dll = release/"EmbervaleHud.dll"
    summary = {"manifest":manifest,"assembly_sha256":digest(dll),"dotnet":version}
    print(f"{manifest['id']} {VERSION}, Mod API {API}. Build output {release}")
    if args.mode=="Test":
        counts = run_tests(mod, stage, evidence, dll, args.runtime_bundle.resolve(strict=True),
                           args.kiln_source.resolve(strict=True),feed/f"Kiln.Sdk.{SDK}.nupkg",command)
        summary["assertions"] = counts
        print(f"{sum(counts.values())} managed assertions passed")
    (evidence/"summary.json").write_text(json.dumps(summary,indent=2),encoding="utf8")


if __name__=="__main__":
    main()
