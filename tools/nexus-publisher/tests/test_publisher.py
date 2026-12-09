import copy
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch
from uuid import UUID

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS))

import publication
from nexus_api import ApiError, Nexus, PublishingError, load_credential
from publication import execute, reconcile, verify_version
from release_plan import GATES, bind_snapshot, build_plan, inspect_zip, retention

IDENTITY = {"name": "Kelaren", "id": "123"}
TARGET = {"game_domain": "enshrouded", "game_id": "5811", "public_id": "22", "mod_id": "444"}
TEXT = "[b]Community Feedback & Mod Requests[/b]\nPublication fixture"
UID = str(UUID(int=1))


class MockNexus:
    def __init__(self, prior):
        self.prior = copy.deepcopy(prior)
        self.events = []
        self.wait = lambda seconds: None
        self.scan = "cleared"
        self.upload_state = "available"
        self.filename_status = None
        self.pending_checks = 0
        self.failed_part = False
        self.failure = None
        self.next_id = 800
        self.uploaded = b""
        self.files_state = copy.deepcopy(prior["files"])

    def snapshot(self, public_id, mod_id, manifest=None):
        return copy.deepcopy(self.prior)

    def files(self, mod_id):
        return copy.deepcopy(self.files_state)

    def versions(self, file):
        rows = copy.deepcopy(next(x["versions"] for x in self.files_state if x["id"] == file))
        if self.pending_checks:
            for row in rows:
                if row["id"] != "701":
                    row["security_scan_status"] = "pending"
            self.pending_checks -= 1
        return rows

    def changelogs(self, mod_id):
        return copy.deepcopy(self.prior["changelogs"])

    def mod(self, public_id):
        return {"version": self.prior["version"]}

    def listing_fields(self, public_id, mod_id, fields):
        return {key: self.prior[key] for key in fields}

    def published_file(self, public_id, file_id):
        if self.filename_status:
            raise ApiError(self.filename_status)
        return {"file_id": file_id, "version": "2.0.0", "file_name": "Nexus published filename.zip"}

    def signed_request(self, method, url, headers, body):
        self.events.append((method, "storage"))
        if self.failed_part:
            raise PublishingError("signed storage test failure")
        if method == "PUT":
            self.uploaded += body
        return b"<CompleteMultipartUploadResult/>", {"ETag": '"e123abc"'}

    def data(self, method, route, body=None):
        self.events.append((method, route))
        if (method, route) == self.failure:
            raise PublishingError("simulated remote failure")
        if route == "/uploads/multipart":
            return {"id": UID, "part_size_bytes": body["size_bytes"] // 2 + 1,
                    "part_presigned_urls": ["https://fixture.s3.amazonaws.com/a?q=1", "https://fixture.s3.amazonaws.com/b?q=1"],
                    "complete_presigned_url": "https://fixture.s3.amazonaws.com/c?q=1"}
        if route == "/uploads":
            self.uploaded = b""
            return {"id": UID, "presigned_url": "https://fixture.s3.amazonaws.com/a?q=1"}
        if route.startswith("/uploads/"):
            return {"id": UID, "state": self.upload_state}
        if method == "GET" and route.startswith("/mod-file-versions/"):
            version_id = route.rsplit("/", 1)[1]
            for chain in self.files_state:
                for version in self.versions(chain["id"]):
                    if version["id"] == version_id:
                        return version
            raise ApiError(404)
        if method == "POST" and (route.startswith("/mod-files/") or route == "/mod-files"):
            self.next_id += 1
            vid = str(self.next_id)
            if route == "/mod-files":
                file_id = str(self.next_id + 100)
                chain = {"id": file_id, "name": body["name"], "versions": []}
                self.files_state.append(chain)
            else:
                file_id = route.split("/")[2]
                chain = next(x for x in self.files_state if x["id"] == file_id)
            item = {"id": vid, "version": body["version"], "name": body["name"],
                    "category": body["file_category"], "security_scan_status": self.scan,
                    "description": body.get("description"), "position": "9", "game_scoped_id": vid,
                    "size_in_bytes": len(self.uploaded), "is_primary": body["primary_mod_manager_download"]}
            chain["versions"].append(item)
            if body["update_mod_version"]:
                self.prior["version"] = body["version"]
            if route == "/mod-files":
                return {"id": file_id}
            return {"file": {"id": file_id}, "version": {"id": vid}}
        if route == "/mods/444" and method == "PATCH":
            self.prior.update(body)
            return None
        if route.endswith("/changelogs"):
            self.prior["changelogs"].append({"version": body["version"], "entries": body["changelog"].splitlines()})
            return {}
        raise AssertionError((method, route))


class Fixture(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.path = self.root / "manifest.json"
        self.journals = self.root / "journals"
        self.journals.mkdir()
        self.zip = self.root / "Release.zip"
        self.archive()
        (self.root / "evidence.md").write_text("test evidence", encoding="utf-8")
        (self.root / "description.bbcode").write_text(TEXT, encoding="utf-8")
        (self.root / "changelog.txt").write_text("Package checks updated.", encoding="utf-8")
        self.manifest = {
            "schema_version": 1, "mode": "release", "channel": "stable", "slug": "example-fixture",
            "mod_name": "Example", "version": "2.0.0", "target": dict(TARGET),
            "packages": [{"path": self.zip.name, "size_bytes": self.zip.stat().st_size,
                          "sha256": hashlib.sha256(self.zip.read_bytes()).hexdigest(),
                          "version": "2.0.0", "name": "Example", "category": "main", "strategy": "update",
                          "file_id": "555", "previous_version_id": "701", "primary": True,
                          "components": [{"id": "example", "version": "2.0.0"}],
                          "required_notices": ["LICENSE"], "installation_scope": "server"}],
            "text": {"description": "description.bbcode", "changelog": "changelog.txt"},
            "compatibility": {"game": "isolated fixture", "kiln": "test", "scope": "server"},
            "gates": {key: {"status": "passed", "evidence": "evidence.md"} for key in GATES},
            "author_decisions": [], "retention_versions": 4, "download_check": True, "update_displayed_version": True,
        }
        self.prior = {
            "identity": IDENTITY, "target": {"id": "444", "public_id": "22", "name": "Example", "affiliation": "owner"},
            "version": "1.0.0", "status": "published", "summary": "Before", "description": "Before",
            "files": [{"id": "555", "name": "Example", "versions": [{"id": "701", "position": "1", "version": "1.0.0"}]}],
            "changelogs": [],
        }
        self.write()

    def archive(self, name="LICENSE"):
        with zipfile.ZipFile(self.zip, "w") as archive:
            archive.writestr(name, "MIT software license")
            archive.writestr("kiln.mod.json", json.dumps({"id": "example", "version": "2.0.0", "entryAssembly": "mod.dll"}))
            archive.writestr("mod.dll", b"fixture")

    def write(self):
        self.path.write_text(json.dumps(self.manifest), encoding="utf-8")

    def approved(self):
        return build_plan(self.path, self.prior)

    def run_approved(self, nexus, plan=None, allowed=True):
        plan = self.approved() if plan is None else plan
        return execute(nexus, self.path, plan, plan["approval_sha256"], self.journals,
                       execute_requested=allowed, allow_experimental=allowed)

    def test_dry_run_is_local_and_blocked(self):
        result = subprocess.run([sys.executable, "-B", str(TOOLS / "nexus_publisher.py"), "plan", str(self.path)],
                                capture_output=True, text=True, check=False)
        self.assertEqual(result.returncode, 0, result.stderr)
        plan = json.loads(result.stdout)
        self.assertIn("Authenticated remote preflight required.", plan["blockers"])
        self.assertIsNone(plan["remote_snapshot_sha256"])

    def test_stamped_plan_inspects_archive_once_and_binds_written_manifest(self):
        package = self.manifest["packages"][0]
        package.pop("size_bytes")
        package.pop("sha256")
        self.write()
        stamped = self.root / "stamped.json"
        with patch("release_plan.inspect_zip", wraps=inspect_zip) as inspect:
            plan = bind_snapshot(build_plan(self.path, stamp_to=stamped), self.prior)
            self.assertEqual(inspect.call_count, 1)
        self.assertEqual(plan["manifest_sha256"], hashlib.sha256(stamped.read_bytes()).hexdigest())
        self.assertEqual(plan, build_plan(stamped, self.prior))

    def test_explicit_execution_required(self):
        nexus = MockNexus(self.prior)
        with self.assertRaisesRegex(PublishingError, "requires both"):
            self.run_approved(nexus, allowed=False)
        self.assertEqual(nexus.events, [])

    def test_publish_and_no_automatic_archive_or_duplicate_retry(self):
        nexus = MockNexus(self.prior)
        plan = self.approved()
        result = self.run_approved(nexus, plan)
        self.assertEqual(result["outcome"], "verified")
        self.assertEqual(result["published_filenames"], ["Nexus published filename.zip"])
        self.assertIn(("GET", "/mod-file-versions/801"), nexus.events)
        self.assertFalse(any(route.endswith("/download-link") for _, route in nexus.events))
        self.assertIn(("POST", "/mod-files/555/versions"), nexus.events)
        self.assertFalse(plan["archive_existing_file"])
        before = len(nexus.events)
        with self.assertRaises(PublishingError):
            self.run_approved(nexus, plan)
        self.assertEqual(len(nexus.events), before)

    def test_fresh_logical_file(self):
        package = self.manifest["packages"][0]
        package.update(strategy="new", name="Alternate format")
        package.pop("file_id")
        package.pop("previous_version_id")
        self.write()
        nexus = MockNexus(self.prior)
        self.assertEqual(self.run_approved(nexus)["outcome"], "verified")
        self.assertIn(("POST", "/mod-files"), nexus.events)

    def test_wrong_game_or_mod(self):
        self.manifest["target"]["game_id"] = "77"
        self.write()
        with self.assertRaisesRegex(PublishingError, "Only Enshrouded"):
            self.approved()
        self.manifest["target"] = dict(TARGET, mod_id="999")
        self.write()
        with self.assertRaisesRegex(PublishingError, "different account or target"):
            self.approved()

    def test_wrong_file_and_old_predecessor(self):
        row = self.manifest["packages"][0]
        row["file_id"] = "999"
        self.write()
        self.assertIn("Update file does not belong to the verified mod.", self.approved()["blockers"])
        row["file_id"] = "555"
        row["previous_version_id"] = "702"
        self.write()
        self.assertIn("The approved predecessor is not the latest verified file version.", self.approved()["blockers"])

    def test_missing_and_changed_archive(self):
        plan = self.approved()
        self.zip.write_bytes(b"changed")
        nexus = MockNexus(self.prior)
        with self.assertRaisesRegex(PublishingError, "SHA-256"):
            self.run_approved(nexus, plan)
        self.zip.unlink()
        with self.assertRaisesRegex(PublishingError, "missing"):
            self.approved()
        self.assertEqual(nexus.events, [])

    def test_archive_path_and_component_checks(self):
        self.archive("../LICENSE")
        row = self.manifest["packages"][0]
        row.update(size_bytes=self.zip.stat().st_size, sha256=hashlib.sha256(self.zip.read_bytes()).hexdigest())
        self.write()
        with self.assertRaisesRegex(PublishingError, "supplied root"):
            self.approved()
        self.archive()
        row.update(size_bytes=self.zip.stat().st_size, sha256=hashlib.sha256(self.zip.read_bytes()).hexdigest())
        row["components"][0]["version"] = "3.0.0"
        self.write()
        with self.assertRaisesRegex(PublishingError, "identities or versions"):
            self.approved()

    def test_manifest_and_text_changes_invalidate_approval(self):
        plan = self.approved()
        self.path.write_text(self.path.read_text() + "\n", encoding="utf-8")
        with self.assertRaisesRegex(PublishingError, "have changed"):
            self.run_approved(MockNexus(self.prior), plan)
        self.write()
        (self.root / "description.bbcode").write_text(TEXT + "\nChanged", encoding="utf-8")
        with self.assertRaisesRegex(PublishingError, "have changed"):
            self.run_approved(MockNexus(self.prior), plan)

    def test_evidence_changes_invalidate_approval(self):
        plan = self.approved()
        (self.root / "evidence.md").write_text("changed evidence", encoding="utf-8")
        with self.assertRaisesRegex(PublishingError, "have changed"):
            self.run_approved(MockNexus(self.prior), plan)

    def test_duplicate_versions_and_changelogs_block(self):
        self.prior["changelogs"] = [{"version": "2.0.0", "entries": ["already there"]}]
        self.prior["files"][0]["versions"][0]["version"] = "2.0.0"
        blockers = self.approved()["blockers"]
        self.assertIn("The package version already exists on its update chain.", blockers)
        self.assertIn("A changelog for this version already exists.", blockers)

    def test_description_only_and_closed_gates(self):
        self.manifest.update(mode="description-only", version="1.0.0", packages=[], update_displayed_version=False)
        self.manifest["text"] = {"description": "description.bbcode"}
        self.manifest["gates"]["published_copy_review"] = {"status": "passed", "evidence": "evidence.md"}
        self.write()
        nexus = MockNexus(self.prior)
        self.assertEqual(self.run_approved(nexus)["outcome"], "verified")
        self.assertEqual(nexus.events, [("PATCH", "/mods/444")])

    def test_interrupted_upload_retains_lock_and_disallows_retry(self):
        plan = self.approved()
        nexus = MockNexus(self.prior)
        nexus.failed_part = True
        with self.assertRaisesRegex(PublishingError, "Reconcile|reconcile"):
            self.run_approved(nexus, plan)
        self.assertTrue((self.journals / "mod-444.lock").is_file())
        self.assertFalse(any(url.startswith("/mod-files") for _, url in nexus.events))
        self.assertEqual(len(list(self.journals.glob("*/events.jsonl"))), 1)

    def test_pending_then_clear_and_quarantine(self):
        nexus = MockNexus(self.prior)
        nexus.pending_checks = 2
        self.assertEqual(self.run_approved(nexus)["outcome"], "verified")
        jar = MockNexus(self.prior)
        row = copy.deepcopy(self.manifest["packages"][0])
        jar.files_state[0]["versions"] = [{"id": "812", "security_scan_status": "quarantined"}]
        with self.assertRaisesRegex(PublishingError, "not eligible"):
            verify_version(jar, "555", "812", {"spec": row, "facts": {}}, None)

    def test_upload_processing_pending_is_bounded_and_reconciled_read_only(self):
        plan = self.approved()
        nexus = MockNexus(self.prior)
        nexus.upload_state = "created"
        result = self.run_approved(nexus, plan)
        self.assertEqual(result["outcome"], "processing-pending")
        self.assertEqual(nexus.events.count(("GET", f"/uploads/{UID}")), 4)
        self.assertTrue((self.journals / "mod-444.lock").exists())
        self.assertFalse(any(route.startswith("/mod-files") for _, route in nexus.events))
        nexus.upload_state = "available"
        report = reconcile(nexus, plan, self.journals / plan["approval_sha256"])
        self.assertEqual(report["upload_processing_state"], "available")
        self.assertFalse(report["write_attempted"])

    def test_pending_scan_does_not_claim_availability(self):
        nexus = MockNexus(self.prior)
        nexus.scan = "pending"
        self.assertEqual(self.run_approved(nexus)["outcome"], "processing-pending")
        self.assertEqual(nexus.events.count(("GET", "/mod-file-versions/801")), 4)
        self.assertTrue((self.journals / "mod-444.lock").exists())

    def test_unavailable_filename_remains_pending_after_metadata_writes(self):
        nexus = MockNexus(self.prior)
        nexus.filename_status = 403
        plan = self.approved()
        result = self.run_approved(nexus, plan)
        self.assertEqual(result["outcome"], "verification-pending")
        self.assertIn(("PATCH", "/mods/444"), nexus.events)
        self.assertTrue((self.journals / "mod-444.lock").exists())
        nexus.prior["files"] = nexus.files_state
        nexus.filename_status = None
        report = reconcile(nexus, plan, self.journals / plan["approval_sha256"])
        self.assertEqual(report["published_filenames"], {"801": "Nexus published filename.zip"})
        self.assertTrue(report["changelog_matches"])

    def test_experimental_write_rejection_has_no_followup_write(self):
        nexus = MockNexus(self.prior)
        nexus.failure = ("POST", "/mods/444/changelogs")
        with self.assertRaises(PublishingError):
            self.run_approved(nexus)
        self.assertEqual(nexus.events.count(("POST", "/mods/444/changelogs")), 1)
        self.assertTrue((self.journals / "mod-444.lock").exists())

    def test_multipart_failure_stops_before_attach(self):
        plan = self.approved()
        nexus = MockNexus(self.prior)
        nexus.failed_part = True
        with patch.object(publication, "SINGLE_PART_LIMIT", 1), self.assertRaises(PublishingError):
            self.run_approved(nexus, plan)
        self.assertIn(("POST", "/uploads/multipart"), nexus.events)
        self.assertFalse(any(url.startswith("/mod-files") for _, url in nexus.events))

    def test_multipart_success(self):
        nexus = MockNexus(self.prior)
        with patch.object(publication, "SINGLE_PART_LIMIT", 1):
            self.assertEqual(self.run_approved(nexus)["outcome"], "verified")

    def test_partial_release_reconciles_without_repeating_the_attachment(self):
        second = copy.deepcopy(self.manifest["packages"][0])
        secondary_archive = self.root / "Companion.zip"
        secondary_archive.write_bytes(self.zip.read_bytes())
        second.update(path=secondary_archive.name, name="Companion", category="optional", primary=False,
                      file_id="556", previous_version_id="702")
        self.manifest["packages"].append(second)
        self.prior["files"].append({"id": "556", "name": "Companion",
                                    "versions": [{"id": "702", "position": "1", "version": "1.0.0"}]})
        self.write()
        plan = self.approved()
        nexus = MockNexus(self.prior)
        nexus.failure = ("POST", "/mod-files/555/versions")
        with self.assertRaises(PublishingError):
            self.run_approved(nexus, plan)
        nexus.prior["files"] = nexus.files_state
        before = list(nexus.events)
        report = reconcile(nexus, plan, self.journals / plan["approval_sha256"])
        self.assertFalse(report["write_attempted"])
        self.assertEqual(len(report["known_created_versions"]), 1)
        self.assertEqual(nexus.events, before)

    def test_draft_accepts_unresolved_update_chain_for_a_local_plan(self):
        self.manifest["channel"] = "draft"
        package = self.manifest["packages"][0]
        package.pop("file_id")
        package.pop("previous_version_id")
        self.write()
        self.assertIn("Verified update file and predecessor IDs required.", build_plan(self.path)["blockers"])

    def test_remote_state_changed_after_approval(self):
        plan = self.approved()
        remote = copy.deepcopy(self.prior)
        remote["description"] = "Other approved edit"
        nexus = MockNexus(remote)
        with self.assertRaisesRegex(PublishingError, "state changed"):
            self.run_approved(nexus, plan)
        self.assertEqual(nexus.events, [])

    def test_invalid_metadata_and_open_rights_gate(self):
        self.manifest["packages"][0]["description"] = "x" * 256
        self.write()
        with self.assertRaisesRegex(PublishingError, "description"):
            self.approved()
        self.manifest["packages"][0]["description"] = "Short"
        self.manifest["gates"]["asset_and_third_party_rights"]["status"] = "pending"
        self.write()
        self.assertIn("Gate open: asset_and_third_party_rights.", self.approved()["blockers"])


class TransportTests(unittest.TestCase):
    def test_target_snapshot_uses_only_documented_authenticated_reads(self):
        routes = {
            "/v1/users/validate.json": {"name": "Kelaren", "user_id": 123, "email": "not for output"},
            "/v3/team-mods": {"data": {"mods": [{"mod": {"id": "444", "game_scoped_id": "22", "name": "Example",
                "game": {"id": "5811", "domain_name": "enshrouded"}}, "affiliation": "owner"}]}, "meta": {"total_count": 1}},
            "/v3/games/enshrouded/mods/22": {"data": {"id": "444", "game_scoped_id": "22", "game_id": "5811",
                "version": "1.0.0", "status": "published", "description": "Current"}},
            "/v1/games/enshrouded/mods/22.json": {"mod_id": 22, "game_id": 5811, "domain_name": "enshrouded", "summary": "Short"},
            "/v3/mods/444/files": {"data": {"mod_files": [{"id": "555", "name": "Primary"}]}},
            "/v3/mod-files/555/versions": {"data": {"versions": [{"id": "701", "game_scoped_id": "101",
                "name": "Primary", "version": "1.0.0", "position": "1", "manifest_url": "not for output"}]}},
            "/v3/mods/444/changelogs": {"data": [], "meta": {"total_count": 0}},
        }
        def read(method, url, headers, body):
            self.assertEqual(method, "GET")
            self.assertEqual(headers["apikey"], "mock-key")
            self.assertTrue(url.startswith("https://api.nexusmods.com/"))
            self.assertIsNone(body)
            return json.dumps(routes[url.removeprefix("https://api.nexusmods.com").split("?")[0]]).encode(), {}
        result = Nexus("mock-key", read).snapshot("22", "444")
        self.assertEqual(result["summary"], "Short")
        self.assertEqual(result["files"][0]["versions"][0]["game_scoped_id"], "101")
        self.assertNotIn("not for output", json.dumps(result))
        with self.assertRaisesRegex(PublishingError, "no verified"):
            Nexus("mock-key", read).snapshot("22", "567")
        scoped = {"text": {"description": "example.bbcode"}, "packages": [], "version": "1.0.0"}
        seen = []
        def read_scoped(method, url, headers, body):
            seen.append(url)
            return read(method, url, headers, body)
        result = Nexus("mock-key", read_scoped).snapshot("22", "444", scoped)
        self.assertEqual(len(seen), 3)
        self.assertEqual(result["files"], [])
        self.assertEqual(result["changelogs"], [])

    def test_missing_wrong_and_env_credentials(self):
        with self.assertRaisesRegex(PublishingError, "not found"):
            load_credential(lambda _: None, {})
        self.assertEqual(load_credential(lambda _: None, {"NEXUSMODS_API_KEY": "mock-key"})[1], "process environment")
        def inaccessible(_):
            raise PublishingError("Windows Credential Manager is inaccessible.")
        with self.assertRaisesRegex(PublishingError, "inaccessible"):
            load_credential(inaccessible, {"NEXUSMODS_API_KEY": "ignored"})

    def test_identity_and_authentication_failure(self):
        def wrong(*_):
            return b'{"name":"someone-else","user_id":5}', {}
        with self.assertRaisesRegex(PublishingError, "does not match"):
            Nexus("mock-key", wrong).identity()
        def rejected(*_):
            raise ApiError(401)
        with self.assertRaisesRegex(PublishingError, "HTTP 401"):
            Nexus("mock-key", rejected).identity()

    def test_rate_limit_get_but_never_post_retry(self):
        calls = []
        def transport(method, *_):
            calls.append(method)
            if len(calls) < 2 or method == "POST":
                raise ApiError(429, 1)
            return b'{"name":"Kelaren","user_id":1}', {}
        nexus = Nexus("mock-key", transport, wait=lambda _: None)
        self.assertEqual(nexus.identity()["name"], "Kelaren")
        self.assertEqual(calls, ["GET", "GET"])
        with self.assertRaises(ApiError):
            nexus.data("POST", "/uploads", {})
        self.assertEqual(calls.count("POST"), 1)

    def test_signed_destination_and_auth_redaction(self):
        calls = []
        def transport(method, url, headers, body):
            calls.append(headers)
            raise ApiError(403)
        nexus = Nexus("mock-secret", transport)
        for endpoint in ("https://127.0.0.1/a?q=secret", "http://x.s3.amazonaws.com/a?q=secret",
                         "https://x.s3.amazonaws.com.evil.invalid/a?q=secret"):
            with self.assertRaisesRegex(PublishingError, "unexpected"):
                nexus.signed_request("PUT", endpoint, {}, b"")
        with self.assertRaises(PublishingError) as result:
            nexus.signed_request("PUT", "https://x.s3.amazonaws.com/a?q=secret", {"Content-Type": "binary"}, b"")
        self.assertNotIn("secret", str(result.exception))
        self.assertEqual(calls, [{"Content-Type": "binary"}])

    def test_signed_upload_allows_only_the_nexus_r2_host(self):
        calls = []

        def transport(method, url, headers, body):
            calls.append((method, url, headers, body))
            return b"", {}

        nexus = Nexus("mock-secret", transport)
        host = "nexus-files.04fb79c0e95598720de4dff7e8d589b5.r2.cloudflarestorage.com"
        signed = f"https://{host}/upload?X-Amz-Signature=fixture"
        headers = {"Content-Type": "application/octet-stream"}
        nexus.signed_request("PUT", signed, headers, b"archive")
        for endpoint in (f"https://{host}.invalid/upload?q=fixture",
                         signed.replace("04fb79c0e95598720de4dff7e8d589b5", "0" * 32),
                         signed.replace("https://", "http://"), signed.split("?")[0]):
            with self.assertRaisesRegex(PublishingError, "unexpected signed storage destination"):
                nexus.signed_request("PUT", endpoint, headers, b"archive")
        with self.assertRaisesRegex(PublishingError, "unexpected signed storage destination"):
            nexus.signed_request("PUT", signed, {"Authorization": "fixture"}, b"archive")
        self.assertEqual(calls, [("PUT", signed, headers, b"archive")])


class RetentionTests(unittest.TestCase):
    def test_grouping_protection_and_manual_archive(self):
        def row(i):
            return {"version": f"1.0.{i}", "published_at": f"2026-12-0{i}T00:00:00Z", "stable": True,
                    "tested": True, "published": True, "verified_available": True, "complete": True,
                    "files": [{"id": f"{i}01", "game_scoped_id": f"{i}02", "category": "main"},
                              {"id": f"{i}03", "game_scoped_id": f"{i}04", "category": "optional"}],
                    "protected_reason": "required rollback dependency" if i == 2 else ""}
        entries = [row(i) for i in range(1, 8)]
        entries[-1]["complete"] = False
        plan = retention(entries)
        self.assertEqual([x["version"] for x in plan["retained"]], ["1.0.6", "1.0.5", "1.0.4", "1.0.3"])
        self.assertEqual([x["version"] for x in plan["manual_archive_candidates"]], ["1.0.1"])
        self.assertEqual([x["version"] for x in plan["protected_or_unverified"]], ["1.0.7", "1.0.2"])
        self.assertEqual(len(plan["retained"][0]["files"]), 2)


if __name__ == "__main__":
    unittest.main()
