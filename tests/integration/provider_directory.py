"""Private OpenLDAP fixture with separate LDAP and AD-compatible attribute sets."""
from contextlib import contextmanager
from pathlib import Path
import secrets
import signal
import socket
import ssl
import subprocess
import time
from uuid import uuid4

from provider_keys import b64


@contextmanager
def directory(root, keys, port, accounts, browser_process):
    schema = next(directory for directory in (Path('/etc/ldap/schema'), Path('/etc/openldap/schema'))
                  if (directory / 'inetorgperson.schema').is_file())
    database = root / 'directory'
    database.mkdir(mode=0o700)
    config = root / 'slapd.conf'
    modules = 'modulepath /usr/lib/ldap\nmoduleload back_mdb\n' if Path('/usr/lib/ldap/back_mdb.so').exists() else ''
    config.write_text(f"""include {schema}/core.schema
include {schema}/cosine.schema
include {schema}/inetorgperson.schema
pidfile {root}/slapd.pid
argsfile {root}/slapd.args
{modules}attributetype ( 1.3.6.1.4.1.32473.1.1 NAME 'objectGUID' EQUALITY octetStringMatch SYNTAX 1.3.6.1.4.1.1466.115.121.1.40 SINGLE-VALUE )
attributetype ( 1.3.6.1.4.1.32473.1.2 NAME 'userAccountControl' EQUALITY integerMatch SYNTAX 1.3.6.1.4.1.1466.115.121.1.27 SINGLE-VALUE )
objectclass ( 1.3.6.1.4.1.32473.1.3 NAME 'adTestAccount' SUP top AUXILIARY MUST ( objectGUID $ userAccountControl ) )
TLSCACertificateFile {keys.ca}
TLSCertificateFile {keys.cert}
TLSCertificateKeyFile {keys.key}
database mdb
maxsize 10485760
suffix "dc=example,dc=test"
directory {database}
access to attrs=userPassword by anonymous auth by * none
access to * by self read by * none
""", encoding='utf8')
    data = ['dn: dc=example,dc=test\nobjectClass: domain\ndc: example']
    providers = []
    password = secrets.token_urlsafe(27)
    for kind, name in (('ldap', 'Testverzeichnis'), ('ad', 'Testdomäne')):
        mapping = []
        for index, user in enumerate(accounts):
            enabled = index == 0
            login = ('aktiv' if enabled else 'gesperrt') + '.' + kind
            subject = uuid4()
            dn = f'uid={login},dc=example,dc=test'
            attributes = (f'objectClass: adTestAccount\nobjectGUID:: {b64(subject.bytes_le)}\n'
                          f'userAccountControl: {512 if enabled else 514}' if kind == 'ad' else
                          f'entryUUID: {subject}\nemployeeType: {"active" if enabled else "inactive"}')
            data.append(f'dn: {dn}\nobjectClass: inetOrgPerson\nuid: {login}\ncn: {login}\nsn: Test\n'
                        f'userPassword: {password}\n{attributes}')
            mapping.append({'userId': user, 'subject': str(subject), 'login': login, 'dn': dn})
        item = {'id': kind, 'kind': kind, 'name': name, 'endpoint': f'ldaps://127.0.0.1:{port}/', 'accounts': mapping}
        if kind == 'ldap':
            item.update(activeAttribute='employeeType', activeValue='active')
        providers.append(item)
    init = subprocess.run(['slapadd', '-f', str(config)], input='\n\n'.join(data) + '\n',
                          text=True, capture_output=True, timeout=10)
    if init.returncode:
        raise RuntimeError('Cannot initialize synthetic directory. Check slapadd and schema availability.')
    secure = ssl.create_default_context(cafile=str(keys.ca))
    with browser_process(['slapd', '-f', str(config), '-h', f'ldaps://127.0.0.1:{port}/', '-d', '0'],
                         interrupt=signal.SIGTERM, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as process:
        for _ in range(50):
            if process.poll() is not None:
                raise RuntimeError(f'Test directory stopped (exit {process.returncode}). '
                                   'Check the slapd profile and CRAFTOS_TEST_PROVIDER_DIR for private database access.')
            try:
                with socket.create_connection(('127.0.0.1', port), timeout=1) as channel:
                    with secure.wrap_socket(channel, server_hostname='127.0.0.1'):
                        break
            except ssl.SSLError:
                raise
            except OSError:
                time.sleep(.1)
        else:
            raise RuntimeError('Test directory unavailable')
        yield providers, password
