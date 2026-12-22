from unittest import TestCase
from unittest.mock import Mock

from tools.test_lab import LabError, seed_own_allocations


class LabOwnAllocationsTests(TestCase):
    def lab(self, peer_items):
        lab = Mock(root='/north', company='workshop')
        times = '/north/time-tracking/companies/workshop/me/timesheets'
        state = {'revision': 3, 'schedule': {'phases': [{'id': 'phase'}]}, 'packages': [{'id': 'package'}]}

        def read(account, path=''):
            if not path:
                return {'userId': 'owner'}
            if path.endswith('/file'):
                return state
            if path == times:
                self.assertEqual(account, 'b')
                return {'canRecord': True, 'canViewAllocations': True, 'items': peer_items}
            self.assertEqual(path, times + '/sheet/activities?customerId=customer&projectId=project')
            # The server can list the tasks in a different order than they were created.
            return {'projectRevision': 17, 'items': [
                {'title': 'Prüfung', 'taskId': 'check'}, {'title': 'Montage', 'taskId': 'fit'}]}

        def post(path, body, expected=200):
            if path.endswith('/file'):
                return state
            if path.endswith('/properties'):
                return {'property': {'id': 'site'}}
            return {'id': {'projects': 'project', 'orders': 'order', 'timesheets': 'sheet',
                           'allocations': 'entry'}[path.split('/')[-1]]}

        lab.call.side_effect, lab.post.side_effect = read, post
        return lab

    def test_saved_work_and_adjacent_allocations_use_activity_ids_and_current_revision(self):
        lab = self.lab([])
        seed_own_allocations(lab, 'customer')
        sheet, mount, check = [c.args for c in lab.post.call_args_list if '/me/timesheets' in c.args[0]]
        self.assertEqual(sheet[1]['intervals'], [{'kind': 'Work', 'start': '2026-01-16T08:00:00+01:00',
                                                  'end': '2026-01-16T10:00:00+01:00'}])
        self.assertEqual(len({row[1]['requestId'] for row in (sheet, mount, check)}), 3)
        for row, task, start, end, billable in ((mount, 'fit', '08:00', '08:45', True),
                                                 (check, 'check', '08:45', '09:15', False)):
            path, body, status = row
            self.assertEqual((path, status), (sheet[0] + '/sheet/allocations', 201))
            self.assertEqual(body, {'requestId': body['requestId'], 'customerId': 'customer', 'projectId': 'project',
                                    'projectRevision': 17, 'taskId': task, 'billable': billable,
                                    'start': f'2026-01-16T{start}:00+01:00', 'end': f'2026-01-16T{end}:00+01:00'})

    def test_second_member_must_have_a_separate_empty_list(self):
        with self.assertRaises(LabError):
            seed_own_allocations(self.lab([{'id': 'sheet'}]), 'customer')
