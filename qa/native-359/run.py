"""One disposable hosted job. No entry point for a user-selected device."""
import contextlib, hashlib, json, os, platform, re, shutil, signal, socket
from session import baseline, call, child, quiet, deferred_stops, checkpoint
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
    print(name, flush=True)


def digest(path, algorithm='sha256'):
    with path.open('rb') as f:
        return hashlib.file_digest(f, algorithm).hexdigest()


def download(url, file):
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
        call('git', 'clone', '--depth=1', '--single-branch', '--branch', '3.50.3',
             'https://github.com/flutter/flutter.git', flutter, limit=180)
    require(call('git', 'rev-parse', 'HEAD', cwd=flutter) == SDK)
    require((flutter/'bin/internal/engine.version').read_text().strip() == ENGINE)
    ENV.update(PATH=f"{flutter}/bin:{ENV['PATH']}", PUB_CACHE=str(tmp/'pub'),
               FLUTTER_SUPPRESS_ANALYTICS='true')
    version = json.loads(call('flutter', '--version', '--machine', limit=360))
    require(version['frameworkVersion'] == '3.50.3' and version['frameworkRevision'] == SDK)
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


def source(tmp, ref, step=lambda _: None):
    step('DIR')
    dst = tmp/ref
    dst.mkdir()
    archive = tmp/(ref+'.tar')
    call('git', 'archive', '-o', archive, ref, 'apps/mobile', trace=step('ARCHIVE'))
    call('tar', '-xf', archive, '-C', dst, trace=step('EXTRACT'))
    mobile = dst/'apps/mobile'
    step('LOCK_READ')
    lock = digest(mobile/'pubspec.lock')
    call('flutter', 'pub', 'get', '--enforce-lockfile', cwd=mobile, limit=180, trace=step('PUB'))
    step('LOCK_MATCH')
    require(digest(mobile/'pubspec.lock') == lock)
    return mobile


def apk(tmp, ref, trace):
    from adb359 import BuildSteps
    step = BuildSteps(trace, {BASE: 'BASE_', PRODUCT: 'PRODUCT_'}[ref]).step
    stage('Build: ' + ref)
    mobile = source(tmp, ref, step)
    wrapper = mobile/'android/gradle/wrapper'
    step('PIN_READ')
    pin = digest(wrapper/'gradle-wrapper.properties')
    step('WRAPPER_ABSENT')
    require(not (mobile/'android/gradlew').exists())
    call('flutter', 'build', 'apk', '--debug', '--no-pub', cwd=mobile, limit=1000, trace=step('APK'))
    step('PIN_MATCH')
    require(digest(wrapper/'gradle-wrapper.properties') == pin)
    for file in ['gradlew', 'gradle/wrapper/gradle-wrapper.jar']:
        label = 'SCRIPT' if file == 'gradlew' else 'JAR'
        step(label)
        generated = digest(mobile/'android'/file)
        step(label+'_CACHE')
        cached = digest(tmp/'flutter/bin/cache/artifacts/gradle_wrapper'/file)
        step(label+'_MATCH')
        require(generated == cached)
    step('APK_FILE')
    result = mobile/'build/app/outputs/flutter-apk/app-debug.apk'
    require(result.is_file() and result.stat().st_size > 0 and trace.first is None)
    return result


def descriptors(p, trace=None):
    if trace:
        trace.running(p)
        trace.mark('PGID')
    require(os.getpgid(p.pid) == p.pid)
    if trace:
        trace.mark('SID')
    require(os.getsid(p.pid) == p.pid)
    if trace:
        trace.mark('FD')
    result = set()
    for fd in Path(f'/proc/{p.pid}/fd').iterdir():
        with contextlib.suppress(FileNotFoundError):
            result.add(os.readlink(fd))
    return result


def listeners(port, trace=None):
    for table, loopback in [('tcp', '0100007F'), ('tcp6', '00000000000000000000000001000000')]:
        for row in Path('/proc/net', table).read_text().splitlines()[1:]:
            fields = row.split()
            address, number = fields[1].split(':')
            if fields[3] == '0A' and int(number, 16) == port:
                if trace:
                    trace.mark('LOOPBACK')
                require(address == loopback)
                if trace:
                    trace.mark('INODE')
                require(int(fields[9]) > 0)
                yield 'socket:[' + fields[9] + ']'


def listens(fds, port, trace=None):
    if trace:
        trace.mark('LISTENERS')
    sockets = set(listeners(port, trace))
    if trace:
        trace.mark('NO_LISTENER' if not sockets else 'OWNED' if sockets <= fds else 'UNOWNED')
    return bool(sockets) and sockets <= fds


def free_ports(trace):
    for port, role in ((5037, 'ADB'), (5554, 'CONSOLE'), (5555, 'TRANSPORT')):
        trace.mark('FREE_'+role)
        require(not list(listeners(port)))
        trace.mark('BIND_'+role)
        with socket.socket() as sock:
            sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            sock.bind(('127.0.0.1', port))


@deferred_stops()
def android(tmp, expected):
    from adb359 import Trace
    trace = Trace()
    trace.mark('PORTS_BEFORE')
    try:
        free_ports(trace)
    except Exception as error:
        trace.failure(error)
        raise
    trace.mark('ENTRY')
    try:
        android_probe(tmp, expected, trace)
    except Exception as error:
        trace.failure(error)
        raise
    finally:
        trace.mark('PORTS_AFTER')
        try:
            free_ports(trace)
            trace.mark('PORTS_CLEAN')
        except Exception as error:
            trace.failure(error)
            raise
    require(trace.first is None)


@contextlib.contextmanager
def accelerated(expected):
    import kvm359
    with kvm359.lease(expected):
        require('KVM' in call('emulator', '-accel-check'))
        yield


def await_adb(server, trace):
    for _ in range(50):
        checkpoint()
        if listens(descriptors(server, trace), 5037, trace):
            return
        time.sleep(.2)
    # Retain the original mandatory final check in adb() even at the boundary.
    trace.mark('WINDOW_END')


def adb_preflight(tmp, trace):
    trace.mark('ADB_PATH')
    binary = tmp/'sdk/platform-tools/adb'
    require(shutil.which('adb') == str(binary) and binary.is_file() and not binary.is_symlink())
    trace.mark('ADB_ABI')
    with binary.open('rb') as f:
        elf = f.read(20)
    require(elf[:7] == b'\x7fELF\x02\x01\x01' and elf[18:20] == b'\x3e\x00')
    trace.mark('ADB_HELP')
    lines = call(binary, 'help', limit=15).splitlines()
    trace.mark('ADB_VERSION')
    require(len(lines) >= 2 and re.fullmatch(r'Android Debug Bridge version 1\.0\.[0-9]+', lines[0])
            and re.fullmatch(r'Version 37\.0\.3(?:-[0-9]+)?', lines[1]))
    trace.mark('ADB_CLI')
    options = [line.split() for line in lines if line.split()[:1] == ['-L']]
    require(len(options) == 1 and options[0][:2] == ['-L', 'SOCKET']
            and options[0][-1] == '[default=tcp:localhost:5037]' and trace.first is None)


def android_probe(tmp, expected, trace):
    avd = android_sdk(tmp)
    name = 'craftos359_' + uuid.uuid4().hex
    folder = avd/(name+'.avd')
    call('avdmanager', 'create', 'avd', '-n', name, '-k', 'system-images;android-34;default;x86_64',
         '-d', 'pixel', '-p', folder, data=b'no\n', limit=120)
    require((folder/'config.ini').is_file() and ('path='+str(folder)) in (avd/(name+'.ini')).read_text().splitlines())
    require(call('emulator', '-list-avds') == name)
    stage('Setup: exclusive ADB and KVM')
    adb_preflight(tmp, trace)
    trace.mark('PORTS_START')
    free_ports(trace)
    trace.mark('SERVER_START')
    # AOSP socket_spec.cpp recognizes literal localhost for the IPv4 loopback listener.
    with child('adb', '-L', 'tcp:localhost:5037', 'nodaemon', 'server',
               trace=trace, cleanup='SERVER_CLEANUP') as server:
        await_adb(server, trace)

        def adb(*args, limit=30, observe=None):
            require(listens(descriptors(server, observe), 5037, observe))
            if observe:
                observe.mark('CLIENT_START')
            return call('adb', '-H', '127.0.0.1', '-P', '5037', '-s', SERIAL, *args, limit=limit, trace=observe)

        trace.mark('RECHECK')
        trace.empty(adb('devices', observe=trace))
        trace.mark('POST_HANDSHAKE')
        require(trace.first is None)
        from adb359 import BuildSteps
        old = apk(tmp, BASE, trace)
        app = apk(tmp, PRODUCT, trace)
        step = BuildSteps(trace).step
        stage('Build: Android instrumentation')
        call('./gradlew', '--no-daemon', ':app:assembleDebugAndroidTest',
             cwd=tmp/PRODUCT/'apps/mobile/android', limit=540, trace=step('TEST_ASSEMBLE'))
        step('TEST_FILE')
        test = tmp/PRODUCT/'apps/mobile/build/app/outputs/apk/androidTest/debug/app-debug-androidTest.apk'
        require(test.is_file() and test.stat().st_size > 0)
        step('MANIFESTS')
        stage('Evidence: APK packages, permissions, instrumentation and DEX')
        analyzer = tmp/'sdk/cmdline-tools/24.0/bin/apkanalyzer'
        manifests(*(call(analyzer, 'manifest', 'print', f) for f in (old, app, test)))
        for apk_file, defines_probe in [(app, False), (test, True)]:
            step('DEX_TEST' if defines_probe else 'DEX_APP')
            dex(call(analyzer, 'dex', 'packages', '--defined-only', apk_file, limit=120), defines_probe)
        step('PRE_LEASE')
        require(trace.first is None)
        require(adb('devices') == 'List of devices attached')
        with accelerated(expected), child('emulator', '-avd', name, '-port', '5554', '-no-audio', '-no-window', '-no-metrics',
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
    call('flutter', 'precache', '--ios', limit=420)
    mobile = source(tmp, PRODUCT)
    stage('Build: simulator ' + PRODUCT)
    call('flutter', 'build', 'ios', '--simulator', '--debug', '--no-codesign', '--no-pub',
         cwd=mobile, limit=600)
    runtime = 'com.apple.CoreSimulator.SimRuntime.iOS-18-5'
    model = 'com.apple.CoreSimulator.SimDeviceType.iPhone-16-Pro'

    def sim(*args, limit=45):
        return call('xcrun', 'simctl', *args, limit=limit)

    def devices():
        inventory = {}
        seen = set()
        for r, group in json.loads(sim('list', 'devices', '-j'))['devices'].items():
            for d in group:
                uid = uuid.UUID(d['udid'])
                require(uid not in seen)
                seen.add(uid)
                inventory[d['udid']] = (r, d)
        return inventory

    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 5180))
    stage('Setup: create exclusive simulator')
    before = devices()
    require(all(d['name'] != SIM for _, d in before.values()))
    device = None
    workers = None

    def owned(uid):
        r, d = devices()[uid]
        require(r == runtime and d['name'] == SIM and d['deviceTypeIdentifier'] == model)
        return d['state']

    try:
        created = sim('create', SIM, model, runtime)
        require(str(uuid.UUID(created)).upper() == created and created not in before)
        require(set(devices()) == set(before) | {created})
        require(owned(created) == 'Shutdown')
        device = created
        sim('bootstatus', device, '-b', limit=600)
        require(owned(device) == 'Booted')
        apps = json.loads(call('plutil', '-convert', 'json', '-o', '-', '-',
                              data=sim('listapps', device).encode()))
        require(not any(n.startswith('de.craftos.') for n in apps))
        result = tmp/'359.xcresult'
        stage('Test: ProfileFiles359.noCreationOrRepair with real simulator attributes')
        require(owned(device) == 'Booted')
        workers = baseline()
        call('xcodebuild', 'test', '-workspace', 'Runner.xcworkspace', '-scheme', 'Runner',
             '-configuration', 'Debug', '-destination', 'platform=iOS Simulator,id='+device,
             '-only-testing:RunnerTests/ProfileFiles359', '-parallel-testing-enabled', 'NO',
             '-derivedDataPath', tmp/'DerivedData', '-resultBundlePath', result, 'CODE_SIGNING_ALLOWED=NO', cwd=mobile/'ios', limit=840)
        stage('Evidence: xcresult identity, execution and counts')
        require(owned(device) == 'Booted')
        xcresult(*(json.loads(call('xcrun', 'xcresulttool', 'get', 'test-results', kind,
                                   '--path', result)) for kind in ('summary', 'tests')), device)
    finally:
        if device is None:
            # Lost stdout or an unverified identity cannot authorize deletion.
            require(set(devices()) == set(before))
            raise RuntimeError('simulator creation unconfirmed')
        # Keep failures chained. Worker uncertainty fails QA but cannot skip teardown.
        try:
            if workers is not None:
                quiet(workers)
        finally:
            try:
                if owned(device) != 'Shutdown':
                    sim('shutdown', device)
                require(owned(device) == 'Shutdown')
                sim('delete', device)
            finally:
                if workers is not None:
                    quiet(workers)
                require(set(devices()) == set(before))


def check_event(event):
    require(event['created'] is True and event['forced'] is False and event['deleted'] is False)
    require(event['repository']['private'] is False and event['after'] == ENV['GITHUB_SHA'])
    require(event['before'] == '0'*40 and event['repository']['visibility'] == 'public')
    require(event['repository']['full_name'] == 'rygos/CraftOS' and event['ref'] == ENV['GITHUB_REF'])
    require(re.fullmatch('[0-9a-f]{40}', event['after']) and event['after'] != event['before'])


def main():
    original = baseline()
    require(platform.machine() == 'x86_64' and platform.system() == 'Linux')
    require(sys.flags.optimize == 0 and sys.version_info >= (3, 11))
    require(ENV['GITHUB_ACTIONS'] == 'true' and ENV['RUNNER_ENVIRONMENT'] == 'github-hosted')
    require(ENV['GITHUB_REPOSITORY'] == 'rygos/CraftOS' and ENV['GITHUB_EVENT_NAME'] == 'push')
    require(ENV['GITHUB_WORKFLOW_REF'] == 'rygos/CraftOS/.github/workflows/native-profile-359-f236d80-android-run6.yml@' + ENV['GITHUB_REF'])
    require(ENV['GITHUB_REF'] == 'refs/heads/test/native-profile-359-f236d80-android-run6')
    check_event(json.loads(Path(ENV['GITHUB_EVENT_PATH']).read_text()))
    require(ENV['GITHUB_RUN_ATTEMPT'] == ENV['GITHUB_RUN_NUMBER'] == '1')
    require(call('git', 'rev-parse', 'HEAD') == ENV['GITHUB_SHA'])
    require(not any(ENV.get(k) for k in ('ADB_SERVER_SOCKET', 'ANDROID_SERIAL', 'ANDROID_ADB_SERVER_PORT',
                                        'ANDROID_ADB_SERVER_ADDRESS', 'ADB_VENDOR_KEYS', 'FLUTTER_STORAGE_BASE_URL', 'PUB_HOSTED_URL')))
    require(ENV['RUNNER_OS'] == 'Linux' and platform.freedesktop_os_release()['VERSION_ID'] == '24.04')
    import kvm359
    stage('Preflight: restricted KVM baseline and tools')
    expected = kvm359.preflight()
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='native359-', dir=ENV['RUNNER_TEMP']) as scratch:
        tmp = Path(scratch)
        setup(tmp, True)
        android(tmp, expected)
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
