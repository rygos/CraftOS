import signal
import socket
import subprocess
import sys
import unittest

from tests.integration import host_smoke


class BrowserCleanupTests(unittest.TestCase):
    def test_timeout_interrupts_the_client_and_releases_its_child_listener(self):
        listener = (
            'import signal, socket; '
            'signal.signal(signal.SIGINT, lambda *_: exit(0)); '
            'sock = socket.socket(); sock.bind(("127.0.0.1", 0)); sock.listen(); '
            'print(sock.getsockname()[1], flush=True); signal.pause()'
        )
        client = (
            'import signal, subprocess, sys; '
            'signal.signal(signal.SIGINT, lambda *_: None); '
            'child = subprocess.Popen([sys.executable, "-c", sys.argv[1]]); '
            'sys.exit(child.wait())'
        )
        with self.assertRaises(subprocess.TimeoutExpired):
            with host_smoke.browser_process([sys.executable, '-c', client, listener],
                                            interrupt=signal.SIGINT, stdout=subprocess.PIPE,
                                            text=True) as process:
                self.assertIsNotNone(process.stdout)
                with process.stdout:
                    port = int(process.stdout.readline())
                process.wait(timeout=0.1)
        self.assertEqual(process.returncode, 0)
        with socket.socket() as rebound:
            rebound.bind(('127.0.0.1', port))
