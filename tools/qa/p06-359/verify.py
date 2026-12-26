"""Read-only checks for the two exact #359 inputs and their Flutter evidence."""

from hashlib import sha256
import json
from pathlib import Path
import re
from subprocess import check_output
import sys

# Each entry is (commit, tree), newest first. No merged or overlaid source.
BASE = ('d35fe074f5cc8155f47e74a9ee367d39a596c825', '20dd877aa78dda21e837ffd57954bf7c3cc54577')
HISTORY = {
    'time': [
        ('ac79da1bd27f95cb6985127f1c902bc71c03362d', '23ade105bea766a44205eba3b1ec85d75e56fc9a'),
        ('ab418fff229111f4bcea81ffcd3a4435b36b65ba', '27b4a15b2d742d4902f2182f630609e267e9a7fc'),
        BASE,
    ],
    'model': [
        ('77133908a7bd324a22d37557ae2dbdc3362d034c', '3ef4f26f873bc22f356a053eb66e7e534cc55d95'),
        ('5d8ffb8df28e172b8191bc8b44a33a7a6579ac16', '8b81924014aee21d224ecfd912f13986cfdfa919'),
        ('4b031dded5806a5937327ebb8533daea1a7dbccc', '261b28dd19600b339efcc2e8e2688f9b5884a4db'),
        BASE,
    ],
}
TARGETS = {
    'time': ('own_device_observation_time_test.dart', 3),
    'model': ('first_use_trace_test.dart', 10),
}
LOCK = 'd961682590b798b2bf8b2aaa5b42dac3c96a359400284b35142929996a566e22'
MANIFEST = '88e34a709989ed55abf5cf8b569eb118168f962b1611e64483a110fbdeee056c'
INVENTORY = '73ffc68f240c0bbc609dbc6abe2814447eaea6c16a2e0dbfd9f31a1242add578'


def require(condition):
    if not condition:
        raise ValueError('inconsistent evidence')


def source(key):
    root = Path('source-' + key).resolve()

    def git(*args):
        return check_output(['git', '--no-replace-objects', *args], cwd=root, text=True).strip()

    chain = HISTORY[key]
    require(git('rev-parse', 'HEAD') == chain[0][0])
    for index, (commit, tree) in enumerate(chain):
        require(git('rev-parse', commit + '^{tree}') == tree)
        if index + 1 < len(chain):
            parents = git('rev-list', '--parents', '-1', commit).split()
            require(parents == [commit, chain[index + 1][0]])
    require(not git('status', '--porcelain', '--untracked-files=all'))
    mobile = root / 'apps/mobile'
    for name, digest in [('pubspec.lock', LOCK), ('pubspec.yaml', MANIFEST)]:
        require(sha256((mobile / name).read_bytes()).hexdigest() == digest)
    print(key, *chain[0], 'clean, exact linear ancestry to', BASE[0])
    return mobile / 'test' / TARGETS[key][0]


def packages(document):
    require(document['root'] == 'craftos_mobile')
    rows = sorted((p['name'], p['version'], p['source']) for p in document['packages'])
    require(len(rows) == 48 and len(set(rows)) == 48)
    require(sha256(json.dumps(rows).encode()).hexdigest() == INVENTORY)


def results(path, count, data):
    # These pinned files only contain top-level test/testWidgets declarations.
    text = path.read_text(encoding='utf-8')
    expected = [(m[1], text.count('\n', 0, m.start()) + 1)
                for m in re.finditer(r"(?m)^  test(?:Widgets)?\(\s*'([^'\n]+)'", text)]
    require(len(expected) == count)
    events = [json.loads(line) for line in data.splitlines() if line.strip()]
    require(events[0]['type'] == 'start' and events[0]['protocolVersion'] == '0.1.1')
    require(events[-1]['type'] == 'done' and events[-1]['success'] is True)
    suite = None
    pending = None
    ids = set()
    passed = []
    loaded = all_suites = False
    for event in events[1:-1]:
        if isinstance(event, list):
            # Flutter's machine transport reports the spawned tester separately.
            require(len(event) == 1 and event[0]['event'] == 'test.startedProcess')
            continue
        kind = event['type']
        if kind == 'suite':
            info = event['suite']
            require(suite is None and info['platform'] == 'vm' and info['path'] == str(path))
            suite = info['id']
            require(type(suite) is int)
        elif kind == 'allSuites':
            require(not all_suites and event['count'] == 1)
            all_suites = True
        elif kind == 'testStart':
            test = event['test']
            require(suite is not None and suite == test['suiteID'] and pending is None)
            require(test['id'] not in ids and test['metadata']['skip'] is False)
            ids.add(test['id'])
            pending = test
        elif kind == 'testDone':
            require(pending is not None and event['testID'] == pending['id'])
            require(event['result'] == 'success' and event['skipped'] is False)
            if not loaded:
                require(event['hidden'] is True and pending['name'] == 'loading ' + str(path))
                loaded = True
            else:
                require(event['hidden'] is False)
                # The widget wrapper points at widget_tester.dart. Its root is our test.
                require(pending.get('root_url', pending['url']) == path.as_uri())
                passed.append((pending['name'], pending.get('root_line', pending['line'])))
            pending = None
        else:
            require(kind == 'group' and event['group']['suiteID'] == suite)
    require(loaded and all_suites and pending is None and passed == expected)


def main():
    mode, *paths = sys.argv[1:]
    require((mode == 'sources' and not paths) or
            (mode in ('sdk', 'inventory', 'tests') and len(paths) == 1))
    if mode == 'sdk':
        info = json.loads((Path(paths[0]) / 'flutter-version.json').read_bytes())
        require((info['frameworkVersion'], info['dartSdkVersion'], info['channel'],
                 info['frameworkRevision']) == ('3.50.3', '3.14.3', 'stable',
                                                '493b58a7f990b9f69491a0116208c713946ece77'))
        print('Flutter 3.50.3 stable / Dart 3.14.3 verified')
        return
    for key, (filename, count) in TARGETS.items():
        target = source(key)
        if mode == 'inventory':
            packages(json.loads((Path(paths[0]) / (key + '.deps.json')).read_bytes()))
            print(key, 'exact 43 hosted + 4 SDK packages and application verified')
        elif mode == 'tests':
            results(target, count, (Path(paths[0]) / (key + '.events')).read_text(encoding='utf-8'))
            print(key, filename, count, 'passed, no skips')


if __name__ == '__main__':
    try:
        main()
    except Exception:
        sys.exit('Missing or inconsistent #359 QA evidence')
