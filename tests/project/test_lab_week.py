"""The lab seeds one Berlin Monday via the personal account and retires its write grant."""

from unittest import TestCase
from unittest.mock import Mock, call, patch

from tools.test_lab import LabError, Staffing, seed_week


class LabWeekTests(TestCase):
    def fixture(self, members=('owner', 'peer'), *, recording=None, difference='6000000000'):
        with patch.object(Staffing, '__init__', return_value=None):
            lab = Staffing()
        lab.root, lab.company, lab.staff = '/lab', 'firm', '/hr/employees'
        lab.branch, lab.team, lab.member = 'HH', 'crew', 'peer'
        lab.allow = Mock()
        lab.call = Mock(side_effect=[
            {'workplace': {'accounts': [{'membershipId': value} for value in members]}},
            {'id': 'person'}, {'id': 'model', 'revision': 1}, {}, recording,
            {'status': 'Available', 'creditedTicks': '72000000000', 'differenceTicks': difference},
        ])
        return lab

    def test_monday_one_day_assignment_and_personal_record(self):
        lab = self.fixture(('peer', 'owner'))
        seed_week(lab)
        _, person, model, link, sheet, day = lab.call.call_args_list
        self.assertEqual(person.kwargs['body']['details']['membershipId'], 'peer')
        self.assertEqual(model.args, ('a', '/hr/work-models'))
        self.assertEqual(model.kwargs['body'], {
            'name': 'Montagsmodell',
            'targets': dict(monday=110, tuesday=0, wednesday=0, thursday=0, friday=0, saturday=0, sunday=0),
            'creditWork': True, 'creditTravel': True, 'creditBreak': False,
            'maximumShiftMinutes': 110, 'minimumRestMinutes': 600})
        self.assertEqual(link.args, ('a', '/hr/employees/person/work-assignments'))
        self.assertEqual(link.kwargs['body'], {
            'modelId': 'model', 'modelRevision': 1, 'from': '2027-01-18', 'untilExclusive': '2027-01-19'})
        own = '/lab/time-tracking/companies/firm/me'
        self.assertEqual(sheet.args, ('b', own + '/timesheets'))
        body = sheet.kwargs['body']
        self.assertEqual((body['start'], body['end']), ('2027-01-18T08:00:00+01:00', '2027-01-18T11:00:00+01:00'))
        self.assertEqual(body['intervals'], [
            {'kind': kind, 'start': f'2027-01-18T{start}:00+01:00', 'end': f'2027-01-18T{end}:00+01:00'}
            for kind, start, end in [('Work', '08:00', '09:30'), ('Break', '09:30', '09:45'),
                                     ('Travel', '10:30', '11:00')]])
        self.assertEqual(day.args, ('b', own + '/work-days/2027-01-18'))
        self.assertEqual(lab.allow.call_args_list, [
            call('timetracking.self.read', 'timetracking.self.write'),
            call('timetracking.self.read', 'timetracking.self.evaluate')])

    def test_no_unexpected_accounts_or_incorrect_initial_balance(self):
        lab = self.fixture(('owner', 'other'))
        with self.assertRaises(LabError):
            seed_week(lab)
        lab.allow.assert_not_called()
        lab.call.assert_called_once_with('a', lab.staff)
        with self.assertRaises(LabError):
            seed_week(self.fixture(difference='0'))

    def test_failed_recording_also_retires_write_grant(self):
        lab = self.fixture(recording=RuntimeError('recording failed'))
        with self.assertRaisesRegex(RuntimeError, 'recording failed'):
            seed_week(lab)
        self.assertEqual(lab.allow.call_args, call('timetracking.self.read', 'timetracking.self.evaluate'))
