import json
import os
import stat
import sys
from collections import Counter

# Dart package:test JSON reporter protocol: testDone.hidden excludes
# virtual loading/setup tests; skipped is authoritative, and every
# error event (including after a successful testDone) fails the proof.
expected_suites = {"test/lab_channel_test.dart"}
expected_focus = {"test/lab_channel_test.dart":["run and independent public CA pin are exact and bounded","exact one reserved test origin and fixed status path, no proxy","host unit tests never connect and sealed probe cannot reopen"]}
expected_new = expected_focus
expected_focused_cases = {(path, name) for path, names in expected_focus.items() for name in names}
expected_skips = set()
maximum = 16 * 1024 * 1024

def require(value):
    if not value:
        raise ValueError()

def unique_object(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result)
        result[key] = value
    return result

def invalid_constant(_):
    raise ValueError()

def id_value(value):
    require(type(value) is int and 0 <= value <= 100000)
    return value

stage = "file"
processed = 0
event_counts = Counter()
event_tags = {
    "start": "start", "allSuites": "suite-count", "suite": "suite",
    "testStart": "test-start", "testDone": "test-done", "error": "error",
    "done": "terminal", "group": "group", "print": "print", "debug": "debug",
}
try:
    with os.fdopen(os.open(sys.argv[1], os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK), "rb") as stream:
        before = os.fstat(stream.fileno())
        require(stat.S_ISREG(before.st_mode) and before.st_uid == os.getuid()
                and before.st_nlink == 1 and not (before.st_mode & 0o077)
                and 0 < before.st_size <= maximum)
        raw = stream.read(maximum + 1)
        after = os.fstat(stream.fileno())
        require(len(raw) == before.st_size == after.st_size
                and before.st_dev == after.st_dev and before.st_ino == after.st_ino
                and before.st_mtime_ns == after.st_mtime_ns
                and before.st_ctime_ns == after.st_ctime_ns)
    stage = "lines"
    lines = [line for line in raw.split(b"\n") if line.strip()]
    require(0 < len(lines) <= 10000)
    suites, tests, completed = {}, {}, {}
    errors, success, finished, suite_count = 0, False, False, None
    exact_paths = {path: path for path in expected_suites}
    exact_paths.update({os.path.join(sys.argv[2], path): path for path in expected_suites})

    for index, line in enumerate(lines):
        stage = "event-shape"
        require(len(line) <= 1024 * 1024)
        event = json.loads(line.decode("utf-8", errors="strict"),
                           object_pairs_hook=unique_object, parse_constant=invalid_constant)
        require(isinstance(event, dict) and not finished)
        kind = event.get("type")
        require(isinstance(kind, str) and kind in event_tags)
        stage = event_tags[kind]
        processed += 1
        event_counts[kind] += 1
        if index == 0:
            require(kind == "start")
        if kind == "start":
            require(index == 0 and event.get("protocolVersion") == "0.1.1")
        elif kind == "allSuites":
            require(suite_count is None and type(event.get("count")) is int)
            suite_count = event["count"]
        elif kind == "suite":
            data = event["suite"]
            key = id_value(data["id"])
            path = data["path"]
            require(key not in suites and isinstance(path, str) and path in exact_paths)
            suites[key] = exact_paths[path]
        elif kind == "testStart":
            data = event["test"]
            key = id_value(data["id"])
            suite = id_value(data["suiteID"])
            name = data["name"]
            require(key not in tests and suite in suites and isinstance(name, str)
                    and 0 < len(name) <= 2048)
            tests[key] = (suites[suite], name)
        elif kind == "testDone":
            key = id_value(event["testID"])
            result, hidden, skipped = event["result"], event["hidden"], event["skipped"]
            retried = event.get("retried", False)
            require(key in tests and key not in completed
                    and result in {"success", "failure", "error"}
                    and type(hidden) is bool and type(skipped) is bool and type(retried) is bool)
            completed[key] = (result, hidden, skipped, retried)
        elif kind == "error":
            require(id_value(event["testID"]) in tests)
            errors += 1
        elif kind == "done":
            require(type(event.get("success")) is bool and index == len(lines) - 1)
            success = event["success"]
            finished = True
        else:
            # No payload is printed or interpreted as a result.
            require(kind in {"group", "print", "debug"})

    stage = "completeness"
    require(finished and set(tests) == set(completed)
            and suite_count == len(expected_suites)
            and len(suites) == len(expected_suites)
            and set(suites.values()) == expected_suites)
    stage = "visible-cases"
    outcomes, focused_outcomes, skipped_cases = Counter(), {}, Counter()
    visible_paths, visible_cases = set(), set()
    hidden_bad = retried_count = 0
    for key, (result, hidden, skipped, retried) in completed.items():
        if retried:
            retried_count += 1
        if hidden:
            if result != "success" or skipped or retried:
                hidden_bad += 1
            continue
        case = tests[key]
        require(case not in visible_cases)
        visible_cases.add(case)
        path, _ = case
        visible_paths.add(path)
        outcome = "passed" if result == "success" and not skipped else (
            "skipped" if result == "success" and skipped else "failed")
        outcomes[outcome] += 1
        if outcome == "skipped":
            skipped_cases[case] += 1
        if path in expected_focus:
            focused_outcomes.setdefault(case, []).append(outcome)
    # Public output is limited to fixed source-defined test names and
    # bounded counts; no runner messages, raw paths, XML/JSON or errors.
    for path, names in expected_new.items():
        label = "desktop non-network"
        for name in names:
            observed = focused_outcomes.get((path, name), [])
            state = observed[0] if len(observed) == 1 else (
                "missing" if not observed else "duplicate")
            print(f"QA app {label}: {name}: {state}")
    print(f"Flutter: {outcomes['passed']} passed, {outcomes['skipped']} skipped, "
          f"{outcomes['failed']} failed, {errors} error events, "
          f"{hidden_bad} hidden failures, {retried_count} retried, "
          f"{len(visible_paths)} suites")
    stage = "acceptance"
    require(success and errors == hidden_bad == retried_count == 0
            and visible_paths == expected_suites
            and outcomes == Counter({"passed": 3})
            and skipped_cases == Counter(expected_skips)
            and set(focused_outcomes) == expected_focused_cases
            and all(value == ["passed"] for value in focused_outcomes.values()))
    print("All three exact desktop non-network tests passed. No TLS handshake or Android connection exercised.")
except (OSError, UnicodeError, ValueError, KeyError, TypeError, RecursionError):
    # Stage and counter keys are fixed enums; never print event payloads,
    # unexpected names/paths, exception text or VM service information.
    print(f"Flutter JSON reporter rejected: stage={stage}, events={processed}, "
          f"suites={event_counts['suite']}, testStart={event_counts['testStart']}, "
          f"testDone={event_counts['testDone']}, error={event_counts['error']}, "
          f"done={event_counts['done']}.", file=sys.stderr)
    sys.exit(1)
