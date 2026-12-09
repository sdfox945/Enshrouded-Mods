# Kelaren Nexus publisher

Local Python 3.11+ utility for the Kelaren Enshrouded collection. It uses the standard library, Windows Credential Manager and documented Nexus API operations. [API guide and capability matrix](../../docs/standards/NEXUS_API_PUBLISHING.md)

Use this tool for supported updates to existing published listings. For first publication, prepare the [manual upload handoff](../../docs/standards/NEXUS_PUBLISHING_STANDARDS.md#first-publication-handoff) with FIRST_PUBLICATION.md, raw BBCode, final archives and SHA-256 checksums, a 1300 × 372 banner and supporting media. Give the author direct local upload paths. The author completes the form unless they specifically request browser assistance. Use `verify` and `inventory` after author confirmation to reconcile the listing before planning updates. For unsupported operations, hand off concise manual steps and copy-ready values.

```powershell
python -B tools/nexus-publisher/nexus_publisher.py verify
python -B tools/nexus-publisher/nexus_publisher.py inventory --output $privateInventory
python -B tools/nexus-publisher/nexus_publisher.py stamp $privateTemplate --output $privateManifest
python -B tools/nexus-publisher/nexus_publisher.py plan $privateManifest --output $privateDryRun
python -B tools/nexus-publisher/nexus_publisher.py plan $privateManifest --online --output $privateReviewPlan
```

Use new paths outside this checkout for private manifests, evidence, review plans, inventory exports and journals. `stamp` writes exact archive lengths and SHA-256 to a new file alongside the input template. `plan` verifies packages, referenced text, component IDs and versions, notices, bad paths and readiness gates. An offline plan is always blocked for execution. The online plan adds the authorized account, target and observed Nexus state to the approval digest.

Use the [JSON schema](schemas/release.schema.json) when creating a private manifest. Package paths, evidence and publishing drafts are relative to the manifest folder. Copy approved mod-specific BBCode or changelog text into that private folder and reference those files from the manifest. Use `mode: "description-only"` and no packages or changelog for text changes to a verified existing release. [Illustrative draft structure](examples/README.md)

For a separately authorized release, create one private journal parent shared by all publishing sessions. After the author approves the exact online plan and experimental operation set, run:

```powershell
python -B tools/nexus-publisher/nexus_publisher.py publish $privateManifest --plan $privateReviewPlan --approve $approvedDigest --journal $privateJournalParent --execute --allow-experimental
```

The manifest and evidence, archive bytes, exact text and remote snapshot are bound by the digest. A mod-level lock and per-approval journal prevent overlapping writes in the same journal parent. The process leaves automatic archival off. If an operation stalls, is quarantined, partially succeeds or returns an uncertain result, keep the journal and lock. Use `reconcile --plan $privateReviewPlan --journal $executionDirectory --output $newPrivateRecord` for read-only recovery. Inspect remote state before any further publication approval.

Use `reconcile-history --inventory $privateInventory --archives $privateArchiveLedger` with the workspace release manifest TSV to distinguish version/filename and size matches from exact archive identities. Use `retention $privateLogicalReleases --inventory $privateInventory --public-id $approvedListing` to check known version IDs against authenticated file records before proposing manual archive actions. The private logical-release ledger groups each version with its exact required file set and evidence.

```powershell
python -B -m unittest discover -s tools/nexus-publisher/tests -v
```
