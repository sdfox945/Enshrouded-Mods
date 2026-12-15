"""Prepare reproducible, reviewable release plans from local files."""
import hashlib
import io
import json
import re
import stat
import zipfile
from datetime import datetime
from pathlib import Path, PurePosixPath
from decimal import Decimal, InvalidOperation
from nexus_api import GAME, GAME_ID, USER, PublishingError, identifier
from descriptions import comparable_snapshot, convert, equivalent, format_changelog

VERSION = r"[A-Za-z0-9.-]{1,50}"
SHA256 = r"[0-9a-fA-F]{64}"
CATEGORIES = {"main", "optional", "miscellaneous"}
TEXT_FIELDS = {"summary": 350, "description": 1_000_000, "changelog": 65_535}
ACTIVE_CATEGORIES = {"main", "update", "optional", "miscellaneous", "old_version"}
GATES = {
    "build", "package_inspection", "applicable_runtime_tests", "launcher_import_and_upgrade",
    "client_and_multiplayer_scope", "persistence_and_rollback", "software_license",
    "asset_and_third_party_rights", "ai_and_permissions", "published_baseline",
}


def require(condition, message):
    if not condition:
        raise PublishingError(message)


def members(obj, required=(), optional=()):
    require(isinstance(obj, dict), "Manifest value must be an object.")
    require(set(required) <= obj.keys() <= set(required) | set(optional),
            "Manifest has missing or unsupported fields.")


def match(value, pattern, message):
    require(isinstance(value, str) and re.fullmatch(pattern, value), message)


def digest(value):
    raw = json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False, allow_nan=False).encode()
    return hashlib.sha256(raw).hexdigest()


def strict_json(text):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, "Duplicate JSON field.")
            result[key] = value
        return result

    def invalid_constant(_):
        raise PublishingError("Non-finite JSON value.")

    try:
        return json.loads(text, object_pairs_hook=unique, parse_constant=invalid_constant)
    except (ValueError, UnicodeError):
        raise PublishingError("Invalid JSON.") from None


def read_json(path):
    try:
        require(path.stat().st_size <= 8 * 1024 * 1024, "JSON exceeded size limit.")
        return strict_json(path.read_text(encoding="utf-8-sig"))
    except OSError:
        raise PublishingError("Could not read JSON input.") from None


def safe_name(path):
    require(isinstance(path, str) and 0 < len(path) <= 380, "Invalid package or document path.")
    require(not any(c in path for c in ('\\', ':', '"', '\r', '\n', '\0', '<', '>', '|', '?', '*')),
            "Package and document paths must use safe relative names.")
    require(not path.startswith("/") and all(part not in {"", ".", ".."} and not part.endswith((" ", "."))
                                               for part in path.split("/")),
            "Package and document paths must remain within their supplied root.")
    return PurePosixPath(path)


def local_path(root, name):
    relative = safe_name(name)
    try:
        target = (root / relative).resolve(strict=True)
    except (OSError, RuntimeError):
        raise PublishingError("Referenced package, document or evidence file is missing.") from None
    require(target.is_relative_to(root) and target.is_file(), "Referenced path must be a file within the manifest root.")
    return target


def text_input(root, ref, limit):
    path = local_path(root, ref)
    try:
        require(path.stat().st_size <= 4 * limit + 4, "Release text exceeds its size limit.")
        content = path.read_bytes().decode("utf-8-sig")
    except (OSError, UnicodeError):
        raise PublishingError("Could not read the release text as UTF-8.") from None
    require(bool(content.strip()) and len(content.encode("utf-16-le")) // 2 <= limit
            and not any(ord(c) < 32 and c not in "\t\r\n" for c in content),
            "Release text is empty, oversized or contains a disallowed control character.")
    return content


def inspect_zip(archive, depth=0):
    manifests = set()
    notices = set()
    entries = archive.infolist()
    require(len(entries) <= 10_000 and sum(p.file_size for p in entries) <= 2 * 1024**3,
            "Archive exceeds the inspection limits.")
    names = set()
    files = {p.filename for p in entries if not p.is_dir()}
    for entry in entries:
        relative = safe_name(entry.filename.rstrip("/"))
        lower = str(relative).casefold()
        require(lower not in names and not stat.S_ISLNK(entry.external_attr >> 16)
                and not entry.flag_bits & 1, "Archive contains duplicate, encrypted or linked entries.")
        names.add(lower)
        require(not (relative.name.casefold().startswith(".env")
                     or relative.name.casefold() in {"enshrouded_server.json", "secrets.json", "credentials.json"}
                     or any(p.casefold() in {"savegame", ".git"} for p in relative.parts)
                     or relative.suffix.casefold() in {".dat", ".kfc", ".kfc_resources", ".dmp", ".nupkg", ".pfx", ".key"}),
                "Archive contains a locally scoped or excluded file type.")
        if entry.is_dir():
            continue
        if relative.name in {"kiln.mod.json", "native.json"}:
            require(entry.file_size <= 1024**2, "Mod manifest exceeds the inspection limit.")
            manifest = strict_json(archive.read(entry).decode("utf-8-sig"))
            mod_id, version = manifest.get("id"), manifest.get("version")
            match(mod_id, r"[A-Za-z0-9_.-]{1,100}", "Invalid packaged component ID.")
            match(version, VERSION, "Invalid packaged component version.")
            manifests.add((mod_id, version))
            required_files = manifest.get("dlls", []) if relative.name == "native.json" else [manifest.get("entryAssembly")]
            require(isinstance(required_files, list) and required_files
                    and all(str(relative.parent / safe_name(path)) in files for path in required_files),
                    "Packaged mod manifest references a missing assembly or native library.")
        if re.match(r"(license|third.party|software.license|notice|credits)", relative.name, re.I):
            notices.add(relative.name)
        if relative.suffix.casefold() == ".kiln":
            require(depth == 0 and entry.file_size <= 128 * 1024**2, "Nested Kiln package exceeds the inspection limits.")
            with zipfile.ZipFile(io.BytesIO(archive.read(entry))) as nested:
                nested_manifests, nested_notices = inspect_zip(nested, depth + 1)
            manifests.update(nested_manifests)
            notices.update(nested_notices)
    require(archive.testzip() is None, "Archive CRC check failed.")
    return manifests, notices


def package_facts(root, package, *, stamp=False):
    p = local_path(root, package["path"])
    require(re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9 _.()+-]{0,179}\.zip", p.name, re.I),
            "Use a Nexus upload ZIP with a safe filename. Wrap the .kiln file if required.")
    try:
        with p.open("rb") as file:
            size = file.seek(0, 2)
            require(0 < size <= 4 * 1024**3, "Archive exceeds the utility's size limit.")
            file.seek(0)
            sha = hashlib.file_digest(file, "sha256").hexdigest()
            if stamp:
                package.update(size_bytes=size, sha256=sha)
            else:
                require(size == package["size_bytes"] and sha == package["sha256"].lower(),
                        "Package size or SHA-256 differs from the manifest.")
            with zipfile.ZipFile(file) as archive:
                found, notices = inspect_zip(archive)
    except (OSError, zipfile.BadZipFile, ValueError, AttributeError, KeyError, RuntimeError, NotImplementedError):
        raise PublishingError("Could not inspect the release archive.") from None
    require(found == {(row["id"], row["version"]) for row in package["components"]},
            "Packaged component identities or versions differ from the manifest.")
    require(set(package["required_notices"]) <= notices, "Archive is missing a required license or attribution notice.")
    return {"filename": p.name, "bytes": size, "sha256": sha, "notices": sorted(notices)}


def validate_package(root, row, draft=False, *, stamp=False):
    identity_fields = ("size_bytes", "sha256")
    members(row, ("path", "version", "name", "category", "strategy", "components",
                  "required_notices", "installation_scope") + (() if stamp else identity_fields),
            ("description", "file_id", "previous_version_id", "primary", "allow_mod_manager", "requirements_popup")
            + (identity_fields if stamp else ()))
    if not stamp:
        require(type(row["size_bytes"]) is int and row["size_bytes"] > 0, "Invalid package length.")
        match(row["sha256"], SHA256, "Invalid package SHA-256.")
    match(row["version"], VERSION, "Invalid package file version.")
    match(row["name"], r"[A-Za-z0-9 _'().-]{1,50}", "Invalid Nexus file display name.")
    require(row["category"] in CATEGORIES and row["strategy"] in {"new", "update"}, "Invalid Nexus file operation.")
    require(isinstance(row["installation_scope"], str) and bool(row["installation_scope"].strip()),
            "Package installation scope is required.")
    if row["strategy"] == "update":
        if not (draft and "file_id" not in row and "previous_version_id" not in row):
            identifier(row.get("file_id"))
            identifier(row.get("previous_version_id"))
    else:
        require("file_id" not in row and "previous_version_id" not in row, "A new file cannot claim a prior file ID.")
    for key in ("primary", "allow_mod_manager", "requirements_popup"):
        require(key not in row or type(row[key]) is bool, "The Nexus file option must be a boolean.")
    require(not row.get("primary") or row["category"] == "main", "Only a main file can be the primary download.")
    description = row.get("description", "")
    require(isinstance(description, str) and len(description.encode("utf-16-le")) // 2 <= 255
            and "\r" not in description and "\n" not in description, "Invalid file version description.")
    require(isinstance(row["required_notices"], list) and row["required_notices"]
            and all(isinstance(n, str) and re.fullmatch(r"[A-Za-z0-9_. -]{1,100}", n) for n in row["required_notices"]),
            "At least one required package license or notice is required.")
    require(isinstance(row["components"], list) and row["components"], "At least one package component is required.")
    for component in row["components"]:
        members(component, ("id", "version"))
        match(component["id"], r"[A-Za-z0-9_.-]{1,100}", "Invalid expected component ID.")
        match(component["version"], VERSION, "Invalid expected component version.")
    require(len({x["id"] for x in row["components"]}) == len(row["components"]), "Duplicate component ID within a package.")
    return package_facts(root, row, stamp=stamp)


def build_plan(manifest_path, snapshot=None, *, stamp_to=None, plan_version=3):
    root = manifest_path.parent.resolve(strict=True)
    require(manifest_path.stat().st_size <= 8 * 1024 * 1024, "JSON exceeded size limit.")
    manifest_bytes = manifest_path.read_bytes()
    manifest = strict_json(manifest_bytes.decode("utf-8-sig"))
    members(manifest, ("schema_version", "mode", "channel", "slug", "mod_name", "version", "target",
                       "packages", "text", "compatibility", "gates", "author_decisions", "retention_versions"),
            ("download_check", "update_displayed_version", "description_source"))
    require(manifest.get("description_source", "auto") in ("raw", "nexus", "auto"),
            "Description source must be raw, nexus or auto.")
    require(type(manifest["schema_version"]) is int and manifest["schema_version"] == 1
            and type(manifest["retention_versions"]) is int and manifest["retention_versions"] == 4, "Unsupported schema or retention settings.")
    match(manifest["slug"], r"[a-z0-9]+(?:-[a-z0-9]+)*", "Invalid canonical mod slug.")
    require(isinstance(manifest["mod_name"], str) and bool(manifest["mod_name"].strip()), "Missing mod name.")
    match(manifest["version"], VERSION, "Invalid logical release version.")
    require(manifest["mode"] in {"release", "description-only"} and manifest["channel"] in {"draft", "stable"},
            "Invalid release mode or channel.")
    target = manifest["target"]
    members(target, ("game_domain", "game_id", "public_id", "mod_id"))
    require(target["game_domain"] == GAME and target["game_id"] == GAME_ID, "Only Enshrouded is supported.")
    identifier(target["public_id"], True)
    identifier(target["mod_id"])
    compatibility = manifest["compatibility"]
    members(compatibility, ("game", "kiln", "scope"), ("dependencies", "source_commit"))
    require(all(isinstance(compatibility[key], str) and compatibility[key].strip() for key in ("game", "kiln", "scope")),
            "Compatibility evidence needs game, Kiln and installation scope.")
    if "dependencies" in compatibility:
        require(isinstance(compatibility["dependencies"], list) and all(isinstance(item, str) for item in compatibility["dependencies"]),
                "Dependencies must be a list of strings.")
    if "source_commit" in compatibility:
        match(compatibility["source_commit"], r"[0-9a-f]{40}|[0-9a-f]{64}", "Invalid source commit.")
    require(type(manifest.get("download_check", False)) is bool and type(manifest.get("update_displayed_version", False)) is bool,
            "Release options must be boolean.")
    require(isinstance(manifest["author_decisions"], list) and all(isinstance(item, str) for item in manifest["author_decisions"]),
            "Expected a list of unresolved author decisions.")
    text = manifest["text"]
    members(text, (), TEXT_FIELDS)
    texts = {key: text_input(root, ref, TEXT_FIELDS[key]) for key, ref in text.items()}
    submission = dict(texts)
    if plan_version >= 3 and "changelog" in submission:
        submission["changelog"] = format_changelog(submission["changelog"])
        require(bool(submission["changelog"]), "Nexus changelog has no entries after formatting.")
    manual = {}
    if "summary" in submission:
        submission["summary"] = " ".join(submission["summary"].split())
    if "description" in submission:
        description, issue = convert(texts["description"], manifest.get("description_source", "auto"))
        require(description.count("Community Feedback & Mod Requests") == 1,
                "The full description needs exactly one Community Feedback & Mod Requests heading.")
        submission["description"] = description
        if issue:
            manual["description"] = {"reason": issue, "copy": description}
    gates = manifest["gates"]
    members(gates, (), GATES | {"published_copy_review"})
    evidence_hashes = {}
    for key, gate in gates.items():
        members(gate, ("status", "evidence"))
        require(gate["status"] in {"passed", "pending", "not_applicable"}, "Invalid validation gate status.")
        if gate["status"] != "pending":
            with local_path(root, gate["evidence"]).open("rb") as evidence:
                evidence_hashes[key] = hashlib.file_digest(evidence, "sha256").hexdigest()
    blockers = []
    if manifest["channel"] != "stable":
        blockers.append("Draft plan.")
    if manifest["author_decisions"]:
        blockers.append("Unresolved author decisions.")
    packages = manifest["packages"]
    require(isinstance(packages, list) and len(packages) <= 12, "Invalid package list.")
    if manifest["mode"] == "description-only":
        require(not packages and bool(texts) and "changelog" not in texts and not manifest.get("update_displayed_version"),
                "Description-only changes cannot upload files, append changelogs or change versions.")
        gate_names = {"published_copy_review", "ai_and_permissions", "published_baseline"}
    else:
        require(bool(packages), "A release needs at least one package.")
        require(sum(row.get("primary", False) is True for row in packages if isinstance(row, dict)) <= 1,
                "At most one primary download is allowed.")
        if manifest.get("update_displayed_version"):
            require(any(isinstance(row, dict) and row.get("primary") is True and row.get("version") == manifest["version"]
                        for row in packages), "Displayed version changes need a primary file with the logical release version.")
        gate_names = GATES
    for key in sorted(gate_names):
        state = gates.get(key, {}).get("status")
        essential = key not in {"client_and_multiplayer_scope", "persistence_and_rollback"}
        if state not in ({"passed"} if essential else {"passed", "not_applicable"}):
            blockers.append(f"Gate open: {key}.")
    prepared = [{"spec": row, "facts": validate_package(root, row, manifest["channel"] == "draft", stamp=stamp_to is not None)}
                for row in packages]
    if any(row["strategy"] == "update" and "file_id" not in row for row in packages):
        blockers.append("Verified update file and predecessor IDs required.")
    unique = lambda values: len(set(values)) == len(values)
    require(unique([item["facts"]["filename"].casefold() for item in prepared])
            and unique([row["file_id"] for row in packages if row["strategy"] == "update" and "file_id" in row])
            and unique([row["name"].casefold() for row in packages if row["strategy"] == "new"]),
            "Duplicate package filename, update chain or new file name.")
    if stamp_to is not None:
        require(stamp_to.parent == root, "Write the stamped manifest beside its template so relative paths resolve.")
        manifest_bytes = (json.dumps(manifest, indent=2, ensure_ascii=False) + "\n").encode("utf-8")
        with stamp_to.open("xb") as file:
            file.write(manifest_bytes)
    content = {"plan_version": plan_version, "manifest": manifest, "manifest_sha256": hashlib.sha256(manifest_bytes).hexdigest(),
               "source_texts": texts, "texts": submission, "manual": manual,
               "evidence_sha256": evidence_hashes, "packages": prepared, "archive_existing_file": False,
               "blockers": blockers}
    return bind_snapshot(content, snapshot)


def bind_snapshot(plan, snapshot):
    manifest = plan["manifest"]
    target = manifest["target"]
    packages = manifest["packages"]
    texts = plan["texts"]
    blockers = [item for item in plan["blockers"] if item != "Authenticated remote preflight required."]
    if snapshot is None:
        blockers.append("Authenticated remote preflight required.")
    else:
        require(snapshot["target"]["id"] == target["mod_id"] and snapshot["target"]["public_id"] == target["public_id"]
                and snapshot["identity"]["name"] == USER, "Remote snapshot belongs to a different account or target.")
        if snapshot["status"] != "published":
            blockers.append("The target is not an accessible published mod page.")
        if manifest["mode"] == "description-only":
            if snapshot["version"] != manifest["version"]:
                blockers.append("Description-only version differs from the currently published version.")
        else:
            if snapshot["version"] == manifest["version"]:
                blockers.append("This logical release version is already displayed on Nexus.")
            if "changelog" in texts and any(item["version"] == manifest["version"] for item in snapshot["changelogs"]):
                blockers.append("A changelog for this version already exists.")
            chains = {row["id"]: row for row in snapshot["files"]}
            for row in packages:
                if row["strategy"] == "new":
                    if any(chain["name"].casefold() == row["name"].casefold() for chain in chains.values()):
                        blockers.append("A new file name already exists. Select its verified update chain.")
                    continue
                chain = chains.get(row.get("file_id"))
                if chain is None:
                    blockers.append("Update file does not belong to the verified mod.")
                    continue
                try:
                    latest = max(chain["versions"], key=lambda version: Decimal(version["position"]))
                except (ValueError, KeyError, InvalidOperation):
                    blockers.append("The update chain has no verifiable latest version.")
                    continue
                if str(latest["id"]) != row["previous_version_id"]:
                    blockers.append("The approved predecessor is not the latest verified file version.")
                if any(item["version"] == row["version"] for item in chain["versions"]):
                    blockers.append("The package version already exists on its update chain.")
    content = {key: value for key, value in plan.items() if key != "approval_sha256"}
    content["metadata_payload"] = {
        key: text for key, text in texts.items() if key in {"summary", "description"} and key not in plan["manual"]
        and (snapshot is None or not equivalent(key, snapshot.get(key), text))
    }
    content.update(remote_snapshot_sha256=digest(comparable_snapshot(snapshot)) if snapshot is not None else None,
                   blockers=sorted(set(blockers)))
    return {"approval_sha256": digest(content), **content}


def check_recovery_inputs(path, plan):
    """Recheck exact bytes. The approved first execution already inspected these archives."""
    require(path.stat().st_size <= 8 * 1024 * 1024, "JSON exceeded size limit.")
    raw = path.read_bytes()
    require(hashlib.sha256(raw).hexdigest() == plan["manifest_sha256"]
            and strict_json(raw.decode("utf-8-sig")) == plan["manifest"], "Approved manifest bytes have changed.")
    root = path.parent.resolve(strict=True)
    for key, reference in plan["manifest"]["text"].items():
        require(text_input(root, reference, TEXT_FIELDS[key]) == plan["source_texts"][key],
                "Approved publication texts have changed.")
    for key, expected in plan["evidence_sha256"].items():
        with local_path(root, plan["manifest"]["gates"][key]["evidence"]).open("rb") as stream:
            require(hashlib.file_digest(stream, "sha256").hexdigest() == expected, "Approved evidence bytes have changed.")
    for package in plan["packages"]:
        facts = package["facts"]
        source = local_path(root, package["spec"]["path"])
        with source.open("rb") as archive:
            require(source.name == facts["filename"] and source.stat().st_size == facts["bytes"]
                    and hashlib.file_digest(archive, "sha256").hexdigest() == facts["sha256"],
                    "Approved archive size or SHA-256 has changed.")


def retention(records):
    require(isinstance(records, list), "Retention input must be a list of logical release records.")
    seen_versions = set()
    seen_files = set()
    eligible = []
    protected = []
    for row in records:
        members(row, ("version", "published_at", "stable", "tested", "published", "verified_available",
                      "complete", "files", "protected_reason"))
        match(row["version"], VERSION, "Invalid retention version.")
        require(row["version"] not in seen_versions, "Repeat logical release version in retention ledger.")
        seen_versions.add(row["version"])
        require(isinstance(row["protected_reason"], str) and isinstance(row["files"], list), "Invalid release protection record.")
        for file in row["files"]:
            members(file, ("id", "game_scoped_id", "category"), ("name", "sha256"))
            file_id = identifier(file["id"])
            identifier(file["game_scoped_id"], True)
            require(file_id not in seen_files, "A version file was assigned to more than one logical release.")
            seen_files.add(file_id)
        flags = ("stable", "tested", "published", "verified_available", "complete")
        require(all(type(row[key]) is bool for key in flags), "Retention evidence flags must be boolean.")
        if all(row[key] for key in flags) and row["files"] and all(f["category"] in ACTIVE_CATEGORIES for f in row["files"]):
            try:
                date = datetime.fromisoformat(row["published_at"])
                require(date.utcoffset() is not None, "Published timestamp requires a timezone.")
            except (TypeError, ValueError):
                raise PublishingError("Verified published releases require a timestamp.") from None
            eligible.append((date, row))
        else:
            protected.append(row)
    ordered = [row for _, row in sorted(eligible, key=lambda item: (item[0], item[1]["version"]), reverse=True)]
    candidates = []
    for row in ordered[4:]:
        (protected if row["protected_reason"] else candidates).append(row)
    return {"maintained": ordered[0] if ordered else None, "retained": ordered[:4],
            "protected_or_unverified": protected, "manual_archive_candidates": candidates,
            "execution": "planning only"}
