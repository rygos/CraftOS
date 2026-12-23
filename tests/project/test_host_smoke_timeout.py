"""Keep the ordinary integration-request budget and the single cold exception."""
import ast
import importlib.util
from pathlib import Path
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[2]
HOST_SMOKE = ROOT / 'tests/integration/host_smoke.py'
spec = importlib.util.spec_from_file_location('host_smoke_timeout', HOST_SMOKE)
host_smoke = importlib.util.module_from_spec(spec)
spec.loader.exec_module(host_smoke)


class HostSmokeTimeoutTests(unittest.TestCase):
    def test_only_first_openapi_call_overrides_timeout(self):
        tree = ast.parse(HOST_SMOKE.read_text())
        overrides = [(call, kw.value) for call in ast.walk(tree)
                     if isinstance(call, ast.Call) and isinstance(call.func, ast.Name) and call.func.id == 'get'
                     for kw in call.keywords if kw.arg == 'timeout']
        self.assertEqual(len(overrides), 1)
        call, timeout = overrides[0]
        self.assertIsInstance(timeout, ast.Constant)
        self.assertEqual(timeout.value, 10)
        self.assertEqual(len(call.args), 1)
        url = call.args[0]
        self.assertIsInstance(url, ast.BinOp)
        self.assertIsInstance(url.op, ast.Add)
        self.assertIsInstance(url.left, ast.Name)
        self.assertEqual(url.left.id, 'base')
        self.assertIsInstance(url.right, ast.Constant)
        self.assertEqual(url.right.value, '/openapi/v1.json')
        # A later OpenAPI GET may be added, but must retain the ordinary
        # budget. Only the first literal OpenAPI call is the exception.
        docs = [node for node in ast.walk(tree) if isinstance(node, ast.Call)
                and isinstance(node.func, ast.Name) and node.func.id == 'get'
                and any(isinstance(c, ast.Constant) and c.value == '/openapi/v1.json'
                        for arg in node.args for c in ast.walk(arg))]
        self.assertTrue(docs)
        self.assertIs(min(docs, key=lambda node: node.lineno), call)

    def test_get_passes_finite_budget_and_propagates_timeout_without_retry(self):
        for timeout, kwargs in ((3, {}), (10, {'timeout': 10})):
            with self.subTest(timeout=timeout):
                with patch.object(host_smoke.OPENER, 'open') as opener:
                    response = opener.return_value.__enter__.return_value
                    response.status = 200
                    response.read.return_value = b'unchanged body'
                    self.assertEqual(host_smoke.get('http://127.0.0.1/example', **kwargs),
                                     (200, b'unchanged body'))
                    opener.assert_called_once_with('http://127.0.0.1/example', timeout=timeout)
                with patch.object(host_smoke.OPENER, 'open', side_effect=TimeoutError('timed out')) as opener:
                    with self.assertRaises(TimeoutError):
                        host_smoke.get('http://127.0.0.1/example', **kwargs)
                    opener.assert_called_once_with('http://127.0.0.1/example', timeout=timeout)


if __name__ == '__main__':
    unittest.main()
