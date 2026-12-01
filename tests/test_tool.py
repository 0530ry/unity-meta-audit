import tempfile
import unittest
from pathlib import Path
from unity_meta_audit import audit

class AuditTests(unittest.TestCase):
    def test_clean(self):
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp)
            (p/'a.txt').touch()
            (p/'a.txt.meta').write_text('guid: ' + 'a'*32)
            self.assertEqual(audit(p), [])
    def test_issues(self):
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)
            (p/'a.txt').touch()
            (p/'b.meta').write_text('guid: ' + 'b'*32)
            (p/'c.meta').write_text('guid: ' + 'b'*32)
            (p/'bad.meta').write_text('invalid')
            kinds={i['type'] for i in audit(p)}
            self.assertEqual(kinds, {'missing_meta','orphan_meta','duplicate_guid','invalid_guid'})
    def test_missing_directory(self):
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(ValueError): audit(Path(tmp)/'missing')
