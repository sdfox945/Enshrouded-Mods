"""Local-first Kelaren publisher. Default commands are read-only."""
import argparse
import csv
import hashlib
import json
import sys
from pathlib import Path

# The isolated Windows embedded distribution omits the script's own directory.
sys.path.insert(0, str(Path(__file__).resolve().parent))

from nexus_api import GAME, ApiError, Nexus, PublishingError, identifier, load_credential, public_changelogs
from descriptions import format_changelog
from publication import execute, reconcile
from release_plan import bind_snapshot, build_plan, local_path, read_json, require, retention

REPO = Path(__file__).resolve().parents[2]


def private_path(path):
    try:
        resolved = path.resolve(strict=False)
        require(not resolved.is_relative_to(REPO), "Use a private path outside the public checkout.")
        return resolved
    except (OSError, RuntimeError):
        raise PublishingError("Could not resolve the private output path.") from None


def emit(obj, destination=None):
    if destination is None:
        print(json.dumps(obj, indent=2, ensure_ascii=True))
    else:
        with private_path(destination).open("x", encoding="utf-8", newline="\n") as stream:
            json.dump(obj, stream, indent=2, ensure_ascii=False)
            stream.write("\n")


def connect(mode="auto"):
    key, provider = load_credential(lambda _target: None) if mode == "environment" else load_credential()
    return Nexus(key), provider


def inventory(nexus, selector=None):
    account = nexus.identity()
    entries = []
    for team in nexus.team_mods():
        if selector is not None and team["public_id"] != selector:
            continue
        listing = nexus.mod(team["public_id"])
        require(str(listing["id"]) == team["id"] and str(listing["game_scoped_id"]) == team["public_id"]
                and str(listing["game_id"]) == "5811", "Nexus returned an inconsistent listing.")
        files = []
        for chain in nexus.files(team["id"]):
            versions = nexus.versions(str(chain["id"]))
            keys = ("id", "game_scoped_id", "name", "version", "category", "is_primary", "supports_mod_managers",
                    "security_scan_status", "size_in_bytes", "uploaded_at")
            files.append({"id": chain["id"], "name": chain["name"],
                          "versions": [{k: v[k] for k in keys if k in v} for v in versions]})
        legacy = []
        try:
            data = nexus.request("GET", f"/v1/games/{GAME}/mods/{team['public_id']}/files.json")
            for row in data["files"]:
                legacy.append({key: row[key] for key in ("file_id", "file_name", "version", "category_name",
                                                        "size_in_bytes", "uploaded_timestamp", "is_primary") if key in row})
        except ApiError as error:
            if error.status not in {403, 404}:
                raise
        entries.append({**team, "url": f"https://www.nexusmods.com/{GAME}/mods/{team['public_id']}",
                        "displayed_version": listing["version"], "status": listing["status"], "files": files,
                        "public_file_metadata": legacy})
    if selector is not None and not entries:
        raise PublishingError("No authorized Nexus listing matched that game-scoped ID.")
    collection = read_json(Path(__file__).resolve().parent / "collection-public.json")["mods"]
    coverage = []
    for configured in collection:
        match = next((row for row in entries if row["public_id"] == configured.get("public_id")
                      and row["id"] == configured.get("mod_id")), None)
        name = configured["name"].casefold().removesuffix(" (kiln)").strip()
        suggestions = [row["public_id"] for row in entries
                       if row["name"].casefold().removesuffix(" (kiln)").strip() == name]
        coverage.append({"slug": configured["slug"], "verified_public_id": match["public_id"] if match else None,
                         "author_review_name_candidates": [] if match else suggestions})
    return {"account": account["name"], "game": GAME, "mods": entries, "collection_coverage": coverage}


def reconcile_history(inventory_path, archive_path):
    snapshot = read_json(inventory_path)
    require(snapshot.get("account") == "Kelaren" and snapshot.get("game") == GAME,
            "Use an authenticated Enshrouded inventory from the intended author.")
    known = {item["public_id"]: item for item in snapshot["mods"]}
    coverage = {item["slug"]: item["verified_public_id"] for item in snapshot["collection_coverage"]}
    result = []
    with archive_path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream, delimiter="\t"):
            mod = known.get(coverage.get(row["mod"]))
            matches = []
            if mod and row["state"] == "archive":
                name = Path(row["source"]).name.casefold()
                matches = [
                    {"game_scoped_file_id": str(f["file_id"]), "category": f.get("category_name"),
                     "filename_and_version_match": True,
                     "size_match": f.get("size_in_bytes") is not None and int(f["size_in_bytes"]) == int(row["bytes"])}
                    for f in mod["public_file_metadata"]
                    if f.get("file_name", "").casefold() == name and f.get("version") == row["version"]
                ]
            result.append({"mod": row["mod"], "version": row["version"], "local_archive": row["destination"],
                           "local_sha256": row["sha256"], "public_matches": matches,
                           "byte_for_byte_verified": False})
    return {"game": GAME, "records": result, "note": "Display names and local hashes never establish remote archive bytes."}


def stamp(template, output):
    data = read_json(template)
    paths = private_path(output).parent
    require(paths == template.resolve().parent, "Write the stamped manifest beside its template so relative paths resolve.")
    for package in data["packages"]:
        target = local_path(paths, package["path"])
        package["size_bytes"] = target.stat().st_size
        with target.open("rb") as archive:
            package["sha256"] = hashlib.file_digest(archive, "sha256").hexdigest()
    emit(data, output)


def retention_from_inventory(records, inventory_path, public_id):
    data = read_json(private_path(inventory_path))
    require(data.get("account") == "Kelaren" and data.get("game") == GAME, "Use an authenticated Enshrouded inventory.")
    selected = next((mod for mod in data["mods"] if mod["public_id"] == identifier(public_id, True)), None)
    require(selected is not None, "The target is absent from the authenticated inventory.")
    versions = {str(version["id"]): version for file in selected["files"] for version in file["versions"]}
    for release in records:
        for entry in release["files"]:
            match = versions.get(entry["id"])
            require(match is not None and str(match["game_scoped_id"]) == entry["game_scoped_id"]
                    and match["category"] == entry["category"], "Retention files differ from the Nexus inventory.")
            if match.get("security_scan_status") != "cleared":
                release["verified_available"] = False
    return retention(records)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--credential-provider", choices=("auto", "environment"), default="auto",
                        help="Select environment-only authentication for explicitly configured automation.")
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("verify", help="Authenticate and verify the intended author without mutations.")
    changelog = commands.add_parser("format-changelog", help="Print copy-ready Nexus changelog text without authentication.")
    changelog.add_argument("source", type=Path)
    inv = commands.add_parser("inventory", help="Read authenticated owner/team Enshrouded listings and file history.")
    inv.add_argument("--public-id")
    inv.add_argument("--output", type=Path)
    plan = commands.add_parser("plan", help="Validate a manifest and produce a dry run.")
    plan.add_argument("manifest", type=Path)
    plan.add_argument("--online", action="store_true", help="Include a read-only authenticated preflight.")
    plan.add_argument("--stamp-manifest", type=Path, help="Validate and hash the archives once and write a new private manifest beside the template.")
    plan.add_argument("--output", type=Path)
    s = commands.add_parser("stamp", help="Fill exact local archive lengths and hashes in a new private manifest.")
    s.add_argument("template", type=Path)
    s.add_argument("--output", type=Path, required=True)
    keep = commands.add_parser("retention", help="Calculate a four-version retention plan from a private evidence ledger.")
    keep.add_argument("ledger", type=Path)
    keep.add_argument("--output", type=Path)
    keep.add_argument("--inventory", type=Path)
    keep.add_argument("--public-id")
    hist = commands.add_parser("reconcile-history", help="Compare authenticated file records with the private release archive ledger.")
    hist.add_argument("--inventory", type=Path, required=True)
    hist.add_argument("--archives", type=Path, required=True)
    hist.add_argument("--output", type=Path)
    pub = commands.add_parser("publish", help="Execute a separately authorized plan.")
    pub.add_argument("manifest", type=Path)
    pub.add_argument("--plan", type=Path, required=True)
    pub.add_argument("--approve", required=True, help="Digest from explicit author approval of the exact plan.")
    pub.add_argument("--journal", type=Path, required=True, help="Existing private parent directory for publication records.")
    pub.add_argument("--execute", action="store_true")
    pub.add_argument("--allow-experimental", action="store_true")
    recovery = pub.add_mutually_exclusive_group()
    recovery.add_argument("--resume", action="store_true", help="Reconcile and continue the original approval.")
    recovery.add_argument("--finalize", action="store_true", help="Verify completed operations and release the owned local lock without Nexus writes.")
    rec = commands.add_parser("reconcile", help="Read Nexus state against an interrupted execution journal.")
    rec.add_argument("--plan", type=Path, required=True)
    rec.add_argument("--journal", type=Path, required=True, help="Specific existing execution directory.")
    rec.add_argument("--output", type=Path)
    args = parser.parse_args(argv)
    try:
        if args.command == "format-changelog":
            text = format_changelog(args.source.read_text(encoding="utf-8-sig"))
            require(bool(text), "Nexus changelog has no entries after formatting.")
            print(text)
        elif args.command == "verify":
            nexus, provider = connect(args.credential_provider)
            account = nexus.identity()
            team = nexus.team_mods()
            emit({"provider": provider, "authenticated": True, "account": account["name"],
                  "owner_listings": sum(item["affiliation"] == "owner" for item in team),
                  "contributor_listings": sum(item["affiliation"] == "contributor" for item in team)})
        elif args.command == "inventory":
            nexus, _ = connect(args.credential_provider)
            selector = identifier(args.public_id, True) if args.public_id else None
            emit(inventory(nexus, selector), args.output)
        elif args.command == "plan":
            stamped = private_path(args.stamp_manifest) if args.stamp_manifest else None
            local = build_plan(args.manifest, stamp_to=stamped)
            snapshot = None
            if args.online:
                nexus, _ = connect(args.credential_provider)
                target = local["manifest"]["target"]
                snapshot = nexus.snapshot(target["public_id"], target["mod_id"], local["manifest"])
            emit(bind_snapshot(local, snapshot) if snapshot else local, args.output)
        elif args.command == "stamp":
            stamp(args.template, args.output)
        elif args.command == "retention":
            require(bool(args.inventory) == bool(args.public_id), "Supply both the inventory and game-scoped mod ID.")
            records = read_json(args.ledger)
            result = retention_from_inventory(records, args.inventory, args.public_id) if args.inventory else retention(records)
            emit(result, args.output)
        elif args.command == "reconcile-history":
            emit(reconcile_history(private_path(args.inventory), args.archives), args.output)
        elif args.command == "publish":
            require(args.execute and (args.allow_experimental or args.finalize),
                    "Explicit execution and experimental approval are required for writes.")
            plan_path = private_path(args.plan)
            journal = private_path(args.journal)
            require(journal.is_dir(), "Use an existing private journal parent directory.")
            approved = read_json(plan_path)
            # Reject mismatches before loading credentials.
            require(approved["approval_sha256"] == args.approve and not approved["blockers"],
                    "Plan is blocked or the approval digest differs.")
            nexus, _ = connect(args.credential_provider)
            result = execute(nexus, args.manifest, approved, args.approve, journal,
                             execute_requested=args.execute, allow_experimental=args.allow_experimental,
                             resume=args.resume, finalize_only=args.finalize,
                             public_changelog_reader=public_changelogs)
            emit(result)
            if result["outcome"] != "verified":
                return 2
        else:
            nexus, _ = connect(args.credential_provider)
            emit(reconcile(nexus, read_json(private_path(args.plan)), private_path(args.journal),
                           public_changelog_reader=public_changelogs, public_retry_wait=nexus.wait), args.output)
        return 0
    except PublishingError as error:
        print(str(error), file=sys.stderr)
        return 1
    except (OSError, KeyError, TypeError, ValueError, AttributeError, RuntimeError):
        print("Operation failed because an input, local path or documented Nexus response was invalid.", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
