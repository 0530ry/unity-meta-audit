# Editor package smoke test / 编辑器验收清单

Status: **not executed**. Run in a disposable Unity project, not a production game. Record Unity version, OS, package commit and actual result for each item.

| Test | Expected result |
|---|---|
| Cancel while hashing a large duplicate candidate | Partial report; cancellation checked between blocks |
| Export the scene audit report over an existing file | Existing file preserved; export refused |
| Open Tools > Unity Meta Audit - Storage in a disposable project | Storage window appears |
| Import two nonempty files with identical bytes and a different same-size file | Only the matching SHA-256 files form a duplicate group |
| Import a larger source file | Largest list orders by descending source-file size |
| Duplicate empty files | Not counted as duplicate candidates |
| Cancel during hashing | Partial report and progress bar cleared |
| Export storage report to a new file; try an existing file | JSON created for new path; existing file is not overwritten |
| Install from Git URL or disk | Editor compiles without errors; Tools > Unity Meta Audit appears |
| Clean scene with an ordinary cube | No missing-script findings for the cube |
| Create a dummy MonoBehaviour, attach to a scene object, save, then delete its script in the disposable project | After import, missing script is reported |
| Save the test object as a prefab before deleting its script | Prefab scan reports its hierarchy and asset path |
| Disable a child containing the missing script | It is still reported |
| Click Locate on the scene finding | The object is selected in Hierarchy |
| Click Locate on the prefab finding | The prefab asset is selected in Project |
| Clear an ordinary optional object reference | A normal null reference is not reported as missing |
| Delete a referenced test asset and inspect the remaining serialized reference | Verify whether the heuristic reports it; record actual behavior |
| Enable saved-scene scanning with a text-serialized closed scene containing a null or unresolved script reference | A possible missing scene script is reported with path and line; scene remains closed |
| Select enabled build settings and include one enabled and one disabled scene | Only enabled scenes under Assets are selected for saved-scene scanning |
| Scan a scene both open and selected for disk scan | Live scan runs once; saved copy is omitted |
| Include a binary scene in saved-scene scan | Scan skipped is reported, complete is false |
| Export a cancelled or skipped scan | JSON includes scope, processed and planned counts, and complete=false |
| Cancel a scan containing multiple prefabs | Partial report, progress bar cleared |
| Filter by path and export JSON | Filter works; exported report includes all findings and complete flag |
| Enable build guard, build a disposable scene containing a missing script | Build fails with a useful hierarchy message |
| Fix the script or disable the guard | Guard no longer blocks the clean build |

Build guard is local to the current project/editor user; do not assume it is enabled on CI. Do not delete scripts or assets from production projects to test this tool.

When submitting an issue, include exact steps, expected and actual results, Unity version, and a minimal reproduction with no credentials or private assets.
