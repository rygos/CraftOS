"""Fixed backend-only QA holder and metadata probe, passed as exact argv.
No external client, CA export, Android, ADB, KVM or general command dispatch.
"""
import hashlib
import os
import re
import signal
import stat
import sys
import threading
import time

sys.path.insert(0, "/opt/mobile-qa")
import tls_channel
import tls_identity
import tls_supervisor

UID = 1654
PARENT = "/home/mobile/qa-private"
TARGET = "0100007F:1543"
MAX_TABLE = 65536


def require(condition):
    if not condition:
        raise ValueError("Invalid isolated backend evidence")


def stamp(info):
    require(stat.S_ISDIR(info.st_mode) and info.st_uid == UID and info.st_gid == UID
            and stat.S_IMODE(info.st_mode) == 0o700)
    return f"{info.st_dev}:{info.st_ino}"


def status():
    require((os.geteuid(), os.getegid()) == (UID, UID))
    with open("/proc/1/status", "rb") as stream:
        lines = stream.read(MAX_TABLE + 1).splitlines()
    for name in (b"CapEff", b"CapPrm", b"CapBnd", b"CapInh", b"CapAmb"):
        values = [line.split()[1:] for line in lines if line.startswith(name + b":")]
        require(len(values) == 1 and len(values[0]) == 1 and re.fullmatch(rb"0+", values[0][0]))
    require([line.split()[1:] for line in lines if line.startswith(b"NoNewPrivs:")] == [[b"1"]])
    require(os.listdir("/sys/class/net") == ["lo"])


def holder_identity(run, digest):
    require(re.fullmatch(r"[a-f0-9]{32}", run) is not None
            and re.fullmatch(r"[a-f0-9]{64}", digest) is not None)
    with open("/proc/1/cmdline", "rb") as stream:
        value = stream.read(MAX_TABLE + 1)
    args = value.split(b"\0")
    require(len(value) <= MAX_TABLE and len(args) == 9
            and args[:4] == [b"/usr/bin/python3", b"-I", b"-B", b"-c"]
            and hashlib.sha256(args[4]).hexdigest() == digest
            and args[5:] == [b"holder", run.encode(), digest.encode(), b""])
    status()


def raw_unix(expected):
    with open("/proc/net/unix", "rb") as stream:
        data = stream.read(MAX_TABLE + 1)
    require(0 < len(data) <= MAX_TABLE)
    lines = data.decode("ascii").splitlines()
    require(bool(lines) and lines[0].split() == ["Num", "RefCount", "Protocol", "Flags", "Type", "St", "Inode", "Path"])
    if expected is None:
        require(len(lines) == 1)
    else:
        require(len(lines) == 2)
        row = lines[1].split()
        # Linux v6.18 unix_seq_show reports __SO_ACCEPTCON (1<<16)
        # only for TCP_LISTEN; a freshly bound, not-yet-listening STREAM
        # remains SS_UNCONNECTED (1) with zero flags. It is never ready.
        require(len(row) == 8 and row[2] == "00000000"
                and row[3] in ("00000000", "00010000") and row[4:6] == ["0001", "01"]
                and re.fullmatch(r"[1-9][0-9]*", row[6]) and row[7] == tls_channel.SOCKET_PATH)
        return row[3] == "00010000", row[6]


def tcp_state(active, allow_timewait):
    v4 = tls_channel.read_table(False)
    v6 = tls_channel.read_table(True)
    require(tls_channel.listeners(v4, 8) == ([TARGET] if active else []))
    require(tls_channel.listeners(v6, 32) == [] and len(v6.splitlines()) == 1)
    tls_channel.empty_udp(tls_channel.read_table(False, udp=True))
    tls_channel.empty_udp(tls_channel.read_table(True, udp=True))
    timewait = 0
    for line in v4.decode("ascii").splitlines()[1:]:
        fields = line.split()
        local, remote, state = fields[1:4]
        if state.upper() == "0A":
            require(active and local.upper() == TARGET and remote.upper() == "00000000:0000")
            continue
        require(allow_timewait and state.upper() == "06")
        local, remote = local.upper(), remote.upper()
        require(local.startswith("0100007F:") and remote.startswith("0100007F:")
                and (local == TARGET) != (remote == TARGET))
        other = remote if local == TARGET else local
        require(int(other[-4:], 16) != 0)
        timewait += 1
        require(timewait <= 8)


def mount_rw():
    with open("/proc/self/mountinfo", "rb") as stream:
        data = stream.read(MAX_TABLE + 1)
    require(0 < len(data) <= MAX_TABLE)
    rows = [line.split() for line in data.splitlines()]
    matching = [row for row in rows if len(row) >= 6 and row[4] == b"/run/craftos-mobile-qa"]
    require(len(matching) == 1 and matching[0][5].split(b",")[0] == b"rw")


def directory_evidence(empty=True):
    with tls_identity._directory(PARENT) as parent:
        with tls_channel.open_directory() as channel:
            parent_stamp, volume_stamp = stamp(os.fstat(parent)), stamp(os.fstat(channel))
            if empty:
                require(os.listdir(parent) == [] and os.listdir(channel) == [])
            mount_rw()
            return parent_stamp, volume_stamp


def marker_name(run):
    return ".gate-" + run


def marker_ok(parent, run):
    name = marker_name(run)
    observed = os.stat(name, dir_fd=parent, follow_symlinks=False)
    require(stat.S_ISREG(observed.st_mode) and observed.st_uid == UID and observed.st_gid == UID
            and stat.S_IMODE(observed.st_mode) == 0o600 and observed.st_nlink == 1 and observed.st_size == 0)
    return (observed.st_dev, observed.st_ino, observed.st_mode, observed.st_uid,
            observed.st_gid, observed.st_nlink, observed.st_size)


def start_marker(run, expected_parent, expected_volume):
    require(directory_evidence() == (expected_parent, expected_volume))
    tcp_state(False, False)
    raw_unix(None)
    with tls_identity._directory(PARENT) as parent:
        require(stamp(os.fstat(parent)) == expected_parent and not os.listdir(parent))
        fd = os.open(marker_name(run), os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                     0o600, dir_fd=parent)
        try:
            inside = os.fstat(fd)
            require(marker_ok(parent, run) == (inside.st_dev, inside.st_ino, inside.st_mode,
                    inside.st_uid, inside.st_gid, inside.st_nlink, inside.st_size))
            # The holder can now legitimately advance to its private run
            # directory. Exact emptiness was checked before publication;
            # only recheck the same parent and gate identity after it.
            require(stamp(os.fstat(parent)) == expected_parent)
        finally:
            os.close(fd)


def holder(run):
    require(os.getpid() == 1)
    stop = threading.Event()
    signal.signal(signal.SIGTERM, lambda *_: stop.set())
    signal.signal(signal.SIGINT, lambda *_: stop.set())
    # The controlled host exec may authorize immediately after PID1 starts.
    # Accept only empty or the exact already-verified one-use gate, not any
    # other file. The host independently observed emptiness before creation.
    parent_id, volume_id = directory_evidence(empty=False)
    with tls_identity._directory(PARENT) as parent:
        require(stamp(os.fstat(parent)) == parent_id)
        entries = os.listdir(parent)
        require(entries in ([], [marker_name(run)]))
        if entries:
            marker_ok(parent, run)
    with tls_channel.open_directory() as channel:
        require(os.listdir(channel) == [])
    tcp_state(False, False)
    raw_unix(None)
    deadline = time.monotonic() + 90
    while True:
        require(not stop.is_set() and time.monotonic() < deadline)
        with tls_identity._directory(PARENT) as parent:
            require(stamp(os.fstat(parent)) == parent_id)
            entries = os.listdir(parent)
            if entries:
                require(entries == [marker_name(run)])
                marker_ok(parent, run)
                break
        stop.wait(.1)
    require(directory_evidence(empty=False) == (parent_id, volume_id))
    with tls_channel.open_directory() as channel:
        require(os.listdir(channel) == [])
    tcp_state(False, False)
    raw_unix(None)
    require(not stop.is_set())
    # Generated pin kept only in this PID1. No public_ca invocation, no
    # certificate/key bytes or digest printed or copied out of the container.
    pin = tls_supervisor.prepare(run)
    count = tls_supervisor.serve(run, pin, stop)
    require(stop.is_set() and count == 0)
    # The existing supervisor has waited for the exact child. Observe no
    # listener or Unix endpoint, only bounded internal loopback TIME_WAIT.
    require(directory_evidence(empty=False) == (parent_id, volume_id))
    with tls_channel.open_directory() as channel:
        require(os.listdir(channel) == [])
    tcp_state(False, True)
    raw_unix(None)
    private_run_state(run, parent_id)
    return 0


def private_run_state(run, expected_parent):
    with tls_identity._directory(PARENT) as parent:
        require(stamp(os.fstat(parent)) == expected_parent)
        require(set(os.listdir(parent)) == {marker_name(run), ".started-" + run, run})
        marker_ok(parent, run)
        start = os.stat(".started-" + run, dir_fd=parent, follow_symlinks=False)
        require(stat.S_ISREG(start.st_mode) and start.st_uid == UID and start.st_gid == UID
                and stat.S_IMODE(start.st_mode) == 0o600 and start.st_nlink == 1 and start.st_size == 0)
        child = os.open(run, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=parent)
        try:
            stamp(os.fstat(child))
            require(set(os.listdir(child)) == set(tls_identity.FILES))
            for name in tls_identity.FILES:
                info = os.stat(name, dir_fd=child, follow_symlinks=False)
                require(stat.S_ISREG(info.st_mode) and info.st_uid == UID and info.st_gid == UID
                        and stat.S_IMODE(info.st_mode) == 0o600 and info.st_nlink == 1
                        and 0 < info.st_size <= tls_identity.MAX_FILE)
        finally:
            os.close(child)


def readiness(run, expected_parent, expected_volume):
    require(directory_evidence(empty=False) == (expected_parent, expected_volume))
    with tls_channel.open_directory() as channel:
        entries = os.listdir(channel)
        if not entries:
            return 10  # bounded not-ready, never a success
        require(entries == [tls_channel.SOCKET_NAME])
        private_run_state(run, expected_parent)
        observed = os.stat(tls_channel.SOCKET_NAME, dir_fd=channel, follow_symlinks=False)
        identity = tls_channel.socket_stamp(observed)
        require(identity[1] > 0)
        tcp_state(True, True)
        listening, kernel_inode = raw_unix(tls_channel.SOCKET_PATH)
        require(tls_channel.socket_stamp(os.stat(tls_channel.SOCKET_NAME, dir_fd=channel,
                                                 follow_symlinks=False)) == identity)
        # Pin both filesystem and socket-table inode across the bounded
        # bind-before-listen observation. No client or connection is made.
        print(f"{identity[0]}:{identity[1]}:{kernel_inode}")
        return 0 if listening else 11


def main():
    require(len(sys.argv) in (4, 6))
    action, run, digest = sys.argv[1:4]
    holder_identity(run, digest)
    if action == "holder" and len(sys.argv) == 4:
        return holder(run)
    require(os.getpid() != 1)
    if action == "inert" and len(sys.argv) == 4:
        parent_id, volume_id = directory_evidence()
        tcp_state(False, False)
        raw_unix(None)
        print(f"{parent_id}|{volume_id}")
        return 0
    require(len(sys.argv) == 6 and all(re.fullmatch(r"[0-9]+:[0-9]+", item) for item in sys.argv[4:]))
    if action == "start":
        start_marker(run, *sys.argv[4:])
        return 0
    if action == "ready":
        return readiness(run, *sys.argv[4:])
    raise ValueError("Invalid isolated backend action")


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        # Private paths, certs, pin, errors and logs never reported.
        sys.exit(1)
