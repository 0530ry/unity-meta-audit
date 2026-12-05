import json
import stat
import tempfile
import unittest
import warnings
import zipfile
from pathlib import Path
from unity_handoff import snapshot, verify, load_manifest, main

class HandoffTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.project = self.root / "Project"
        self.files = {"Assets/模型.txt": b"mesh", "Assets/模型.txt.meta": b"guid: abc",
                      "Packages/manifest.json": b"{}", "ProjectSettings/ProjectVersion.txt": b"2022.3"}
        for name, data in self.files.items():
            p = self.project / name
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(data)
        self.manifest = snapshot(self.project)
        self.archive = self.root / "test.zip"

    def zip(self, files, prefix="Project/"):
        with zipfile.ZipFile(self.archive, "w", zipfile.ZIP_DEFLATED) as z:
            for name, data in files.items():
                z.writestr(prefix + name, data)
        return self.archive

    def test_exact_nested(self):
        r = verify(self.zip(self.files), self.manifest["files"])
        self.assertTrue(r["ok"])
        self.assertEqual(r["matched"], 4)

    def test_root_and_ignored(self):
        r = verify(self.zip(dict(self.files, **{"Library/cache": b"ignored"}), ""), self.manifest["files"])
        self.assertTrue(r["ok"])
        self.assertEqual(r["ignored_outside_core"], 1)

    def test_changed_same_size(self):
        r = verify(self.zip(dict(self.files, **{"Assets/模型.txt": b"oops"})), self.manifest["files"])
        self.assertEqual(r["changed"], ["Assets/模型.txt"])

    def test_missing_and_extra(self):
        f = dict(self.files)
        del f["Assets/模型.txt.meta"]
        f["Assets/other.txt"] = b"x"
        r = verify(self.zip(f), self.manifest["files"])
        self.assertFalse(r["ok"])
        self.assertEqual(r["missing"], ["Assets/模型.txt.meta"])
        self.assertEqual(r["extra"], ["Assets/other.txt"])

    def test_traversal(self):
        with self.assertRaises(ValueError):
            verify(self.zip(dict(self.files, **{"../bad": b"x"})), self.manifest["files"])

    def test_case_collision(self):
        with self.assertRaises(ValueError):
            verify(self.zip(dict(self.files, **{"assets/another": b"x"})), self.manifest["files"])

    def test_duplicate_zip_entry(self):
        self.zip(self.files)
        with warnings.catch_warnings():
            warnings.simplefilter("ignore", UserWarning)
            with zipfile.ZipFile(self.archive, "a") as z:
                z.writestr("Project/Assets/模型.txt", b"mesh")
        with self.assertRaises(ValueError):
            verify(self.archive, self.manifest["files"])

    def test_symlink_zip(self):
        self.zip(self.files)
        with zipfile.ZipFile(self.archive, "a") as z:
            entry = zipfile.ZipInfo("Project/Assets/link")
            entry.create_system = 3
            entry.external_attr = (stat.S_IFLNK | 0o777) << 16
            z.writestr(entry, "target")
        with self.assertRaises(ValueError):
            verify(self.archive, self.manifest["files"])

    def test_budget(self):
        with self.assertRaises(ValueError):
            verify(self.zip(self.files), self.manifest["files"], 1)
        with self.assertRaises(ValueError):
            snapshot(self.project, 1)

    def test_manifest_roundtrip(self):
        p = self.root / "manifest.json"
        p.write_text(json.dumps(self.manifest), encoding="utf-8")
        self.assertEqual(load_manifest(p), self.manifest["files"])

    def test_multiple_projects(self):
        self.zip(self.files)
        with zipfile.ZipFile(self.archive, "a") as z:
            z.writestr("Other/ProjectSettings/ProjectVersion.txt", "other")
        with self.assertRaises(ValueError):
            verify(self.archive, self.manifest["files"])

if __name__ == "__main__":
    unittest.main()
