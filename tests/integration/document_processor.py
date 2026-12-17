"""Run the real private document processor against the local host."""
from contextlib import contextmanager
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time


@contextmanager
def processor():
    script = Path(__file__).resolve().parents[2] / 'tools/document_processing/server.py'
    with tempfile.TemporaryDirectory(prefix='craftos-doc-', dir='/tmp') as tmp:
        path = Path(tmp) / 'processor.sock'
        with subprocess.Popen([sys.executable, '-IB', str(script), '--socket', str(path)],
                              env={'PATH': os.environ['PATH'], 'LANG': 'C.UTF-8'}) as process:
            try:
                for _ in range(100):
                    if process.poll() is not None:
                        raise RuntimeError('Document processor stopped before readiness')
                    if path.is_socket():
                        break
                    time.sleep(.05)
                else:
                    raise RuntimeError('Document processor unavailable')
                yield {'CRAFTOS_DOCUMENT_PROCESSOR_SOCKET': str(path)}
            finally:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()
