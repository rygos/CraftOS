"""Exercise explicit local renewal without printing synthetic credentials."""

from contextlib import redirect_stdout
from datetime import datetime, timedelta, timezone
import fcntl
from io import StringIO
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from tools import test_lab as lab


class LabAccessTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.state = Path(scratch.name)
        self.run_name = 'craftos-lab-example'
        self.accounts = self.state / 'accounts'
        self.manifest = self.accounts / 'accounts.json'
        self.ready = self.state / 'ready'
        self.ready.touch()
        lab.dev_accounts.issue(self.accounts)
        self.enterContext(patch.object(lab, 'STATE', self.state))
        self.enterContext(patch.dict(os.environ, CRAFTOS_LAB_RUN=self.run_name))

    def invoke(self, action, run=None):
        with redirect_stdout(StringIO()) as output:
            lab.local_access(action, run or self.run_name)
        value = output.getvalue()
        account = 'b' if action == '--show-review-access' else 'a'
        self.assertTrue(value == (self.accounts / account).read_text())
        return value

    def test_only_explicit_renewal_replaces_both_values_for_one_hour(self):
        before = json.loads(self.manifest.read_text())
        previous = self.invoke('--show-access')
        peer = self.invoke('--show-review-access')
        self.assertTrue(peer != previous and peer == self.invoke('--show-review-access'))
        self.assertEqual(json.loads(self.manifest.read_text()), before)
        self.assertTrue(self.invoke('--show-access') == previous)
        start = datetime.now(timezone.utc)
        current = self.invoke('--renew-access')
        self.assertTrue(current != previous and current == self.invoke('--show-access'))
        self.assertEqual(len({previous, current, peer, self.invoke('--show-review-access')}), 4)
        after = json.loads(self.manifest.read_text())
        for old, new in zip(before, after, strict=True):
            self.assertEqual(old['id'], new['id'])
            self.assertEqual(old['canManageUsers'], new['canManageUsers'])
            self.assertTrue(old['digest'] != new['digest'])
            issued = datetime.fromisoformat(new['expires']) - timedelta(hours=1)
            self.assertTrue(start <= issued <= datetime.now(timezone.utc))

    def test_requires_own_ready_run_and_existing_accounts(self):
        with self.assertRaises(lab.LabError):
            self.invoke('--renew-access', 'another-lab')
        with self.assertRaises(lab.LabError):
            self.invoke('--show-review-access', 'another-lab')
        self.ready.unlink()
        with self.assertRaises(lab.LabError):
            self.invoke('--renew-access')
        self.ready.touch()
        self.manifest.unlink()
        with self.assertRaises(lab.LabError):
            self.invoke('--renew-access')
        self.assertFalse(self.manifest.exists())

    def test_busy_or_interrupted_renewal_never_displays_partial_state(self):
        with self.ready.open('rb') as lock:
            fcntl.flock(lock, fcntl.LOCK_EX)
            for action in ('--show-access', '--show-review-access', '--renew-access'):
                with self.assertRaises(lab.LabError):
                    self.invoke(action)
        with patch.object(lab.dev_accounts, 'issue', side_effect=OSError), self.assertRaises(OSError):
            self.invoke('--renew-access')
        with self.assertRaises(lab.LabError):
            self.invoke('--show-access')
        with self.assertRaises(lab.LabError):
            self.invoke('--show-review-access')
        self.invoke('--renew-access')
