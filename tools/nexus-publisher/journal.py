"""Durable per-approval state, separate from the OS-owned execution lock."""

from contextlib import contextmanager
from datetime import datetime, timezone
import json
import os
import uuid

from nexus_api import ApiError, PublishingError, StorageRefused, identifier, rejected_write
from release_plan import digest, require, strict_json


@contextmanager
def exclusive(directory, mod_id):
    # Keep the guard file. Only the OS lock on its first byte denotes a live owner.
    guard = directory / f"mod-{identifier(mod_id)}.guard"
    with guard.open("a+b", buffering=0) as stream:
        try:
            if os.name == "nt":
                import msvcrt
                if not os.fstat(stream.fileno()).st_size:
                    stream.write(b"\0")
                stream.seek(0)
                msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(stream, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            raise PublishingError("Another executor owns this mod or the execution lock is unavailable.") from None
        yield


def save_record(path, data):
    temporary = path.with_name(f".{path.name}-{uuid.uuid4().hex}.tmp")
    with temporary.open("x", encoding="utf-8") as stream:
        json.dump(data, stream, indent=2, ensure_ascii=False)
        stream.flush()
        os.fsync(stream.fileno())
    temporary.replace(path)


def record_release(journal, manifest, result):
    """Append once to the existing workspace ledger, including after interrupted local completion."""
    parent = journal.path.parent
    if (parent.name, parent.parent.name, parent.parent.parent.name) != (
            "publication-journals", "nexus-private", "workspace-docs"):
        return
    inventory = parent.parent.parent / "RELEASE_INVENTORY.md"
    if not inventory.is_file() or inventory.is_symlink():
        raise PublishingError("Nexus verified. Restore the private release inventory and run --finalize.")
    link = f"nexus-private/publication-journals/{journal.path.name}/publication-record.json"
    with exclusive(parent, "inventory"):
        with inventory.open("a+", encoding="utf-8", newline="") as stream:
            stream.seek(0)
            if link in stream.read():
                return
            ids = ", ".join(result["public_file_ids"]) or "description only"
            changelog = result.get("changelog_verification")
            detail = (f" Changelog API confirmed. Public visibility {changelog['public_visibility']}."
                      if changelog else "")
            stream.write(f"\n- [{manifest['slug']} {manifest['version']}]({result['listing']}) "
                         f"— Nexus verified ({ids}).{detail} [Publication record]({link})\n")
            stream.flush()
            os.fsync(stream.fileno())


def read_events(path, approval):
    try:
        rows = [strict_json(line) for line in (path / "events.jsonl").read_text(encoding="utf-8-sig").splitlines()
                if line.strip()]
    except (OSError, ValueError, PublishingError):
        raise PublishingError("Publication journal is unreadable or incomplete. Check the private record before continuing.") from None
    require(rows and all(isinstance(r, dict) and isinstance(r.get("action"), str) for r in rows)
            and rows[0].get("action") == "approved" and rows[0].get("approval_sha256") == approval,
            "The journal belongs to another approval or is malformed.")
    return rows


class Journal:
    def __init__(self, directory, digest_value, *, resume=False):
        self.path = directory / digest_value
        self.log = self.path / "events.jsonl"
        self.operation = None
        self.events = []
        if resume:
            self.events = read_events(self.path, digest_value)
            require(self.events[0].get("format") == 2, "Legacy journal supports read-only reconciliation only.")
        else:
            try:
                self.path.mkdir()
            except OSError:
                raise PublishingError("Approval journal already exists or is inaccessible. Reconcile before retrying.") from None

    def event(self, action, **data):
        row = {"action": action, "at": datetime.now(timezone.utc).isoformat(), **data}
        if self.operation:
            row["operation"] = self.operation
        with self.log.open("a", encoding="utf-8", newline="\n") as stream:
            stream.write(json.dumps(row, ensure_ascii=False) + "\n")
            stream.flush()
            os.fsync(stream.fileno())
        self.events.append(row)

    def snapshot(self, data):
        save_record(self.path / "previous-public-state.json", data)

    def last(self, action):
        return next((row for row in reversed(self.events)
                     if row.get("operation") == self.operation and row["action"] == action), None)

    def latest_state(self):
        # An intent flushed just before a crash supersedes any previous rejection.
        return next((row for row in reversed(self.events)
                     if row.get("operation") == self.operation and "state" in row), None)

    def status(self, state, **details):
        self.event("operation", state=state, **details)

    def write(self, action, send, **details):
        """Flush the intent before crossing a write boundary. Never replay an ambiguous request."""
        self.event(action, state="requested", **details)
        try:
            result = send()
        except (ApiError, StorageRefused) as error:
            self.status("rejected" if rejected_write(error) else "uncertain",
                        request=action, http_status=getattr(error, "status", None),
                        refused_before_transfer=isinstance(error, StorageRefused), upload_id=details.get("upload_id"))
            raise
        except (Exception, KeyboardInterrupt):
            self.status("uncertain", request=action)
            raise
        self.status("accepted", request=action)
        return result

    def operations(self):
        states = {}
        for row in self.events:
            if row.get("operation") and "state" in row:
                states[row["operation"]] = row["state"]
        return states

    def begin(self, plan, prior):
        self.snapshot(prior)
        self.event("approved", format=2, approval_sha256=plan["approval_sha256"],
                   game=plan["manifest"]["target"]["game_domain"], mod_id=prior["target"]["id"])
        for item in plan["packages"]:
            for stage in ("upload", "file"):
                self.operation = stage + "/" + item["facts"]["filename"]
                self.status("not-started", input_sha256=digest(item))
        for field, text in plan["texts"].items():
            self.operation = field
            self.status("not-started", input_sha256=digest(text))
        self.operation = None
