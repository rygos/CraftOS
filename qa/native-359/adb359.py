"""Bounded, fixed diagnostics for the initial private ADB handshake only."""
import os, signal, subprocess
from evidence import require

SIGNALS = {s: s.name for s in (signal.SIGABRT, signal.SIGSEGV, signal.SIGILL, signal.SIGBUS,
                                signal.SIGSYS, signal.SIGKILL, signal.SIGTERM)}
LABELS = frozenset("""
ADB_PATH ADB_ABI ADB_HELP ADB_VERSION ADB_CLI
SERVER_KILLED SERVER_DUMPED SERVER_UNKNOWN SIGOTHER
ENTRY PORTS_BEFORE PORTS_START PORTS_AFTER FREE_ADB FREE_CONSOLE FREE_TRANSPORT
BIND_ADB BIND_CONSOLE BIND_TRANSPORT SERVER_START SERVER_WAIT SERVER_EXIT
SERVER_SIGNAL PGID SID FD LISTENERS LOOPBACK INODE NO_LISTENER UNOWNED OWNED
WINDOW_END RECHECK CLIENT_START CLIENT_WAIT CLIENT_CLEANUP CLIENT_CLEAN CLIENT_EXIT
CLIENT_SIGNAL CLIENT_OUTPUT EMPTY BAD_HEADER ONE_ROW MANY_ROWS EXACT_EMPTY
POST_HANDSHAKE SERVER_CLEANUP SERVER_CLEAN PORTS_CLEAN
""".split()).union(SIGNALS.values())


class Trace:
    def __init__(self):
        self.current = 'ENTRY'
        self.first = self.last = None
        self.seen = set()

    def emit(self, message):
        if message not in self.seen:
            self.seen.add(message)
            try:
                print(message, flush=True)
            except Exception:
                # Never let a broken output channel interrupt finish().
                self.first = self.first or 'FAIL ENTRY LOG'

    def mark(self, label):
        if label not in LABELS:
            self.first = self.first or 'FAIL ENTRY LABEL'
            return
        self.current = label
        self.emit('CHECK '+label)

    def failure(self, error):
        # The same exception can propagate through nested child contexts.
        if self.last is error:
            return
        self.last = error
        kind = next((name for cls, name in (
            (InterruptedError, 'STOP'), (subprocess.TimeoutExpired, 'TIMEOUT'),
            (ChildProcessError, 'CHILD'), (ProcessLookupError, 'GONE'),
            (PermissionError, 'DENIED'), (FileNotFoundError, 'ABSENT'),
            (OSError, 'OS'), (UnicodeError, 'TEXT'), (ValueError, 'CHECK'),
            (KeyError, 'MISSING'), (RuntimeError, 'STATE')) if isinstance(error, cls)), 'OTHER')
        message = 'FAIL '+self.current+' '+kind
        if self.first is None:
            self.first = message
            self.emit(message)
        elif message != self.first:
            self.emit('ALSO '+message)

    def running(self, server):
        self.mark('SERVER_WAIT')
        # Observe only this child, never reap it before session.finish().
        status = os.waitid(os.P_PID, server.pid, os.WEXITED | os.WNOHANG | os.WNOWAIT)
        if status is not None:
            require(status.si_pid == server.pid)
            if status.si_code == os.CLD_EXITED:
                self.mark('SERVER_EXIT')
            elif status.si_code in (os.CLD_KILLED, os.CLD_DUMPED):
                self.mark('SERVER_SIGNAL')
                self.mark('SERVER_KILLED' if status.si_code == os.CLD_KILLED else 'SERVER_DUMPED')
                self.mark(SIGNALS.get(status.si_status, 'SIGOTHER'))
            else:
                self.mark('SERVER_UNKNOWN')
            raise RuntimeError()

    def empty(self, listing):
        header = 'List of devices attached'
        rows = listing.splitlines()
        if not rows:
            self.mark('EMPTY')
        elif rows[0] != header:
            self.mark('BAD_HEADER')
        elif len(rows) > 1:
            self.mark('ONE_ROW' if len(rows) == 2 else 'MANY_ROWS')
        else:
            self.mark('EXACT_EMPTY' if listing == header else 'BAD_HEADER')
        require(listing == header and self.first is None)
