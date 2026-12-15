"""Exercise real request serialization, journals and recovery with an offline Nexus transport."""
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch
from urllib.parse import urlsplit
from uuid import UUID

import test_publisher as original

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import descriptions
import nexus_publisher
from journal import Journal, exclusive
from nexus_api import ApiError, NEXUS_R2_UPLOAD_HOST, Nexus, PublishingError, public_changelogs
from publication import execute, reconcile
from release_plan import bind_snapshot, build_plan, digest

READBACK = json.loads(Path(__file__).with_name("nexus_readbacks.json").read_text(encoding="utf-8"))
SCANS = READBACK["version_pending"]
HEADER = "[b]Community Feedback & Mod Requests[/b]\n"
SECRET = "fixture-api-key"
SIGNED = "signature-fixture"


class Server:
    """Return v3 envelopes, legacy file records, and storage replies from independent state."""

    def __init__(self):
        self.calls = []
        self.waits = []
        self.host = NEXUS_R2_UPLOAD_HOST
        self.api = Nexus(SECRET, self.request, wait=self.waits.append)
        self.version = "1.0.0"
        self.summary = "Before"
        self.description = "Before"
        self.logs = []
        self.files = {"555": [{"id": "701", "position": "1.0", "version": "1.0.0",
                               "game_scoped_id": "203", "name": "Example", "is_primary": True}]}
        self.names = {"555": "Example"}
        self.session = 0
        self.uploads = {}
        self.storage = {}
        self.next_id = 800
        self.filename_missing = False
        self.scan = "cleared"
        self.state = "available"
        self.failure_after = None
        self.failure_before = None
        self.invalid_attach_reply = False
        self.incomplete_read = False
        self.capture = []
        self.account = "123"

    def request(self, method, url, headers, body):
        parts = urlsplit(url)
        path = parts.path
        self.calls.append((method, path))
        if parts.hostname == self.host:
            assert "apikey" not in headers and SECRET not in repr(headers)
            key = path.strip("/").split("/")[0]
            if method == "PUT":
                self.storage[key] = self.storage.get(key, b"") + body
                return b"", {"etag": '"abc123"'}
            assert b"<ETag>abc123</ETag>" in body
            return b'<CompleteMultipartUploadResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/"/>', {}
        assert parts.hostname == "api.nexusmods.com" and headers["apikey"] == SECRET
        data = json.loads(body) if body else None
        if self.failure_before == (method, path):
            raise ApiError(422)
        result = self.route(method, path, data)
        if self.failure_after == (method, path):
            self.failure_after = None
            raise TimeoutError(f"{SECRET} {SIGNED}")
        if result is None:
            return b"", {}
        if path.startswith("/v3/"):
            result = {"data": result}
            if path.endswith(("/team-mods", "/changelogs")):
                result["meta"] = {"page": 1, "total_count": len(self.logs) if "changelog" in path else 1,
                                  "page_size": 100}
        return json.dumps(result, ensure_ascii=False).encode(), {}

    def route(self, method, path, data):
        if path == "/v1/users/validate.json":
            return {"name": "Kelaren", "user_id": self.account}
        if path == "/v3/team-mods":
            return {"mods": [{"mod": {"id": "444", "game_scoped_id": "22", "name": "Example",
                                      "game": {"id": "5811", "domain_name": "enshrouded"}}, "affiliation": "owner"}]}
        if path == "/v3/games/enshrouded/mods/22":
            return {"status": "published", "game_id": "5811", "id": "444", "game_scoped_id": "22",
                    "description": self.description, "version": self.version}
        if path == "/v1/games/enshrouded/mods/22.json":
            return {"game_id": 5811, "domain_name": "enshrouded", "mod_id": 22, "summary": self.summary}
        if path == "/v3/mods/444/files":
            return {"mod_files": [{"id": key, "name": name} for key, name in self.names.items()]}
        if path == "/v3/mods/444" and method == "PATCH":
            self.capture.append(data)
            if "summary" in data:
                self.summary = data["summary"]
            if "description" in data:
                self.description = data["description"].replace("&", "&amp;").replace("\n", "\n<br />")
            return None
        if path == "/v3/mods/444/changelogs":
            if method == "POST":
                self.logs.append({"version": data["version"], "entries": [
                    line.replace("&", "&amp;") for line in data["changelog"].splitlines() if line.strip()]})
                return self.logs[-1]
            return self.logs
        if path in ("/v3/uploads", "/v3/uploads/multipart"):
            self.session += 1
            key = str(UUID(int=self.session))
            self.uploads[key] = data
            url = f"https://{self.host}/{key}"
            if path.endswith("/multipart"):
                return {"id": key, "part_size_bytes": data["size_bytes"] // 2 + 1,
                        "part_presigned_urls": [url + f"/{idx}?s={SIGNED}" for idx in (1, 2)],
                        "complete_presigned_url": url + "?s=" + SIGNED}
            return {"id": key, "presigned_url": url + "?s=" + SIGNED}
        if path.startswith("/v3/uploads/"):
            key = path.split("/")[3]
            if key not in self.storage:
                return {"id": key, "state": "created"}
            assert len(self.storage[key]) == self.uploads[key]["size_bytes"]
            return {"id": key, "state": self.state, "filename": "generated-storage-name.zip"}
        if path.startswith("/v3/mod-files/") and method == "GET":
            return {"versions": self.files[path.split("/")[3]]}
        if path.startswith("/v3/mod-files") and method == "POST":
            self.next_id += 1
            new = path == "/v3/mod-files"
            chain = str(self.next_id + 100) if new else path.split("/")[3]
            rows = self.files.setdefault(chain, [])
            if not new:
                assert not data["archive_existing_file"] and data["previous_version_id"] == rows[-1]["id"]
            self.names.setdefault(chain, data["name"])
            row = dict(SCANS, id=str(self.next_id), game_scoped_id=str(self.next_id+8000),
                       category=data["file_category"], name=data["name"], version=data["version"],
                       description=data.get("description"), size_in_bytes=len(self.storage[data["upload_id"]]),
                       is_primary=data["primary_mod_manager_download"], file={"id": chain, "name": self.names[chain]},
                       security_scan_status=self.scan)
            rows.append(row)
            if data["update_mod_version"]:
                self.version = row["version"]
            if self.invalid_attach_reply:
                return {}
            if new:
                return {"id": chain, "name": row["name"], "file_category": row["category"]}
            return {"file": {"id": chain}, "version": {"id": row["id"], "position": "4.0"}}
        if path.startswith("/v3/mod-file-versions/"):
            if self.incomplete_read:
                raise ApiError(404)
            item = next(v for group in self.files.values() for v in group if v["id"] == path.split("/")[-1])
            return {k: v for k, v in item.items() if k != "description"}
        if path.startswith("/v1/games/enshrouded/mods/22/files/"):
            if self.filename_missing:
                raise ApiError(404)
            public = path.rsplit("/", 1)[-1].split(".")[0]
            item = next(v for group in self.files.values() for v in group if v["game_scoped_id"] == public)
            name = READBACK["nexus_names"][int(item["is_primary"])]
            return {"file_id": int(public), "version": item["version"], "file_name": name}
        raise AssertionError((method, path))

    def writes(self):
        return [item for item in self.calls if item[0] != "GET"]


class Recovery(unittest.TestCase):
    def setUp(self):
        original.Fixture.setUp(self)
        self.server = Server()
        self.description = self.root / "description.bbcode"

    archive = original.Fixture.archive
    write = original.Fixture.write

    def plan(self):
        self.write()
        local = build_plan(self.path)
        self.approved = bind_snapshot(local, self.server.api.snapshot("22", "444", self.manifest))
        self.directory = self.journals / self.approved["approval_sha256"]
        self.lock = self.journals / "mod-444.lock"

    def run_plan(self, **options):
        return execute(self.server.api, self.path, self.approved, self.approved["approval_sha256"],
                       self.journals, execute_requested=True, allow_experimental=True, **options)

    def description_only(self, text):
        self.manifest.update(mode="description-only", version="1.0.0", packages=[], update_displayed_version=False)
        self.manifest["text"] = {"description": "description.bbcode"}
        self.manifest["gates"]["published_copy_review"] = {"status": "passed", "evidence": "evidence.md"}
        self.description.write_bytes(text.encode())

    def test_listing_517_round_trip_and_formatting_recovery(self):
        fix = READBACK["description_517"]
        self.description_only(HEADER + fix["submitted_previously"])
        self.plan()
        expected = HEADER + fix["corrected_input"]
        self.assertEqual(self.approved["metadata_payload"], {"description": expected})
        self.assertEqual(self.run_plan()["outcome"], "verified")
        self.assertEqual(self.server.capture, [{"description": expected}])
        for key, verdict in (("corrected_readback", True), ("failed_readback", False)):
            self.server.description = HEADER + fix[key]
            result = reconcile(self.server.api, self.approved, self.directory)
            self.assertEqual(result["metadata_matches"]["description"], verdict)

    def test_preserves_structure_code_unicode_and_spacing(self):
        raw = (HEADER + "  déjà  vu \n\n[color=#AABBCC][b]Ω[/b][/color]\n"
               "[list=1]\n[*]first\n[*]second\n[/list]\n[url=https://example.org/?x=1&y=2]link[/url]\n"
               "[code]  <br /> &amp; [*]literal[/*]  [/code]")
        remote = raw.replace("first\n", "first[/*]\n").replace("second\n", "second[/*]\n")
        remote = remote.replace("[/list]\n", "[/list]").replace("&y=", "&amp;y=")
        self.assertEqual(descriptions.convert(raw), (raw, None))
        self.assertTrue(descriptions.equivalent("description", remote, raw))
        for change in (("  vu", " vu"), ("\n\n", "\n"), ("[b]", ""), ("Ω", "O"),
                       ("#AABBCC", "#112233"), ("?x=1", "?x=2"), ("first", "third"),
                       ("list=1", "list"), ("  <br />", " <br />")):
            self.assertFalse(descriptions.equivalent("description", remote.replace(*change), raw), change)

    def test_normalized_snapshot_and_unchanged_metadata_skip_patch(self):
        self.description_only(HEADER + "[list]\n[*]one\n[/list]\nNext")
        self.manifest["text"]["summary"] = "summary.txt"
        (self.root / "summary.txt").write_text("Before\n", encoding="utf-8")
        self.server.description = self.description.read_text()
        self.plan()
        self.server.description = self.server.description.replace("one", "one[/*]").replace("[/list]\n", "[/list]")
        self.assertEqual(self.approved["metadata_payload"], {})
        self.assertEqual(self.run_plan()["outcome"], "verified")
        self.assertEqual(self.server.writes(), [])

    def test_unsafe_copy_withheld_without_blocking_release_or_changelog(self):
        self.description.write_text(HEADER+"<div>Review</div>", encoding="utf-8")
        self.plan()
        self.assertNotIn("description", self.approved["metadata_payload"])
        result = self.run_plan()
        self.assertTrue((self.directory / "manual-description.bbcode").is_file())
        self.assertEqual(result["outcome"], "verification-pending")
        self.assertEqual(len(self.server.logs), 1)
        self.assertFalse(self.server.capture)

    def test_generated_filename_late_recovery_finalizes_without_repeating_writes(self):
        self.plan()
        self.server.filename_missing = True
        self.assertEqual(self.run_plan()["outcome"], "verification-pending")
        self.assertTrue(self.lock.exists())
        previous = self.server.writes()
        self.server.filename_missing = False
        result = self.run_plan(finalize_only=True)
        self.assertEqual(result["published_filenames"], [READBACK["nexus_names"][1]])
        self.assertEqual(self.server.writes(), previous)
        self.assertFalse(self.lock.exists())
        self.assertTrue((self.directory / "publication-record.json").exists())

    def test_manual_field_matching_unreviewed_baseline_keeps_lock(self):
        markup = HEADER + "<div>Check formatting</div>"
        self.description_only(markup)
        self.server.description = markup
        self.plan()
        self.assertEqual(self.run_plan()["outstanding"]["description"], "manual")
        result = self.run_plan(finalize_only=True)
        self.assertEqual(result["outcome"], "verification-pending")
        self.assertTrue(self.lock.exists())
        self.assertFalse(self.server.writes())

    def test_crash_after_new_intent_supersedes_previous_rejection(self):
        self.plan()
        self.server.failure_before = ("POST", "/v3/mods/444/changelogs")
        with self.assertRaisesRegex(PublishingError, "rejected"):
            self.run_plan()
        self.server.failure_before = None
        journal = Journal(self.journals, self.approved["approval_sha256"], resume=True)
        journal.operation = "changelog"
        journal.event("changelog-intent", state="requested", version="2.0.0")
        before = self.server.writes()
        self.assertEqual(self.run_plan(resume=True)["outstanding"]["changelog"], "uncertain")
        self.assertEqual(self.server.writes(), before)
        self.assertTrue(self.lock.exists())

    def test_crash_after_upload_retry_intent_never_opens_another_session(self):
        self.plan()
        self.server.failure_before = ("POST", "/v3/uploads")
        with self.assertRaisesRegex(PublishingError, "rejected"):
            self.run_plan()
        self.server.failure_before = None
        journal = Journal(self.journals, self.approved["approval_sha256"], resume=True)
        journal.operation = "upload/Release.zip"
        journal.event("create-single-upload-intent", state="requested", filename="Release.zip")
        before = self.server.writes()
        with self.assertRaisesRegex(PublishingError, "creation outcome is uncertain"):
            self.run_plan(resume=True)
        self.assertEqual(self.server.writes(), before)
        self.assertTrue(self.lock.exists())

    def test_uncertain_version_request_with_delayed_visibility_is_never_replayed(self):
        self.plan()
        self.server.failure_after = ("POST", "/v3/mod-files/555/versions")
        with self.assertRaises(PublishingError):
            self.run_plan()
        accepted = self.server.files["555"].pop()
        before = self.server.writes()
        self.assertEqual(self.run_plan(resume=True)["outcome"], "processing-pending")
        self.assertEqual(self.server.writes(), before)
        self.assertTrue(self.lock.exists())
        self.server.files["555"].append(accepted)
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(self.server.writes().count(("POST", "/v3/mod-files/555/versions")), 1)

    def test_two_components_and_delayed_scan_preserve_primary_order(self):
        spec = self.manifest["packages"][0]
        second = dict(spec, name="Optional relay", version="1.1.7", category="optional", primary=False,
                      path="Relay.zip", strategy="new")
        for key in ("file_id", "previous_version_id"):
            second.pop(key)
        (self.root / "Relay.zip").write_bytes(self.zip.read_bytes())
        self.manifest["packages"].append(second)
        self.server.scan = "unverified"
        self.plan()
        self.assertEqual(self.run_plan()["outcome"], "processing-pending")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(self.server.version, "1.0.0")
        self.server.scan = "cleared"
        self.server.files["901"][0]["security_scan_status"] = "cleared"
        result = self.run_plan(resume=True)
        self.assertEqual(result["outcome"], "verified")
        self.assertEqual(result["published_filenames"], READBACK["nexus_names"])
        self.assertEqual(self.server.session, 2)
        self.assertEqual(self.server.version, "2.0.0")
        self.assertEqual(len(self.server.logs), 1)

    def test_single_s3_with_real_transport_shapes(self):
        self.server.host = "example.s3.eu-west-2.amazonaws.com"
        self.plan()
        self.assertEqual(self.run_plan()["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertNotIn(SECRET, (self.directory/"events.jsonl").read_text())
        self.assertNotIn(SIGNED, (self.directory/"events.jsonl").read_text())

    def test_r2_multipart(self):
        self.plan()
        with patch("publication.SINGLE_PART_LIMIT", 1):
            self.assertEqual(self.run_plan()["outcome"], "verified")
        self.assertEqual(sum(m == "PUT" for m, _ in self.server.writes()), 2)

    def test_pretransfer_destination_refusal_can_recover_without_duplicate_transfer(self):
        self.server.host = "unapproved.r2.cloudflarestorage.com"
        self.plan()
        with self.assertRaisesRegex(PublishingError, "unexpected signed storage destination"):
            self.run_plan()
        self.assertEqual(self.server.storage, {})
        self.server.host = NEXUS_R2_UPLOAD_HOST
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(self.server.session, 2)
        self.assertEqual(len(self.server.storage), 1)
        self.assertEqual(len(self.server.files["555"]), 2)

    def test_accepted_attachment_without_usable_response(self):
        self.plan()
        self.server.invalid_attach_reply = True
        self.assertEqual(self.run_plan()["outcome"], "verified")
        self.assertEqual(len(self.server.files["555"]), 2)

    def test_timeout_after_attachment_reconciles_without_duplication(self):
        self.plan()
        self.server.failure_after = ("POST", "/v3/mod-files/555/versions")
        with self.assertRaises(PublishingError) as error:
            self.run_plan()
        self.assertNotIn(SECRET, str(error.exception))
        self.assertTrue(self.lock.exists())
        result = self.run_plan(resume=True)
        self.assertEqual(result["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(len(self.server.files["555"]), 2)
        self.assertEqual(len(self.server.logs), 1)

    def test_upload_available_later_does_not_repeat_storage_or_finalization(self):
        self.server.state = "created"
        self.plan()
        self.assertEqual(self.run_plan()["outcome"], "processing-pending")
        self.server.state = "available"
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(sum(p.endswith("/finalise") for m,p in self.server.writes()), 1)

    def test_timeout_after_metadata_and_changelog(self):
        self.plan()
        self.server.failure_after = ("PATCH", "/v3/mods/444")
        self.assertEqual(self.run_plan()["outcome"], "interrupted-or-incomplete")
        self.assertEqual(len(self.server.logs), 1)
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(len(self.server.capture), 1)
        self.assertEqual(len(self.server.logs), 1)

    def test_timeout_after_append_does_not_append_twice(self):
        self.plan()
        self.server.failure_after = ("POST", "/v3/mods/444/changelogs")
        with self.assertRaises(PublishingError):
            self.run_plan()
        self.assertEqual(self.run_plan(finalize_only=True)["outcome"], "verified")
        self.assertEqual(len(self.server.logs), 1)

    def test_confirmed_attachment_survives_temporary_version_404(self):
        self.plan()
        self.server.incomplete_read = True
        self.assertEqual(self.run_plan()["outcome"], "processing-pending")
        self.server.incomplete_read = False
        with patch("release_plan.inspect_zip", side_effect=AssertionError("Recovery reopened the ZIP")):
            self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(len(self.server.files["555"]), 2)

    def test_shutdown_after_confirmation_and_before_inventory_is_recoverable(self):
        self.plan()
        with patch("publication.record_release", side_effect=OSError("inventory busy")), self.assertRaises(OSError):
            self.run_plan()
        self.assertTrue(self.lock.exists())
        before = self.server.writes()
        self.assertEqual(self.run_plan(finalize_only=True)["outcome"], "verified")
        self.assertEqual(self.server.writes(), before)
        self.assertFalse(self.lock.exists())

    def test_changed_link_or_formatting_stays_in_conflict(self):
        self.description_only(HEADER + "[url=https://example.org/old]Title[/url]")
        self.plan()
        self.server.failure_after = ("PATCH", "/v3/mods/444")
        self.run_plan()
        self.server.description = self.server.description.replace("/old", "/new")
        before = self.server.writes()
        self.assertEqual(self.run_plan(finalize_only=True)["outcome"], "interrupted-or-incomplete")
        self.assertEqual(self.server.writes(), before)
        self.assertTrue(self.lock.exists())

    def test_escaped_break_and_malformed_tags_are_held_for_manual_review(self):
        for markup in ("&lt;br /&gt;", "[url=https://example.org]Missing end", "[b]Mismatched[/color]"):
            self.description_only(HEADER + markup)
            self.plan()
            self.assertIn("description", self.approved["manual"])
            self.assertFalse(self.approved["metadata_payload"])

    def test_changelog_blank_lines_preserve_order_and_text(self):
        self.assertTrue(descriptions.changelog_matches(["One &amp; two", "Three"], "One & two\n\nThree\n"))
        self.assertFalse(descriptions.changelog_matches(["Three", "One &amp; two"], "One & two\n\nThree\n"))
        self.assertFalse(descriptions.changelog_matches(["One two"], "One  two"))

    def test_plain_text_formatting_preserves_categories_and_literals(self):
        source = ("## Fixed\n- Fixed `Input_Check` — 2× on **Kiln dev.33.4**.\n"
                  "## Compatibility\n* Keep `**` and -1.\n"
                  "## Credits\n+ Thanks to _fafawanji_ & friends.\n"
                  "+ Thanks to _fafawanji_ & friends.\n")
        expected = ("Fixed:\nFixed Input_Check — 2× on Kiln dev.33.4.\n"
                    "Compatibility:\nKeep ** and -1.\nCredits\nThanks to fafawanji & friends.")
        self.assertEqual(descriptions.format_changelog(source), expected)
        plain = "Fixed an inventory issue.\nThanks to Kelaren — tested on dev.33.4."
        self.assertEqual(descriptions.format_changelog(plain), plain)
        self.assertEqual(descriptions.format_changelog("## Fixed\n- Fixed a hang.\n- Improved startup."),
                         "Fixed a hang.\nImproved startup.")

    def test_grounding_hook_style_changelog_stays_bound_to_plan(self):
        source = ("## Fixed\n\n- Grounding Hook Expanded now accepts stock Kiln dev.33.3 or newer.\n"
                  "- Install 0.2.5 on the host or dedicated server and each joining client.")
        # A sole heading may remain as a plain label when the following lines do not state the category.
        expected = ("Fixed:\nGrounding Hook Expanded now accepts stock Kiln dev.33.3 or newer.\n"
                    "Install 0.2.5 on the host or dedicated server and each joining client.")
        (self.root / "changelog.txt").write_bytes(source.encode("utf-8"))
        self.plan()
        self.assertEqual(self.approved["source_texts"]["changelog"], source)
        self.assertEqual(self.approved["texts"]["changelog"], expected)
        result = self.run_plan(public_changelog_reader=lambda _: [])
        self.assertEqual(self.server.logs[-1]["entries"], expected.splitlines())
        self.assertEqual(result["outcome"], "verified")
        evidence = result["changelog_verification"]
        self.assertTrue(evidence["submission_accepted"])
        self.assertEqual(evidence["authenticated_readback"], "confirmed")
        self.assertEqual(evidence["public_observations"], ["pending"])
        self.assertIn("without appending", evidence["next"])
        self.assertFalse(self.lock.exists())
        before = self.server.writes()
        report = reconcile(self.server.api, self.approved, self.directory,
                           public_changelog_reader=lambda _: self.server.logs)
        self.assertEqual(report["changelog_verification"]["public_visibility"], "verified")
        self.assertEqual(self.server.writes(), before)

    def test_food_buff_release_confirmed_before_public_readback_converges(self):
        approved_text = (
            "- Dismiss one eligible food, drink, flask, or buff scroll effect early. "
            "The host or server admin enables this option, which defaults to off.\n"
            "- Open Buffs directly from the pause menu when the mod is installed in your game profile. "
            "Food poisoning and other protected effects stay active.\n"
            "- Wait for Kiln's Server windows service so the settings and Buffs pages appear when hosting a world."
        )
        (self.root / "changelog.txt").write_bytes(approved_text.encode())
        self.plan()
        # The historical release used a v2 approval with literal bullets.
        local = build_plan(self.path, plan_version=2)
        self.approved = bind_snapshot(local, self.server.api.snapshot("22", "444", self.manifest))
        self.directory = self.journals / self.approved["approval_sha256"]
        result = self.run_plan(public_changelog_reader=lambda _: [{"version": "1.0.0", "entries": ["Previous"]}])
        self.assertEqual(result["changelog_verification"]["authenticated_readback"], "confirmed")
        self.assertEqual(result["changelog_verification"]["public_visibility"], "pending")
        self.assertEqual(result["outcome"], "verified")
        self.assertFalse(self.lock.exists())
        writes = self.server.writes()
        public_reads = iter([[], self.server.logs])
        delays = []
        report = reconcile(self.server.api, self.approved, self.directory,
                           public_changelog_reader=lambda _: next(public_reads), public_retry_wait=delays.append)
        self.assertEqual(report["changelog_verification"]["public_observations"], ["pending", "verified"])
        self.assertEqual(report["changelog_verification"]["public_visibility"], "verified")
        self.assertEqual(delays, [2])
        self.assertEqual(self.server.writes(), writes)

    def test_reconciliation_distinguishes_missing_incorrect_and_conflicting_api_rows(self):
        self.plan()
        self.run_plan()
        expected = self.server.logs[-1]
        writes = self.server.writes()

        def unexpected(_):
            self.fail("Public visibility must not override the authenticated mismatch")

        for status, logs in (("missing", []),
                             ("incorrect", [{**expected, "entries": ["Unexpected text"]}]),
                             ("conflicting", [expected, expected])):
            with self.subTest(status=status):
                self.server.logs = logs
                report = reconcile(self.server.api, self.approved, self.directory, public_changelog_reader=unexpected)
                proof = report["changelog_verification"]
                self.assertEqual(proof["authenticated_readback"], status)
                self.assertTrue(proof["submission_accepted"])
                self.assertEqual(proof["public_visibility"], "not-checked")
                self.assertEqual(self.server.writes(), writes)

    def test_website_unavailable_does_not_make_recovered_changelog_missing(self):
        self.plan()
        route = ("POST", "/v3/mods/444/changelogs")
        self.server.failure_after = route
        with self.assertRaises(PublishingError):
            self.run_plan()
        before = self.server.writes()

        def unavailable(_):
            raise ApiError(403)

        result = self.run_plan(resume=True, public_changelog_reader=unavailable)
        self.assertEqual(result["outcome"], "verified")
        self.assertTrue(result["changelog_verification"]["authenticated_readback_confirmed"])
        self.assertFalse(result["changelog_verification"]["submission_accepted"])
        self.assertEqual(result["changelog_verification"]["public_visibility"], "unavailable")
        self.assertEqual(self.server.writes(), before)

    def test_existing_v2_approval_keeps_its_original_changelog(self):
        source = "## Fixed\n- Fixed a hang."
        (self.root / "changelog.txt").write_bytes(source.encode("utf-8"))
        self.plan()
        local = build_plan(self.path, plan_version=2)
        self.approved = bind_snapshot(local, self.server.api.snapshot("22", "444", self.manifest))
        self.assertEqual(self.run_plan()["outcome"], "verified")
        self.assertEqual(self.server.logs[-1]["entries"], source.splitlines())

    def test_public_logs_parser_reads_entries_without_sending_credentials(self):
        def fetch(method, url, headers):
            self.assertEqual(method, "GET")
            self.assertEqual(url, "https://www.nexusmods.com/enshrouded/mods/22?tab=logs")
            self.assertEqual(set(headers), {"User-Agent", "Accept"})
            return (b'<ul class="change-logs"><li><h3>Version 2.0.0</h3>'
                    b'<div class="log-change"><ul class="arrowlist">'
                    b'<li>Fixed A &amp; B.</li><li>Keep build 2.0.0.</li></ul></div></li></ul>', {})

        self.assertEqual(public_changelogs("22", fetch), [
            {"version": "2.0.0", "entries": ["Fixed A & B.", "Keep build 2.0.0."]}])
        with self.assertRaises(PublishingError):
            public_changelogs("22", lambda *_: (b"<html>Just a moment...</html>", {}))

    def test_quarantine_is_a_stop_and_keeps_the_marker(self):
        self.plan()
        self.server.scan = "quarantined"
        with self.assertRaisesRegex(PublishingError, "not eligible"):
            self.run_plan()
        self.assertTrue(self.lock.exists())
        self.assertFalse(self.server.capture or self.server.logs)

    def test_rejected_attach_reuses_approved_upload_after_readback(self):
        self.plan()
        self.server.failure_before = ("POST", "/v3/mod-files/555/versions")
        with self.assertRaisesRegex(PublishingError, "rejected"):
            self.run_plan()
        self.server.failure_before = None
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(len(self.server.files["555"]), 2)

    def test_uncertain_absent_changelog_cannot_be_replayed(self):
        self.plan()
        self.server.failure_after = ("POST", "/v3/mods/444/changelogs")
        with self.assertRaises(PublishingError):
            self.run_plan()
        self.server.logs.clear()
        writes = self.server.writes()
        self.assertEqual(self.run_plan(resume=True)["outcome"], "interrupted-or-incomplete")
        self.assertEqual(self.server.writes(), writes)
        self.assertTrue(self.lock.exists())

    def test_identity_bytes_and_ownership_guard_recovery(self):
        self.plan()
        self.server.filename_missing = True
        self.run_plan()
        before = self.server.writes()
        with exclusive(self.journals, "444"), self.assertRaisesRegex(PublishingError, "executor"):
            self.run_plan(resume=True)
        with exclusive(self.journals, "444"), self.assertRaisesRegex(PublishingError, "executor"):
            self.run_plan(finalize_only=True)
        self.server.account = "456"
        with self.assertRaisesRegex(PublishingError, "Account"):
            self.run_plan(resume=True)
        self.server.account = "123"
        original_bytes = self.zip.read_bytes()
        self.zip.write_bytes(original_bytes + b"changed")
        with self.assertRaisesRegex(PublishingError, "SHA-256"):
            self.run_plan(resume=True)
        self.zip.write_bytes(original_bytes)
        self.description.write_text(HEADER + "different", encoding="utf-8")
        with self.assertRaisesRegex(PublishingError, "changed"):
            self.run_plan(resume=True)
        self.assertTrue(self.lock.exists())
        self.assertEqual(self.server.writes(), before)

    def test_same_version_different_package_is_a_conflict(self):
        self.plan()
        self.server.failure_after = ("POST", "/v3/mod-files/555/versions")
        with self.assertRaises(PublishingError):
            self.run_plan()
        self.server.files["555"][-1]["size_in_bytes"] += 10
        writes = self.server.writes()
        with self.assertRaisesRegex(PublishingError, "size_in_bytes"):
            self.run_plan(resume=True)
        self.assertEqual(self.server.writes(),writes)
        self.assertTrue(self.lock.exists())

    def test_legacy_approval_cannot_execute(self):
        self.plan()
        self.approved.pop("plan_version")
        self.approved.pop("approval_sha256")
        self.approved["approval_sha256"] = digest(self.approved)
        with self.assertRaisesRegex(PublishingError, "Legacy"):
            self.run_plan()
        self.assertEqual(self.server.calls[-1][0], "GET")

    def test_recovery_rejects_modified_approved_payload(self):
        self.plan()
        self.approved["metadata_payload"]["description"] += "unreviewed"
        with self.assertRaisesRegex(PublishingError, "Approval"):
            self.run_plan()
        self.assertFalse(self.server.writes())

    def test_cli_plan_publish_resume_and_private_inventory(self):
        self.journals = self.root / "workspace-docs/nexus-private/publication-journals"
        self.journals.mkdir(parents=True)
        inventory = self.root / "workspace-docs/RELEASE_INVENTORY.md"
        inventory.write_text("# Existing release inventory\n", encoding="utf-8")
        plan_path = self.root / "review.json"
        output = StringIO()
        with patch.object(nexus_publisher, "connect", return_value=(self.server.api, "fixture")), redirect_stdout(output):
            self.assertEqual(nexus_publisher.main(["plan", str(self.path), "--online", "--output", str(plan_path)]), 0)
            approval = json.loads(plan_path.read_text(encoding="utf-8"))["approval_sha256"]
            args = ["publish", str(self.path), "--plan", str(plan_path), "--journal", str(self.journals),
                    "--approve", approval, "--execute", "--allow-experimental"]
            self.server.scan = "unverified"
            self.assertEqual(nexus_publisher.main(args), 2)
            self.assertNotIn("publication-record", inventory.read_text(encoding="utf-8"))
            self.server.files["555"][-1]["security_scan_status"] = "cleared"
            self.assertEqual(nexus_publisher.main([*args, "--resume"]), 0)
        self.assertEqual(inventory.read_text(encoding="utf-8").count(approval), 1)
        self.assertEqual(self.server.session, 1)
        self.assertNotIn(SECRET, output.getvalue())
        self.assertNotIn(SIGNED, output.getvalue())

    def test_rejected_metadata_retry_after_changelog_succeeded(self):
        self.plan()
        self.server.failure_before = ("PATCH", "/v3/mods/444")
        result = self.run_plan()
        self.assertIn("rejected", result["issue"])
        self.assertEqual(len(self.server.logs), 1)
        self.server.failure_before = None
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(len(self.server.logs), 1)

    def test_foreign_lock_survives_finalization(self):
        self.plan()
        self.server.filename_missing = True
        self.run_plan()
        self.lock.write_text("different-approval", encoding="utf-8")
        before = self.server.writes()
        with self.assertRaisesRegex(PublishingError, "owned by this approval"):
            self.run_plan(finalize_only=True)
        self.assertEqual(self.lock.read_text(), "different-approval")
        self.assertEqual(self.server.writes(), before)

    def test_manual_summary_and_description_conflict_are_independent(self):
        self.description_only(HEADER + "Approved")
        self.manifest["text"]["summary"] = "summary.txt"
        (self.root / "summary.txt").write_text("New  summary", encoding="utf-8")
        self.plan()
        self.server.failure_after = ("PATCH", "/v3/mods/444")
        self.run_plan()
        self.server.description = "Unexpected outside edit"
        before = self.server.writes()
        result = self.run_plan(resume=True)
        self.assertIn("conflict", result["issue"])
        self.assertTrue(self.lock.exists())
        self.assertEqual(self.server.writes(), before)

    def test_accepted_finalization_timeout_reuses_original_upload(self):
        self.plan()
        self.server.failure_after = ("POST", f"/v3/uploads/{original.UID}/finalise")
        with self.assertRaises(PublishingError):
            self.run_plan()
        self.assertEqual(self.run_plan(resume=True)["outcome"], "verified")
        self.assertEqual(self.server.session, 1)
        self.assertEqual(sum(path.endswith("/finalise") for _, path in self.server.writes()), 1)

    def test_unknown_storage_completion_is_never_replayed(self):
        self.plan()
        with patch.object(self.server.api, "signed_request", side_effect=TimeoutError(SIGNED)):
            with self.assertRaises(PublishingError):
                self.run_plan()
        before = self.server.writes()
        with self.assertRaisesRegex(PublishingError, "Storage completion"):
            self.run_plan(resume=True)
        self.assertEqual(self.server.writes(), before)
        self.assertTrue(self.lock.exists())

    def test_legacy_517_read_only_does_not_reinterpret_the_old_submission(self):
        self.description_only(HEADER + READBACK["description_517"]["submitted_previously"])
        self.plan()
        for key in ("approval_sha256", "plan_version", "metadata_payload", "source_texts", "manual"):
            self.approved.pop(key)
        self.approved["texts"]["description"] = self.description.read_text()
        self.approved["approval_sha256"] = digest(self.approved)
        self.directory.mkdir()
        log = self.directory/"events.jsonl"
        log.write_text(json.dumps({"action": "approved", "approval_sha256": self.approved["approval_sha256"]})
                       + '\n{"action":"metadata-intent"}\n{"action":"interrupted-or-incomplete"}\n', encoding="utf-8")
        self.server.description = HEADER + READBACK["description_517"]["failed_readback"]
        result = reconcile(self.server.api, self.approved, self.directory)
        self.assertTrue(result["legacy_read_only"])
        self.assertFalse(result["metadata_matches"]["description"])
        self.assertFalse(self.server.writes())


class Transport(unittest.TestCase):
    def test_get_retries_and_no_write_retries(self):
        calls = []
        def fail(method, url, headers, body):
            calls.append(method)
            if len(calls) == 1:
                raise ApiError(503)
            raise TimeoutError(SIGNED)
        api = Nexus(SECRET, fail, wait=lambda seconds: None)
        with self.assertRaises(PublishingError):
            api.mod("22")
        self.assertEqual(calls, ["GET"] * 3)
        with self.assertRaises(PublishingError) as result:
            api.data("POST", "/uploads", {})
        self.assertEqual(calls.count("POST"), 1)
        self.assertNotIn(SIGNED, str(result.exception))

    def test_invalid_responses_and_restricted_storage(self):
        for raw in (b"Bad data", b"[]", b'{"data":null}', b'{"data":{"versions":{}}}'):
            with self.assertRaises(PublishingError):
                Nexus(SECRET, lambda *args: (raw, {})).versions("555")
        for bad in ("https://x.execute-api.us-east-1.amazonaws.com/x?q=a",
                    "https://bucket.s3.amazonaws.com.evil.invalid/x?q=a",
                    "https://example.r2.cloudflarestorage.com/x?q=a"):
            with self.assertRaises(PublishingError):
                Nexus(SECRET, lambda *args: self.fail("storage was contacted")).signed_request("PUT", bad, {}, b"x")

    def test_paging_and_inconsistent_empty_page(self):
        pages = [{"data": [{"version": "1"}], "meta": {"page": 1, "page_size": 1, "total_count": 2}},
                 {"data": [{"version": "2"}], "meta": {"page": 2, "page_size": 1, "total_count": 2}}]
        def read(*args):
            return json.dumps(pages.pop(0)).encode(), {}
        self.assertEqual(len(Nexus(SECRET, read).changelogs("444")), 2)
        pages.append({"data": [], "meta": {"page": 1, "total_count": 1}})
        with self.assertRaises(PublishingError):
            Nexus(SECRET, read).changelogs("444")
