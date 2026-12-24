"""Approximate outer observations of the pinned, serial Podman routing build.

No Containerfile or build recipe changes. The observer never prints raw log text.
"""
import re
import time

if __package__:
    from .lab_build import private_chunk
else:
    from lab_build import private_chunk

# Buildah numbers FROM as the first command in each stage. The last measurement
# is the final runtime trial, not the whole assembly or OCI export.
STEPS = {
    b'[2/4] STEP 4/10: RUN': 'prepare',
    b'[2/4] STEP 7/10: RUN': 'compile',
    b'[2/4] STEP 10/10: RUN': 'package',
    b'[3/4] STEP 4/6: RUN': 'graph',
    b'[3/4] STEP 6/6: RUN': 'graph.proof',
    b'[4/4] STEP 7/8: RUN': 'assemble.trial',
}
HEADER = re.compile(rb'\[([1-4])/4\] STEP ([1-9][0-9]?)/([1-9][0-9]?): ([A-Z]+) .+')
STAGE_LENGTHS = (1, 10, 6, 8)
LAYER = re.compile(rb'--> [0-9a-f]{12}')
CACHE = re.compile(rb'--> Using cache [0-9a-f]{64}')


class RoutingObservation:
    def __init__(self):
        self.offset = 0
        self.identity = None
        self.active = None
        self.last = (0, 0)
        self.results = {}
        self.stopped = False

    def stop(self):
        # Unclear attribution invalidates the diagnostic, never the build/test.
        self.stopped = True
        self.active = None
        self.results.clear()

    def poll(self, output):
        if self.stopped:
            return
        lab = re.findall(r'^Build-Fortschritt in einem zweiten Terminal: tail -f /tmp/craftos-lab\.'
                         r'([a-zA-Z0-9]{10})/build\.log$', output, re.MULTILINE)
        router = re.findall(r'^OSRM-Fortschritt: tail -f /tmp/craftos-lab\.'
                            r'([a-zA-Z0-9]{10})/router\.log$', output, re.MULTILINE)
        if not router:
            if self.identity is not None or any(line.startswith('OSRM-Fortschritt:') for line in output.splitlines()):
                self.stop()
            return
        if (len(lab) != 1 or router != lab
                or sum(line.startswith('OSRM-Fortschritt:') for line in output.splitlines()) != 1
                or sum(line.startswith('Build-Fortschritt in einem zweiten Terminal:') for line in output.splitlines()) != 1):
            self.stop()
            return
        try:
            self.identity, chunk = private_chunk(router[0], self.offset, self.identity, 'router.log')
        except FileNotFoundError:
            if self.identity is not None:
                self.stop()
            return  # The announcement can precede the redirection.
        except OSError:
            self.stop()
            return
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
            header = HEADER.fullmatch(line)
            if not header:
                self.stop()
                return
            stage, index, length = map(int, header.groups()[:3])
            opcode = header.group(4)
            position = (stage, index)
            if (length != STAGE_LENGTHS[stage - 1] or index > length
                    or position <= self.last or (opcode == b'FROM') != (index == 1)):
                self.stop()
                return
            if self.active:
                previous, previous_index, previous_opcode, previous_length, _, _, cache_prefix = self.active
                # Buildah's FROM opens the stage, but may have no layer line
                # (including the first, FROM-only pinned base stage).
                # No other instruction may overlap a following header.
                next_after_from = ((stage == previous and index == 2) or
                                   (previous_length == 1 and stage == previous + 1 and index == 1))
                if previous_opcode != b'FROM' or previous_index != 1 or cache_prefix is not None or not next_after_from:
                    self.stop()
                    return
            step = next((name for marker, name in STEPS.items() if line.startswith(marker + b' ')), None)
            self.last = position
            # Keep even non-target instructions open until their own layer.
            self.active = (stage, index, opcode, length, step, now, None)
        elif line.startswith(b'--> '):
            if not self.active:
                self.stop()
                return
            stage, index, opcode, length, step, start, cache_prefix = self.active
            if LAYER.fullmatch(line):
                if cache_prefix is not None and line[-12:] != cache_prefix:
                    self.stop()
                    return
                if step:
                    self.results[step] = ('hit' if cache_prefix is not None else 'unmarked',
                                          f'{now - start:.1f}' if now > start else 'unknown')
                self.active = None
            elif CACHE.fullmatch(line) and cache_prefix is None:
                self.active = (stage, index, opcode, length, step, start, line[-64:-52])
            else:
                self.stop()

    def failure_report(self):
        # Active instruction is observational, not proof of the failing command.
        step = self.active[4] if not self.stopped and self.active else None
        if step not in STEPS.values():
            step = 'unknown'
        print(f'routing_build active={step}', flush=True)
        self.report()

    def report(self):
        for step in STEPS.values():
            signal, seconds = self.results.get(step, ('unknown', 'unknown'))
            print(f'routing_build step={step} cache={signal} observed_s={seconds}', flush=True)
