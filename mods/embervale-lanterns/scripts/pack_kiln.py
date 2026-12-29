"""Convert the SDK's Embervale Lanterns folder ZIP to a root-manifest .kiln archive."""

import argparse
import json
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("zip", type=Path, help="Embervale Lanterns folder ZIP from KilnPack")
    args = parser.parse_args()
    if args.zip.suffix.lower() != ".zip":
        parser.error("expected a folder ZIP")

    prefix = "embervale-lanterns/"
    output = args.zip.with_suffix(".kiln")
    with ZipFile(args.zip) as source:
        paths = {}
        for entry in source.infolist():
            if entry.is_dir():
                continue
            name = entry.filename
            if not name.startswith(prefix):
                parser.error(f"file outside the embervale-lanterns folder: {name}")
            relative = name.removeprefix(prefix)
            if "\\" in relative or ":" in relative or any(
                part in ("", ".", "..") for part in relative.split("/")
            ):
                parser.error(f"invalid payload path: {name}")
            key = relative.casefold()
            if key in paths or key.startswith("assets/cooked/"):
                parser.error(f"duplicate path or cooked asset: {name}")
            paths[key] = relative

        if paths.get("kiln.mod.json") != "kiln.mod.json":
            parser.error("missing embervale-lanterns/kiln.mod.json")
        manifest = json.loads(source.read(prefix + "kiln.mod.json"))
        if manifest.get("id") != "embervale-lanterns":
            parser.error("the manifest must identify Embervale Lanterns")

        payload = {path: source.read(prefix + path) for path in paths.values()}
        with ZipFile(output, "x", compression=ZIP_DEFLATED, compresslevel=9) as package:
            for path, data in payload.items():
                package.writestr(path, data)

    print(output)


if __name__ == "__main__":
    main()
