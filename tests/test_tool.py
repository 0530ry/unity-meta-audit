import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from unity_meta_audit import audit, inventory, references, compare, load_snapshot, main

A, B, C = 'a'*32, 'b'*32, 'c'*32

def asset(root, name, guid, content=''):
    p = root / name
    p.write_text(content, encoding='utf-8')
    p.with_name(p.name+'.meta').write_text('guid: '+guid+'\n', encoding='utf-8')
    return p

def scene(*guids):
    return '%YAML 1.1\n--- !u!1 &1\n' + ''.join(
        '  ref: {fileID: 123, guid: '+g+', type: 3}\n' for g in guids)

class AuditTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)/'Assets'
        self.root.mkdir()

    def test_clean(self):
        asset(self.root, 'a.txt', A)
        self.assertEqual(audit(self.root), [])

    def test_issues(self):
        (self.root/'a.txt').touch()
        (self.root/'b.meta').write_text('guid: '+B)
        (self.root/'c.meta').write_text('guid: '+B)
        (self.root/'bad.meta').write_text('invalid')
        self.assertEqual({i['type'] for i in audit(self.root)},
                         {'missing_meta','orphan_meta','duplicate_guid','invalid_guid'})

    def test_missing_directory(self):
        with self.assertRaises(ValueError):
            audit(self.root/'missing')

    def test_hidden_and_ignored_directories(self):
        for name in ('.hidden', 'Samples~'):
            p = self.root/name
            p.mkdir()
            (p/'ignored.txt').touch()
        self.assertEqual(audit(self.root), [])

    def test_folder_needs_meta(self):
        (self.root/'Folder').mkdir()
        self.assertEqual(audit(self.root), [{'type':'missing_meta','path':'Folder'}])

    def test_references_and_line_number(self):
        asset(self.root, 'a.txt', A)
        asset(self.root, 'Level.unity', B, scene(A,C,'0'*16+'e'+'0'*15))
        _, mapping, items = inventory(self.root)
        self.assertEqual(references(self.root, items, mapping),
                         [{'type':'unresolved_reference','path':'Level.unity','line':4,'guid':C}])

    def test_external_package_and_allowlist(self):
        package = self.root.parent/'Packages'
        package.mkdir()
        asset(package, 'Dependency.txt', C)
        asset(self.root, 'Level.unity', B, scene(C,A))
        _, mapping, items = inventory(self.root)
        self.assertEqual(references(self.root, items, mapping,[package],[A]), [])

    def test_null_and_binary_references(self):
        asset(self.root, 'Null.prefab', A, '%YAML 1.1\n  ref: {fileID: 0, guid: '+C+', type: 3}\n')
        asset(self.root, 'Binary.asset', B)
        (self.root/'Binary.asset').write_bytes(b'\x00\xff'+scene(C).encode())
        _, mapping, items = inventory(self.root)
        self.assertEqual(references(self.root, items, mapping), [])

    def test_compare_changed_not_moved(self):
        self.assertEqual(compare({'a.txt':A,'old.txt':C},{'a.txt':B,'new.txt':C}),
                         [{'type':'guid_changed','path':'a.txt','old_guid':A,'guid':B}])

    def test_snapshot_round_trip(self):
        asset(self.root, 'a.txt', A)
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            self.assertEqual(main([str(self.root),'--snapshot']), 0)
        snapshot = self.root.parent/'baseline.json'
        snapshot.write_text(output.getvalue(),encoding='utf-8')
        self.assertEqual(load_snapshot(snapshot), {'a.txt':A})
        (self.root/'a.txt.meta').write_text('guid: '+B)
        with contextlib.redirect_stdout(io.StringIO()) as report:
            self.assertEqual(main([str(self.root),'--baseline',str(snapshot),'--json']),1)
        self.assertEqual(json.loads(report.getvalue())[0]['type'],'guid_changed')

    def test_invalid_snapshot(self):
        snapshot = self.root.parent/'bad.json'
        snapshot.write_text('{"schema": 1, "guids": {"a": "bad"}}')
        with self.assertRaises(ValueError):
            load_snapshot(snapshot)

    def test_snapshot_refuses_dirty_inventory(self):
        (self.root/'bad.txt').touch()
        with contextlib.redirect_stdout(io.StringIO()) as output, contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(main([str(self.root),'--snapshot']),1)
        self.assertEqual(output.getvalue(),'')

if __name__ == '__main__':
    unittest.main()
