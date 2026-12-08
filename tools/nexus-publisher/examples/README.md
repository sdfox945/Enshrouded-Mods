# Example manifest structure

This description-only example is an illustrative offline draft. Use the real, verified public and global identifiers, the currently displayed public version and private evidence files for a real plan. Required fields and upload component examples are defined in the [schema](../schemas/release.schema.json).

```json
{
  "schema_version": 1,
  "mode": "description-only",
  "channel": "draft",
  "slug": "illustrative-mod",
  "mod_name": "Illustrative Mod",
  "version": "0.0.0",
  "target": {
    "game_domain": "enshrouded",
    "game_id": "5811",
    "public_id": "1",
    "mod_id": "fixture-only"
  },
  "packages": [],
  "text": {"description": "description.bbcode"},
  "compatibility": {"game": "Published game version", "kiln": "Published Kiln requirement", "scope": "Published scope"},
  "gates": {"published_copy_review": {"status": "pending", "evidence": ""}},
  "author_decisions": ["Verify the published text before approval."],
  "retention_versions": 4
}
```

For a release, set `mode` to `release`. Give each package its relative archive path, exact size and SHA-256, version, display name, category, installation scope, required notices and component IDs/versions. Choose `new` for a new persistent file chain or `update` for an existing chain with its API file ID and latest version ID. For a draft, both update-chain identifiers may be omitted until verified. Run `stamp` to fill sizes and hashes, then `plan` to validate the resulting file. Do not use the illustrative IDs or version in any actual operation.
