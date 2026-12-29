"""Keep the session leader waitable until all verified workers have exited."""
import contextlib, ctypes, os, signal, subprocess as sp, sys, tempfile, time
from typing import NamedTuple

from evidence import require


class Row(NamedTuple):
    parent: int
    group: int
    uid: int
    sid: int | None
    zombie: bool


def snapshot():
    # Fixed numeric observer. No process arguments or environment.
    ps = sp.Popen(['/bin/ps', '-axo', 'pid=,ppid=,pgid=,uid=,stat='],
                  start_new_session=True, stdout=sp.PIPE, stderr=sp.DEVNULL)
    try:
        data = ps.communicate(timeout=5)[0]
    except BaseException:
        ps.kill()
        ps.wait(3)
        raise
    require(ps.returncode == 0)
    rows = {}
    for line in data.splitlines():
        pid, parent, group, uid, state = line.split()
        pid = int(pid)
        if pid != ps.pid:
            zombie = state.startswith(b'Z')
            try:
                sid = os.getsid(pid)
            except ProcessLookupError:
                if not zombie:
                    continue
                sid = None  # Darwin may hide a zombie. Never authorize signals from it.
            rows[pid] = Row(int(parent), int(group), int(uid), sid, zombie)
    require(os.getpid() in rows)
    return rows


def baseline():
    return {pid for pid, row in snapshot().items() if row.uid == os.getuid()}


def members(rows, leader):
    uid = os.getuid()
    anchor = rows[leader]
    require(leader > 1 and leader != os.getpgrp() and anchor.parent == os.getpid())
    require(anchor.group == leader and anchor.uid == uid == os.geteuid())
    family = {pid for pid, row in rows.items() if leader in (row.group, row.sid)}
    for pid, row in rows.items():
        if pid in family or row.parent in family:
            require(row.group == leader and row.uid == uid)
            require(row.sid == leader or (row.zombie and row.sid is None))
    return family


def quiet(before):
    # A surviving same-UID newcomer could be an escaped worker. Never signal it.
    for _ in range(30):
        if baseline() <= before:
            return
        time.sleep(.1)
    raise RuntimeError('unattributed processes')


def finish(p):
    # Never poll/wait the leader before the last possible group signal.
    for sig, seconds in [(signal.SIGTERM, 4), (signal.SIGKILL, 3)]:
        rows = snapshot()
        family = members(rows, p.pid)
        if any(not rows[i].zombie for i in family):
            require(rows[p.pid].sid == p.pid)
            require(os.getpgid(p.pid) == os.getsid(p.pid) == p.pid)
            os.killpg(p.pid, sig)
        until = time.monotonic() + seconds
        while True:
            rows = snapshot()
            family = members(rows, p.pid)
            if family == {p.pid} and rows[p.pid].zombie:
                p.wait(2)
                require(all(p.pid not in (r.group, r.sid) for r in snapshot().values()))
                return
            for pid in family - {p.pid}:
                if rows[pid].zombie and rows[pid].parent == os.getpid():
                    os.waitpid(pid, os.WNOHANG)
            if time.monotonic() >= until:
                break
            time.sleep(.05)
    raise RuntimeError('session cleanup incomplete')


@contextlib.contextmanager
def child(*args, trace=None, cleanup=None, **options):
    if sys.platform == 'linux':
        # Adopt orphaned grandchildren inside this QA process only.
        require(ctypes.CDLL(None).prctl(36, 1, 0, 0, 0) == 0)  # PR_SET_CHILD_SUBREAPER
    options.setdefault('stdin', sp.DEVNULL)
    options.setdefault('stdout', sp.DEVNULL)
    p = sp.Popen(args, start_new_session=True, stderr=sp.DEVNULL, **options)
    try:
        yield p
    except Exception as error:
        if trace:
            trace.failure(error)
        raise
    finally:
        if trace:
            trace.mark(cleanup)
        finish(p)
        if trace:
            trace.mark('CLIENT_CLEAN' if cleanup == 'CLIENT_CLEANUP' else 'SERVER_CLEAN')


# Single-threaded Android probe only. Never raise asynchronously inside
# process acquisition, finish(), ACL changes, or the outer ADB teardown.
_pending = None


def checkpoint():
    if _pending:
        raise InterruptedError()


@contextlib.contextmanager
def deferred_stops():
    global _pending
    require(_pending is None)

    def stop(*_):
        global _pending
        _pending = True

    _pending = False
    try:
        with contextlib.ExitStack() as stack:
            for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP, signal.SIGQUIT):
                stack.callback(signal.signal, sig, signal.signal(sig, stop))
            yield
        checkpoint()
    finally:
        _pending = None


def call(*args, cwd=None, limit=45, data=b'', trace=None):
    checkpoint()
    with tempfile.TemporaryFile() as src, tempfile.TemporaryFile() as out:
        src.write(data)
        src.seek(0)
        with child(*args, cwd=cwd, stdin=src, stdout=out, trace=trace, cleanup='CLIENT_CLEANUP') as p:
            if trace:
                trace.mark('CLIENT_WAIT')
            deadline = time.monotonic() + limit
            while True:
                checkpoint()
                rows = snapshot()
                members(rows, p.pid)
                if rows[p.pid].zombie:
                    break
                if time.monotonic() >= deadline:
                    raise sp.TimeoutExpired(args[0], limit)
                time.sleep(.5 if limit >= 120 else .1)
        if trace:
            trace.mark('CLIENT_SIGNAL' if p.returncode < 0 else 'CLIENT_EXIT')
        require(p.returncode == 0)
        if trace:
            trace.mark('CLIENT_OUTPUT')
        checkpoint()
        out.seek(0)
        return out.read().decode().strip()
