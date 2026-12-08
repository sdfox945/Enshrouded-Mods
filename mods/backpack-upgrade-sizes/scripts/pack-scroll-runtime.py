"""Assemble the dev.32.25 scrollbar bundle from a stock ZIP and a rebuilt DLL."""

import argparse
import hashlib
import json
from pathlib import Path
import zipfile

VERSION = "0.2.0-dev.32.25+20261207.4b32177"
CLIENT_SHA256 = "12360f808cd3116e4169269e7f8ffd012cdb37ed38956c8dbfebf3bc0bb4bc33"
DLL = "kiln/services/kiln-ui.dll"
STOCK_DLL_SHA256 = "183400184af96327509b7eab396fcdb1d3f094500a793fe0e140ae811431536e"
COMPAT = Path(__file__).resolve().parents[1] / "compat/scrollbar"


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def entry(path, component, data):
    return {
        "path": path,
        "size": len(data),
        "sha256": sha256(data),
        "component": component,
        "config": False,
    }


def pack(stock_zip, patched_dll, output):
    patched = patched_dll.read_bytes()
    replacement = {
        DLL: ("core", patched),
        "kiln/sigdb/client.d/backpack-scroll.json": (
            "sigdb-client", (COMPAT / "backpack-scroll-signatures-27093864.json").read_bytes()
        ),
        "kiln/state/backpack-scroll.enable": ("core", (COMPAT / "backpack-scroll.enable").read_bytes()),
    }
    with zipfile.ZipFile(stock_zip) as stock:
        manifest = json.loads(stock.read("kiln-runtime.json"))
        if manifest["version"] != VERSION or manifest["api"] != "0.2.49":
            raise ValueError("Expected the official Windows Kiln dev.32.25 bundle.")
        if sha256(stock.read(DLL)) != STOCK_DLL_SHA256 or patched == stock.read(DLL):
            raise ValueError("Supply the stock bundle and a separately rebuilt scrollbar DLL.")
        manifest["version"] += ".backpack.1"
        manifest["components"] = {
            name: {**part, "sides": ["client"]}
            for name, part in manifest["components"].items()
            if "client" in part["sides"]
        }
        builds = [build for build in manifest["builds"]["client"] if build["sha256"] == CLIENT_SHA256]
        if len(builds) != 1:
            raise ValueError("The stock bundle is missing the tested Steam client record.")
        manifest["builds"] = {"client": builds}
        files = {
            file["path"]: file for file in manifest["files"]
            if file["component"] in manifest["components"]
        }
        if set(files).intersection(replacement) != {DLL}:
            raise ValueError("Unexpected stock runtime contents.")
        files.update({name: entry(name, part, data) for name, (part, data) in replacement.items()})
        manifest["files"] = [files[name] for name in sorted(files)]

        output.mkdir(parents=True, exist_ok=True)
        bundle = output / f"kiln-runtime-{manifest['version']}.zip"
        pending = bundle.with_suffix(".zip.tmp")
        with zipfile.ZipFile(pending, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=3) as target:
            target.writestr("kiln-runtime.json", json.dumps(manifest, indent=2) + "\n")
            for file in manifest["files"]:
                name = file["path"]
                data = replacement[name][1] if name in replacement else stock.read(name)
                if len(data) != file["size"] or sha256(data) != file["sha256"]:
                    raise ValueError(f"Runtime manifest mismatch: {name}")
                target.writestr(name, data)
        pending.replace(bundle)
    print(bundle)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stock_zip", type=Path)
    parser.add_argument("patched_dll", type=Path)
    parser.add_argument("output", type=Path)
    options = parser.parse_args()
    pack(options.stock_zip, options.patched_dll, options.output)
