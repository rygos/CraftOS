"""The lab owner exists only to provision two independent Warnwerk memberships."""

from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
from unittest import TestCase
from unittest.mock import Mock, call

from tools.lab_warning_review import REVIEW, SELF, member_ids, seed_warning_review, setup_owner


class WarningLabTests(TestCase):
    def test_exact_memberships_in_either_order(self):
        users = ('person', 'reviewer')
        first = {'userId': 'person', 'membershipId': 'one'}
        second = {'userId': 'reviewer', 'membershipId': 'two'}
        self.assertEqual(member_ids([second, first], users), dict(person='one', reviewer='two'))
        for rows in ([first], [first, first], [first, second, second],
                     [first, second | {'userId': 'other'}], [first, second | {'membershipId': None}],
                     [first, second | {'membershipId': 'one'}]):
            with self.subTest(rows=rows), self.assertRaises(RuntimeError):
                member_ids(rows, users)

    def test_identical_accounts_stop_before_setup(self):
        api = Mock(return_value={'userId': 'same'})
        with self.assertRaises(RuntimeError):
            seed_warning_review(api)
        self.assertEqual(api.call_args_list, [call('a'), call('b')])

    def test_roles_and_temporary_writes_are_not_interactive_grants(self):
        self.assertCountEqual(SELF, ['timetracking.self.read', 'timetracking.self.evaluate', 'timetracking.self.submit'])
        self.assertCountEqual(REVIEW, [
            'timetracking.self.read', 'timetracking.warnings.read', 'timetracking.warnings.acknowledge',
            'personnel.staff.read', 'personnel.staff.edit', 'personnel.workmodels.read', 'personnel.workmodels.edit'])

    def test_local_owner_is_disabled_even_on_partial_setup_without_printing_access(self):
        owner = {'id': 'setup', 'displayName': 'Warnwerk Einrichtung', 'revision': 1}
        for stage in ('activation', 'seed', 'ready'):
            with self.subTest(stage=stage):
                failure = RuntimeError('fixture stopped')
                replies = [owner, {'code': 'invitation'}]
                if stage == 'activation':
                    replies.append(failure)
                else:
                    replies.extend([{'access': 'temporary'}, failure if stage == 'seed' else {}])
                api = Mock(side_effect=[*replies, owner | {'enabled': False}])
                output = StringIO()
                with redirect_stdout(output), redirect_stderr(output):
                    try:
                        with setup_owner(api, ('person', 'reviewer')) as provision:
                            provision('/tenant')
                    except RuntimeError as error:
                        self.assertIs(error, failure)
                        self.assertNotEqual(stage, 'ready')
                    else:
                        self.assertEqual(stage, 'ready')
                self.assertEqual(output.getvalue(), '')
                self.assertEqual(api.call_args, call('a', '/setup', collection='users', method='PUT', body={
                    'revision': 1, 'displayName': 'Warnwerk Einrichtung', 'enabled': False}))

    def test_interactive_account_cannot_be_used_or_disabled_as_owner(self):
        api = Mock(return_value={'id': 'reviewer'})
        with self.assertRaises(RuntimeError):
            with setup_owner(api, ('person', 'reviewer')):
                self.fail('Unexpected setup session')
        api.assert_called_once()
