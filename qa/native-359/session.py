"""Keep the session leader waitable until all verified workers have exited."""
import contextlib, ctypes, os, signal, subprocess as sp, sys, tempfile, time
from enum import Enum
from typing import NamedTuple

from evidence import require


# Only these fixed categories may leave the observer. Never include a process value.
Fault = Enum('Fault', """
PS_EXIT PS_FIELDS PS_NUMBER PS_SELF PS_SID PS_TIMEOUT
ANCHOR_MISSING ANCHOR_LOOKUP ANCHOR_ID ANCHOR_PARENT ANCHOR_GROUP ANCHOR_UID ANCHOR_SID
MEMBER_GROUP MEMBER_UID MEMBER_SID CHILD_OUTSIDE CHILD_ZOMBIE
CLEAN_ANCHOR_SID CLEAN_LOOKUP CLEAN_GROUP CLEAN_SID CLEAN_RESIDUAL
""")


class ObservationError(ValueError):
    pass


def check(ok, fault):
    if not ok:
        raise ObservationError(fault)


def number(value):
    try:
        return int(value)
    except ValueError:
        raise ObservationError(Fault.PS_NUMBER) from None


class Row(NamedTuple):
    parent: int
    group: int
    uid: int
    sid: int | None
    zombie: bool


def snapshot(leader=None):
    # Fixed numeric observer. No process arguments or environment.
    ps = sp.Popen(['/bin/ps', '-axo', 'pid=,ppid=,pgid=,uid=,stat='],
                  start_new_session=True, stdout=sp.PIPE, stderr=sp.DEVNULL)
    try:
        data = ps.communicate(timeout=5)[0]
    except BaseException as error:
        ps.kill()
        ps.wait(3)
        if isinstance(error, sp.TimeoutExpired):
            raise ObservationError(Fault.PS_TIMEOUT) from None
        raise
    check(ps.returncode == 0, Fault.PS_EXIT)
    rows = {}
    for line in data.splitlines():
        fields = line.split()
        check(len(fields) == 5, Fault.PS_FIELDS)
        raw, parent, group, uid, state = fields
        pid = number(raw)
        if pid != ps.pid:
            zombie = state.startswith(b'Z')
            try:
                sid = os.getsid(pid)
            except ProcessLookupError:
                if not zombie:
                    check(pid != leader, Fault.ANCHOR_LOOKUP)
                    continue
                sid = None  # Darwin may hide a zombie. Never authorize signals from it.
            except OSError:
                raise ObservationError(Fault.PS_SID) from None
            rows[pid] = Row(number(parent), number(group), number(uid), sid, zombie)
    check(os.getpid() in rows, Fault.PS_SELF)
    return rows


def baseline():
    return {pid for pid, row in snapshot().items() if row.uid == os.getuid()}


def members(rows, leader):
    uid = os.getuid()
    check(leader in rows, Fault.ANCHOR_MISSING)
    anchor = rows[leader]
    check(leader > 1 and leader != os.getpgrp(), Fault.ANCHOR_ID)
    check(anchor.parent == os.getpid(), Fault.ANCHOR_PARENT)
    check(anchor.group == leader, Fault.ANCHOR_GROUP)
    check(anchor.uid == uid == os.geteuid(), Fault.ANCHOR_UID)
    family = {pid for pid, row in rows.items() if leader in (row.group, row.sid)}
    for pid, row in rows.items():
        if pid in family or row.parent in family:
            # Direct child of a member, but neither group nor session matches.
            check(pid in family, Fault.CHILD_ZOMBIE if row.zombie else Fault.CHILD_OUTSIDE)
            check(row.group == leader, Fault.MEMBER_GROUP)
            check(row.uid == uid, Fault.MEMBER_UID)
            check(row.sid == leader or (row.zombie and row.sid is None),
                  Fault.ANCHOR_SID if pid == leader else Fault.MEMBER_SID)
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
        rows = snapshot(p.pid)
        family = members(rows, p.pid)
        if any(not rows[i].zombie for i in family):
            check(rows[p.pid].sid == p.pid, Fault.CLEAN_ANCHOR_SID)
            try:
                group, sid = os.getpgid(p.pid), os.getsid(p.pid)
            except ProcessLookupError:
                raise ObservationError(Fault.CLEAN_LOOKUP) from None
            check(group == p.pid, Fault.CLEAN_GROUP)
            check(sid == p.pid, Fault.CLEAN_SID)
            os.killpg(p.pid, sig)
        until = time.monotonic() + seconds
        while True:
            rows = snapshot(p.pid)
            family = members(rows, p.pid)
            if family == {p.pid} and rows[p.pid].zombie:
                p.wait(2)
                check(all(p.pid not in (r.group, r.sid) for r in snapshot().values()), Fault.CLEAN_RESIDUAL)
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
                rows = snapshot(p.pid)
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
