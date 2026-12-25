"""Private, authenticated recovery sets for the bounded single-host profile."""
import contextlib
import fcntl
import hashlib
import io
import json
import math
import os
from pathlib import Path
import re
import secrets
import stat
import tempfile
import time
from uuid import UUID, uuid4
import zipfile

from cryptography.hazmat.primitives.ciphers.aead import AESGCM

LIMIT = 256 * 1024 * 1024
MAGIC = b'CraftOS-recovery-v1\0'
SET_NAME = re.compile(r'[0-9]{20}-[0-9a-f]{32}\.cob')
PORTAL_PROFILE_CURRENT = 'portal-inert-feedback-revisions-v1'
PORTAL_MIGRATIONS_CURRENT = (
    '20261217041948_ReleasedCases', '20261217144052_OrderPost',
    '20261225120000_FeedbackLinkHistory', '20261226001000_FeedbackDerivedReleaseGate',
    '20261226002000_FeedbackInvitationRevisions',
)
PORTAL_PROFILE_MARKER = 'portal-recovery-profile.json'


class RecoveryError(Exception):
    pass


def check(condition, message):
    if not condition:
        raise RecoveryError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def encode(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False).encode()


PORTAL_PROFILE_MARKER_BYTES = encode({
    'format': 2, 'portal_profile': PORTAL_PROFILE_CURRENT,
    'portal_migrations': list(PORTAL_MIGRATIONS_CURRENT),
}) + b'\n'


def validate_full_manifest(manifest):
    """Only full installation backups: shared pack/unpack also serve portable archives."""
    check(type(manifest) is dict and type(manifest.get('format')) is int,
          'Unbekanntes Vollsicherungsformat.')
    legacy = {'format', 'set', 'snapshot', 'site', 'tenants', 'rows', 'application'}
    check(legacy <= manifest.keys()
          and type(manifest['set']) is str and SET_NAME.fullmatch(manifest['set'])
          and (type(manifest['snapshot']) is int
               or (type(manifest['snapshot']) is float and math.isfinite(manifest['snapshot'])))
          and manifest['snapshot'] > 0 and type(manifest['site']) is str
          and type(manifest['tenants']) is list and bool(manifest['tenants'])
          and all(type(tenant) is str and tenant for tenant in manifest['tenants'])
          and type(manifest['rows']) is dict and type(manifest['application']) is str
          and re.fullmatch(r'[0-9a-f]{64}', manifest['application']),
          'Ungültiges Vollsicherungsmanifest.')
    if manifest['format'] == 1:
        check(set(manifest) == legacy, 'Ungültiges historisches Vollsicherungsmanifest.')
        return
    check(manifest['format'] == 2, 'Unbekanntes Vollsicherungsformat.')
    check(set(manifest) == legacy | {'portal_profile', 'portal_migrations'}
          and manifest['portal_profile'] == PORTAL_PROFILE_CURRENT
          and type(manifest['portal_migrations']) is list
          and manifest['portal_migrations'] == list(PORTAL_MIGRATIONS_CURRENT),
          'Unbekanntes oder unvollständiges Portal-Sicherungsprofil.')


def scope(settings):
    return digest(encode([settings['attachments'], sorted(settings['configuration'])]))


def private_directory(path):
    item = path.lstat()
    check(path.absolute() == path.resolve() and stat.S_ISDIR(item.st_mode)
          and item.st_uid == os.getuid() and stat.S_IMODE(item.st_mode) == 0o700,
          'Ein eigenes Verzeichnis ohne Verknüpfungen mit Modus 0700 ist erforderlich.')


def read_file(path, *, private=False, limit=LIMIT):
    with os.fdopen(os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK), 'rb') as stream:
        item = os.fstat(stream.fileno())
        check(stat.S_ISREG(item.st_mode) and item.st_uid == os.getuid() and item.st_nlink == 1
              and item.st_size <= limit and (not private or stat.S_IMODE(item.st_mode) == 0o600),
              'Dateityp, Größe, Eigentümer oder Rechte sind ungültig.')
        data = stream.read(limit + 1)
        check(len(data) == item.st_size, 'Datei hat sich während des Lesens geändert.')
        return data


def write_file(path, data, *, replace=False):
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as handle:
        temp = Path(handle.name)
        try:
            handle.write(data)
            handle.flush()
            os.fsync(handle.fileno())
            if replace:
                os.replace(temp, path)
            else:
                os.link(temp, path)
        finally:
            temp.unlink(missing_ok=True)
    fd = os.open(path.parent, os.O_DIRECTORY | os.O_RDONLY)
    try:
        os.fsync(fd)
    finally:
        os.close(fd)


def new_key(path):
    private_directory(path.parent)
    write_file(path, AESGCM.generate_key(bit_length=256))


def policy(path):
    data = json.loads(read_file(path, private=True, limit=1024 * 1024))
    check(set(data) == {'installation', 'anchor', 'intervalSeconds', 'keep', 'rpoSeconds', 'rtoSeconds',
                        'attachments', 'configuration'}, 'Unvollständiges Sicherungsprofil.')
    for field in ('installation', 'anchor'):
        check(str(UUID(data[field])) == data[field] and UUID(data[field]).int, 'Ungültige Installations- oder Mandanten-ID.')
    for field in ('intervalSeconds', 'keep', 'rpoSeconds', 'rtoSeconds'):
        check(type(data[field]) is int and data[field] > 0, 'Ungültiger Grenzwert im Sicherungsprofil.')
    check(2 <= data['keep'] <= 1000 and data['intervalSeconds'] < data['rpoSeconds'], 'Aufbewahrung oder Intervall unzulässig.')
    check(isinstance(data['attachments'], dict) and isinstance(data['configuration'], list)
          and len(data['configuration']) == len(set(data['configuration']))
          and all(re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9_.-]{0,119}', item) for item in data['configuration']),
          'Dateizuordnungen und Konfigurationsnamen prüfen.')
    return data


def pack(manifest, files):
    check(0 < len(files) <= 10000 and sum(map(len, files.values())) <= LIMIT, 'Größenlimit der Installation überschritten.')
    inventory = {name: {'size': len(data), 'sha256': digest(data)} for name, data in files.items()}
    output = io.BytesIO()
    with zipfile.ZipFile(output, 'w', compression=zipfile.ZIP_STORED) as bundle:
        bundle.writestr('inventory.json', encode(manifest | {'files': inventory}))
        for name, data in files.items():
            bundle.writestr(name, data)
    check(output.tell() < LIMIT - 1024, 'Archiv überschreitet das lokale Größenlimit.')
    return output.getvalue()


def _strict_inventory(data):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            check(key not in result, 'Doppelter Schlüssel im Vollsicherungsmanifest.')
            result[key] = value
        return result

    def reject_constant(_):
        raise RecoveryError('Unzulässige Zahl im Vollsicherungsmanifest.')

    def finite_float(value):
        number = float(value)
        check(math.isfinite(number), 'Unzulässige Zahl im Vollsicherungsmanifest.')
        return number

    try:
        return json.loads(data, object_pairs_hook=unique, parse_constant=reject_constant, parse_float=finite_float)
    except (ValueError, UnicodeError) as error:
        raise RecoveryError('Ungültiges Vollsicherungsmanifest.') from error


def unpack(data, *, strict_full_manifest=False):
    with zipfile.ZipFile(io.BytesIO(data)) as bundle:
        names = bundle.namelist()
        check(len(names) <= 10001 and len(set(names)) == len(names)
              and all(i.compress_type == zipfile.ZIP_STORED for i in bundle.infolist())
              and sum(i.file_size for i in bundle.infolist()) <= LIMIT, 'Archivverzeichnis ist ungültig.')
        inventory_bytes = bundle.read('inventory.json')
        manifest = _strict_inventory(inventory_bytes) if strict_full_manifest else json.loads(inventory_bytes)
        if strict_full_manifest:
            check(type(manifest) is dict and type(manifest.get('files')) is dict,
                  'Ungültiges Vollsicherungsmanifest oder Datei-Inventar.')
        inventory = manifest.pop('files')
        check(set(names) == set(inventory) | {'inventory.json'} and 'inventory.json' not in inventory,
              'Bestandteile fehlen oder sind nicht zugeordnet.')
        files = {}
        for name, expected in inventory.items():
            check(name and not name.startswith('/') and '\\' not in name
                  and not set(name.split('/')) & {'', '.', '..'}, 'Unzulässiger Archivname.')
            value = bundle.read(name)
            check(expected == {'size': len(value), 'sha256': digest(value)}, 'Prüfsumme oder Länge stimmt nicht.')
            files[name] = value
        return manifest, files


class Vault:
    def __init__(self, path, key, settings):
        private_directory(path)
        private_directory(key.parent)
        check(not key.is_relative_to(path) and not path.is_relative_to(key.parent), 'Schlüssel getrennt aufbewahren.')
        secret = read_file(key, private=True, limit=32)
        check(len(secret) == 32, 'Ungültiger Schlüssel.')
        self.cipher = AESGCM(secret)
        self.path = path
        self.settings = settings

    @contextlib.contextmanager
    def lock(self):
        fd = os.open(self.path, os.O_DIRECTORY | os.O_RDONLY)
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            yield
        finally:
            os.close(fd)

    def context(self, name):
        return MAGIC + encode([self.settings['installation'], self.settings['anchor'], name])

    def seal(self, name, data, *, replace=False):
        nonce = secrets.token_bytes(12)
        payload = MAGIC + nonce + self.cipher.encrypt(nonce, data, self.context(name))
        write_file(self.path / name, payload, replace=replace)
        return digest(payload)

    def open(self, name):
        raw = read_file(self.path / name, private=True)
        check(raw.startswith(MAGIC), 'Unbekanntes Sicherungsformat.')
        offset = len(MAGIC)
        return self.cipher.decrypt(raw[offset:offset+12], raw[offset+12:], self.context(name)), digest(raw)

    def start(self):
        if (self.path / 'latest').exists():
            self.latest()
        name = f'{time.time_ns():020d}-{uuid4().hex}.cob'
        self.seal('latest', encode({'set': name}), replace=True)
        return name

    def latest(self):
        name = json.loads(self.open('latest')[0])['set']
        check(SET_NAME.fullmatch(name), 'Ungültige Sicherungskennung.')
        return name

    def load(self, name):
        check(SET_NAME.fullmatch(name), 'Ungültige Sicherungskennung.')
        data, fingerprint = self.open(name)
        manifest, files = unpack(data, strict_full_manifest=True)
        validate_full_manifest(manifest)
        check(manifest['site'] == self.settings['installation'] and self.settings['anchor'] in manifest['tenants']
              and manifest['set'] == name, 'Installation oder Mandantenkontext stimmt nicht.')
        required = {'database.dump', 'config/appsettings.json', 'config/policy.json'}
        check(required <= files.keys() and all(files[x] for x in required)
              and any(key.startswith('keys/') for key in files), 'Datenbank, Konfiguration oder Schlüsselbund fehlt.')
        saved = json.loads(files['config/policy.json'])
        check(saved['installation'] == manifest['site'] and saved['anchor'] == self.settings['anchor']
              and all('config/extra/' + key in files for key in saved['configuration'])
              and all('objects/' + key in files and digest(files['objects/' + key]) == checksum
                      for key, checksum in saved['attachments'].items()), 'Benötigte Datei fehlt oder wurde verändert.')
        return manifest, files, fingerprint

    def verified(self, name):
        manifest, files, fingerprint = self.load(name)
        proof = json.loads(self.open(name + '.ok')[0])
        check(proof['set'] == name and proof['sha256'] == fingerprint and proof['snapshot'] == manifest['snapshot']
              and proof['scope'] == scope(json.loads(files['config/policy.json']))
              and proof['result'] == 'verified', 'Wiederherstellungsnachweis fehlt oder passt nicht.')
        return proof

    def begin_drill(self, name):
        check(SET_NAME.fullmatch(name), 'Ungültige Sicherungskennung.')
        proof = self.path / (name + '.ok')
        if proof.exists():
            self.open(proof.name)
            proof.unlink()

    def prune(self):
        keep = self.settings['keep']
        names = sorted((p.name for p in self.path.iterdir() if SET_NAME.fullmatch(p.name)
                        and (self.path / (p.name + '.ok')).exists()), reverse=True)
        if len(names) <= keep:
            return
        for name in names:
            self.verified(name)
        check(self.latest() in names[:keep], 'Zeitabweichung bei der Aufbewahrung.')
        for name in names[keep:]:
            (self.path / (name + '.ok')).unlink()
            (self.path / name).unlink()
