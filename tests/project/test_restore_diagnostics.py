import unittest

from tests.integration.restore_diagnostics import assembly_restore_diagnostic, _CATEGORIES


class RestoreDiagnosticTests(unittest.TestCase):
    def test_only_fixed_categories_and_comparisons_are_reported(self):
        def query(name, statement):
            if 'group by' in statement.lower():
                return '\n'.join(f'{key}|{("b" if key == "constraint" and name == "copy" else "a") * 64}'
                                 for key in _CATEGORIES)
            if 'ledger_digest()' in statement:
                return ('a' if name == 'source' else 'b') * 64
            return 'f' if 'assembly_number_ledger_ok()' in statement and name == 'copy' else 't'

        result = assembly_restore_diagnostic(query, 'source', 'copy')
        self.assertIn('assembly-ledger=true/false', result)
        self.assertIn('assembly-privileged-view=true/false', result)
        self.assertIn('assembly-digest=different', result)
        self.assertIn('digest-constraint=different', result)
        for key in _CATEGORIES:
            if key != 'constraint':
                self.assertIn(f'digest-{key}=same', result)
        self.assertNotIn('a' * 64, result)
        self.assertNotIn('b' * 64, result)

    def test_exact_public_constraint_identity_and_field_comparison(self):
        from tests.integration.restore_diagnostics import _CONSTRAINT_KEYS, _constraint_differences
        one, two, three = _CONSTRAINT_KEYS[:3]

        def query(name, statement):
            if name == 'source':
                return f'{one}|' + '|'.join(['a' * 64] * 4) + f'\n{two}|' + '|'.join(['a' * 64] * 4) + '\nunknown|1|-|-|-'
            return (f'{one}|' + '|'.join(['b' * 64, 'a' * 64, 'b' * 64, 'a' * 64])
                    + f'\n{three}|' + '|'.join(['a' * 64] * 4) + '\nunknown|2|-|-|-')

        result = ' '.join(_constraint_differences(query, 'source', 'copy'))
        self.assertIn(f'constraint:{one}=definition,keys', result)
        self.assertIn(f'constraint:{two}=missing', result)
        self.assertIn(f'constraint:{three}=extra', result)
        self.assertIn('constraint-unknown-count=1/2', result)
        self.assertNotIn('a' * 64, result)
        self.assertNotIn('b' * 64, result)
        self.assertEqual(_constraint_differences(lambda *_: 'private|unknown|data|raw|value', 'source', 'copy'),
                         ['constraint-details=error'])

    def test_errors_and_unexpected_values_never_escape(self):
        def query(name, statement):
            if name == 'copy':
                raise RuntimeError('private error')
            if 'ledger_ok()' in statement:
                return ''
            return 'private raw data'

        result = assembly_restore_diagnostic(query, 'source', 'copy')
        self.assertIn('assembly-ledger=null/error', result)
        self.assertIn('assembly-digest=error', result)
        self.assertIn('digest-constraint=error', result)
        self.assertNotIn('private', result)
