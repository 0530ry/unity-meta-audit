# Changelog

## 0.5.1 (2026-12-03)
- Both report exporters refuse to overwrite existing files.
- Shared source-path validation rejects out-of-Assets paths and detected links.
- Large-file SHA-256 hashing checks cancellation between blocks.
- Added standalone .NET 8 regression checks for the shared C# file helper, with Windows and Linux CI jobs.
- Unity editor compilation and integration testing still pending.

## 0.5.0 (2026-12-02)
- New Asset Storage editor window: indexed source-file size totals, top 100 largest assets, duplicate-content groups based on size and SHA-256.
- Inspect assets by selecting them in the Project window; export local JSON reports to new files.
- Exclude metadata, zero-byte duplicate candidates, folders, linked paths and assets outside Assets; explicitly report skipped or unreadable indexed files and partial scans.
- No deletion or automatic merging. Source bytes are not runtime memory or build sizes.
- Preview: Unity compilation and runtime validation pending.

## 0.4.0 (2026-12-02)
- Optional read-only inspection of saved scenes under Assets or enabled scenes in EditorBuildSettings.
- Detect null or unresolved script references in supported text-serialized scene objects without opening the scene.
- Avoid duplicate saved-scene scans when the same scene is already scanned live.
- Record scope, processed/total counts, skipped formats, cancellation and incomplete coverage in reports.
- Preview: Unity compilation and runtime verification pending.

## 0.3.0 (2026-12-01)
- Initial editor package: inspect prefab assets and loaded scenes.
- Missing scripts, possible broken references, filtered results, local JSON export.
- Opt-in local build guard for missing scripts in processed build scenes.
- Existing Python metadata and GUID baseline tools remain separate.
- Preview: Unity compilation and runtime verification pending.
