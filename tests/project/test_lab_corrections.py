"""Exercise the lab-only setup through the same staffing and time commands as the starter."""

from unittest import TestCase
from unittest.mock import Mock, patch

from tools.test_lab import LabError, Staffing, seed_corrections


class LabCorrectionTests(TestCase):
    def fixture(self, members=('owner', 'peer'), *, self_review=False):
        with patch.object(Staffing, '__init__', return_value=None):
            lab = Staffing()
        lab.root, lab.company, lab.staff = '/lab', 'werk', '/staff'
        lab.branch, lab.team, lab.member = 'HH', 'crew', 'peer'
        lab.allow = Mock()
        queue = [{'id': 'proposal'}]
        lab.call = Mock(side_effect=[
            {'workplace': {'accounts': [{'membershipId': value} for value in members]}},
            {}, {}, {'id': 'original'}, {'id': 'proposal'}, {'items': queue, 'canDecide': True},
            {'items': queue if self_review else []},
        ])
        return lab

    def test_same_branch_distinct_members_and_only_one_pending_change(self):
        lab = self.fixture(('peer', 'owner'))
        seed_corrections(lab)
        lab.allow.assert_called_once_with('timetracking.self.read', 'timetracking.corrections.read',
                                          'timetracking.corrections.decide')
        _, employee, reviewer, original, request, pending, own = lab.call.call_args_list
        for row, member in ((employee, 'owner'), (reviewer, 'peer')):
            self.assertEqual(row.args, ('a', '/staff'))
            details = row.kwargs['body']['details']
            self.assertTrue(details['active'] and details['changeAccount'])
            self.assertEqual((details['branchId'], details['membershipId']), ('HH', member))
        scope = '/lab/time-tracking/companies/werk'
        times = scope + '/me/timesheets'
        self.assertEqual(original.args, ('a', times))
        self.assertEqual(request.args, ('a', times + '/original/corrections'))
        work = {'start': '2027-05-04T08:00:00+02:00', 'end': '2027-05-04T10:00:00+02:00'}
        body = original.kwargs['body']
        self.assertEqual(body, {'requestId': body['requestId'], **work, 'intervals': [{'kind': 'Work', **work}]})
        change = request.kwargs['body']
        self.assertNotEqual(change['requestId'], body['requestId'])
        self.assertEqual(change, {'requestId': change['requestId'], 'baseVersion': 0,
                                  'end': '2027-05-04T09:30:00+02:00', 'reason': 'Montage früher beendet'})
        self.assertEqual(pending.args, ('b', scope + '/corrections'))
        self.assertEqual(own.args, ('a', scope + '/corrections'))

    def test_ambiguous_members_stop_before_any_write(self):
        for members in [('owner',), ('peer', 'peer'), ('owner', 'peer', 'extra'), ('owner', 'other')]:
            lab = self.fixture(members)
            with self.subTest(members=members), self.assertRaises(LabError):
                seed_corrections(lab)
            lab.call.assert_called_once_with('a', '/staff')
            lab.allow.assert_not_called()

    def test_no_ready_lab_with_an_own_review_item(self):
        with self.assertRaises(LabError):
            seed_corrections(self.fixture(self_review=True))
