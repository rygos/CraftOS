from datetime import date
from unittest import TestCase
from unittest.mock import Mock, patch

from tools.test_lab import LabError, ResourceLab, seed_planning_review


class LabPlanningReviewTests(TestCase):
    def lab(self, start, current):
        with patch.object(ResourceLab, '__init__', return_value=None):
            lab = ResourceLab()
        lab.today, lab.branch = start, 'HH'
        lab.staff, lab.pool, lab.calendar = '/hr/employees', '/resources', '/appointments'
        booking = {'id': 'job', 'revision': 1, 'plan': {'day': current['plan']['day']}}
        lab.call = Mock(side_effect=[{'id': 'kind', 'revision': 2}, {}, booking, {}, current])
        return lab

    def test_personal_booking_then_absence_use_one_berlin_date(self):
        for start, day in [(date(2027, 3, 21), '2027-03-28'), (date(2027, 10, 24), '2027-10-31'),
                           (date(2027, 12, 31), '2028-01-07')]:
            with self.subTest(start=start):
                lab = self.lab(start, {'id': 'job', 'revision': 1, 'availabilityReview': True, 'plan': {'day': day}})
                self.assertEqual(seed_planning_review(lab, {'id': 'alex'}), '.'.join(reversed(day.split('-'))))
                calls = lab.call.call_args_list
                self.assertEqual([c.args for c in calls], [('a', path) for path in (
                    '/hr/qualification-types', '/hr/employees/alex/qualifications', '/resources/book',
                    '/hr/employees/alex/absences', '/appointments/job')])
                self.assertEqual(calls[1].kwargs['body'], {
                    'qualificationId': 'kind', 'kindRevision': 2, 'validFrom': day, 'validThrough': day})
                booking = calls[2].kwargs['body']
                self.assertEqual(booking['window'], {'day': day, 'at': '11:00', 'minutes': 60})
                self.assertEqual(booking['work'], {
                    'employeeId': 'alex', 'branchId': None,
                    'requirements': {'teamId': None, 'items': [], 'requiredJob': None,
                                     'weather': None, 'requiredQualificationId': 'kind'}})
                self.assertEqual(calls[3].kwargs['body'], {
                    'kind': 'school', 'allDay': False, 'from': day, 'through': day,
                    'startAt': '11:15', 'endAt': '11:45'})

    def test_missing_hint_or_changed_booking_stops_startup(self):
        for current in [{'id': 'job', 'revision': 1}, {'id': 'job', 'revision': 2, 'availabilityReview': True}]:
            with self.subTest(current=current), self.assertRaises(LabError):
                current['plan'] = {'day': '2027-01-08'}
                seed_planning_review(self.lab(date(2027, 1, 1), current), {'id': 'alex'})
