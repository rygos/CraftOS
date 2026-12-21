"""Check client selection without starting containers or connecting to a database."""
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from tests.integration import dev_compose_smoke as smoke


class ComposePostgresTests(unittest.TestCase):
    def test_psql_uses_caller_path_but_receives_only_connection_settings(self):
        with tempfile.TemporaryDirectory() as directory:
            client = Path(directory) / 'psql'
            client.write_text('#!/bin/sh\nexit 0\n', encoding='utf-8')
            client.chmod(0o700)
            with patch.dict(os.environ, {'PATH': directory}), patch.object(smoke, 'execute') as execute:
                smoke.pg(15432, 'SELECT 1', 'fixture')
            execute.assert_called_once()
            self.assertEqual(execute.call_args.args[0][0], str(client))
            self.assertEqual(execute.call_args.kwargs['env'], {
                'PGPASSWORD': 'fixture', 'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C',
            })

    def test_relative_and_empty_path_entries_launch_an_absolute_client(self):
        with tempfile.TemporaryDirectory() as directory:
            client = Path(directory).resolve() / 'psql'
            client.write_text('#!/bin/sh\nexit 0\n', encoding='utf-8')
            client.chmod(0o700)
            previous = Path.cwd()
            try:
                os.chdir(directory)
                for path in ('.', os.pathsep + 'missing'):
                    with self.subTest(path=path), patch.dict(os.environ, {'PATH': path}):
                        with patch.object(smoke, 'execute') as execute:
                            smoke.pg(15432, 'SELECT 1', 'fixture')
                        self.assertEqual(execute.call_args.args[0][0], str(client))
            finally:
                os.chdir(previous)

    def test_missing_psql_reports_the_required_program_before_launch(self):
        with tempfile.TemporaryDirectory() as directory, patch.dict(os.environ, {'PATH': directory}):
            with patch.object(smoke, 'execute') as execute:
                with self.assertRaisesRegex(FileNotFoundError, 'psql.*PATH'):
                    smoke.pg(15432, 'SELECT 1', 'fixture')
                execute.assert_not_called()
