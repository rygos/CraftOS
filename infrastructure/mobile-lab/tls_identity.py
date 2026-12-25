"""Unregistered, disposable mobile-lab certificate fixture (container-side only)."""
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
from pathlib import PurePosixPath
import hashlib
import hmac
import os
import re
import stat

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.x509.oid import ExtendedKeyUsageOID, NameOID

FILES = ("ca.pem", "server.pem", "server-key.pem")
MAX_FILE = 8192
CA_AGE = timedelta(hours=2)
SERVER_AGE = timedelta(hours=1)


class FixtureError(ValueError):
    """Fixed diagnostic only; never includes inputs or key material."""


def hostname(run):
    if not isinstance(run, str) or re.fullmatch(r"[a-f0-9]{32}", run) is None:
        raise FixtureError("Invalid mobile lab run identity")
    return "craftos-" + run + ".test"


def origin(run):
    return "https://" + hostname(run) + ":5443"


def _now():
    return datetime.now(timezone.utc).replace(microsecond=0)


def _name(value):
    return x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, value)])


def _pub(key):
    return key.public_bytes(serialization.Encoding.DER,
                            serialization.PublicFormat.SubjectPublicKeyInfo)


def _pem(cert):
    return cert.public_bytes(serialization.Encoding.PEM)


def _extensions(is_ca, host):
    basic = x509.BasicConstraints(ca=is_ca, path_length=0 if is_ca else None)
    usage = x509.KeyUsage(digital_signature=not is_ca, content_commitment=False,
                          key_encipherment=False, data_encipherment=False,
                          key_agreement=False, key_cert_sign=is_ca, crl_sign=is_ca,
                          encipher_only=False, decipher_only=False)
    result = [(basic, True), (usage, True)]
    if not is_ca:
        result += [(x509.SubjectAlternativeName([x509.DNSName(host)]), False),
                   (x509.ExtendedKeyUsage([ExtendedKeyUsageOID.SERVER_AUTH]), False)]
    return result


def _certificate(subject, issuer, pub, signing, now, lifetime, is_ca, host):
    builder = (x509.CertificateBuilder().subject_name(subject).issuer_name(issuer)
               .public_key(pub).serial_number(x509.random_serial_number())
               .not_valid_before(now).not_valid_after(now + lifetime))
    for value, critical in _extensions(is_ca, host):
        builder = builder.add_extension(value, critical)
    return builder.sign(signing, hashes.SHA256())


def generate(run):
    """Return private fixture bytes in memory; no output, I/O or trust change."""
    host = hostname(run)
    now = _now()
    ca_key = ec.generate_private_key(ec.SECP256R1())
    server_key = ec.generate_private_key(ec.SECP256R1())
    ca_name = _name("CraftOS mobile lab " + run)
    ca = _certificate(ca_name, ca_name, ca_key.public_key(), ca_key, now,
                      CA_AGE, True, host)
    server = _certificate(_name(host), ca_name, server_key.public_key(), ca_key,
                          now, SERVER_AGE, False, host)
    return (_pem(ca), _pem(server),
            server_key.private_bytes(serialization.Encoding.PEM,
                                     serialization.PrivateFormat.PKCS8,
                                     serialization.NoEncryption()))


def ca_digest(ca):
    return hashlib.sha256(ca).hexdigest()


def _validity(cert, field):
    value = getattr(cert, field + "_utc", None)
    return value if value is not None else getattr(cert, field).replace(tzinfo=timezone.utc)


def verify(run, bundle, expected_ca_digest):
    """Verify exact fixture profile. CA pin must be retained independently."""
    host = hostname(run)
    try:
        if (len(bundle) != 3 or any(type(v) is not bytes or not 0 < len(v) <= MAX_FILE
                                    for v in bundle)
                or not isinstance(expected_ca_digest, str)
                or re.fullmatch(r"[a-f0-9]{64}", expected_ca_digest) is None
                or not hmac.compare_digest(ca_digest(bundle[0]), expected_ca_digest)):
            raise ValueError()
        ca, server = (x509.load_pem_x509_certificate(v) for v in bundle[:2])
        key = serialization.load_pem_private_key(bundle[2], password=None)
        if (_pem(ca) != bundle[0] or _pem(server) != bundle[1]
                or not isinstance(key, ec.EllipticCurvePrivateKey)
                or not isinstance(key.curve, ec.SECP256R1)
                or key.private_bytes(serialization.Encoding.PEM,
                                     serialization.PrivateFormat.PKCS8,
                                     serialization.NoEncryption()) != bundle[2]):
            raise ValueError()
        ca_name = _name("CraftOS mobile lab " + run)
        now = _now()
        for cert, subject, is_ca, age in ((ca, ca_name, True, CA_AGE),
                                         (server, _name(host), False, SERVER_AGE)):
            pub = cert.public_key()
            if (not isinstance(pub, ec.EllipticCurvePublicKey)
                    or not isinstance(pub.curve, ec.SECP256R1)
                    or cert.subject != subject or cert.issuer != ca_name
                    or cert.signature_hash_algorithm.name != "sha256"
                    or not _validity(cert, "not_valid_before") <= now < _validity(cert, "not_valid_after")
                    or _validity(cert, "not_valid_after") - _validity(cert, "not_valid_before") != age
                    or list((e.value, e.critical) for e in cert.extensions)
                    != _extensions(is_ca, host)):
                raise ValueError()
            ca.public_key().verify(cert.signature, cert.tbs_certificate_bytes,
                                   ec.ECDSA(hashes.SHA256()))
        if (_validity(server, "not_valid_before") != _validity(ca, "not_valid_before")
                or _validity(server, "not_valid_after") > _validity(ca, "not_valid_after")
                or _pub(key.public_key()) != _pub(server.public_key())
                or _pub(ca.public_key()) == _pub(server.public_key())):
            raise ValueError()
    except Exception:
        raise FixtureError("Invalid mobile lab TLS fixture") from None


@contextmanager
def _directory(path):
    # Descriptor-relative no-follow walk: the caller supplies an existing private
    # absolute parent; no links, aliases, host trust or external files.
    path = os.fspath(path)
    parts = PurePosixPath(path).parts
    if not parts or parts[0] != "/" or len(parts) < 2 or "/" + "/".join(parts[1:]) != path or ".." in parts:
        raise FixtureError("Invalid mobile lab private directory")
    flags = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW
    fd = os.open("/", flags)
    try:
        for part in parts[1:]:
            child = os.open(part, flags, dir_fd=fd)
            os.close(fd)
            fd = child
        _private_dir(fd)
        yield fd
    finally:
        os.close(fd)


def _private_dir(fd):
    observed = os.fstat(fd)
    if observed.st_uid != os.geteuid() or stat.S_IMODE(observed.st_mode) != 0o700:
        raise FixtureError("Invalid mobile lab private directory")


def write_fixture(parent, run):
    """Exclusive new child, fixed files, no overwrite or reusable run.
    Failure leaves a partial, unusable child for the caller's scoped cleanup.
    """
    hostname(run)
    if os.geteuid() == 0:
        raise FixtureError("Mobile lab fixture requires a non-root identity")
    bundle = generate(run)
    pin = ca_digest(bundle[0])
    verify(run, bundle, pin)
    try:
        with _directory(parent) as fd:
            os.mkdir(run, 0o700, dir_fd=fd)
            child = os.open(run, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=fd)
            try:
                _private_dir(child)
                for name, value in zip(FILES, bundle):
                    out = os.open(name, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                                  0o600, dir_fd=child)
                    with os.fdopen(out, "wb") as stream:
                        stream.write(value)
                        os.fchmod(stream.fileno(), 0o600)
            finally:
                os.close(child)
    except OSError:
        raise FixtureError("Cannot create mobile lab TLS fixture") from None
    return pin


def _read_verified_fixture(parent, run, expected_ca_digest):
    hostname(run)
    try:
        with _directory(parent) as fd:
            child = os.open(run, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=fd)
            try:
                _private_dir(child)
                if set(os.listdir(child)) != set(FILES):
                    raise FixtureError("Invalid mobile lab fixture layout")
                bundle = []
                for name in FILES:
                    file = os.open(name, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK,
                                   dir_fd=child)
                    with os.fdopen(file, "rb") as stream:
                        observed = os.fstat(stream.fileno())
                        if (not stat.S_ISREG(observed.st_mode) or observed.st_uid != os.geteuid()
                                or observed.st_nlink != 1
                                or stat.S_IMODE(observed.st_mode) != 0o600
                                or not 0 < observed.st_size <= MAX_FILE):
                            raise FixtureError("Invalid mobile lab fixture file")
                        value = stream.read(MAX_FILE + 1)
                        if len(value) != observed.st_size:
                            raise FixtureError("Invalid mobile lab fixture file")
                        bundle.append(value)
                verify(run, bundle, expected_ca_digest)
                return tuple(bundle)
            finally:
                os.close(child)
    except OSError:
        raise FixtureError("Cannot verify mobile lab TLS fixture") from None


def verify_fixture(parent, run, expected_ca_digest):
    """Verify without exporting private fixture bytes to callers."""
    _read_verified_fixture(parent, run, expected_ca_digest)
