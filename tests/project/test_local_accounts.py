import json
from pathlib import Path
import tempfile
import unittest
from hashlib import sha256

from tools import dev_accounts


class LocalAccountTests(unittest.TestCase):
    def test_rotation_keeps_identities_but_replaces_short_lived_access(self):
        with tempfile.TemporaryDirectory() as name:
            path = Path(name) / 'accounts'
            dev_accounts.issue(path)
            before = json.loads((path / 'accounts.json').read_text())
            dev_accounts.issue(path)
            after = json.loads((path / 'accounts.json').read_text())
            self.assertEqual([entry['canManageUsers'] for entry in after], [True, False])
            self.assertEqual(len(set(x['id'] for x in after)), 2)
            self.assertEqual([x['id'] for x in before], [x['id'] for x in after])
            for i, user in enumerate(('a', 'b')):
                self.assertNotEqual(before[i]['digest'], after[i]['digest'])
                file = path / user
                self.assertEqual(file.stat().st_mode & 0o777, 0o600)
                self.assertEqual(after[i]['digest'], sha256(file.read_bytes().strip()).hexdigest())
                self.assertNotIn(file.read_text().strip(), (path / 'accounts.json').read_text())
