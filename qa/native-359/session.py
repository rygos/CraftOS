"""Keep the session leader waitable until all verified workers have exited."""
import contextlib, ctypes, os, signal, subprocess as sp, sys, tempfile, time
from typing import NamedTuple

from evidence import require


# Enabled only by the isolated iOS diagnostic. Never record observed values.
diagnose = None


def mark(code):
    if diagnose is not None:
        diagnose(code)


class Row(NamedTuple):
    parent: int
    group: int
    uid: int
    sid: int | None
    zombie: bool


def snapshot(timeout=5):
    # Fixed numeric observer. No process arguments or environment.
    mark('PS_START')
    ps = sp.Popen(['/bin/ps', '-axo', 'pid=,ppid=,pgid=,uid=,stat='],
                  start_new_session=True, stdout=sp.PIPE, stderr=sp.DEVNULL)
    try:
        mark('PS_WAIT')
        data = ps.communicate(timeout=timeout)[0]
    except BaseException:
        ps.kill()
        ps.wait(3)
        raise
    mark('PS_EXIT')
    require(ps.returncode == 0)
    rows = {}
    for line in data.splitlines():
        mark('PS_FIELDS')
        pid, parent, group, uid, state = line.split()
        mark('PS_PID')
        pid = int(pid)
        if pid != ps.pid:
            zombie = state.startswith(b'Z')
            try:
                mark('PS_GETSID')
                sid = os.getsid(pid)
            except ProcessLookupError:
                if not zombie:
                    continue
                sid = None  # Darwin may hide a zombie. Never authorize signals from it.
            mark('PS_PARENT')
            parent = int(parent)
            mark('PS_GROUP')
            group = int(group)
            mark('PS_UID')
            rows[pid] = Row(parent, group, int(uid), sid, zombie)
    mark('PS_SELF')
    require(os.getpid() in rows)
    return rows


def baseline():
    rows = snapshot()
    mark('BASELINE_UID')
    return {pid for pid, row in rows.items() if row.uid == os.getuid()}


def members(rows, leader):
    uid = os.getuid()
    mark('LEADER_PRESENT')
    anchor = rows[leader]
    mark('LEADER_ID')
    require(leader > 1 and leader != os.getpgrp())
    mark('LEADER_PARENT')
    require(anchor.parent == os.getpid())
    mark('LEADER_GROUP')
    require(anchor.group == leader)
    mark('LEADER_UID')
    require(anchor.uid == uid == os.geteuid())
    return checked_family(rows, leader, uid)


def checked_family(rows, leader, uid):
    family = {pid for pid, row in rows.items() if leader in (row.group, row.sid)}
    for pid, row in rows.items():
        if pid in family or row.parent in family or row.parent == leader:
            mark('MEMBER_GROUP')
            require(row.group == leader)
            mark('MEMBER_UID')
            require(row.uid == uid)
            mark('MEMBER_SESSION')
            require(row.sid == leader or (row.zombie and row.sid is None))
    return family


def observe(p, deadline=None):
    # Only the direct, unreaped Popen child. Never poll or retry a command.
    rows = snapshot()
    if sys.platform == 'darwin' and p.pid not in rows:
        mark('LEADER_GAP')
        require(p.returncode is None and p.pid > 1 and p.pid != os.getpgrp())
        checked_family(rows, p.pid, os.getuid())  # No contradictory partial evidence.
        end = time.monotonic() + .5
        if deadline is not None:
            end = min(end, deadline)
        mark('LEADER_RECHECK')
        require(time.monotonic() + .05 < end)
        time.sleep(.05)
        remaining = end - time.monotonic()
        require(p.returncode is None and remaining > 0)
        rows = snapshot(timeout=remaining)
        mark('LEADER_WINDOW')
        require(p.returncode is None and time.monotonic() < end)
    return rows, members(rows, p.pid)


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
        rows, family = observe(p)
        if any(not rows[i].zombie for i in family):
            mark('SIGNAL_SESSION')
            require(rows[p.pid].sid == p.pid)
            mark('SIGNAL_GROUP')
            require(os.getpgid(p.pid) == os.getsid(p.pid) == p.pid)
            mark('SIGNAL_SEND')
            os.killpg(p.pid, sig)
        until = time.monotonic() + seconds
        while True:
            rows, family = observe(p, until)
            if family == {p.pid} and rows[p.pid].zombie:
                mark('LEADER_WAIT')
                p.wait(2)
                remaining = snapshot()
                mark('SESSION_EMPTY')
                require(all(p.pid not in (r.group, r.sid) for r in remaining.values()))
                return
            for pid in family - {p.pid}:
                if rows[pid].zombie and rows[pid].parent == os.getpid():
                    mark('WORKER_WAIT')
                    os.waitpid(pid, os.WNOHANG)
            if time.monotonic() >= until:
                break
            time.sleep(.05)
    mark('CLEANUP_LIMIT')
    raise RuntimeError('session cleanup incomplete')


@contextlib.contextmanager
def child(*args, **options):
    if sys.platform == 'linux':
        # Adopt orphaned grandchildren inside this QA process only.
        require(ctypes.CDLL(None).prctl(36, 1, 0, 0, 0) == 0)  # PR_SET_CHILD_SUBREAPER
    options.setdefault('stdin', sp.DEVNULL)
    options.setdefault('stdout', sp.DEVNULL)
    mark('COMMAND_START')
    p = sp.Popen(args, start_new_session=True, stderr=sp.DEVNULL, **options)
    try:
        yield p
    except Exception as error:
        if diagnose is not None:
            diagnose(None, error)  # Preserve the failing check across finish().
        raise
    finally:
        mark('COMMAND_CLEANUP')
        finish(p)


def call(*args, cwd=None, limit=45, data=b''):
    mark('COMMAND_FILES')
    with tempfile.TemporaryFile() as src, tempfile.TemporaryFile() as out:
        src.write(data)
        src.seek(0)
        with child(*args, cwd=cwd, stdin=src, stdout=out) as p:
            deadline = time.monotonic() + limit
            while True:
                rows, _ = observe(p, deadline)
                mark('COMMAND_STATE')
                if rows[p.pid].zombie:
                    break
                if time.monotonic() >= deadline:
                    mark('COMMAND_LIMIT')
                    raise sp.TimeoutExpired(args[0], limit)
                time.sleep(.5 if limit >= 120 else .1)
        mark('COMMAND_EXIT')
        require(p.returncode == 0)
        mark('COMMAND_OUTPUT')
        out.seek(0)
        return out.read().decode().strip()
