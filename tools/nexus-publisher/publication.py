"""Execute separately authorized publication plans and reconcile interrupted writes."""
import base64
import hashlib
import json
import os
import re
import uuid
import xml.etree.ElementTree as ET
from decimal import Decimal

from nexus_api import GAME, PublishingError, identifier
from release_plan import ACTIVE_CATEGORIES, build_plan, digest, local_path, read_json, require

MIB = 1024**2
SINGLE_PART_LIMIT = 100 * MIB


class Journal:
    def __init__(self, directory, digest_value):
        try:
            # One atomic directory per approval prefix. Keep it after success or interruption.
            self.path = directory / digest_value
            self.path.mkdir()
            self.log = self.path / "events.jsonl"
        except OSError:
            raise PublishingError("Approval journal already exists or is inaccessible. Reconcile before retrying.") from None

    def event(self, action, **data):
        with self.log.open("a", encoding="utf-8", newline="\n") as stream:
            stream.write(json.dumps({"action": action, **data}, ensure_ascii=False) + "\n")
            stream.flush()
            os.fsync(stream.fileno())

    def snapshot(self, data):
        with (self.path / "previous-public-state.json").open("x", encoding="utf-8") as stream:
            json.dump(data, stream, indent=2, ensure_ascii=False)


def upload_id(value):
    try:
        return str(uuid.UUID(value))
    except (ValueError, TypeError, AttributeError):
        raise PublishingError("Nexus returned an invalid upload session ID.") from None


def poll(nexus, retrieve, ready, terminal, description, attempts=20):
    for attempt in range(attempts):
        value = retrieve()
        if ready(value):
            return value
        if terminal(value):
            raise PublishingError(f"{description} failed or is not eligible for publication.")
        if attempt < attempts - 1:
            nexus.wait(min(2 + attempt * 2, 12))
    raise PublishingError(f"{description} remains pending. Reconcile remote state before retrying.")


def exact_bytes(root, package):
    path = local_path(root, package["spec"]["path"])
    try:
        with path.open("rb") as file:
            body = file.read(package["facts"]["bytes"] + 1)
    except OSError:
        raise PublishingError("Approved archive became inaccessible.") from None
    require(len(body) == package["facts"]["bytes"] and hashlib.sha256(body).hexdigest() == package["facts"]["sha256"],
            "Approved package bytes changed before upload.")
    return body


def send_archive(nexus, root, package, journal):
    facts = package["facts"]
    filename = facts["filename"]
    size = facts["bytes"]
    if size <= SINGLE_PART_LIMIT:
        body = exact_bytes(root, package)
        md5 = hashlib.md5(body, usedforsecurity=False)
        journal.event("create-single-upload-intent", filename=filename)
        opened = nexus.data("POST", "/uploads", {"filename": filename, "size_bytes": size, "md5": md5.hexdigest()})
        session = upload_id(opened["id"])
        journal.event("upload-created", upload_id=session, filename=filename)
        journal.event("storage-put-intent", upload_id=session)
        nexus.signed_request("PUT", opened["presigned_url"], {
            "Content-Type": "application/octet-stream",
            "Content-Disposition": f'attachment; filename="{filename}"',
            "Content-MD5": base64.b64encode(md5.digest()).decode("ascii"),
        }, body)
    else:
        journal.event("create-multipart-upload-intent", filename=filename)
        opened = nexus.data("POST", "/uploads/multipart", {"filename": filename, "size_bytes": size})
        session = upload_id(opened["id"])
        journal.event("upload-created", upload_id=session, filename=filename)
        parts, chunk_size = opened["part_presigned_urls"], opened["part_size_bytes"]
        require(isinstance(chunk_size, int) and 1 <= chunk_size <= 128 * MIB
                and isinstance(parts, list) and len(parts) == (size + chunk_size - 1) // chunk_size,
                "Nexus returned unexpected multipart geometry.")
        xml = ET.Element("CompleteMultipartUpload")
        sha = hashlib.sha256()
        path = local_path(root, package["spec"]["path"])
        with path.open("rb") as stream:
            for index, url in enumerate(parts, 1):
                expected = min(chunk_size, size - (index - 1) * chunk_size)
                chunk = stream.read(expected)
                require(len(chunk) == expected, "Approved archive ended during upload.")
                sha.update(chunk)
                journal.event("storage-part-intent", upload_id=session, part=index)
                _, headers = nexus.signed_request("PUT", url, {"Content-Type": "application/octet-stream"}, chunk)
                etag = headers.get("ETag", "").strip('"')
                require(bool(re.fullmatch(r"[A-Za-z0-9-]{1,128}", etag)), "Storage did not return a usable part identifier.")
                part = ET.SubElement(xml, "Part")
                ET.SubElement(part, "PartNumber").text = str(index)
                ET.SubElement(part, "ETag").text = etag
                journal.event("storage-part-uploaded", upload_id=session, part=index)
            require(not stream.read(1) and sha.hexdigest() == facts["sha256"],
                    "Approved archive changed while streaming. Multipart completion was withheld.")
        journal.event("storage-complete-intent", upload_id=session)
        response, _ = nexus.signed_request("POST", opened["complete_presigned_url"], {"Content-Type": "application/xml"},
                                           ET.tostring(xml, encoding="utf-8"))
        try:
            reply = ET.fromstring(response)
        except ET.ParseError:
            raise PublishingError("Storage returned an invalid multipart completion response.") from None
        require(reply.tag.rsplit("}", 1)[-1] == "CompleteMultipartUploadResult",
                "Storage did not confirm multipart completion.")
    journal.event("finalise-upload-intent", upload_id=session)
    nexus.data("POST", f"/uploads/{session}/finalise")
    poll(nexus, lambda: nexus.data("GET", f"/uploads/{session}"),
         lambda row: row.get("state") == "available", lambda row: row.get("state") not in {"created", "available"},
         "Upload processing")
    return session


def has_download_link(nexus, public_file_id):
    path = f"/games/{GAME}/mod-file-versions/{identifier(str(public_file_id), True)}/download-link"
    response = nexus.data("GET", path)
    return bool(response.get("links"))


def verify_version(nexus, file_id, version_id, package, journal):
    row = package["spec"]
    evidence = poll(nexus,
                    lambda: next((x for x in nexus.versions(file_id) if str(x["id"]) == version_id), {}),
                    lambda version: version.get("security_scan_status") == "cleared",
                    lambda version: version.get("security_scan_status") in {"quarantined", "unverified"},
                    "Version security scan")
    require(evidence.get("category") == row["category"] and evidence.get("version") == row["version"]
            and evidence.get("name") == row["name"] and evidence.get("size_in_bytes") == package["facts"]["bytes"]
            and (evidence.get("description") or "") == row.get("description", "")
            and bool(evidence.get("is_primary")) == row.get("primary", False)
            and ("allow_mod_manager" not in row or evidence.get("supports_mod_managers") == row["allow_mod_manager"]),
            "Published version does not match the approved file metadata.")
    public_id = identifier(str(evidence["game_scoped_id"]), True)
    journal.event("version-scan-cleared", file_id=file_id, version_id=version_id, public_file_id=public_id)
    return public_id


def publish_package(nexus, root, package, journal, mod_id, update_display):
    row = package["spec"]
    session = send_archive(nexus, root, package, journal)
    request = {"upload_id": session, "name": row["name"], "version": row["version"],
               "file_category": row["category"], "primary_mod_manager_download": row.get("primary", False),
               "update_mod_version": update_display}
    if "description" in row:
        request["description"] = row["description"]
    if "allow_mod_manager" in row:
        request["allow_mod_manager_download"] = row["allow_mod_manager"]
    if "requirements_popup" in row:
        request["show_requirements_pop_up"] = row["requirements_popup"]
    if row["strategy"] == "update":
        file_id = row["file_id"]
        current = nexus.versions(file_id)
        previous = max(current, key=lambda item: Decimal(item["position"]), default={})
        require(str(previous.get("id")) == row["previous_version_id"]
                and all(item["version"] != row["version"] for item in current),
                "Update chain changed after review. No version was created.")
        request.update(archive_existing_file=False, previous_version_id=row["previous_version_id"])
        journal.event("create-version-intent", file_id=file_id, version=row["version"], upload_id=session)
        response = nexus.data("POST", f"/mod-files/{file_id}/versions", request)
        require(str(response["file"]["id"]) == file_id, "Nexus returned the wrong update chain.")
        version_id = identifier(str(response["version"]["id"]))
    else:
        require(all(chain["name"].casefold() != row["name"].casefold() for chain in nexus.files(mod_id)),
                "New file name appeared after review. No file was created.")
        request["mod_id"] = mod_id
        journal.event("create-file-intent", mod_id=mod_id, version=row["version"], upload_id=session)
        response = nexus.data("POST", "/mod-files", request)
        file_id = identifier(str(response["id"]))
        journal.event("file-created", file_id=file_id, version=row["version"])
        matches = [item for item in nexus.versions(file_id) if item["version"] == row["version"]]
        require(len(matches) == 1, "Could not uniquely verify the newly created version. Reconcile before retrying.")
        version_id = identifier(str(matches[0]["id"]))
    journal.event("version-created", file_id=file_id, version_id=version_id, version=row["version"])
    return verify_version(nexus, file_id, version_id, package, journal)


def execute(nexus, path, approved_plan, approval_digest, journal_directory,
            *, execute_requested=False, allow_experimental=False):
    require(execute_requested and allow_experimental, "Execution requires both explicit write and experimental approval.")
    require(isinstance(approved_plan, dict) and "approval_sha256" in approved_plan, "An approved plan is required.")
    payload = {key: value for key, value in approved_plan.items() if key != "approval_sha256"}
    require(digest(payload) == approved_plan["approval_sha256"] == approval_digest,
            "Approval does not match this exact plan.")
    manifest = approved_plan["manifest"]
    target = manifest["target"]
    current_local = build_plan(path)
    require(current_local["manifest_sha256"] == approved_plan["manifest_sha256"]
            and current_local["manifest"] == manifest and current_local["texts"] == approved_plan["texts"]
            and current_local["evidence_sha256"] == approved_plan["evidence_sha256"]
            and current_local["packages"] == approved_plan["packages"], "Approved manifest, text or packages have changed.")
    require(not approved_plan["blockers"], "The approved plan has unresolved blockers.")
    if (journal_directory / approval_digest).exists():
        raise PublishingError("Approval journal already exists. Reconcile before retrying.")
    lock = journal_directory / f"mod-{identifier(target['mod_id'])}.lock"
    try:
        with lock.open("x", encoding="utf-8") as stream:
            stream.write(approval_digest + "\n")
    except OSError:
        raise PublishingError("The mod publication lock already exists or is inaccessible.") from None
    completed = False
    try:
        result = execute_locked(nexus, path, approved_plan, approval_digest, journal_directory, manifest, target)
        completed = result["outcome"] == "verified"
        return result
    finally:
        if completed or not (journal_directory / approval_digest).exists():
            lock.unlink()


def execute_locked(nexus, path, approved_plan, approval_digest, journal_directory, manifest, target):
    prior = nexus.snapshot(target["public_id"], target["mod_id"])
    require(build_plan(path, prior) == approved_plan, "Source or Nexus state changed after review. Prepare a fresh plan.")
    journal = Journal(journal_directory, approval_digest)
    journal.snapshot(prior)
    journal.event("approved", approval_sha256=approval_digest, game=target["game_domain"], mod_id=target["mod_id"])
    public_files = []
    try:
        # Keep primary promotion and the displayed version change until the other uploads have cleared.
        for package in sorted(approved_plan["packages"], key=lambda item: item["spec"].get("primary", False)):
            update = bool(manifest.get("update_displayed_version") and package["spec"].get("primary"))
            public_id = publish_package(nexus, path.parent.resolve(), package, journal, target["mod_id"], update)
            public_files.append(public_id)
        if manifest.get("download_check"):
            for public_id in public_files:
                require(has_download_link(nexus, public_id),
                        "The account could not verify a download link. Reconcile manually before any retry.")
                journal.event("download-link-verified", public_file_id=public_id)
        if manifest.get("update_displayed_version"):
            require(nexus.mod(target["public_id"])["version"] == manifest["version"],
                    "Mod page displayed version differs from the approved release.")
        texts = approved_plan["texts"]
        metadata = {key: text for key, text in texts.items() if key != "changelog"}
        if metadata:
            current = nexus.snapshot(target["public_id"], target["mod_id"])
            require(all(current[key] == prior[key] for key in metadata),
                    "Public descriptions changed after approval. Metadata write withheld.")
            journal.event("metadata-intent", fields=sorted(metadata))
            nexus.data("PATCH", f"/mods/{target['mod_id']}", metadata)
            verified = nexus.snapshot(target["public_id"], target["mod_id"])
            require(all(verified[key] == text for key, text in metadata.items()),
                    "Public metadata differs from the approved text. Verify manually.")
            journal.event("metadata-verified", fields=sorted(metadata))
        if "changelog" in texts:
            require(not any(item["version"] == manifest["version"] for item in nexus.changelogs(target["mod_id"])),
                    "A remote changelog for this version already exists. Nothing was appended.")
            journal.event("changelog-intent", version=manifest["version"])
            nexus.data("POST", f"/mods/{target['mod_id']}/changelogs",
                       {"version": manifest["version"], "changelog": texts["changelog"]})
            changelogs = nexus.changelogs(target["mod_id"])
            expected = texts["changelog"].splitlines()
            require(any(item["version"] == manifest["version"] and item["entries"] == expected
                        for item in changelogs), "Changelog appended but exact remote rendering requires review.")
            journal.event("changelog-verified", version=manifest["version"])
        final = "verified" if not public_files or manifest.get("download_check") else "availability-review-required"
        journal.event(final, public_file_ids=public_files)
        return {"outcome": final, "public_file_ids": public_files}
    except (KeyError, TypeError, ValueError, ArithmeticError, OSError, PublishingError, KeyboardInterrupt):
        journal.event("interrupted-or-incomplete", public_file_ids=public_files)
        raise PublishingError("Publication stopped. Check the private journal and reconcile Nexus state before any new attempt.") from None


def reconcile(nexus, approved_plan, journal_dir):
    target = approved_plan["manifest"]["target"]
    snapshot = nexus.snapshot(target["public_id"], target["mod_id"])
    rows = {}
    for chain in snapshot["files"]:
        for version in chain["versions"]:
            rows[str(version["id"])] = version
    with (journal_dir / "events.jsonl").open(encoding="utf-8") as stream:
        events = [json.loads(line) for line in stream]
    require(events and events[0].get("approval_sha256") == approved_plan["approval_sha256"],
            "The journal belongs to another approval.")
    planned = approved_plan["manifest"]["packages"]
    matches = []
    for spec in planned:
        chains = [c for c in snapshot["files"] if c["id"] == spec["file_id"]] if spec["strategy"] == "update" else [
            c for c in snapshot["files"] if c["name"].casefold() == spec["name"].casefold()]
        matches.append({"package": spec["path"], "remote_matches": [row for chain in chains for row in chain["versions"] if row["version"] == spec["version"]]})
    texts = approved_plan["texts"]
    return {"journal_last_action": events[-1]["action"], "version": snapshot["version"], "planned_package_matches": matches,
            "known_created_versions": [rows.get(x["version_id"]) for x in events if x["action"] == "version-created"],
            "metadata_matches": {key: snapshot.get(key) == val for key, val in texts.items() if key != "changelog"},
            "changelog_version_exists": any(x["version"] == approved_plan["manifest"]["version"] for x in snapshot["changelogs"]),
            "archive_hash_verified_remotely": False, "write_attempted": False}
