# Kelaren Nexus publisher

Local Python 3.11+ utility for the Kelaren Enshrouded collection. It uses the standard library, Windows Credential Manager and documented Nexus API operations. [API guide and capability matrix](../../docs/standards/NEXUS_API_PUBLISHING.md)

Use this tool for supported updates to existing published listings. For first publication, deliver the [self-contained manual upload guide](../../docs/standards/NEXUS_PUBLISHING_STANDARDS.md#first-publication-handoff) at `releases/<mod-slug>/<version>/FIRST_PUBLICATION.md` outside the public checkout. Include full copy-ready form text, exact archive hashes and absolute paths to the archives, 1300 × 372 banner and supporting media. The author completes the form unless they specifically request browser assistance. After author confirmation, use `inventory --public-id $listingId` to reconcile that listing. For unsupported operations, hand off concise manual steps and copy-ready values.

```powershell
python -B tools/nexus-publisher/nexus_publisher.py plan $privateTemplate --online --stamp-manifest $privateManifest --output $privateReviewPlan
```

Use new private paths outside this checkout. The command validates and hashes archives once during preparation, writes the stamped manifest beside its template, and builds the dry run against the target listing. When the manifest already contains exact archive sizes and hashes, use it with `plan --online`. Reserve offline plans for offline work or diagnosis. Reuse applicable validation evidence and approved metadata. The plan adds the authorized account, target and relevant Nexus state to the approval digest.

Use the [JSON schema](schemas/release.schema.json) when creating a private manifest. Package paths, evidence and publishing drafts are relative to the manifest folder. Copy approved mod-specific BBCode or changelog text into that private folder and reference those files from the manifest. Use `mode: "description-only"` and no packages or changelog for text changes to a verified existing release. [Illustrative draft structure](examples/README.md)

Use one private journal parent shared by all publishing sessions. Include the exact Nexus plan digest and any experimental writes in the [consolidated release approval](../../docs/standards/NEXUS_PUBLISHING_STANDARDS.md#complete-release-workflow). That approval covers the listed Nexus operations and the included GitHub steps for a complete release. Run with that approval and the required environment permissions:

```powershell
python -B tools/nexus-publisher/nexus_publisher.py publish $privateManifest --plan $privateReviewPlan --approve $approvedDigest --journal $privateJournalParent --execute --allow-experimental
```

The publisher checks the exact approved inputs and upload bytes at execution. A mod-level lock and per-approval journal prevent overlapping writes. Routine readback verifies the listing, file records and names, primary flag, processing and approved metadata. It does not download archives or request signed download links. The legacy `download_check` option is accepted but no longer changes verification.

If processing or verification is pending, `publish` reports a pending outcome and exits with code 2. Keep the journal and lock. Use `reconcile --plan $privateReviewPlan --journal $executionDirectory --output $newPrivateRecord` to check remote state without replaying a write or repeating release preparation. Request new approval only for changes to the approved scope.

When the target's private ledger exceeds four eligible stable releases, use `retention` to prepare recommendations and verify any proposed archival against target-specific records. Run `reconcile-history` for a concrete inventory issue. Automatic archival stays off.

```powershell
python -B -m unittest discover -s tools/nexus-publisher/tests -v
```
