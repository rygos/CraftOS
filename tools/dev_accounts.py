"""Issue two short-lived, synthetic local accounts. No production identity provider."""

from datetime import datetime, timedelta, timezone
from hashlib import sha256
import json
import os
from pathlib import Path
import secrets
import stat
import tempfile
from uuid import UUID, uuid4


def issue(directory):
    directory.mkdir(mode=0o700, exist_ok=True)
    meta = directory.lstat()
    if not stat.S_ISDIR(meta.st_mode) or meta.st_uid != os.getuid() or stat.S_IMODE(meta.st_mode) != 0o700:
        raise ValueError('Expected a private account directory')
    manifest = directory / 'accounts.json'
    if manifest.is_symlink():
        raise ValueError('Unexpected account manifest')
    ids = ([UUID(item['id']) for item in json.loads(manifest.read_text())] if manifest.exists()
           else [uuid4(), uuid4()])
    if len(ids) != 2 or len(set(ids)) != 2 or any(not value.int for value in ids):
        raise ValueError('Expected two distinct synthetic accounts')
    expires = datetime.now(timezone.utc) + timedelta(hours=1)
    entries = []
    with tempfile.TemporaryDirectory(dir=directory) as tmp:
        for name, account in zip(('a', 'b'), ids, strict=True):
            value = secrets.token_hex(32)
            with (Path(tmp) / name).open('x') as stream:
                os.fchmod(stream.fileno(), 0o600)
                stream.write(value + '\n')
            entries.append({'id': str(account), 'digest': sha256(value.encode()).hexdigest(),
                            'expires': expires.isoformat(), 'canManageUsers': name == 'a'})
        with (Path(tmp) / manifest.name).open('x') as stream:
            os.fchmod(stream.fileno(), 0o600)
            json.dump(entries, stream)
        for name in ('a', 'b', manifest.name):
            (Path(tmp) / name).replace(directory / name)


if __name__ == '__main__':
    import dev
    dev.init_state()
    issue(dev.STATE / 'accounts')
    print('Lokale Testkonten a und b: Zugang für eine Stunde in .craftos-dev/accounts/.')
