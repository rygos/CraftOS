"""Best-effort observations of the serial Buildah output in the local lab smoke."""

import os
import re
import stat
import time

# Only these Lab.Containerfile instructions can contribute to the report.
# Stage, step, step count, instruction. Never retain an argument or print a log line.
STEPS = {
    b'[1/4] STEP 4/6: RUN': 'web.dependencies',
    b'[1/4] STEP 6/6: RUN': 'web.build',
    b'[2/4] STEP 4/5: COPY': 'code.source',
    b'[2/4] STEP 5/5: RUN': 'backend.publish',
    b'[4/4] STEP 11/14: RUN': 'runtime.assemble',
}
EXECUTION = {
    'web.dependencies': rb'added [0-9]+ packages in [0-9]+(?:ms|s|m)',
    'web.build': rb'> craftos-web@[0-9.]+ build',
    'backend.publish': rb'Determining projects to restore\.\.\.',
}


def private_chunk(run, offset, identity, filename="build.log"):
    if filename not in ("build.log", "router.log") or not re.fullmatch(r'[a-zA-Z0-9]{10}', run):
        raise OSError
    flags = os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK
    directory = os.open('/tmp/craftos-lab.' + run, flags | os.O_DIRECTORY)
    try:
        info = os.fstat(directory)
        if info.st_uid != os.geteuid() or stat.S_IMODE(info.st_mode) != 0o700:
            raise OSError
        entry = os.stat(filename, dir_fd=directory, follow_symlinks=False)
        if not stat.S_ISREG(entry.st_mode):
            raise OSError
        fd = os.open(filename, flags | os.O_NOCTTY, dir_fd=directory)
    finally:
        os.close(directory)
    try:
        info = os.fstat(fd)
        current = (info.st_dev, info.st_ino)
        if (not os.path.samestat(info, entry) or info.st_uid != os.geteuid() or info.st_nlink != 1
                or info.st_mode & 0o077 or identity not in (None, current)
                or not offset <= info.st_size <= min(offset + 262144, 8388608)):
            raise OSError
        return current, os.pread(fd, info.st_size - offset, offset)
    finally:
        os.close(fd)


class BuildObservation:
    def __init__(self):
        self.offset = 0
        self.identity = None
        self.active = None
        self.results = {}
        self.stopped = False

    def poll(self, output):
        if self.stopped:
            return
        runs = re.findall(r'^Build-Fortschritt in einem zweiten Terminal: tail -f /tmp/craftos-lab\.'
                          r'([a-zA-Z0-9]{10})/build\.log$', output, re.MULTILINE)
        if len(runs) != 1:
            return
        try:
            self.identity, chunk = private_chunk(runs[0], self.offset, self.identity)
        except FileNotFoundError:
            return  # The announcement precedes the redirection.
        except OSError:
            self.stopped = True
            return
        # Re-read a trailing partial line at the next poll. All lines from this
        # sample share one timestamp, regardless of how long the writer buffered.
        complete = chunk.rfind(b'\n') + 1
        self.offset += complete
        now = time.monotonic()
        for line in chunk[:complete].split(b'\n')[:-1]:
            self.observe(line.rstrip(b'\r'), now)
            if self.stopped:
                break

    def observe(self, line, now):
        if self.stopped:
            return
        if line.startswith(b'[') and b'] STEP ' in line:
            step = next((name for header, name in STEPS.items() if line.startswith(header + b' ')), None)
            if self.active or step in self.results:
                # A second header before a layer boundary makes attribution ambiguous.
                self.stopped = True
                if step in self.results:
                    del self.results[step]
            elif step:
                self.cache_prefix = None
                self.active = (step, now, 'unmarked')
        elif self.active:
            step, start, signal = self.active
            if re.fullmatch(rb'--> [0-9a-f]{12}', line):
                if signal == 'hit' and line[-12:] != self.cache_prefix:
                    signal = 'unknown'
                self.results[step] = (signal, f'{now - start:.1f}' if now > start else 'unknown')
                self.active = None
            elif re.fullmatch(rb'--> Using cache [0-9a-f]{64}', line):
                self.cache_prefix = line[-64:-52]
                self.active = (step, start, 'hit' if signal == 'unmarked' else 'unknown')
            elif step in EXECUTION and re.fullmatch(EXECUTION[step], line.strip()):
                self.active = (step, start, 'ran' if signal in ('unmarked', 'ran') else 'unknown')

    def report(self, first):
        for step in STEPS.values():
            signal, seconds = self.results.get(step, ('unknown', 'unknown'))
            print(f'lab_build run={1 if first else 2} step={step} cache={signal} observed_s={seconds}', flush=True)
