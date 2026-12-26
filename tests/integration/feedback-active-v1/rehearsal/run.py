"""Isolated QA only. No target, release, database or caller-supplied archive arguments."""
import os
from pathlib import Path
import re
import signal
import sys
import tempfile
import traceback

sys.path.insert(0, str(Path(__file__).resolve().parent))
from prepare import PINS, QA, ROOT, prepare, require, run


def pinned(revision):
    require(re.fullmatch('[0-9a-f]{40}', revision) and
            run(ROOT, 'git', 'rev-parse', 'HEAD').decode().strip() == revision)
    require(not run(ROOT, 'git', 'status', '--porcelain', '--untracked-files=all'))
    changes = run(ROOT, 'git', 'diff', '--name-only', PINS['active'][0], revision).decode().splitlines()
    require(changes and all(path.startswith(str(QA.relative_to(ROOT)) + '/') for path in changes))


def interrupted(*_):
    raise RuntimeError("Interrupted isolated rehearsal")


def main():
    require(sys.flags.isolated and sys.dont_write_bytecode and sys.platform == 'linux' and os.getuid() != 0)
    full = len(sys.argv) == 3 and sys.argv[1] == '--full'
    require(full or sys.argv[1:] == ['--build-only'])
    os.umask(0o077)
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGINT, interrupted)
    allowed = ('PATH', 'HOME', 'USER', 'LOGNAME', 'LANG', 'LC_ALL', 'XDG_RUNTIME_DIR', 'TMPDIR',
               'DOTNET_ROOT', 'DOTNET_CLI_HOME', 'NUGET_PACKAGES', 'NUGET_HTTP_CACHE_PATH')
    env = {key: os.environ[key] for key in allowed if key in os.environ}
    # Keep the package feed's trust and network configuration exclusively
    # for locked restore and the transitive vulnerability report.
    feed = {key: os.environ[key] for key in ('HTTPS_PROXY', 'https_proxy', 'HTTP_PROXY', 'http_proxy',
                                           'NO_PROXY', 'no_proxy', 'SSL_CERT_FILE') if key in os.environ}
    os.environ.clear()
    os.environ.update(env, GIT_NO_REPLACE_OBJECTS='1', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1')
    if full:
        pinned(sys.argv[2])
    with tempfile.TemporaryDirectory(prefix='craftos-feedback-rehearsal-') as path:
        work = Path(path)
        require(work.absolute() == work.resolve() and not work.is_relative_to(ROOT))
        # Never discover a surrounding repository while assembling the private reader.
        os.environ.update(TMPDIR=path, GIT_CEILING_DIRECTORIES=path)
        # A reused build node can recreate NuGet locks under a deleted
        # scratch path on a subsequent invocation. Keep build nodes local.
        os.environ.update(MSBUILDDISABLENODEREUSE='1', DOTNET_CLI_USE_MSBUILD_SERVER='0')
        apps = prepare(work, feed)
        feed.clear()
        del os.environ['MSBUILDDISABLENODEREUSE'], os.environ['DOTNET_CLI_USE_MSBUILD_SERVER']
        sys.path.insert(0, str(work / 'reader/tools'))
        from scenarios import rehearse
        from recovery.source import application_id, capture_profile
        from recovery.feedback_active import ACTIVE_PROFILE, ACTIVE_MIGRATIONS
        require(len(set(map(application_id, apps.values()))) == 4)
        require(capture_profile(apps['active']) == (ACTIVE_PROFILE, ACTIVE_MIGRATIONS))
        if full:
            pinned(sys.argv[2])
            rehearse(work, apps)
            pinned(sys.argv[2])
    require(not os.path.lexists(work))
    print('PASS full rootless rehearsal and cleanup' if full else 'PASS build only, no snapshot or restore')


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        # Static source locations only. Avoid command arguments, messages,
        # stack values, private paths and driver or subprocess output.
        frames = [f'{Path(frame.filename).name}@{frame.lineno}' for frame in traceback.extract_tb(error.__traceback__)
                  if Path(frame.filename).parent == QA]
        print('FAIL isolated rehearsal', *frames, file=sys.stderr)
        sys.exit(1)
