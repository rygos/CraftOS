"""One disposable hosted job. No entry point for a user-selected device."""
import contextlib, hashlib, json, os, platform, re, shutil, signal, socket
import subprocess as sp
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


def call(*args, cwd=None, limit=45, data=b''):
    p = sp.run(args, cwd=cwd, input=data, stdout=sp.PIPE, stderr=sp.DEVNULL, timeout=limit)
    require(p.returncode == 0)
    return p.stdout.decode().strip()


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
    (tmp/'gradle/gradle.properties').write_text('android.builder.sdkDownload=false\norg.gradle.daemon=false\n')
    if not Path('/usr/lib/x86_64-linux-gnu/libpulse.so.0').exists():
        stage('Setup: Ubuntu audio libraries in scratch')
        call('apt-get', 'download', 'libpulse0', 'libasyncns0', 'libwrap0', cwd=tmp, limit=90)
        for deb in tmp.glob('*.deb'):
            call('dpkg-deb', '-x', deb, tmp/'libs')
        lib = tmp/'libs/usr/lib/x86_64-linux-gnu'
        ENV['LD_LIBRARY_PATH'] = f'{lib}:{lib}/pulseaudio'
    return avd


def source(tmp, ref):
    dst = tmp/ref
    dst.mkdir()
    archive = tmp/(ref+'.tar')
    call('git', 'archive', '-o', archive, ref, 'apps/mobile')
    call('tar', '-xf', archive, '-C', dst)
    mobile = dst/'apps/mobile'
    lock = digest(mobile/'pubspec.lock')
    call('flutter', 'pub', 'get', '--enforce-lockfile', cwd=mobile, limit=180)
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


@contextlib.contextmanager
def child(*args):
    p = sp.Popen(args, stdout=sp.DEVNULL, stderr=sp.DEVNULL, stdin=sp.DEVNULL, start_new_session=True)
    try:
        yield p
    finally:
        if p.poll() is None:
            p.terminate()
            try:
                p.wait(20)
            except sp.TimeoutExpired:
                p.kill()
                p.wait(10)
        require(p.poll() is not None)


def descriptors(p):
    require(p.poll() is None)
    result = set()
    for fd in Path(f'/proc/{p.pid}/fd').iterdir():
        with contextlib.suppress(FileNotFoundError):
            result.add(os.readlink(fd))
    return result


def listens(fds, port):
    for table in ('tcp', 'tcp6'):
        for row in Path('/proc/net', table).read_text().splitlines()[1:]:
            fields = row.split()
            if (fields[3] == '0A' and int(fields[1].split(':')[1], 16) == port
                    and 'socket:[' + fields[9] + ']' in fds):
                return True
    return False


def android(tmp):
    avd = android_sdk(tmp)
    name = 'craftos359_' + uuid.uuid4().hex
    folder = avd/(name+'.avd')
    call('avdmanager', 'create', 'avd', '-n', name, '-k', 'system-images;android-34;default;x86_64',
         '-d', 'pixel', '-p', folder, data=b'no\n', limit=120)
    require((folder/'config.ini').is_file() and ('path='+str(folder)) in (avd/(name+'.ini')).read_text().splitlines())
    require(call('emulator', '-list-avds') == name)
    require('KVM' in call('emulator', '-accel-check'))
    stage('Setup: exclusive ADB and KVM')
    for port in [5037, 5554, 5555]:
        with socket.socket() as sock:
            sock.bind(('127.0.0.1', port))
    with child('adb', 'nodaemon', 'server') as server:
        for _ in range(50):
            if listens(descriptors(server), 5037):
                break
            time.sleep(.2)

        def adb(*args, limit=30):
            require(listens(descriptors(server), 5037))
            return call('adb', '-s', SERIAL, *args, limit=limit)

        require(adb('devices') == 'List of devices attached')
        old = apk(tmp, BASE)
        app = apk(tmp, PRODUCT)
        stage('Build: Android instrumentation')
        call('./gradlew', '--no-daemon', ':app:assembleDebugAndroidTest',
             cwd=tmp/PRODUCT/'apps/mobile/android', limit=540)
        test = tmp/PRODUCT/'apps/mobile/build/app/outputs/apk/androidTest/debug/app-debug-androidTest.apk'
        stage('Evidence: APK packages, permissions, instrumentation and DEX')
        manifests(*(call('apkanalyzer', 'manifest', 'print', f) for f in (old, app, test)))
        dex(app, False)
        dex(test, True)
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
    stage('Android fixture passed and owned processes reaped')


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
        return {d['udid']: (r, d) for r, group in json.loads(
            sim('list', 'devices', '-j'))['devices'].items() for d in group}

    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 5180))
    stage('Setup: create exclusive simulator')
    before = devices()
    require(all(d['name'] != SIM for _, d in before.values()))
    device = sim('create', SIM, model, runtime)
    require(str(uuid.UUID(device)).upper() == device and device not in before)

    def owned():
        r, d = devices()[device]
        require(r == runtime and d['name'] == SIM and d['deviceTypeIdentifier'] == model)
        return d['state']

    try:
        require(owned() == 'Shutdown')
        sim('bootstatus', device, '-b', limit=600)
        require(owned() == 'Booted')
        apps = json.loads(call('plutil', '-convert', 'json', '-o', '-', '-',
                              data=sim('listapps', device).encode()))
        require(not any(n.startswith('de.craftos.') for n in apps))
        result = tmp/'359.xcresult'
        stage('Test: ProfileFiles359.noCreationOrRepair with real simulator attributes')
        require(owned() == 'Booted')
        call('xcodebuild', 'test', '-workspace', 'Runner.xcworkspace', '-scheme', 'Runner',
             '-configuration', 'Debug', '-destination', 'platform=iOS Simulator,id='+device,
             '-only-testing:RunnerTests/ProfileFiles359', '-parallel-testing-enabled', 'NO',
             '-derivedDataPath', tmp/'DerivedData', '-resultBundlePath', result, 'CODE_SIGNING_ALLOWED=NO', cwd=mobile/'ios', limit=840)
        stage('Evidence: xcresult identity, execution and counts')
        require(owned() == 'Booted')
        xcresult(*(json.loads(call('xcrun', 'xcresulttool', 'get', 'test-results', kind,
                                   '--path', result)) for kind in ('summary', 'tests')), device)
    finally:
        if owned() != 'Shutdown':
            sim('shutdown', device)
        require(owned() == 'Shutdown')
        sim('delete', device)
        require(device not in devices())
    stage('Simulator fixture passed and owned UUID removed')


def main():
    linux = platform.system() == 'Linux'
    require(platform.machine() == 'x86_64' and platform.system() in ('Linux', 'Darwin'))
    require(sys.flags.optimize == 0 and sys.version_info >= (3, 11))
    require(ENV['GITHUB_ACTIONS'] == 'true' and ENV['RUNNER_ENVIRONMENT'] == 'github-hosted')
    require(ENV['GITHUB_REPOSITORY'] == 'rygos/CraftOS' and ENV['GITHUB_EVENT_NAME'] == 'push')
    require(ENV['GITHUB_WORKFLOW_REF'] == 'rygos/CraftOS/.github/workflows/native-profile-359-f236d80.yml@' + ENV['GITHUB_REF'])
    require(ENV['GITHUB_REF'] == 'refs/heads/test/native-profile-359-f236d80-once')
    event = json.loads(Path(ENV['GITHUB_EVENT_PATH']).read_text())
    require(event['created'] is True and event['forced'] is False and event['deleted'] is False)
    require(event['repository']['private'] is False and event['after'] == ENV['GITHUB_SHA'])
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
        require(call('xcodebuild', '-version').splitlines() == ['Xcode 16.4', 'Build version 16F6'])
        require(call('xcrun', '--sdk', 'iphonesimulator', '--show-sdk-version') == '18.5')
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='native359-', dir=ENV['RUNNER_TEMP']) as scratch:
        tmp = Path(scratch)
        setup(tmp, linux)
        (android if linux else ios)(tmp)
    require(not tmp.exists())
    stage('PASS: scratch removed')


if __name__ == '__main__':
    def stop(*_):
        raise InterruptedError()
    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    try:
        main()
    except Exception:
        sys.exit('FAIL: incomplete stage or cleanup; no acceptance')
