"""One synthetic P-256 proof for a disposable loopback first-use test only."""
from base64 import b64encode
import json
import re
import sys
from uuid import UUID

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec


def proof():
    names = ('tenantId', 'companyId', 'userId', 'membershipId', 'deviceId', 'sessionId', 'requestId')
    raw = sys.stdin.buffer.read(1025)
    if len(raw) > 1024 or not raw.startswith(b'{'):
        raise ValueError()
    items = json.loads(raw, object_pairs_hook=list)
    scope = dict(items)
    if len(items) != 8 or set(scope) != {'origin', *names}:
        raise ValueError()
    local = re.fullmatch(r'https://127\.0\.0\.1:([1-9][0-9]{0,4})', scope['origin'])
    if not local or int(local[1]) > 65535:
        raise ValueError()
    for field in names:
        value = UUID(scope[field])
        if not value.int or str(value) != scope[field]:
            raise ValueError()
    if (UUID(scope['deviceId']).version != 4 or UUID(scope['requestId']).version != 4 or
            scope['deviceId'] == scope['requestId']):
        raise ValueError()
    profile = '/'.join(scope[k] for k in names[:5])
    message = f"CraftOS offline v1\n{profile}\n{scope['sessionId']}/{scope['requestId']}/0".encode('ascii')
    key = ec.generate_private_key(ec.SECP256R1())
    public = key.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)
    signature = key.sign(message, ec.ECDSA(hashes.SHA256()))
    return {'publicKey': b64encode(public).decode('ascii'), 'signature': b64encode(signature).decode('ascii')}


if __name__ == '__main__':
    try:
        sys.stdout.write(json.dumps(proof()))
    except Exception:
        sys.exit('Invalid private synthetic test input')
