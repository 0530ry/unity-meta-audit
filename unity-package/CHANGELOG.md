# Changelog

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
