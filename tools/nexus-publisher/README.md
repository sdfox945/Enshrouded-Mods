# Kelaren Nexus publisher

Local Python 3.11+ utility for the Kelaren Enshrouded collection. It uses the standard library, Windows Credential Manager and documented Nexus API operations. [API guide and capability matrix](../../docs/standards/NEXUS_API_PUBLISHING.md)

Use this tool for supported updates to existing published listings. For first publication, deliver the [self-contained manual upload guide](../../docs/standards/NEXUS_PUBLISHING_STANDARDS.md#first-publication-handoff) at `releases/<mod-slug>/<version>/FIRST_PUBLICATION.md` outside the public checkout. Include full copy-ready form text, exact archive hashes and absolute paths to the archives, 1300 × 372 banner and supporting media. The author completes the form unless they specifically request browser assistance. After author confirmation, use `inventory --public-id $listingId` to reconcile that listing. For unsupported operations, hand off concise manual steps and copy-ready values.

```powershell
python -B tools/nexus-publisher/nexus_publisher.py plan $privateTemplate --online --stamp-manifest $privateManifest --output $privateReviewPlan
```

Use new private paths outside this checkout. The command validates and hashes archives once during preparation, writes the stamped manifest beside its template, and builds the dry run against the target listing. When the manifest already contains exact archive sizes and hashes, use it with `plan --online`. Reserve offline plans for offline work or diagnosis. Reuse applicable validation evidence and approved metadata. The plan adds the authorized account, target and relevant Nexus state to the approval digest.

Use the [JSON schema](schemas/release.schema.json) when creating a private manifest. Package paths, evidence and publishing drafts are relative to the manifest folder. Copy approved mod-specific BBCode or changelog text into that private folder and reference those files from the manifest. Use `mode: "description-only"` and no packages or changelog for text changes to a verified existing release. [Illustrative draft structure](examples/README.md)

Prefer the author's raw BBCode. The optional `description_source` is `auto` by default. Use `raw` for authored text or `nexus` for an edited Nexus API readback. Review `metadata_payload` in the plan for the exact proposed API text. The plan keeps the source text in `source_texts` and the intended submission in `texts`. Equivalent fields drop out of the PATCH. Ambiguous markup goes into `manual` with the copy and review reason. Execution saves the manual alternative as `manual-description.bbcode` in the private journal. An independent file or changelog operation may still succeed.

Review `texts.changelog` as the exact Nexus changelog bound to the approval. New plans convert standard headings, bullets, and inline markup to plain-text entries while preserving meaningful text. Existing approvals keep their approved payload. For manual first-publication guides, run `python -B tools/nexus-publisher/nexus_publisher.py format-changelog $releaseNotes` and paste the reviewed output into the guide. Keep the original Markdown for GitHub and source history.

Apply the [public changelog and release notes standard](../../docs/standards/NEXUS_PUBLISHING_STANDARDS.md#public-changelogs-and-release-notes) during release preparation. Supply a reviewed Nexus draft with one plain-text entry per line. Use inline category prefixes when helpful because the formatter can retain standalone Markdown headings as separate entries.

Use one private journal parent shared by all publishing sessions. Include the exact Nexus plan digest and any experimental writes in the [consolidated release approval](../../docs/standards/NEXUS_PUBLISHING_STANDARDS.md#complete-release-workflow). That approval covers the listed Nexus operations and the included GitHub steps for a complete release. Run with that approval and the required environment permissions:

```powershell
python -B tools/nexus-publisher/nexus_publisher.py publish $privateManifest --plan $privateReviewPlan --approve $approvedDigest --journal $privateJournalParent --execute --allow-experimental
```

The publisher checks the exact approved inputs and upload bytes at execution. A mod-level lock and per-approval journal prevent overlapping writes. Routine readback verifies the listing, file records and names, primary flag, processing and approved metadata. It does not download archives or request signed download links. The legacy `download_check` option is accepted but no longer changes verification.

Report the three `changelog_verification` results explicitly in release summaries. `submission_accepted` records journal evidence of an accepted POST. `authenticated_readback` says `confirmed`, `missing`, `incorrect`, `conflicting` (multiple rows for the version), `unavailable`, or `not-checked`. File, description and summary checks establish none of these. `public_visibility` requires the intended version and complete text in the public Logs page for `verified`. A readable page without the version is `pending`, mismatched text is `different`, and a blocked or unrecognized page is `unavailable`. Publication attempts one anonymous, bounded website read after API confirmation. Read-only reconciliation retries once after a short wait only if the page was readable and the version absent. Public status never triggers another append or holds a completed write open. The signed-in Documents editor can disagree with both read surfaces. Record any such observation separately. An existing changelog can be corrected through the website editor after authenticated comparison and separate authorization.

## Recovery

Keep the original plan, manifest, artifacts and journal. For an interrupted run, repeat the same approved `publish` command with **`--resume`**. It checks the journal, local identities, current access and target records before continuing. It can reuse a finalized upload, skip an accepted file and finish a missing changelog. An uncertain request with insufficient remote evidence stays unresolved. Inspect the reported operation before any further action. Only a changed scope or genuine ambiguity needs an author decision.

- For verification and local completion only, add **`--finalize`** instead. It uses read-only Nexus requests, records confirmed completion and releases only this approval's lock.
- For a read-only report without any journal or lock changes, use `reconcile --plan $privateReviewPlan --journal $executionDirectory --output $newPrivateRecord`. The execution directory is the approval digest under the shared parent. Legacy journals and plans remain readable and need a fresh plan for further writes.
- Exit 0 means verified. Exit 2 means outstanding operations or checks. Exit 1 reports a failed or interrupted command. The journal distinguishes accepted writes from pending, rejected, conflicting and uncertain results. Never delete a lock to retry.

The standard journal parent is `workspace-docs/nexus-private/publication-journals/` at the workspace root. Each approval keeps `events.jsonl`, its pre-publication snapshot and `publication-record.json`. Verified runs using this parent update the existing private release inventory once per approval. Other journal locations retain their own record. A persistent `.guard` file is used for OS locking only. Its presence does not indicate a running process.

When the target's private ledger exceeds four eligible stable releases, use `retention` to prepare recommendations and verify any proposed archival against target-specific records. Run `reconcile-history` for a concrete inventory issue. Automatic archival stays off.

```powershell
python -B -m unittest discover -s tools/nexus-publisher/tests -v
```
