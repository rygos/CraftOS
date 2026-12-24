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
