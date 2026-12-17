"""Short-lived signing and transport certificates for isolated loopback providers."""
import base64
from datetime import datetime, timedelta, timezone
from ipaddress import ip_address
from pathlib import Path
import ssl

from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding, rsa
from cryptography.x509.oid import NameOID


def b64(data):
    return base64.b64encode(data).decode('ascii')


def url64(data):
    return base64.urlsafe_b64encode(data).decode('ascii').rstrip('=')


def signature(key, message):
    return key.sign(message, padding.PKCS1v15(), hashes.SHA256())


class ProviderKeys:
    def __init__(self, path: Path, front: int):
        def private():
            return rsa.generate_private_key(public_exponent=65537, key_size=2048)

        def certificate(key, name, issuer=None, ca=False):
            now = datetime.now(timezone.utc)
            subject = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, name)])
            builder = (x509.CertificateBuilder().subject_name(subject).issuer_name(issuer.subject if issuer else subject)
                       .public_key(key.public_key()).serial_number(x509.random_serial_number())
                       .not_valid_before(now - timedelta(minutes=5)).not_valid_after(now + timedelta(hours=2))
                       .add_extension(x509.SubjectKeyIdentifier.from_public_key(key.public_key()), critical=False)
                       .add_extension(x509.AuthorityKeyIdentifier.from_issuer_public_key(
                           (authority if issuer else key).public_key()), critical=False)
                       .add_extension(x509.KeyUsage(digital_signature=True, content_commitment=False, key_encipherment=not ca,
                                                    data_encipherment=False, key_agreement=False, key_cert_sign=ca,
                                                    crl_sign=ca, encipher_only=False, decipher_only=False), critical=True)
                       .add_extension(x509.BasicConstraints(ca=ca, path_length=None), critical=True))
            if issuer and name != 'localhost':
                point = x509.DistributionPoint([x509.UniformResourceIdentifier(f'http://127.0.0.1:{front}/test.crl')],
                                               None, None, None)
                builder = builder.add_extension(x509.CRLDistributionPoints([point]), critical=False)
            elif issuer:
                builder = builder.add_extension(x509.SubjectAlternativeName(
                    [x509.DNSName('localhost'), x509.IPAddress(ip_address('127.0.0.1'))]), critical=False)
            return builder.sign(authority if issuer else key, hashes.SHA256())

        authority = private()
        ca = certificate(authority, 'CraftOS disposable CA', ca=True)
        now = datetime.now(timezone.utc)
        self.crl = (x509.CertificateRevocationListBuilder().issuer_name(ca.subject)
                    .last_update(now - timedelta(minutes=5)).next_update(now + timedelta(hours=2))
                    .add_extension(x509.AuthorityKeyIdentifier.from_issuer_public_key(authority.public_key()), critical=False)
                    .sign(authority, hashes.SHA256()).public_bytes(serialization.Encoding.DER))
        self.ca = path / 'test-ca.pem'
        self.ca.write_bytes(ca.public_bytes(serialization.Encoding.PEM))
        transport = private()
        self.cert, self.key = path / 'transport.pem', path / 'transport.key'
        self.cert.write_bytes(certificate(transport, 'localhost', ca).public_bytes(serialization.Encoding.PEM))
        self.key.write_bytes(transport.private_bytes(serialization.Encoding.PEM,
                             serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
        self.key.chmod(0o600)
        self.ssl = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        self.ssl.load_cert_chain(self.cert, self.key)
        self.signing = {kind: private() for kind in ('oidc', 'saml')}
        self.public = {kind: b64(certificate(key, 'CraftOS test ' + kind, ca).public_bytes(serialization.Encoding.DER))
                       for kind, key in self.signing.items()}
