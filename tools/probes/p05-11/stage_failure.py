"""Best-effort phase reported by the failed builder, never a verified cause."""

import os
from pathlib import Path
import re
import stat
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))
from tests.integration.local_lab_smoke import routing_failure_cause, routing_failure_parts


def reported_phase(log):
    # Check uniqueness in the whole private log, not just a potentially cut line
    # at the start of the lab's 64 KiB diagnostic window.
    key = b'CraftOS-Routing-Failure'
    if (log.count(key) != 1 or b'CraftOS-Lab-RoutingCause' in log
            or b'CraftOS-Routing-Stage' in log):
        return None
    match = re.search(rb'(?m)^CraftOS-Routing-Failure: ([a-z.]{1,32})\n', log)
    if match and match.start() >= len(log) - 65536:
        return routing_failure_cause('CraftOS-Lab-RoutingCause: ' + match[1].decode('ascii') + '\n')
    return None


def main(path):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK | os.O_NOCTTY)
    try:
        info = os.fstat(fd)
        if (not stat.S_ISREG(info.st_mode) or info.st_uid != os.geteuid() or info.st_nlink != 1
                or info.st_mode & 0o077 or info.st_size > 8388608):
            return
        log = os.pread(fd, info.st_size, 0)
        if len(log) != info.st_size or os.fstat(fd).st_size != info.st_size:
            return
    finally:
        os.close(fd)
    if cause := reported_phase(log):
        phase, slot = routing_failure_parts(cause)
        suffix = f' reported_slot={slot}' if slot else ''
        print(f'CraftOS-Routing-Stage: reported_phase={phase}{suffix}')


if __name__ == '__main__':
    main(sys.argv[1])
