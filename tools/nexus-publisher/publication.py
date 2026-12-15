"""Execute separately authorized publication plans and reconcile interrupted writes."""
import base64
import hashlib
import re
import uuid
import xml.etree.ElementTree as ET
from decimal import Decimal

from nexus_api import ApiError, ConnectionFailure, PublishingError, identifier, rejected_write
from descriptions import changelog_matches, comparable_snapshot, equivalent
from journal import Journal, exclusive, read_events, record_release, save_record
from release_plan import bind_snapshot, build_plan, check_recovery_inputs, digest, local_path, read_json, require

MIB = 1024**2
SINGLE_PART_LIMIT = 100 * MIB


class ProcessingPending(PublishingError):
    pass


def upload_id(value):
    try:
        return str(uuid.UUID(value))
    except (ValueError, TypeError, AttributeError):
        raise PublishingError("Nexus returned an invalid upload session ID.") from None


def poll(nexus, retrieve, ready, terminal, description):
    for attempt in range(4):
        value = retrieve()
        require(isinstance(value, dict), f"{description} returned an invalid response.")
        if ready(value):
            return value
        if terminal(value):
            raise PublishingError(f"{description} failed or is not eligible for publication.")
        if attempt < 3:
            nexus.wait(2 + attempt * 2)
    scan = value.get("security_scan_status")
    detail = f" ({scan})" if scan in ("pending", "unverified") else ""
    raise ProcessingPending(f"{description} remains pending{detail}. Use read-only reconciliation to check again.")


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
        opened = journal.write("create-single-upload-intent", lambda: nexus.data(
            "POST", "/uploads", {"filename": filename, "size_bytes": size, "md5": md5.hexdigest()}),
            filename=filename)
        session = upload_id(opened["id"])
        journal.event("upload-created", upload_id=session, filename=filename)
        journal.write("storage-put-intent", lambda: nexus.signed_request("PUT", opened["presigned_url"], {
            "Content-Type": "application/octet-stream",
            "Content-Disposition": f'attachment; filename="{filename}"',
            "Content-MD5": base64.b64encode(md5.digest()).decode("ascii"),
        }, body), upload_id=session)
    else:
        opened = journal.write("create-multipart-upload-intent", lambda: nexus.data(
            "POST", "/uploads/multipart", {"filename": filename, "size_bytes": size}), filename=filename)
        session = upload_id(opened["id"])
        journal.event("upload-created", upload_id=session, filename=filename)
        parts, chunk_size = opened["part_presigned_urls"], opened["part_size_bytes"]
        require(type(chunk_size) is int and 1 <= chunk_size <= 128 * MIB
                and isinstance(parts, list) and len(parts) <= 10_000
                and len(parts) == (size + chunk_size - 1) // chunk_size,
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
                _, headers = journal.write("storage-part-intent", lambda: nexus.signed_request(
                    "PUT", url, {"Content-Type": "application/octet-stream"}, chunk), upload_id=session, part=index)
                etag = next((v for k, v in headers.items() if k.lower() == "etag"), "").strip('"')
                require(bool(re.fullmatch(r"[A-Za-z0-9-]{1,128}", etag)), "Storage did not return a usable part identifier.")
                part = ET.SubElement(xml, "Part")
                ET.SubElement(part, "PartNumber").text = str(index)
                ET.SubElement(part, "ETag").text = etag
                journal.event("storage-part-uploaded", upload_id=session, part=index)
            require(not stream.read(1) and sha.hexdigest() == facts["sha256"],
                    "Approved archive changed while streaming. Multipart completion was withheld.")
        response, _ = journal.write("storage-complete-intent", lambda: nexus.signed_request(
            "POST", opened["complete_presigned_url"], {"Content-Type": "application/xml"},
            ET.tostring(xml, encoding="utf-8")), upload_id=session)
        try:
            reply = ET.fromstring(response)
        except ET.ParseError:
            raise PublishingError("Storage returned an invalid multipart completion response.") from None
        require(reply.tag.rsplit("}", 1)[-1] == "CompleteMultipartUploadResult",
                "Storage did not confirm multipart completion.")
    journal.event("storage-confirmed", upload_id=session)
    return finish_upload(nexus, session, filename, journal)


def finish_upload(nexus, session, filename, journal):
    finalise = journal.last("finalise-upload-intent")
    rejected = journal.latest_state().get("state") == "rejected"
    if finalise and rejected:
        observed = nexus.data("GET", f"/uploads/{session}")
        require(upload_id(observed["id"]) == session, "Upload identity changed before finalization.")
        if observed["state"] == "created":
            finalise = None
    if not finalise:
        journal.write("finalise-upload-intent", lambda: nexus.data("POST", f"/uploads/{session}/finalise"),
                      upload_id=session)
    completed = poll(nexus, lambda: nexus.data("GET", f"/uploads/{session}"),
                     lambda row: row.get("state") == "available",
                     lambda row: row.get("state") not in {"created", "available"},
                     "Upload processing")
    require(upload_id(completed["id"]) == session, "Nexus reported a different upload session.")
    # Nexus can generate a different storage name. Use the session ID for association.
    journal.status("confirmed", upload_id=session, upload_filename=filename)
    return session


def read_version(nexus, version_id):
    try:
        return nexus.data("GET", f"/mod-file-versions/{identifier(version_id)}")
    except ApiError as error:
        if error.status != 404:
            raise
        return {}


def verify_version(nexus, file_id, version_id, package, journal):
    evidence = poll(nexus,
                    lambda: read_version(nexus, version_id),
                    lambda version: version.get("security_scan_status") == "cleared",
                    lambda version: version.get("security_scan_status") == "quarantined",
                    "Version security scan")
    public_id = check_version(evidence, file_id, version_id, package)
    if "description" in package["spec"] and "description" not in evidence:
        chain = [v for v in nexus.versions(file_id) if str(v["id"]) == version_id]
        if not chain or "description" not in chain[0]:
            raise ProcessingPending("The file is attached. Description readback is pending.")
        require(len(chain) == 1 and check_version(chain[0], file_id, version_id, package) == public_id,
                "File description readback belongs to a different public file.")
    journal.event("version-scan-cleared", file_id=file_id, version_id=version_id, public_file_id=public_id)
    return public_id


def check_version(evidence, file_id, version_id, package):
    row = package["spec"]
    require(str(evidence.get("id")) == version_id, "Version identifier differs from the attachment.")
    if "file" in evidence:
        require(str(evidence["file"]["id"]) == file_id, "Nexus returned a version on the wrong file chain.")
    if evidence.get("security_scan_status") == "quarantined":
        raise PublishingError("The requested version is quarantined. Review it in Nexus.")
    expected = {"category": row["category"], "version": row["version"], "name": row["name"],
                "size_in_bytes": package["facts"]["bytes"], "is_primary": row.get("primary", False)}
    if "allow_mod_manager" in row:
        expected["supports_mod_managers"] = row["allow_mod_manager"]
    for key, value in expected.items():
        if key not in evidence and key != "is_primary":
            raise ProcessingPending(f"Waiting for version metadata ({key}).")
        actual = evidence.get(key, False)
        require(type(value) is type(actual) and actual == value, f"Published file differs in {key}.")
    # File descriptions are observed on the version list but optional on the single-version endpoint.
    if "description" in evidence:
        actual = evidence["description"] or ""
        require(actual == row.get("description", "") or actual.replace("&amp;", "&") == row.get("description", ""),
                "Published file description differs.")
    if not evidence.get("game_scoped_id"):
        raise ProcessingPending("Public file ID is pending.")
    return identifier(str(evidence["game_scoped_id"]), True)


def attachment_request(package, mod_id, update_display, session):
    row = package["spec"]
    request = {"upload_id": session, "name": row["name"], "version": row["version"],
               "file_category": row["category"], "primary_mod_manager_download": row.get("primary", False),
               "update_mod_version": update_display}
    if "description" in row:
        request["description"] = row["description"]
    if "allow_mod_manager" in row:
        request["allow_mod_manager_download"] = row["allow_mod_manager"]
    if "requirements_popup" in row:
        request["show_requirements_pop_up"] = row["requirements_popup"]
    if row["strategy"] == "new":
        request["mod_id"] = mod_id
    else:
        request.update(archive_existing_file=False, previous_version_id=row["previous_version_id"])
    return request


def attach(nexus, package, journal, mod_id, update_display, session):
    row = package["spec"]
    request = attachment_request(package, mod_id, update_display, session)
    if row["strategy"] == "update":
        file_id = row["file_id"]
        current = nexus.versions(file_id)
        require(latest_id(current) == row["previous_version_id"]
                and all(item["version"] != row["version"] for item in current),
                "Update chain changed after review. No version was created.")
        response = journal.write("create-version-intent",
                                 lambda: nexus.data("POST", f"/mod-files/{file_id}/versions", request),
                                 file_id=file_id, version=row["version"], upload_id=session, request_sha256=digest(request))
        if not isinstance(response, dict) or not isinstance(response.get("version"), dict) or not response["version"].get("id"):
            # A successful attachment can be visible in the chain before the POST response can be parsed.
            return recover_attachment(nexus, journal, package, mod_id)
        if response.get("file") is not None:
            require(str(response["file"]["id"]) == file_id, "Nexus returned the wrong update chain.")
        version_id = identifier(response["version"]["id"])
    else:
        require(all(chain["name"].casefold() != row["name"].casefold() for chain in nexus.files(mod_id)),
                "New file name appeared after review. No file was created.")
        response = journal.write("create-file-intent", lambda: nexus.data("POST", "/mod-files", request),
                                 mod_id=mod_id, version=row["version"], upload_id=session, request_sha256=digest(request))
        if not isinstance(response, dict) or not response.get("id"):
            return recover_attachment(nexus, journal, package, mod_id)
        file_id = identifier(response["id"])
        journal.event("file-created", file_id=file_id, version=row["version"])
        matches = [item for item in nexus.versions(file_id) if item["version"] == row["version"]]
        if not matches:
            raise ProcessingPending("New file accepted. Waiting for its first version record.")
        require(len(matches) == 1, "Multiple versions matched the new file.")
        version_id = identifier(matches[0]["id"])
    journal.event("version-created", file_id=file_id, version_id=version_id, version=row["version"])
    return file_id, version_id


def latest_id(versions):
    positions = [(Decimal(row["position"]), str(row["id"])) for row in versions]
    require(positions and all(pos.is_finite() for pos, _ in positions)
            and len({pos for pos, _ in positions}) == len(positions), "Ambiguous file-chain order.")
    return max(positions)[1]


def matching_chains(snapshot, spec):
    if spec["strategy"] == "update":
        return [c for c in snapshot["files"] if c["id"] == spec["file_id"]]
    return [c for c in snapshot["files"] if c["name"].casefold() == spec["name"].casefold()]


def recover_attachment(nexus, journal, package, mod_id):
    spec = package["spec"]
    if spec["strategy"] == "new":
        chains = matching_chains({"files": nexus.files(mod_id)}, spec)
    else:
        chains = [{"id": spec["file_id"]}]
    snapshot = {"files": [{**c, "versions": nexus.versions(c["id"])} for c in chains]}
    history = [row for row in journal.events if row.get("operation") == journal.operation]
    file_id, version_id = locate_attachment(snapshot, package, history)
    journal.event("version-created", file_id=file_id, version_id=version_id, version=spec["version"],
                  recovered=True)
    return file_id, version_id


def locate_attachment(snapshot, package, history):
    """Find a previously requested attachment from its chain, known IDs and approved metadata."""
    spec = package["spec"]
    chains = matching_chains(snapshot, spec)
    intent = next((event for event in reversed(history) if event["action"] in
                   {"create-version-intent", "create-file-intent"}), None)
    if history and history[-1].get("state") == "rejected":
        intent = None
    if not chains:
        if intent:
            raise ProcessingPending("The requested file chain is not visible yet. Do not repeat the upload.")
        require(spec["strategy"] == "new", "Approved update chain disappeared.")
        return None
    require(len(chains) == 1, "Multiple file chains match the approved target.")
    chain = chains[0]
    matches = [v for v in chain["versions"] if v["version"] == spec["version"]]
    if intent is None:
        require(spec["strategy"] == "update" and not matches
                and latest_id(chain["versions"]) == spec["previous_version_id"],
                "File chain changed without a matching journal request.")
        return None
    if not matches:
        raise ProcessingPending("Attachment was requested. Its result remains uncertain. Reconcile before any retry.")
    require(len(matches) == 1, "Multiple attachment candidates. Review the file chain.")
    item = matches[0]
    version_id = identifier(item["id"])
    file_id = identifier(chain["id"])
    require(latest_id(chain["versions"]) == version_id, "Another version superseded this release.")
    for event in history:
        for key, observed in (("file_id", file_id), ("version_id", version_id),
                              ("public_file_id", str(item.get("game_scoped_id")))):
            if key in event:
                require(event[key] == observed, "Remote file identifiers conflict with the publication journal.")
    if spec["strategy"] == "update":
        previous = [v for v in chain["versions"] if v["id"] != item["id"]]
        require(latest_id(previous) == spec["previous_version_id"], "The approved predecessor changed.")
    else:
        require(len(chain["versions"]) == 1, "Unexpected version history on a new file.")
    check_version(item, file_id, version_id, package)
    if not any(e["action"] in {"version-created", "version-scan-cleared"} for e in history):
        # Lost POST response: check the unique transition and all identifying fields.
        require(intent.get("upload_id") and intent.get("request_sha256") and
                (not spec.get("description") or "description" in item),
                "Insufficient evidence to identify the requested attachment.")
    return file_id, version_id


def ensure_upload(nexus, root, package, journal):
    state = journal.latest_state()
    created = journal.last("upload-created")
    if not created:
        require(state["state"] == "rejected" or
                (not journal.last("create-single-upload-intent") and not journal.last("create-multipart-upload-intent")),
                "Upload session creation outcome is uncertain. Reconcile before creating another session.")
        return send_archive(nexus, root, package, journal)
    session = upload_id(created["upload_id"])
    if state["state"] == "rejected" and any(
            e.get("operation") == journal.operation and e.get("request") == "storage-put-intent"
            and e.get("refused_before_transfer") and e.get("upload_id") == session for e in journal.events):
        # GET does not return the signed URL. Only a proven pre-transfer refusal can use a fresh session.
        unused = nexus.data("GET", f"/uploads/{session}")
        require(upload_id(unused["id"]) == session and unused.get("state") == "created",
                "The refused transfer's session changed. Review it before continuing.")
        journal.event("unused-session", upload_id=session)
        return send_archive(nexus, root, package, journal)
    require(journal.last("storage-confirmed"), "Storage completion is uncertain. Verify the existing upload session.")
    if state and state["state"] == "confirmed":
        require(state["upload_id"] == session, "Upload identity changed.")
        return session
    return finish_upload(nexus, session, package["facts"]["filename"], journal)


def package_step(nexus, path, package, journal, manifest, snapshot, finalize_only):
    name = package["facts"]["filename"]
    target = manifest["target"]
    spec = package["spec"]
    journal.operation = "file/" + name
    history = [e for e in journal.events if e.get("operation") == journal.operation]
    intent = journal.last("create-version-intent") or journal.last("create-file-intent")
    update = bool(manifest.get("update_displayed_version") and spec.get("primary"))
    if intent:
        upload = next((e for e in reversed(journal.events) if e.get("operation") == "upload/" + name
                       and e.get("state") == "confirmed"), None)
        require(upload and upload["upload_id"] == intent["upload_id"] and
                digest(attachment_request(package, target["mod_id"], update, upload["upload_id"])) == intent["request_sha256"],
                "Attachment intent differs from the approved upload or package.")
        require(intent["version"] == spec["version"], "Attachment version differs from the approved package.")
    attached = locate_attachment(snapshot, package, history)
    if not attached:
        require(not finalize_only, "The file is not attached. Resume the approved plan.")
        journal.operation = "upload/" + name
        session = ensure_upload(nexus, path.parent.resolve(), package, journal)
        journal.operation = "file/" + name
        attached = attach(nexus, package, journal, target["mod_id"], update, session)
    file_id, version_id = attached
    journal.status("accepted", file_id=file_id, version_id=version_id, request="attachment")
    public_id = verify_version(nexus, file_id, version_id, package, journal)
    journal.status("confirmed", file_id=file_id, version_id=version_id, public_file_id=public_id,
                   scan="cleared")
    journal.operation = "filename/" + name
    filename = published_filename(nexus, target["public_id"], public_id, spec["version"])
    if filename is None:
        journal.status("pending", file_id=file_id, version_id=version_id, public_file_id=public_id,
                       issue="Filename metadata is not visible yet.")
    else:
        journal.status("confirmed", file_id=file_id, version_id=version_id, public_file_id=public_id,
                       published_filename=filename)
    return public_id, filename


def published_filename(nexus, public_id, file_id, version):
    try:
        row = nexus.published_file(public_id, file_id)
    except ApiError as error:
        if error.status in {403, 404, 408, 429, 500, 502, 503, 504}:
            return None
        raise
    except ConnectionFailure:
        return None
    require(str(row.get("file_id")) == file_id and row.get("version") == version,
            "Published filename record belongs to a different file or version.")
    name = row.get("file_name")
    if not name:
        return None
    require(isinstance(name, str) and len(name) <= 512 and not re.search(r"[/\\?\x00-\x1f]", name),
            "Nexus returned an invalid public filename.")
    return name


def verify_approval(plan, approval):
    require(isinstance(plan, dict) and isinstance(approval, str) and re.fullmatch(r"[a-f0-9]{64}", approval)
            and digest({k: v for k, v in plan.items() if k != "approval_sha256"}) == plan.get("approval_sha256") == approval,
            "Approval does not match this exact plan.")


def execute(nexus, path, approved_plan, approval_digest, journal_directory,
            *, execute_requested=False, allow_experimental=False, resume=False, finalize_only=False,
            public_changelog_reader=None):
    require(execute_requested and (allow_experimental or finalize_only),
            "Execution requires both explicit write and experimental approval.")
    verify_approval(approved_plan, approval_digest)
    plan_version = approved_plan.get("plan_version")
    require(plan_version in {2, 3}, "Legacy plans support read-only reconciliation. Prepare a new plan for writes.")
    manifest = approved_plan["manifest"]
    target = manifest["target"]
    require(not approved_plan["blockers"], "The approved plan has unresolved blockers.")
    mod_id = identifier(target["mod_id"])
    lock = journal_directory / f"mod-{mod_id}.lock"
    directory = journal_directory / approval_digest
    with exclusive(journal_directory, mod_id):
        continuing = resume or finalize_only
        if continuing:
            require(directory.is_dir() and not directory.is_symlink(), "No matching private journal for this approval.")
            journal = Journal(journal_directory, approval_digest, resume=True)
            require(lock.is_file() and lock.read_text(encoding="utf-8").strip() == approval_digest,
                    "No unresolved mod lock owned by this approval. Reconcile before retrying.")
            prior = read_json(directory / "previous-public-state.json")
            require(digest(comparable_snapshot(prior)) == approved_plan["remote_snapshot_sha256"],
                    "Original snapshot differs from the approved baseline.")
            check_recovery_inputs(path, approved_plan)
        else:
            require(not directory.exists(), "Approval journal already exists. Reconcile before retrying.")
            require(not lock.exists(), "Another approval owns this mod. Reconcile its private journal first.")
            # Recompute older approvals using the rules they were issued under.
            local = build_plan(path, plan_version=plan_version)
            require(all(local[key] == approved_plan[key] for key in
                        ("manifest_sha256", "manifest", "source_texts", "texts", "evidence_sha256", "packages", "manual")),
                    "Approved manifest, text or packages have changed.")
        current = nexus.snapshot(target["public_id"], mod_id, manifest)
        if not continuing:
            require(bind_snapshot(local, current) == approved_plan, "Source or relevant Nexus state changed after review.")
            prior = current
            journal = Journal(journal_directory, approval_digest)
            journal.begin(approved_plan, prior)
            with lock.open("x", encoding="utf-8") as stream:
                stream.write(approval_digest + "\n")
        else:
            require(current["identity"] == prior["identity"] and current["target"] == prior["target"]
                    and current["status"] == "published", "Account, permissions or published listing changed.")
            permitted = {prior["version"]}
            if manifest.get("update_displayed_version"):
                permitted.add(manifest["version"])
            require(current["version"] in permitted, "A conflicting version is displayed on Nexus.")
            if current["version"] != prior["version"]:
                primary = next(p for p in approved_plan["packages"] if p["spec"].get("primary"))
                require(any(e.get("operation") == "file/" + primary["facts"]["filename"]
                            and e["action"] in {"create-file-intent", "create-version-intent"}
                            for e in journal.events), "Displayed version changed outside the approved execution.")
        result = run_operations(nexus, path, approved_plan, journal, prior, current, finalize_only,
                                public_changelog_reader)
        if result["outcome"] == "verified":
            record_release(journal, manifest, result)
            require(lock.read_text(encoding="utf-8").strip() == approval_digest, "Publication lock ownership changed.")
            lock.unlink()
        return result


def metadata_step(nexus, plan, journal, prior, finalize_only):
    target = plan["manifest"]["target"]
    fields = {k for k in plan["texts"] if k in {"description", "summary"}}
    if not fields:
        return
    journal.operation = "metadata-read"
    state = nexus.listing_fields(target["public_id"], target["mod_id"], fields)
    journal.status("confirmed")
    payload = {}
    for field in sorted(fields):
        journal.operation = field
        desired = plan["texts"][field]
        manual = field in plan["manual"]
        if equivalent(field, state[field], desired) and (
                not manual or not equivalent_remote(field, state[field], prior[field])):
            journal.status("confirmed", verification="equivalent")
        elif manual:
            copy = journal.path / "manual-description.bbcode"
            if not copy.exists():
                with copy.open("x", encoding="utf-8", newline="") as stream:
                    stream.write(plan["manual"][field]["copy"])
            journal.status("manual", issue="Review manual-description.bbcode in the journal and apply it on Nexus.")
        elif field not in plan["metadata_payload"] or not equivalent_remote(field, state[field], prior[field]):
            journal.status("conflict", issue="Public text differs from the baseline and the approved text.")
        elif journal.last("metadata-intent") and journal.latest_state()["state"] != "rejected":
            previous = journal.latest_state()
            state_name = "pending" if previous["state"] in {"pending", "accepted"} else "uncertain"
            journal.status(state_name, issue="Previous metadata request is not reflected. Reconcile before retrying.")
        elif not finalize_only:
            payload[field] = plan["metadata_payload"][field]
        else:
            journal.status("not-started", issue="Approved metadata is absent. Resume the approved plan.")
    if not payload:
        return
    for field in payload:
        journal.operation = field
        journal.event("metadata-intent", state="requested", fields=sorted(payload), payload_sha256=digest(payload))
    try:
        nexus.data("PATCH", f"/mods/{target['mod_id']}", payload)
    except (PublishingError, OSError, KeyboardInterrupt) as error:
        for field in payload:
            journal.operation = field
            if rejected_write(error):
                journal.status("rejected", request="metadata-intent", http_status=error.status)
            else:
                journal.status("uncertain", request="metadata-intent")
            record_failure(journal, error)
        if isinstance(error, KeyboardInterrupt):
            raise
        return
    for field in payload:
        journal.operation = field
        journal.status("accepted")
    received = nexus.listing_fields(target["public_id"], target["mod_id"], set(payload))
    for field, text in payload.items():
        journal.operation = field
        if equivalent(field, received[field], text):
            journal.status("confirmed")
        elif equivalent_remote(field, received[field], prior[field]):
            journal.status("pending", issue="Metadata accepted. Readback still shows the previous text.")
        else:
            journal.status("conflict", issue="Metadata accepted but returned text or formatting differs.")


def equivalent_remote(field, current, prior):
    return comparable_snapshot({field: current}) == comparable_snapshot({field: prior})


def changelog_step(nexus, plan, journal, finalize_only):
    text = plan["texts"].get("changelog")
    if not text:
        return
    journal.operation = "changelog"
    manifest = plan["manifest"]
    mod_id = manifest["target"]["mod_id"]
    version = manifest["version"]

    def readback():
        try:
            result = changelog_readback(nexus.changelogs(mod_id), version, text)
        except (PublishingError, OSError, ValueError, KeyError, TypeError, AttributeError):
            journal.event("changelog-api-readback", version=version, result="unavailable")
            raise
        journal.event("changelog-api-readback", version=version, result=result)
        return result

    result = readback()
    if result == "missing":
        if journal.last("changelog-intent") and journal.latest_state()["state"] != "rejected":
            journal.status("uncertain", issue="A changelog was requested. No matching readback yet. Do not append again.")
            return
        if finalize_only:
            journal.status("not-started", issue="Approved changelog is absent. Resume the approved plan.")
            return
        body = {"version": version, "changelog": text}
        journal.write("changelog-intent", lambda: nexus.data("POST", f"/mods/{mod_id}/changelogs", body),
                      version=version, payload_sha256=digest(body))
        result = readback()
        if result == "missing":
            journal.status("pending", issue="Changelog accepted. Waiting for readback.")
            return
    if result != "confirmed":
        journal.status("conflict", issue="Authenticated changelog differs from the approval or has multiple rows. Append withheld.")
        return
    journal.status("confirmed")


def changelog_readback(rows, version, text):
    matches = [row for row in rows if row["version"] == version]
    if not matches:
        return "missing"
    if len(matches) > 1:
        return "conflicting"
    return "confirmed" if changelog_matches(matches[0].get("entries"), text) else "incorrect"


def changelog_verification(plan, events, api_status, public_reader, public_retry_wait=None):
    manifest = plan["manifest"]
    version = manifest["version"]
    text = plan["texts"]["changelog"]
    accepted = any(e.get("operation") == "changelog" and e.get("state") == "accepted" for e in events)
    observations = []

    def check_public():
        try:
            result = changelog_readback(public_reader(manifest["target"]["public_id"]), version, text)
        except (PublishingError, OSError, ValueError, TypeError, KeyError):
            return "unavailable"
        return {"confirmed": "verified", "missing": "pending"}.get(result, "different")

    if api_status == "confirmed" and public_reader is not None:
        observations.append(check_public())
        if observations[-1] == "pending" and public_retry_wait is not None:
            public_retry_wait(2)
            observations.append(check_public())
    visibility = observations[-1] if observations else "not-checked"
    result = {"submission_accepted": accepted, "authenticated_readback_confirmed": api_status == "confirmed",
              "authenticated_readback": api_status, "public_visibility": visibility,
              "public_observations": observations}
    if visibility in {"pending", "different"}:
        result["next"] = "Authenticated text matches the approval. The public view differs. Reconcile without appending."
    return result


def record_failure(journal, error):
    previous = journal.latest_state()
    state = previous.get("state") if previous else None
    if isinstance(error, ProcessingPending):
        state = "pending"
    elif isinstance(error, ApiError) and state not in {"rejected", "uncertain"}:
        state = "pending"
    elif state not in {"uncertain", "rejected"}:
        state = "uncertain" if state in {"requested", "accepted"} else "conflict"
    # Transport exceptions may include credentials or signed request URLs.
    issue = str(error) if isinstance(error, PublishingError) else "Interrupted request or invalid response. Check remote state."
    journal.status(state, issue=issue, last_response=previous.get("state") if previous else None)


def run_operations(nexus, path, plan, journal, prior, current, finalize_only, public_changelog_reader=None):
    manifest = plan["manifest"]
    target = manifest["target"]
    public_files, filenames = [], []
    fatal = False
    pending = None
    first_event = len(journal.events)
    try:
        for package in sorted(plan["packages"], key=lambda item: item["spec"].get("primary", False)):
            file_id, filename = package_step(nexus, path, package, journal, manifest, current, finalize_only)
            public_files.append(file_id)
            filenames.append(filename)
        journal.operation = "listing"
        expected = manifest["version"] if manifest.get("update_displayed_version") else prior["version"]
        listing = nexus.listing_fields(target["public_id"], target["mod_id"], {"version", "status"})
        require(listing["status"] == "published", "Listing is no longer published.")
        if listing["version"] == prior["version"] and listing["version"] != expected:
            raise ProcessingPending("Displayed version update is still pending.")
        require(listing["version"] == expected, "Displayed version conflicts with this release.")
        journal.status("confirmed")
        for operation, args in ((metadata_step, (prior,)), (changelog_step, ())):
            try:
                operation(nexus, plan, journal, *args, finalize_only)
            except (PublishingError, KeyError, TypeError, ValueError, AttributeError, OSError) as error:
                record_failure(journal, error)
                fatal = True
    except ProcessingPending as error:
        record_failure(journal, error)
        pending = str(error)
    except (PublishingError, KeyError, TypeError, ValueError, AttributeError, ArithmeticError, OSError, KeyboardInterrupt) as error:
        record_failure(journal, error)
        fatal = True
    journal.operation = None
    states = journal.operations()
    unresolved = {key: state for key, state in states.items() if state != "confirmed"}
    if pending:
        outcome = "processing-pending"
    elif not unresolved and not fatal:
        outcome = "verified"
    elif fatal or any(state in {"rejected", "uncertain", "conflict"} for state in unresolved.values()):
        outcome = "interrupted-or-incomplete"
    else:
        outcome = "verification-pending"
    events = {e["operation"]: e for e in journal.events if e.get("operation") and "state" in e}
    issues = [f"{key} ({state}): {events[key].get('issue', 'Verify before continuing.')}"
              for key, state in unresolved.items() if state != "not-started"]
    result = {"outcome": outcome, "mod_name": manifest["mod_name"], "release_version": manifest["version"],
              "listing": f"https://www.nexusmods.com/{target['game_domain']}/mods/{target['public_id']}",
              "public_file_ids": public_files, "published_filenames": filenames}
    if "changelog" in plan["texts"]:
        # Website visibility is evidence, never a write or lock-release condition.
        changelog_status = next((e["result"] for e in reversed(journal.events[first_event:])
                                 if e["action"] == "changelog-api-readback"), "not-checked")
        result["changelog_verification"] = changelog_verification(
            plan, journal.events, changelog_status, public_changelog_reader)
        journal.event("changelog-verification", **result["changelog_verification"])
    if states.get("listing") == "confirmed":
        result["displayed_version"] = expected
    if unresolved:
        result["issue"] = " ".join(issues) or "Approved operations remain unstarted."
        result["confirmed"] = [key for key, state in states.items() if state == "confirmed"]
        result["outstanding"] = unresolved
        result["accepted"] = sorted({e["operation"] for e in journal.events
                                     if e.get("state") == "accepted" and e["operation"] in unresolved})
        result["next"] = "Reconcile this journal. Use --resume for safe remaining steps or --finalize for verification only."
    journal.event(outcome, public_file_ids=public_files, issue=pending)
    record = {**result, "approval_sha256": plan["approval_sha256"], "operations": states,
              "files": [e for key, e in events.items() if key.startswith("file/") and "public_file_id" in e],
              "artifacts": [p["facts"] for p in plan["packages"]], "archive_hash_verified_remotely": False}
    save_record(journal.path / "publication-record.json", record)
    if fatal:
        verification = result.get("changelog_verification")
        detail = (f"Changelog API readback {verification['authenticated_readback']}. "
                  f"Public visibility {verification['public_visibility']}. " if verification else "")
        raise PublishingError(f"{result.get('issue', 'Publication interrupted.')} "
                              f"Confirmed: {', '.join(result.get('confirmed', [])) or 'none'}. "
                              f"Accepted requests awaiting verification: {', '.join(result.get('accepted', [])) or 'none'}. "
                              f"Outstanding: {', '.join(unresolved) or 'review journal'}. "
                              f"{detail}Check the journal and reconcile before continuing.") from None
    return result


def reconcile(nexus, approved_plan, journal_dir, *, public_changelog_reader=None, public_retry_wait=None):
    verify_approval(approved_plan, approved_plan.get("approval_sha256"))
    events = read_events(journal_dir, approved_plan["approval_sha256"])
    target = approved_plan["manifest"]["target"]
    snapshot = nexus.snapshot(target["public_id"], target["mod_id"], approved_plan["manifest"])
    rows = {}
    for chain in snapshot["files"]:
        for version in chain["versions"]:
            rows[str(version["id"])] = version
    last = events[-1]
    latest_upload = next((item["upload_id"] for item in reversed(events) if item["action"] == "upload-created"), None)
    upload_state = None
    attached = any(item.get("upload_id") == latest_upload and item["action"] in
                   {"create-file-intent", "create-version-intent"} for item in events)
    if latest_upload and not attached:
        upload = nexus.data("GET", f"/uploads/{upload_id(latest_upload)}")
        require(upload_id(upload["id"]) == latest_upload, "Upload readback returned a different session.")
        upload_state = upload.get("state")
    planned = approved_plan["manifest"]["packages"]
    matches = []
    for spec in planned:
        chains = matching_chains(snapshot, spec)
        matches.append({"package": spec["path"], "remote_matches": [row for chain in chains for row in chain["versions"] if row["version"] == spec["version"]]})
    texts = approved_plan["texts"]
    version = approved_plan["manifest"]["version"]
    changes = [row for row in snapshot["changelogs"] if row["version"] == version]
    filenames = {}
    if last["action"] in {"processing-pending", "verification-pending"}:
        for match in matches:
            for row in match["remote_matches"]:
                if row.get("security_scan_status") == "cleared" and row.get("game_scoped_id"):
                    file_id = identifier(str(row["game_scoped_id"]), True)
                    filenames[file_id] = published_filename(nexus, target["public_id"], file_id, row["version"])
    states = {row["operation"]: row["state"] for row in events if "operation" in row and "state" in row}
    legacy = approved_plan.get("plan_version") not in {2, 3} or events[0].get("format") != 2
    if not legacy:
        for package, match in zip(approved_plan["packages"], matches, strict=True):
            key = "file/" + package["facts"]["filename"]
            try:
                linked = locate_attachment(snapshot, package, [e for e in events if e.get("operation") == key])
                match["identity"] = "matched" if linked else "not-started"
            except ProcessingPending:
                match["identity"] = "pending"
            except PublishingError:
                match["identity"] = "conflict"
    api_status = changelog_readback(changes, version, texts.get("changelog", ""))
    verification = (changelog_verification(approved_plan, events, api_status, public_changelog_reader, public_retry_wait)
                    if "changelog" in texts else None)
    return {"journal_last_action": last["action"], "version": snapshot["version"], "planned_package_matches": matches,
            "legacy_read_only": legacy, "journal_operations": states,
            "upload_processing_state": upload_state,
            "known_created_versions": [rows.get(x["version_id"]) for x in events if x["action"] == "version-created"],
            "metadata_matches": {key: equivalent(key, snapshot.get(key), val) for key, val in texts.items() if key != "changelog"},
            "changelog_version_exists": bool(changes),
            "changelog_matches": api_status == "confirmed", "changelog_verification": verification,
            "published_filenames": filenames,
            "archive_hash_verified_remotely": False, "write_attempted": False}
