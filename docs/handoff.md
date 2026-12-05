# Unity project handoff verification / Unity 工程交付验收

This standalone Python 3.10+ utility compares a transferred ZIP with a trusted manifest generated from the sender's Unity project. It does not require Unity, Git, third-party packages or an internet connection. Existing editor features are unchanged.

## Workflow

1. Save all work, close Unity and stop processes modifying the project.
2. On the sender's computer, generate the manifest outside the project:

```sh
python unity_handoff.py snapshot "D:/GameProject" > handoff.json
```

3. Zip the original project directories Assets, Packages and ProjectSettings together. Either a ZIP with these folders at its root or one enclosing project directory is supported. Include all files in these three directories, especially .meta files. Do not modify the project between snapshot and packaging.
4. Transfer the ZIP and trusted manifest separately or through an authenticated channel.
5. On the receiving computer, before extracting:

```sh
python unity_handoff.py verify "E:/GameProject.zip" handoff.json
```

Exit codes: 0 exact match of in-scope files; 1 missing, extra or changed in-scope files; 2 invalid input, unsupported/ambiguous paths, unreadable data or exceeded budget. JSON lists relative paths. Do not publish private project manifests or reports.

## What this can and cannot establish

- Checks SHA-256 and byte count for files in Assets, Packages and ProjectSettings; detects same-size content changes.
- Rejects detected duplicate ZIP entries, traversal paths, case/Unicode collisions and symbolic links; does not extract any file. This is not a general-purpose ZIP security scanner.
- Ignores other files (e.g. Library, Temp, builds); empty directories, file permissions and timestamps are not compared.
- Default 20 GiB total hashing budget; use --max-bytes on each subcommand to set a suitable explicit limit. ZIP metadata and entry lists still use memory proportional to the number of entries. Not intended as an untrusted upload service.
- Does not verify that the source is healthy, that external/local dependencies are available, that Git LFS pointers are resolved, that a manifest is authentic, or that the project compiles. A manifest and ZIP both changed by someone else can still match. Perform a real Unity open/build test after verification.
- Existing reports are not automatically written by the tool; shell redirection can overwrite a file, so choose a fresh report path outside the project.

## Example

A teammate transfers an engineering project via a USB drive. A prefab's .meta file is accidentally omitted. The verifier lists the exact missing path without the recipient having to open Unity. If a file is corrupted but retains its original length, SHA-256 comparison still detects the mismatch.

## Tests

```sh
python -m unittest discover -s tests -v
```

The new regression tests use synthetic project directories and ZIP files, not a live Unity project. This utility is a focused complement to existing auditing and version-control tools, not a claim of a unique or complete solution.
