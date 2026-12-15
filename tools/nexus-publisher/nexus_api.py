"""Nexus REST transport and authenticated, scoped inventory."""
import ctypes as c
import http.client
import json
import os
import re
import time
from datetime import datetime, timezone
from email.utils import parsedate_to_datetime
from html.parser import HTMLParser
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode, urlsplit
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener

API = "https://api.nexusmods.com"
NEXUS_R2_UPLOAD_HOST = "nexus-files.04fb79c0e95598720de4dff7e8d589b5.r2.cloudflarestorage.com"
GAME = "enshrouded"
GAME_ID = "5811"
USER = "Kelaren"
UA = "KelarenNexusPublisher/1.0 (local author tool)"
MAX_RESPONSE = 32 * 1024 * 1024


class PublishingError(Exception):
    """Error safe for console display. Never include remote bodies or signed URLs."""


class ApiError(PublishingError):
    def __init__(self, status, retry_after=None):
        self.status = status
        self.retry_after = retry_after
        super().__init__(f"Nexus request failed (HTTP {status}).")


class ConnectionFailure(PublishingError):
    pass


class StorageRefused(PublishingError):
    """A local destination check prevented the transfer."""


def rejected_write(error):
    return isinstance(error, StorageRefused) or (
        isinstance(error, ApiError) and error.status in {400, 401, 403, 404, 405, 413, 415, 422, 429})


def retry_delay(value):
    if not value:
        return None
    try:
        if value.isdigit():
            return int(value)
        return max(0, (parsedate_to_datetime(value) - datetime.now(timezone.utc)).total_seconds())
    except (TypeError, ValueError, OverflowError):
        return None


def object_rows(rows, keys=()):
    if not isinstance(rows, list) or not all(isinstance(row, dict) and all(
            isinstance(row.get(key), str) and row[key] for key in keys) for row in rows):
        raise PublishingError("Nexus returned incomplete or malformed records.")
    return rows


def identifier(value, numeric=False):
    if type(value) is int and value > 0:
        value = str(value)
    pattern = r"[1-9][0-9]{0,19}" if numeric else r"[A-Za-z0-9_-]{1,100}"
    if not isinstance(value, str) or not re.fullmatch(pattern, value):
        raise PublishingError("Invalid Nexus identifier.")
    return value


def windows_credential(target):
    if os.name != "nt":
        return None
    from ctypes import wintypes as w

    class Credential(c.Structure):
        _fields_ = [
            ("Flags", w.DWORD), ("Type", w.DWORD), ("TargetName", w.LPWSTR),
            ("Comment", w.LPWSTR), ("LastWritten", w.FILETIME), ("CredentialBlobSize", w.DWORD),
            ("CredentialBlob", c.POINTER(c.c_ubyte)), ("Persist", w.DWORD),
            ("AttributeCount", w.DWORD), ("Attributes", w.LPVOID), ("TargetAlias", w.LPWSTR),
            ("UserName", w.LPWSTR),
        ]

    lib = c.WinDLL("advapi32", use_last_error=True)
    lib.CredReadW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, c.POINTER(c.POINTER(Credential))]
    lib.CredReadW.restype = w.BOOL
    lib.CredFree.argtypes = [w.LPVOID]
    credential = c.POINTER(Credential)()
    if not lib.CredReadW(target, 1, 0, c.byref(credential)):
        error = c.get_last_error()
        if error == 1168:  # ERROR_NOT_FOUND
            return None
        raise PublishingError(f"Windows Credential Manager is inaccessible (Win32 {error}).")
    blob = None
    try:
        record = credential.contents
        if (record.UserName or "").casefold() != USER.casefold():
            raise PublishingError("Credential Manager username does not match the configured author.")
        if not record.CredentialBlob or not 0 < record.CredentialBlobSize <= 4096:
            raise PublishingError("Credential Manager returned an invalid credential.")
        blob = bytearray(c.string_at(record.CredentialBlob, record.CredentialBlobSize))
        try:
            encoding = "utf-16-le" if 0 in blob else "utf-8"
            return blob.decode(encoding).rstrip("\0")
        except UnicodeError:
            raise PublishingError("Credential Manager returned an invalid credential encoding.") from None
    finally:
        if blob is not None:
            blob[:] = b"\0" * len(blob)
        lib.CredFree(credential)


def load_credential(provider=windows_credential, environ=None):
    environ = os.environ if environ is None else environ
    key = provider("Kelaren/NexusMods")
    source = "Windows Credential Manager"
    if key is None:
        key = environ.get("NEXUSMODS_API_KEY")
        source = "process environment"
    if not key:
        raise PublishingError("Nexus credential not found in the configured account or process environment.")
    if not isinstance(key, str) or not re.fullmatch(r"[\x21-\x7e]{1,1024}", key):
        raise PublishingError("Nexus credential format is invalid.")
    return key, source


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class HttpTransport:
    def __init__(self, timeout=40, response_limit=MAX_RESPONSE):
        self.opener = build_opener(ProxyHandler({}), NoRedirect())
        self.timeout = timeout
        self.response_limit = response_limit

    def __call__(self, method, url, headers=None, body=None):
        request = Request(url, data=body, headers=headers or {}, method=method)
        try:
            with self.opener.open(request, timeout=self.timeout) as response:
                data = response.read(self.response_limit + 1)
                if len(data) > self.response_limit:
                    raise PublishingError("Nexus response exceeded the local size limit.")
                return data, response.headers
        except HTTPError as error:
            retry = error.headers.get("Retry-After", "")
            error.close()
            raise ApiError(error.code, retry_delay(retry)) from None
        except (URLError, OSError, ValueError, http.client.HTTPException):
            raise ConnectionFailure("Nexus connection failed or timed out.") from None


class PublicChangelogParser(HTMLParser):
    """Read the version headings and entries rendered on the public Logs tab."""

    def __init__(self):
        super().__init__()
        self.rows = []
        self.depth = 0
        self.complete = False
        self.capture = None
        self.parts = []
        self.version = None

    def handle_starttag(self, tag, attrs):
        if tag == "ul":
            if self.depth or "change-logs" in (dict(attrs).get("class") or "").split():
                self.depth += 1
        elif (tag, self.depth) in {("h3", 1), ("li", 2)}:
            self.capture = tag
            self.parts = []

    def handle_data(self, data):
        if self.capture:
            self.parts.append(data)

    def handle_endtag(self, tag):
        if tag == self.capture:
            value = "".join(self.parts).strip()
            if tag == "h3":
                self.version = value[8:] if value.startswith("Version ") else None
                if self.version:
                    self.rows.append({"version": self.version, "entries": []})
            elif self.version:
                self.rows[-1]["entries"].append(value)
            self.capture = None
        elif tag == "ul" and self.depth:
            self.depth -= 1
            if not self.depth:
                self.complete = True
                self.version = None


def public_changelogs(public_id, transport=None):
    """One anonymous GET from the website, with no redirects or API credentials."""
    url = f"https://www.nexusmods.com/{GAME}/mods/{identifier(str(public_id), True)}?tab=logs"
    fetch = transport or HttpTransport(timeout=5, response_limit=2 * 1024 * 1024)
    raw, _ = fetch("GET", url, {"User-Agent": UA, "Accept": "text/html"})
    parser = PublicChangelogParser()
    parser.feed(raw.decode("utf-8"))
    parser.close()
    if not parser.complete or parser.depth:
        raise PublishingError("The public Nexus changelog panel could not be read.")
    return parser.rows


class Nexus:
    def __init__(self, key, transport=None, wait=time.sleep):
        self._key = key
        self._transport = transport or HttpTransport()
        self.wait = wait

    def request(self, method, path, payload=None):
        if not re.match(r"^/v[13]/[A-Za-z0-9_.?=&%/-]+$", path) or "//" in path:
            raise PublishingError("Invalid Nexus API path.")
        body = json.dumps(payload, ensure_ascii=False).encode() if payload is not None else None
        headers = {"apikey": self._key, "User-Agent": UA, "Accept": "application/json"}
        if body is not None:
            headers["Content-Type"] = "application/json"
        for attempt in range(3):
            try:
                raw, _ = self._transport(method, API + path, headers, body)
                break
            except ApiError as error:
                if (method != "GET" or attempt == 2 or error.status not in {408, 429, 500, 502, 503, 504}
                        or not 0 <= (error.retry_after or 0) <= 15):
                    raise
                self.wait(error.retry_after if error.retry_after is not None else 2 ** attempt)
            except (ConnectionFailure, OSError, http.client.HTTPException):
                if method != "GET" or attempt == 2:
                    raise ConnectionFailure("Nexus connection failed or timed out.") from None
                self.wait(2 ** attempt)
        if not raw:
            if method == "GET":
                raise PublishingError("Empty Nexus read response.")
            return None
        try:
            result = json.loads(raw)
        except (ValueError, UnicodeError):
            raise PublishingError("Nexus returned an invalid JSON response.") from None
        if not isinstance(result, dict):
            raise PublishingError("Nexus returned an unexpected response shape.")
        return result

    def data(self, method, path, payload=None):
        response = self.request(method, "/v3" + path, payload)
        if response is None:
            return None
        if not isinstance(response.get("data"), dict):
            raise PublishingError("Nexus response did not contain a data object.")
        return response["data"]

    def signed_request(self, method, url, headers, body):
        try:
            target = urlsplit(url)
            host = target.hostname or ""
            s3 = re.fullmatch(r"(?:[a-z0-9-]+\.)*s3(?:-accelerate)?(?:\.dualstack)?"
                              r"(?:[.-][a-z]{2}(?:-[a-z0-9]+)+-\d+)?\.amazonaws\.com(?:\.cn)?", host)
            valid = (method in {"PUT", "POST"} and target.scheme == "https" and "@" not in target.netloc
                     and target.port in (443, None) and not target.fragment and bool(target.query)
                     and (s3 or host == NEXUS_R2_UPLOAD_HOST)
                     and all(k.lower() in {"content-type", "content-md5", "content-disposition"} for k in headers))
        except (TypeError, ValueError, AttributeError):
            valid = False
        if not valid:
            raise StorageRefused("Nexus provided an unexpected signed storage destination. No data was sent.")
        try:
            return self._transport(method, url, headers, body)
        except ApiError as error:
            raise ApiError(error.status, error.retry_after) from None
        except (OSError, http.client.HTTPException, ConnectionFailure):
            raise ConnectionFailure("Storage connection failed or timed out.") from None
        except PublishingError:
            raise PublishingError("Signed storage returned an invalid response.") from None

    def identity(self):
        row = self.request("GET", "/v1/users/validate.json")
        if not row or str(row.get("name", "")).casefold() != USER.casefold():
            raise PublishingError("Authenticated Nexus account does not match Kelaren.")
        return {"name": USER, "id": identifier(str(row.get("user_id", "")), numeric=True)}

    def paged(self, path, key=None, **query):
        values = []
        for page in range(1, 51):
            response = self.request("GET", "/v3" + path + "?" + urlencode({**query, "page": page, "page_size": 100}))
            data, meta = response.get("data"), response.get("meta", {})
            rows = data.get(key) if key and isinstance(data, dict) else data
            if not isinstance(meta, dict) or meta.get("page", page) != page or (key and not isinstance(data, dict)):
                raise PublishingError("Unexpected Nexus pagination response.")
            object_rows(rows)
            total = meta.get("total_count")
            size = meta.get("page_size", 100)
            if type(size) is not int or not 1 <= size <= 100 or len(rows) > size:
                raise PublishingError("Invalid Nexus page size.")
            if total is not None and (type(total) is not int or total < len(values) + len(rows)):
                raise PublishingError("Inconsistent Nexus pagination total.")
            values.extend(rows)
            if len(values) == total or (total is None and len(rows) < size):
                return values
            if not rows:
                raise PublishingError("Nexus pagination ended before the reported total.")
        raise PublishingError("Nexus inventory exceeded the page limit.")

    def team_mods(self):
        rows = self.paged("/team-mods", "mods", game_id=GAME_ID)
        matches = []
        for row in rows:
            mod = row.get("mod")
            if (not isinstance(mod, dict) or not isinstance(mod.get("game"), dict)
                    or not isinstance(row.get("affiliation"), str) or not isinstance(mod.get("name"), str)):
                raise PublishingError("Malformed Nexus team listing. Recheck access before publication.")
            if str(mod["game"].get("id")) == GAME_ID and mod["game"].get("domain_name") == GAME:
                matches.append({
                    "id": identifier(mod.get("id")), "public_id": identifier(str(mod.get("game_scoped_id")), True),
                    "name": mod["name"], "affiliation": row["affiliation"],
                })
        return matches

    def mod(self, public_id):
        return self.data("GET", f"/games/{GAME}/mods/{identifier(str(public_id), True)}")

    def files(self, mod_id):
        chains = object_rows(self.data("GET", f"/mods/{identifier(mod_id)}/files").get("mod_files"), ("id", "name"))
        if len({row["id"] for row in chains}) != len(chains):
            raise PublishingError("Duplicate Nexus file-chain identifiers.")
        return chains

    def versions(self, file_id):
        rows = self.data("GET", f"/mod-files/{identifier(file_id)}/versions").get("versions")
        object_rows(rows, ("id", "version", "position"))
        if len({row["id"] for row in rows}) != len(rows):
            raise PublishingError("Duplicate Nexus file-version identifiers.")
        for row in rows:
            if "file" in row and (not isinstance(row["file"], dict) or str(row["file"].get("id")) != file_id):
                raise PublishingError("Nexus returned a version belonging to another chain.")
        return rows

    def changelogs(self, mod_id):
        return object_rows(self.paged(f"/mods/{identifier(mod_id)}/changelogs"), ("version",))

    def listing_fields(self, public_id, mod_id, fields):
        values = {}
        if fields - {"summary"}:
            mod = self.mod(public_id)
            if (str(mod.get("id")) != mod_id or str(mod.get("game_scoped_id")) != public_id
                    or str(mod.get("game_id")) != GAME_ID):
                raise PublishingError("Nexus public and global target identifiers disagree.")
            for key in fields - {"summary"}:
                if key not in mod or not isinstance(mod[key], str):
                    raise PublishingError(f"Nexus did not return the requested listing field {key}.")
                values[key] = mod[key]
        if "summary" in fields:
            legacy = self.request("GET", f"/v1/games/{GAME}/mods/{identifier(public_id, True)}.json")
            if (str(legacy.get("mod_id")) != public_id or str(legacy.get("game_id")) != GAME_ID
                    or legacy.get("domain_name") != GAME):
                raise PublishingError("Nexus public summary belongs to a different target.")
            if not isinstance(legacy.get("summary"), str):
                raise PublishingError("Nexus did not return the requested summary.")
            values["summary"] = legacy["summary"]
        return values

    def published_file(self, public_id, file_id):
        return self.request("GET", f"/v1/games/{GAME}/mods/{identifier(public_id, True)}"
                                   f"/files/{identifier(file_id, True)}.json")

    def snapshot(self, public_id, mod_id, manifest=None):
        identity = self.identity()
        team = next((mod for mod in self.team_mods()
                     if mod["id"] == mod_id and mod["public_id"] == public_id), None)
        if not team or team["affiliation"] not in {"owner", "contributor"}:
            raise PublishingError("The account has no verified owner/team access to this target.")
        text_fields = {"summary", "description", "changelog"} if manifest is None else set(manifest["text"])
        listing = self.listing_fields(public_id, mod_id, {"version", "status"} | (text_fields - {"changelog"}))
        packages = [] if manifest is None else manifest["packages"]
        update_ids = {row.get("file_id") for row in packages if row["strategy"] == "update"}
        new_names = {row["name"].casefold() for row in packages if row["strategy"] == "new"}
        allowed = ("id", "name", "version", "category", "position", "game_scoped_id", "description",
                   "security_scan_status", "size_in_bytes", "is_primary", "supports_mod_managers", "uploaded_at")
        chains = []
        for chain in self.files(mod_id) if manifest is None or packages else ():
            chain_id = identifier(str(chain["id"]))
            if manifest is not None and chain_id not in update_ids and chain["name"].casefold() not in new_names:
                continue
            versions = [
                {key: row[key] for key in allowed if key in row}
                for row in self.versions(chain_id)
            ]
            chains.append({"id": chain_id, "name": chain["name"], "versions": sorted(versions, key=lambda row: str(row["id"]))})
        changelogs = self.changelogs(mod_id) if "changelog" in text_fields else []
        if manifest is not None:
            changelogs = [row for row in changelogs if row["version"] == manifest["version"]]
        return {"identity": identity, "target": team, **listing,
                "files": sorted(chains, key=lambda item: item["id"]),
                "changelogs": sorted(changelogs, key=lambda row: row["version"])}
