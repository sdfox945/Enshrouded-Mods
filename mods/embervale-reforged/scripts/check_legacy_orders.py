"""Report pending Loot Overhaul Crucible orders in one official Kiln world backup.

This checks the backup pairing and the old mod's order data. It does not restore
the backup, modify a save, or decide whether a payment actually settled.
"""
import argparse
from contextlib import contextmanager
from hashlib import sha256
import json
import math
from pathlib import Path, PurePosixPath
import re
import struct
import sys
from uuid import UUID


SCOPE = "entity/loot-overhaul"
ORDER = "crucible-work"
SHA = re.compile(r"[0-9a-f]{64}")
WORLD_FILE = re.compile(r"world[0-9]\.ksd")
BACKUP_HEADER = struct.Struct("<4s8x16sII")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def no_duplicates(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, f"Repeated JSON field {key}")
        result[key] = value
    return result


def json_object(data, description):
    document = json.loads(data, object_pairs_hook=no_duplicates)
    require(isinstance(document, dict), f"{description} must be a JSON object")
    return document


def safe_member(root, relative):
    require(isinstance(relative, str) and "\\" not in relative and ":" not in relative,
            "Invalid backup member path")
    member = PurePosixPath(relative)
    parts = member.parts
    require(parts and not member.is_absolute() and member.as_posix() == relative and ".." not in parts,
            "Invalid backup member path")
    path = root
    for part in parts:
        path /= part
        require(not path.is_symlink() and not getattr(path, "is_junction", lambda: False)(),
                f"Linked backup member {relative}")
    require(path.is_file(), f"Missing backup member {relative}")
    return path


@contextmanager
def verified_member(root, files, relative):
    entry = files.get(relative)
    require(entry is not None, f"Unindexed backup member {relative}")
    path = safe_member(root, relative)
    with path.open("rb") as stream:
        digest = sha256()
        length = 0
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
            length += len(block)
        require(length == entry["size"] and digest.hexdigest() == entry["sha256"],
                f"Backup member failed size or SHA-256 verification: {relative}")
        stream.seek(0)
        yield stream


def read_json_member(root, files, relative):
    with verified_member(root, files, relative) as member:
        return json_object(member.read(), relative)


def inspect_orders(root):
    # Kiln backup format 1. The save header selects the exact world and revision
    # whose sidecar can be loaded. Never infer the generation from filesystem age.
    index = json_object(safe_member(root, "backup.json").read_bytes(), "Backup index")
    require(index.get("format") == 1, "Unsupported Kiln backup format")
    world = str(UUID(index["worldId"]))
    revision, world_unix = index["revision"], index["worldUnix"]
    require(world == index["worldId"] and UUID(world).int > 0, "Invalid backup world ID")
    require(type(revision) is int and 0 < revision <= 0xffffffff and
            type(world_unix) is int and 0 <= world_unix <= 0xffffffff, "Invalid backup generation")
    saves = index["saveFiles"]
    require(isinstance(saves, list) and len(saves) == 1 and WORLD_FILE.fullmatch(saves[0]),
            "Expected one world save in the Kiln backup")
    files = {}
    for entry in index["files"]:
        relative = entry["path"]
        require(relative not in files, f"Duplicate backup member {relative}")
        files[relative] = entry

    with verified_member(root, files, "savegame/" + saves[0]) as save:
        magic, guid, rev, unix = BACKUP_HEADER.unpack(save.read(BACKUP_HEADER.size))
    require(magic == b"SV2C" and str(UUID(bytes_le=guid)) == world and
            rev == revision and unix == world_unix, "World save header differs from the backup index")

    manifest_name = index["dataManifest"]
    pending = manifest_name == f"{revision:010}.pending.json"
    require(pending or manifest_name == f"{revision:010}-{world_unix}.json" or
            manifest_name == f"{revision:010}-0.json",
            "Backup manifest is not paired with the saved revision")
    sidecar = f"worlds/{world}"
    relative = f"{sidecar}/manifests/{manifest_name}"
    manifest = read_json_member(root, files, relative)
    state = "pending" if pending else "committed"
    require(manifest.get("format", 1) == 1 and manifest.get("world", world) == world and
            manifest.get("revision", revision) == revision and manifest.get("state", state) == state,
            "Sidecar manifest differs from the paired save")
    if not pending:
        expected_unix = 0 if manifest_name.endswith("-0.json") else world_unix
        require(manifest.get("worldUnix", expected_unix) == expected_unix, "Sidecar timestamp differs")
    bundles = manifest["bundles"]
    require(isinstance(bundles, dict) and len(bundles) == index["dataBundles"],
            "Sidecar bundle count differs from the backup index")

    if SCOPE not in bundles:
        return revision, []
    entry = bundles[SCOPE]
    digest = entry["sha256"]
    require(SHA.fullmatch(digest), "Invalid legacy entity bundle checksum")
    relative = f"{sidecar}/blobs/{digest[:2]}/{digest}.json"
    require(relative in files and files[relative].get("sha256") == digest,
            "Legacy entity bundle differs from the backup index")
    require(entry.get("size", files[relative]["size"]) == files[relative]["size"],
            "Legacy entity bundle size differs from the manifest")
    data = read_json_member(root, files, relative)
    require(data.get("format") == 1 and data.get("scope") == SCOPE and isinstance(data.get("entities"), list),
            "Invalid legacy entity bundle")

    orders = []
    for entity in data["entities"]:
        keys = entity["keys"]
        require(isinstance(keys, dict), "Invalid legacy entity keys")
        if ORDER not in keys:
            continue
        order = keys[ORDER]
        pos = entity["pos"]
        require(isinstance(pos, list) and len(pos) == 3 and
                all(type(x) in (int, float) and math.isfinite(x) for x in pos), "Invalid station position")
        require(isinstance(order, dict), "Invalid legacy Crucible order")
        # JsonSerializer's default and camel-case policies are both supported.
        fields = {key.lower(): value for key, value in order.items()}
        require(len(fields) == len(order), "Ambiguous legacy Crucible order fields")
        receipt = UUID(fields["id"])
        tier, paid, ticket = fields["from"], fields["paid"], fields["ticket"]
        require(receipt.int != 0 and type(tier) is int and 1 <= tier < 10 and
                type(paid) is bool and type(ticket) is int and 0 <= ticket <= 0xffffffffffffffff,
                "Invalid legacy Crucible order fields")
        orders.append((receipt, tier, paid, ticket, pos))
    return revision, orders


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("backup", type=Path, help="A completed Kiln backup directory containing backup.json")
    args = parser.parse_args(argv)
    try:
        revision, orders = inspect_orders(args.backup)
    except (OSError, ValueError, TypeError, KeyError, struct.error, AttributeError, RecursionError, OverflowError) as error:
        print(f"Legacy receipt check inconclusive. {error}", file=sys.stderr)
        return 2
    if not orders:
        print(f"Save revision {revision} has no pending Loot Overhaul Crucible orders.")
        return 0
    print(f"Save revision {revision} has {len(orders)} pending Loot Overhaul Crucible order(s).")
    for receipt, tier, paid, ticket, pos in orders:
        status = "paid; replacement still pending" if paid else "payment outcome needs reconciliation"
        print(f"{receipt.hex} | tier {tier} | ticket {ticket} | at {tuple(pos)} | {status}")
    print("Use the original package to finish or reconcile these orders before switching.")
    return 1


if __name__ == "__main__":
    sys.exit(main())


