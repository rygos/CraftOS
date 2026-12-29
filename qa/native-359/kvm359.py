"""One temporary named user entry, only on the disposable Android runner."""
import contextlib, os, pwd, stat, subprocess
import session

from evidence import require

DEVICE = '/dev/kvm'
BASE = ('user::rw-', 'group::rw-', 'other::---')
GET, SET, SUDO = '/usr/bin/getfacl', '/usr/bin/setfacl', '/usr/bin/sudo'
CLEAN = {'PATH': '/usr/bin:/bin', 'LC_ALL': 'C'}


def runner():
    uid = os.getuid()
    require(uid > 0 and os.getresuid() == (uid, uid, uid))
    require(pwd.getpwuid(uid).pw_name == 'runner' and pwd.getpwnam('runner').pw_uid == uid)
    require(os.environ['RUNNER_ENVIRONMENT'] == 'github-hosted' and
            os.environ['RUNNER_ARCH'] == 'X64' and os.environ['RUNNER_OS'] == 'Linux')
    return uid


def identity(s):
    require(stat.S_ISCHR(s.st_mode) and s.st_rdev == os.makedev(10, 232))
    require(s.st_nlink == 1 and s.st_uid == 0 and s.st_gid > 0)
    require(stat.S_IMODE(s.st_mode) == 0o660)
    return s.st_dev, s.st_ino, s.st_rdev, s.st_uid, s.st_gid, s.st_mode


def check(fd, expected):
    for path in ('/', '/dev'):
        s = os.lstat(path)
        require(stat.S_ISDIR(s.st_mode) and s.st_uid == 0 and not s.st_mode & 0o022)
    require(runner() == expected[0])
    require(identity(os.fstat(fd)) == identity(os.lstat(DEVICE)) == expected[1])


def granted(uid):
    return (BASE[0], f'user:{uid}:rw-', BASE[1], 'mask::rw-', BASE[2])


def observe(fd, expected):
    check(fd, expected)
    raw = subprocess.run([GET, '-cpnE', '--', DEVICE], env=CLEAN, cwd='/', check=True,
                         stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                         stderr=subprocess.DEVNULL, timeout=5).stdout.decode('ascii')
    acl = tuple(raw.removesuffix('\n').splitlines())
    require(acl in (BASE, granted(expected[0])))
    check(fd, expected)
    return acl


def verify(fd, expected, allowed):
    require(observe(fd, expected) == (granted(expected[0]) if allowed else BASE))
    for mode in (os.R_OK, os.W_OK):
        require(os.access(DEVICE, mode) == allowed)
    check(fd, expected)


def preflight():
    for path in (GET, SET, SUDO):
        s = os.lstat(path)
        require(stat.S_ISREG(s.st_mode) and s.st_uid == 0 and not s.st_mode & 0o022)
        require(os.access(path, os.X_OK))
    expected = runner(), identity(os.lstat(DEVICE))
    fd = os.open(DEVICE, os.O_PATH | os.O_NOFOLLOW | os.O_CLOEXEC)
    try:
        verify(fd, expected, False)
        return expected
    finally:
        os.close(fd)


def children():
    # session.child already made this thread's process the Linux subreaper.
    # A newly adopted child would make foreground completion uncertain.
    return {pid for pid, row in session.snapshot().items() if row.parent == os.getpid()}


def change(fd, expected, grant):
    uid = expected[0]
    # Only the root-controlled /dev pathname. No arbitrary ACL, path or shell.
    acl = granted(uid) if grant else BASE
    # Ubuntu sudo(8), Command execution: foreground waits for the command
    # (or execs it). No -b, shell, timeout, kill or competing recovery writer.
    before = children()
    check(fd, expected)
    if grant:
        session.checkpoint()
    proc = subprocess.Popen([SUDO, '-n', '--', SET, '--no-mask', '--set=' + ','.join(acl), '--', DEVICE],
                            env=CLEAN, cwd='/', stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                            stderr=subprocess.DEVNULL, start_new_session=True)
    status = os.waitid(os.P_PID, proc.pid, os.WEXITED | os.WNOWAIT)
    code = proc.wait()
    require(status.si_pid == proc.pid and status.si_code == os.CLD_EXITED)
    require(code == status.si_status and code in (0, 1) and children() == before)
    return code


@contextlib.contextmanager
def lease(expected):
    with contextlib.ExitStack() as stack:
        fd = os.open(DEVICE, os.O_PATH | os.O_NOFOLLOW | os.O_CLOEXEC)
        stack.callback(os.close, fd)
        verify(fd, expected, False)
        session.checkpoint()
        # Do not enter recovery at all if writer completion is unknown.
        result = change(fd, expected, True)
        try:
            if result:
                raise OSError('KVM grant failed')
            verify(fd, expected, True)
            session.checkpoint()
            yield
        finally:
            # Exit 1 can also mean sudo refused execution. Only the exact
            # temporary ACL justifies a write, never infer it from status.
            if observe(fd, expected) != BASE:
                require(change(fd, expected, False) == 0)
            verify(fd, expected, False)
            if not result:
                print('KVM: original device and ACL verified after cleanup', flush=True)
