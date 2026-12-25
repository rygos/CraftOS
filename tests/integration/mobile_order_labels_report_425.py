import json
import os
import re
import stat
import sys
from collections import Counter

# Dart package:test JSON reporter protocol: testDone.hidden excludes
# virtual loading/setup tests; skipped is authoritative, and every
# error event (including after a successful testDone) fails the proof.
expected_suites = set(["test/assigned_orders_page_test.dart","test/assigned_orders_test.dart","test/attendance_delivery_attempt_test.dart","test/authorized_queue_test.dart","test/checklist_preview_page_test.dart","test/checklist_preview_test.dart","test/continuity_restart_test.dart","test/design_system_test.dart","test/device_access_test.dart","test/measurement_page_test.dart","test/media_spool_test.dart","test/mobile_material_preview_page_test.dart","test/mobile_material_preview_test.dart","test/offline_queue_test.dart","test/order_package_storage_test.dart","test/order_package_test.dart","test/own_attendance_live_test.dart","test/own_attendance_test.dart","test/personal_session_live_test.dart","test/personal_session_test.dart","test/profile_store_test.dart","test/rectangle_sketch_test.dart","test/synthetic_signature_page_test.dart","test/synthetic_signature_test.dart","test/system_connection_test.dart","test/system_panel_test.dart","test/work_report_preview_page_test.dart","test/work_report_preview_test.dart"])
expected_focus = {"test/assigned_orders_page_test.dart":["empty, bounded next page, distinct same-number visits and exact detail","withdrawn detail is cleared; retry starts a fresh list","account and scope switches cancel and suppress late list/detail replies","background cancels; resume reads fresh; disposal cancels","403, malformed reply, transport failure and timeout allow fresh retry","401 clears details and seals session across retries and resume until new login","a late 401 from an obsolete request cannot invalidate a new session","late 401 after background/resume seals same session and clears newer visible rows","late 401 after deadline invalidates captured session and cancels retry","late transport error after timeout is consumed and typed unauthorized seals old session","external invalidation immediately clears current list and detail","back from a held label read cancels; fresh selection only","background and logout discard held and previously visible names","late label 401 after back invalidates only its captured session","obsolete label 401 cannot clear a replacement personal session","invalid or denied labels never display partial detail or fallback","long labels at 390px and 150 percent text remain accessible","small viewport at large text supports touch-target and semantic guidelines"],"test/assigned_orders_test.dart":["constructs only relative personal-session routes and cursor","exact 25-row page, opaque cursor, distinct assignments to same order","rejects duplicate, excessive, malformed, hidden extra fields and stale cursor","UUID ordering is strictly increasing across page boundary and within page","orderNumber matches the ASCII Projects contract","bounded structural reader rejects duplicate decoded keys and malformed depth","normalizes JSON MIME with optional UTF-8 charset only","401 invalidation permanently seals personal session and signals login owner","detail is bound to the exact listed assignment, revision and number","HTTP failures remain neutral without inspecting server-supplied body","labels v1 retains exact legacy detail and unmodified Unicode names","labels v1 rejects foreign, stale or incomplete exact assignment","both labels require bounded valid Unicode, exact keys and revisions","labels errors are neutral and no alternate detail is accepted","cancellation is observable and idempotent"],"test/personal_session_test.dart":["HTTPS personal login TOTP, server scopes, own-order transport and logout","HTTPS exact labels GET stays within selected company and prior route grammar","reject HTTP, redirects, API token, duplicate response and failed login without fallback","sparse authorized tenant pages retain exclusive cursor, no arbitrary company selection","401 clears captured personal and order scope, no subsequent requests","canceled request and context transition do not return late data, same session can continue","short server expiry invalidates order scope; oversized response cannot become visible","personal login screen refuses cleartext origin","personal page performs real TLS login, scoped choice and local logout","application navigation retains one session; hidden requests cancel and logout warning persists","origin replacement disposes old workspace and requires a fresh login","logout cancels a held order request before server revoke; foreign URI never sent","401 during authorized tenant selection invalidates only its personal session","actual TLS duplicate MIME parameters, final non-JSON header and non-JSON order rejected","untrusted actual self-signed TLS is refused before HTTP login"]}
expected_new = {"test/assigned_orders_page_test.dart":["back from a held label read cancels; fresh selection only","background and logout discard held and previously visible names","late label 401 after back invalidates only its captured session","obsolete label 401 cannot clear a replacement personal session","invalid or denied labels never display partial detail or fallback","long labels at 390px and 150 percent text remain accessible"],"test/assigned_orders_test.dart":["labels v1 retains exact legacy detail and unmodified Unicode names","labels v1 rejects foreign, stale or incomplete exact assignment","both labels require bounded valid Unicode, exact keys and revisions","labels errors are neutral and no alternate detail is accepted"],"test/personal_session_test.dart":["HTTPS exact labels GET stays within selected company and prior route grammar"]}
expected_focused_cases = {(path, name) for path, names in expected_focus.items() for name in names}
expected_skips = {tuple(case) for case in [["test/continuity_restart_test.dart","three-process durable native witness denial; no online recovery"],["test/own_attendance_live_test.dart","actual Kestrel TLS accepts Flutter canonical attendance proof and exact receipts only"],["test/own_attendance_live_test.dart","actual Kestrel TLS sole personal session authorizes, renews and seals on real 401"],["test/personal_session_live_test.dart","actual local Kestrel HTTPS personal access and current assignment"],["test/system_connection_test.dart","reads a running local host when explicitly enabled"]]}
maximum = 16 * 1024 * 1024

# Only diagnostics for the two exact failed synthetic widget cases. Collect
# fixed category codes and source-line numbers; never emit payloads, strings,
# finder values, actual/expected values, paths or stack traces.
diagnostic_cases = {
    ("test/assigned_orders_page_test.dart", "back from a held label read cancels; fresh selection only"): ("held-back", range(475, 504)),
    ("test/assigned_orders_page_test.dart", "background and logout discard held and previously visible names"): ("background-logout", range(505, 553)),
}
source_path = "test/assigned_orders_page_test.dart"
source_pattern = re.compile(
    r"(?:" + re.escape(os.path.join(sys.argv[2], source_path)) +
    r"|(?<![A-Za-z0-9_./-])" + re.escape(source_path) +
    r"):(\d{1,3})(?::\d{1,3})?(?!\d)"
)
diagnostic_categories = (
    ("finder", ("Expected: exactly one matching candidate", "Expected: no matching candidates", "No element", "Bad state: No element")),
    ("assertion", ("Expected:", "TestFailure", "isTrue", "isFalse")),
    ("pending-timer", ("A Timer is still pending", "Pending timers:", "Timers are still pending")),
    ("timeout", ("TimeoutException", "Test timed out")),
    ("framework", ("EXCEPTION CAUGHT BY", "FlutterError", "setState()")),
    ("tap-hit-test", ("would not hit test", "could not find", "hit test")),
)
diagnostics = {}

def observe_diagnostic(case, event):
    if case not in diagnostic_cases:
        return
    _, allowed = diagnostic_cases[case]
    lines, categories = diagnostics.setdefault(case, (set(), set()))
    for field in ("error", "stackTrace", "message"):
        value = event.get(field)
        if not isinstance(value, str) or len(value) > 1024 * 1024:
            continue
        for match in source_pattern.finditer(value):
            number = int(match.group(1))
            if number in allowed:
                lines.add(number)
        for category, markers in diagnostic_categories:
            if any(marker in value for marker in markers):
                categories.add(category)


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
            key = id_value(event["testID"])
            require(key in tests)
            observe_diagnostic(tests[key], event)
            errors += 1
        elif kind == "done":
            require(type(event.get("success")) is bool and index == len(lines) - 1)
            success = event["success"]
            finished = True
        else:
            # No payload is printed or interpreted as a result. Only the
            # two failed synthetic cases collect bounded diagnostic codes.
            require(kind in {"group", "print", "debug"})
            if kind == "print" and type(event.get("testID")) is int:
                case = tests.get(event["testID"])
                if case is not None:
                    observe_diagnostic(case, event)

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
        label = {"test/assigned_orders_test.dart": "domain", "test/assigned_orders_page_test.dart": "widget", "test/personal_session_test.dart": "loopback TLS"}[path]
        for name in names:
            observed = focused_outcomes.get((path, name), [])
            state = observed[0] if len(observed) == 1 else (
                "missing" if not observed else "duplicate")
            print(f"Labels {label}: {name}: {state}")
    print(f"Flutter: {outcomes['passed']} passed, {outcomes['skipped']} skipped, "
          f"{outcomes['failed']} failed, {errors} error events, "
          f"{hidden_bad} hidden failures, {retried_count} retried, "
          f"{len(visible_paths)} suites")
    for case, (label, _) in diagnostic_cases.items():
        if focused_outcomes.get(case) == ["failed"]:
            lines, categories = diagnostics.get(case, (set(), set()))
            safe_lines = ",".join(str(line) for line in sorted(lines)) or "none"
            safe_categories = ",".join(sorted(categories)) or "unknown"
            print(f"Labels diagnostic {label}: source-lines={safe_lines}; categories={safe_categories}")
    stage = "acceptance"
    require(success and errors == hidden_bad == retried_count == 0
            and visible_paths == expected_suites
            and outcomes == Counter({"passed": 224, "skipped": 5})
            and skipped_cases == Counter(expected_skips)
            and set(focused_outcomes) == expected_focused_cases
            and all(value == ["passed"] for value in focused_outcomes.values()))
    print("All 48 exact focused cases passed (37 preserved, 11 new), including the exact real loopback TLS labels case.")
except (OSError, UnicodeError, ValueError, KeyError, TypeError, RecursionError):
    # Stage and counter keys are fixed enums; never print event payloads,
    # unexpected names/paths, exception text or VM service information.
    print(f"Flutter JSON reporter rejected: stage={stage}, events={processed}, "
          f"suites={event_counts['suite']}, testStart={event_counts['testStart']}, "
          f"testDone={event_counts['testDone']}, error={event_counts['error']}, "
          f"done={event_counts['done']}.", file=sys.stderr)
    sys.exit(1)
