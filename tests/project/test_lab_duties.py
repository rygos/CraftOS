from datetime import date, timedelta
from unittest import TestCase
from unittest.mock import Mock, patch

from tools.test_lab import LabError, ResourceLab, seed_duties


class LabDutiesTests(TestCase):
    def lab(self, day, *gaps):
        # Keep the real work, window, booking and capacity request builders.
        with patch.object(ResourceLab, '__init__', return_value=None):
            lab = ResourceLab()
        lab.today, lab.pool = day, '/resources'
        lab.branch, lab.other = 'Hamburg', 'Kiel'
        lab.lead, lab.second, lab.third = ({'id': person} for person in ('Mira', 'Joris', 'Alva'))
        lab.post = Mock()
        lab.call = Mock(side_effect=[{'dutyGaps': value} for value in gaps])
        return lab

    def gap(self, day, hour):
        return {'standby': [], 'emergency': [
            {'startUtc': f'{day}T{hour}:20:00Z', 'endUtc': f'{day}T{hour}:40:00Z'}]}

    def test_berlin_handover_and_gap_on_both_dates(self):
        for day, first, second in ((date(2026, 12, 31), '09', '09'),
                                   (date(2027, 3, 27), '09', '08'),
                                   (date(2027, 10, 30), '08', '09')):
            with self.subTest(day=day):
                tomorrow = day + timedelta(days=1)
                lab = self.lab(day, self.gap(day, first), self.gap(tomorrow, second))
                seed_duties(lab)
                self.assertEqual(lab.post.call_count, 8)
                for current in (day, tomorrow):
                    rows = [call.args[1] for call in lab.post.call_args_list
                            if call.args[1]['window']['day'] == str(current)]
                    self.assertEqual([(r['work']['employeeId'], r['work']['branchId'],
                                       r['work']['requirements']['dutyType'], r['window']['at'], r['window']['minutes'])
                                      for r in rows], [
                        ('Mira', 'Hamburg', 'standby', '10:00', 30),
                        ('Joris', 'Hamburg', 'standby', '10:30', 30),
                        ('Alva', 'Kiel', 'emergency', '10:00', 20),
                        ('Alva', 'Kiel', 'emergency', '10:40', 20)])

    def test_incomplete_or_mistimed_example_prevents_readiness(self):
        day = date(2026, 12, 31)
        for gaps in (None, {'standby': [], 'emergency': []}, self.gap(day, '08')):
            with self.subTest(gaps=gaps), self.assertRaises(LabError):
                seed_duties(self.lab(day, gaps))
