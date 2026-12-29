"""One disposable hosted job. No entry point for a user-selected device."""
import contextlib, hashlib, json, os, platform, re, shutil, signal, socket
import session
from session import baseline, call, child, quiet
import sys, tempfile, time, uuid
from pathlib import Path

from evidence import APP, TEST, RUNNER, dex, instrumentation, manifests, require, xcresult

BASE = '3bd0c81d93b525160459276e86d1baaee0363446'
PRODUCT = 'f236d8004ac73b78b8eaf300048e75929454cf3b'
SDK = '493b58a7f990b9f69491a0116208c713946ece77'
ENGINE = '95122026668d749d712dbdb069255e7385e5029f'
SERIAL = 'emulator-5554'
SIM = 'CraftOS-359-Disposable'
ENV = os.environ


def stage(name):
    if session.diagnose is None:
        print(name, flush=True)


def phase(code):
    if session.diagnose is not None:
        session.diagnose.at(code)


def remember(error):
    if session.diagnose is not None:
        session.diagnose(None, error)


def digest(path, algorithm='sha256'):
    with path.open('rb') as f:
        return hashlib.file_digest(f, algorithm).hexdigest()


def download(url, file):
    phase('DOWNLOAD')
    call('curl', '-q', '-fsSL', '--proto', '=https', '--proto-redir', '=https',
         '--connect-timeout', '20', '--max-time', '300', '-o', file, url, limit=310)


def setup(tmp, linux):
    stage('Setup: pinned Flutter')
    flutter = tmp/'flutter'
    if linux:
        archive = tmp/'flutter.tar.xz'
        download('https://storage.googleapis.com/flutter_infra_release/releases/stable/linux/'
                 'flutter_linux_3.50.3-stable.tar.xz', archive)
        require(digest(archive) == '2e33e549e2dc61593bad95296ca55da2bae072c2d84e9c010d80a982037364ce')
        call('tar', '-xJf', archive, '-C', tmp, limit=200)
        archive.unlink()
    else:
        phase('CLONE')
        call('git', 'clone', '--depth=1', '--single-branch', '--branch', '3.50.3',
             'https://github.com/flutter/flutter.git', flutter, limit=180)
    phase('REVISION')
    revision = call('git', 'rev-parse', 'HEAD', cwd=flutter)
    phase('REVISION_MATCH')
    require(revision == SDK)
    phase('ENGINE')
    require((flutter/'bin/internal/engine.version').read_text().strip() == ENGINE)
    phase('FLUTTER_ENV')
    ENV.update(PATH=f"{flutter}/bin:{ENV['PATH']}", PUB_CACHE=str(tmp/'pub'),
               FLUTTER_SUPPRESS_ANALYTICS='true')
    phase('VERSION')
    raw = call('flutter', '--version', '--machine', limit=360)
    phase('VERSION_JSON')
    version = json.loads(raw)
    phase('FRAMEWORK')
    require(version['frameworkVersion'] == '3.50.3' and version['frameworkRevision'] == SDK)
    phase('DART')
    require(version['dartSdkVersion'].split()[0] == '3.14.3')


def android_sdk(tmp):
    stage('Setup: private Android SDK, existing license only')
    sdk = tmp/'sdk'
    (sdk/'licenses').mkdir(parents=True)
    license_file = Path(ENV['ANDROID_HOME'])/'licenses/android-sdk-license'
    require(license_file.stat().st_size > 0)
    shutil.copyfile(license_file, sdk/'licenses/android-sdk-license')
    lab = Path('infrastructure/mobile-lab')
    for row in (lab/'sdk.lock').read_text().splitlines():
        sha, size, dest, archive, revision = row.split()
        z = tmp/'sdk.zip'
        download('https://dl.google.com/android/repository/' + archive, z)
        require(z.stat().st_size == int(size) and digest(z, 'sha1') == sha)
        unpack = tmp/'unpack'
        call('unzip', '-q', z, '-d', unpack, limit=180)
        folder, = unpack.iterdir()
        props = (folder/'source.properties').read_text()
        require(re.findall(r'^Pkg.Revision[ \t]*=[ \t]*(\S+)', props, re.M) == [revision])
        (sdk/dest).parent.mkdir(parents=True, exist_ok=True)
        folder.rename(sdk/dest)
        unpack.rmdir()
        z.unlink()
    call(sys.executable, '-B', lab/'sdk_metadata.py', sdk, lab/'sdk.lock', lab/'sdk-metadata.json')
    avd = tmp/'home/.android/avd'
    avd.mkdir(parents=True)
    ENV.update(HOME=str(tmp/'home'), ANDROID_HOME=str(sdk), ANDROID_SDK_ROOT=str(sdk),
               ANDROID_USER_HOME=str(avd.parent), ANDROID_AVD_HOME=str(avd),
               ANDROID_EMULATOR_HOME=str(avd.parent), GRADLE_USER_HOME=str(tmp/'gradle'),
               PATH=f"{sdk}/cmdline-tools/24.0/bin:{sdk}/platform-tools:{sdk}/emulator:{ENV['PATH']}")
    (tmp/'gradle').mkdir()
    (tmp/'gradle/gradle.properties').write_text('android.builder.sdkDownload=false\norg.gradle.daemon=false\n'
                                              'kotlin.compiler.execution.strategy=in-process\n')
    if not Path('/usr/lib/x86_64-linux-gnu/libpulse.so.0').exists():
        stage('Setup: Ubuntu audio libraries in scratch')
        call('apt-get', 'download', 'libpulse0', 'libasyncns0', 'libwrap0', cwd=tmp, limit=90)
        for deb in tmp.glob('*.deb'):
            call('dpkg-deb', '-x', deb, tmp/'libs')
        lib = tmp/'libs/usr/lib/x86_64-linux-gnu'
        ENV['LD_LIBRARY_PATH'] = f'{lib}:{lib}/pulseaudio'
    return avd


def source(tmp, ref):
    phase('SOURCE')
    dst = tmp/ref
    dst.mkdir()
    archive = tmp/(ref+'.tar')
    phase('ARCHIVE')
    call('git', 'archive', '-o', archive, ref, 'apps/mobile')
    phase('EXTRACT')
    call('tar', '-xf', archive, '-C', dst)
    mobile = dst/'apps/mobile'
    phase('LOCK')
    lock = digest(mobile/'pubspec.lock')
    phase('PUB')
    call('flutter', 'pub', 'get', '--enforce-lockfile', cwd=mobile, limit=180)
    phase('LOCK_MATCH')
    require(digest(mobile/'pubspec.lock') == lock)
    return mobile


def apk(tmp, ref):
    stage('Build: ' + ref)
    mobile = source(tmp, ref)
    wrapper = mobile/'android/gradle/wrapper'
    pin = digest(wrapper/'gradle-wrapper.properties')
    require(not (mobile/'android/gradlew').exists())
    call('flutter', 'build', 'apk', '--debug', '--no-pub', cwd=mobile, limit=1000)
    require(digest(wrapper/'gradle-wrapper.properties') == pin)
    for file in ['gradlew', 'gradle/wrapper/gradle-wrapper.jar']:
        require(digest(mobile/'android'/file) ==
                digest(tmp/'flutter/bin/cache/artifacts/gradle_wrapper'/file))
    return mobile/'build/app/outputs/flutter-apk/app-debug.apk'


def descriptors(p):
    require(os.getpgid(p.pid) == os.getsid(p.pid) == p.pid)
    result = set()
    for fd in Path(f'/proc/{p.pid}/fd').iterdir():
        with contextlib.suppress(FileNotFoundError):
            result.add(os.readlink(fd))
    return result


def listeners(port):
    for table, loopback in [('tcp', '0100007F'), ('tcp6', '00000000000000000000000001000000')]:
        for row in Path('/proc/net', table).read_text().splitlines()[1:]:
            fields = row.split()
            address, number = fields[1].split(':')
            if fields[3] == '0A' and int(number, 16) == port:
                require(address == loopback and int(fields[9]) > 0)
                yield 'socket:[' + fields[9] + ']'


def listens(fds, port):
    sockets = set(listeners(port))
    return bool(sockets) and sockets <= fds


def free_ports():
    for port in (5037, 5554, 5555):
        require(not list(listeners(port)))
        with socket.socket() as sock:
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            sock.bind(('127.0.0.1', port))


def android(tmp):
    free_ports()
    try:
        android_probe(tmp)
    finally:
        free_ports()


def android_probe(tmp):
    avd = android_sdk(tmp)
    name = 'craftos359_' + uuid.uuid4().hex
    folder = avd/(name+'.avd')
    call('avdmanager', 'create', 'avd', '-n', name, '-k', 'system-images;android-34;default;x86_64',
         '-d', 'pixel', '-p', folder, data=b'no\n', limit=120)
    require((folder/'config.ini').is_file() and ('path='+str(folder)) in (avd/(name+'.ini')).read_text().splitlines())
    require(call('emulator', '-list-avds') == name)
    require('KVM' in call('emulator', '-accel-check'))
    stage('Setup: exclusive ADB and KVM')
    free_ports()
    with child('adb', '-L', 'tcp:127.0.0.1:5037', 'nodaemon', 'server') as server:
        for _ in range(50):
            if listens(descriptors(server), 5037):
                break
            time.sleep(.2)

        def adb(*args, limit=30):
            require(listens(descriptors(server), 5037))
            return call('adb', '-H', '127.0.0.1', '-P', '5037', '-s', SERIAL, *args, limit=limit)

        require(adb('devices') == 'List of devices attached')
        old = apk(tmp, BASE)
        app = apk(tmp, PRODUCT)
        stage('Build: Android instrumentation')
        call('./gradlew', '--no-daemon', ':app:assembleDebugAndroidTest',
             cwd=tmp/PRODUCT/'apps/mobile/android', limit=540)
        test = tmp/PRODUCT/'apps/mobile/build/app/outputs/apk/androidTest/debug/app-debug-androidTest.apk'
        stage('Evidence: APK packages, permissions, instrumentation and DEX')
        analyzer = tmp/'sdk/cmdline-tools/24.0/bin/apkanalyzer'
        manifests(*(call(analyzer, 'manifest', 'print', f) for f in (old, app, test)))
        for apk_file, expected in [(app, False), (test, True)]:
            dex(call(analyzer, 'dex', 'packages', '--defined-only', apk_file, limit=120), expected)
        require(adb('devices') == 'List of devices attached')
        with child('emulator', '-avd', name, '-port', '5554', '-no-audio', '-no-window', '-no-metrics',
                   '-no-snapshot', '-no-boot-anim', '-accel', 'on', '-gpu', 'swiftshader',
                   '-cores', '2', '-memory', '2048', '-camera-back', 'none', '-camera-front', 'none') as emu:
            stage('Setup: fresh API 34 AVD')
            adb('wait-for-device', limit=240)

            def owned():
                fds = descriptors(emu)
                require(listens(fds, 5554) and listens(fds, 5555))
                require('/dev/kvm' in fds or any('kvm-vm' in fd for fd in fds))
                require(adb('devices').splitlines() == ['List of devices attached', SERIAL+'\tdevice'])
                require(adb('emu', 'avd', 'name').splitlines() == [name, 'OK'])

            owned()
            for _ in range(120):
                if adb('shell', 'getprop', 'sys.boot_completed') == '1':
                    break
                time.sleep(2)
            for key, value in [('sys.boot_completed', '1'), ('ro.build.version.sdk', '34'),
                               ('ro.product.cpu.abi', 'x86_64'), ('ro.kernel.qemu', '1')]:
                require(adb('shell', 'getprop', key) == value)
            stage('Setup: verify fresh app set and install')
            for file, expected in [(app, []), (test, [APP]), (None, [APP, TEST])]:
                owned()
                packages = adb('shell', 'pm', 'list', 'packages', APP).splitlines()
                require(sorted(packages) == ['package:'+q for q in expected])
                if file:
                    require(adb('install', '-t', file, limit=120).splitlines()[-1] == 'Success')
            stage('Test: Android ProfileFiles359')
            owned()
            instrumentation(adb('shell', 'am', 'instrument', '-w', '-e', 'disposable', '359',
                                TEST+'/'+RUNNER, limit=120))
            owned()


def ios(tmp):
    phase('PRECACHE')
    call('flutter', 'precache', '--ios', limit=420)
    mobile = source(tmp, PRODUCT)
    stage('Build: simulator ' + PRODUCT)
    phase('BUILD')
    call('flutter', 'build', 'ios', '--simulator', '--debug', '--no-codesign', '--no-pub',
         cwd=mobile, limit=600)
    runtime = 'com.apple.CoreSimulator.SimRuntime.iOS-18-5'
    model = 'com.apple.CoreSimulator.SimDeviceType.iPhone-16-Pro'

    def sim(*args, limit=45):
        return call('xcrun', 'simctl', *args, limit=limit)

    def devices():
        inventory = {}
        seen = set()
        raw = sim('list', 'devices', '-j')
        session.mark('INVENTORY')
        for r, group in json.loads(raw)['devices'].items():
            for d in group:
                uid = uuid.UUID(d['udid'])
                require(uid not in seen)
                seen.add(uid)
                inventory[d['udid']] = (r, d)
        return inventory

    phase('PORT')
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 5180))
    stage('Setup: create exclusive simulator')
    phase('INVENTORY_BEFORE')
    before = devices()
    require(all(d['name'] != SIM for _, d in before.values()))
    device = None
    workers = None

    def owned(uid):
        inventory = devices()
        session.mark('IDENTITY')
        r, d = inventory[uid]
        require(r == runtime and d['name'] == SIM and d['deviceTypeIdentifier'] == model)
        return d['state']

    try:
        phase('CREATE')
        created = sim('create', SIM, model, runtime)
        phase('NEW_UUID')
        require(str(uuid.UUID(created)).upper() == created and created not in before)
        phase('DELTA')
        require(set(devices()) == set(before) | {created})
        phase('NEW_OWNER')
        require(owned(created) == 'Shutdown')
        device = created
        phase('BOOT')
        sim('bootstatus', device, '-b', limit=600)
        phase('BOOT_OWNER')
        require(owned(device) == 'Booted')
        phase('APPS')
        listing = sim('listapps', device).encode()
        phase('PLIST')
        raw = call('plutil', '-convert', 'json', '-o', '-', '-', data=listing)
        phase('APPS_JSON')
        apps = json.loads(raw)
        phase('FRESH')
        require(not any(n.startswith('de.craftos.') for n in apps))
        result = tmp/'359.xcresult'
        stage('Test: ProfileFiles359.noCreationOrRepair with real simulator attributes')
        phase('TEST_OWNER')
        require(owned(device) == 'Booted')
        phase('WORKERS')
        workers = baseline()
        phase('XCTEST')
        call('xcodebuild', 'test', '-workspace', 'Runner.xcworkspace', '-scheme', 'Runner',
             '-configuration', 'Debug', '-destination', 'platform=iOS Simulator,id='+device,
             '-only-testing:RunnerTests/ProfileFiles359', '-parallel-testing-enabled', 'NO',
             '-derivedDataPath', tmp/'DerivedData', '-resultBundlePath', result, 'CODE_SIGNING_ALLOWED=NO', cwd=mobile/'ios', limit=840)
        stage('Evidence: xcresult identity, execution and counts')
        phase('RESULT_OWNER')
        require(owned(device) == 'Booted')
        results = []
        for kind, command, parse in (('summary', 'SUMMARY', 'SUMMARY_JSON'), ('tests', 'TESTS', 'TESTS_JSON')):
            phase(command)
            raw = call('xcrun', 'xcresulttool', 'get', 'test-results', kind, '--path', result)
            phase(parse)
            results.append(json.loads(raw))
        phase('RESULT_CHECK')
        xcresult(*results, device)
    except Exception as error:
        remember(error)
        raise
    finally:
        if device is None:
            phase('UNCONFIRMED')
            # Lost stdout or an unverified identity cannot authorize deletion.
            require(set(devices()) == set(before))
            raise RuntimeError('simulator creation unconfirmed')
        # Keep failures chained. Worker uncertainty fails QA but cannot skip teardown.
        try:
            if workers is not None:
                phase('WORKERS_BEFORE')
                quiet(workers)
        except Exception as error:
            remember(error)
            raise
        finally:
            try:
                phase('STOP_OWNER')
                if owned(device) != 'Shutdown':
                    phase('SHUTDOWN')
                    sim('shutdown', device)
                phase('DELETE_OWNER')
                require(owned(device) == 'Shutdown')
                phase('DELETE')
                sim('delete', device)
            except Exception as error:
                remember(error)
                raise
            finally:
                if workers is not None:
                    phase('WORKERS_AFTER')
                    quiet(workers)
                phase('INVENTORY_AFTER')
                require(set(devices()) == set(before))


def check_event(event):
    require(event['created'] is True and event['forced'] is False and event['deleted'] is False)
    require(event['repository']['private'] is False and event['after'] == ENV['GITHUB_SHA'])
    require(event['before'] == '0'*40 and event['repository']['visibility'] == 'public')
    require(event['repository']['full_name'] == 'rygos/CraftOS' and event['ref'] == ENV['GITHUB_REF'])
    require(re.fullmatch('[0-9a-f]{40}', event['after']) and event['after'] != event['before'])


def main():
    original = baseline()
    linux = platform.system() == 'Linux'
    require(platform.machine() == 'x86_64' and platform.system() in ('Linux', 'Darwin'))
    require(sys.flags.optimize == 0 and sys.version_info >= (3, 11))
    require(ENV['GITHUB_ACTIONS'] == 'true' and ENV['RUNNER_ENVIRONMENT'] == 'github-hosted')
    require(ENV['GITHUB_REPOSITORY'] == 'rygos/CraftOS' and ENV['GITHUB_EVENT_NAME'] == 'push')
    require(ENV['GITHUB_WORKFLOW_REF'] == 'rygos/CraftOS/.github/workflows/native-profile-359-f236d80.yml@' + ENV['GITHUB_REF'])
    require(ENV['GITHUB_REF'] == 'refs/heads/test/native-profile-359-f236d80-once')
    check_event(json.loads(Path(ENV['GITHUB_EVENT_PATH']).read_text()))
    require(ENV['GITHUB_RUN_ATTEMPT'] == ENV['GITHUB_RUN_NUMBER'] == '1')
    require(call('git', 'rev-parse', 'HEAD') == ENV['GITHUB_SHA'])
    require(not any(ENV.get(k) for k in ('ADB_SERVER_SOCKET', 'ANDROID_SERIAL', 'ANDROID_ADB_SERVER_PORT',
                                        'ANDROID_ADB_SERVER_ADDRESS', 'ADB_VENDOR_KEYS', 'FLUTTER_STORAGE_BASE_URL', 'PUB_HOSTED_URL')))
    if linux:
        require(ENV['RUNNER_OS'] == 'Linux' and platform.freedesktop_os_release()['VERSION_ID'] == '24.04')
        stage('Preflight: existing KVM access required')
        require(Path('/dev/kvm').is_char_device() and os.access('/dev/kvm', os.R_OK | os.W_OK))
    else:
        require(ENV['RUNNER_OS'] == 'macOS' and platform.mac_ver()[0].startswith('15.'))
        stage('Preflight: Xcode 16.4 and iOS 18.5')
        ENV['DEVELOPER_DIR'] = '/Applications/Xcode_16.4.app/Contents/Developer'
        require(Path(ENV['DEVELOPER_DIR']).is_dir())
        require(call('xcodebuild', '-version').splitlines() == ['Xcode 16.4', 'Build version 16F6'])
        require(call('xcrun', '--sdk', 'iphonesimulator', '--show-sdk-version') == '18.5')
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='native359-', dir=ENV['RUNNER_TEMP']) as scratch:
        tmp = Path(scratch)
        setup(tmp, linux)
        (android if linux else ios)(tmp)
    require(not tmp.exists())
    quiet(original)
    stage('PASS: native fixture, teardown and scratch verified')


if __name__ == '__main__':
    def stop(*_):
        raise InterruptedError()
    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    try:
        main()
    except Exception:
        sys.exit('FAIL: incomplete stage or cleanup; no acceptance')
