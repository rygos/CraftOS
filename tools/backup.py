#!/usr/bin/env python3
"""Back up, verify and rehearse a local CraftOS release without replacing a running installation."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
from xml.etree import ElementTree
import zipfile

from cryptography.exceptions import InvalidTag

from recovery.drill import isolated, rehearse
from recovery.source import PODMAN, application_id, capture, command
from recovery.tenant import TRANSFER, stage, transfer_vault
from recovery.vault import RecoveryError, Vault, check, new_key, policy, scope

ROOT = Path(__file__).resolve().parents[1]


def execute(args):
    check(not args.key.resolve().is_relative_to(ROOT) and not args.key.resolve().is_relative_to(args.source.resolve()),
          'Schlüssel muss außerhalb der Installation liegen.')
    check(not args.archive or args.action in ('drill', 'restore', 'export'), 'Unerwartete Archivangabe.')
    check(not args.destination or args.action in ('restore', 'export', 'stage'), 'Unerwartetes Zielverzeichnis.')
    if args.action == 'keygen':
        new_key(args.key)
        return {'result': 'created'}
    check(args.vault, 'Sicherungsziel fehlt.')
    if args.action in ('restore', 'export', 'stage'):
        check(args.destination and not any(args.destination.resolve().is_relative_to(root.resolve()) for root in
              (args.vault, args.key.parent, args.source, ROOT)), 'Ein getrenntes, neues Zielverzeichnis angeben.')
    if args.action == 'stage':
        check(args.installation and args.tenant, 'Installation und Mandant angeben.')
        transfer = transfer_vault(args.vault, args.key, args.installation, args.tenant)
        with transfer.lock():
            return stage(transfer, args.destination)
    check(args.policy, 'Sicherungsprofil fehlt.')
    settings = policy(args.policy)
    for target in (args.key, args.vault):
        check(not target.resolve().is_relative_to(args.source.resolve())
              and not target.resolve().is_relative_to(ROOT), 'Ziel und Schlüssel müssen außerhalb der Installation liegen.')
    check(not args.source.resolve().is_relative_to(args.vault.resolve()), 'Quelle darf nicht im Sicherungsziel liegen.')
    vault = Vault(args.vault, args.key, settings)
    with vault.lock():
        if args.action == 'status':
            proof = vault.verified(vault.latest())
            check(proof['scope'] == scope(settings), 'Sicherungsumfang geändert. Neue Sicherung erforderlich.')
            age = time.time() - proof['snapshot']
            check(0 <= age <= settings['rpoSeconds'] and proof['recoverySeconds'] <= settings['rtoSeconds'],
                  'Wiederherstellungsnachweis ist zu alt oder außerhalb des Zeitbudgets.')
            return proof | {'ageSeconds': round(age, 3)}
        check(command([*PODMAN, 'info', '--format', '{{.Host.Security.Rootless}}']).strip() == b'true',
              'Rootless Podman erforderlich.')
        if args.action == 'tick' and (args.vault / 'latest').exists():
            latest = vault.latest()
            if (args.vault / (latest + '.ok')).exists():
                previous = vault.verified(latest)
                age = time.time() - previous['snapshot']
                if (previous['scope'] == scope(settings) and 0 <= age < settings['intervalSeconds']
                        and previous['recoverySeconds'] <= settings['rtoSeconds']):
                    return {'result': 'not-due', 'set': latest}
        if args.action in ('snapshot', 'tick'):
            name = capture(vault, args.source, args.application)
            if args.action == 'snapshot':
                return {'result': 'pending', 'set': name}
        else:
            name = args.archive or vault.latest()
        if args.action == 'export':
            check(args.tenant and args.transfer_key and args.transfer_key.resolve() != args.key.resolve()
                  and not any(args.transfer_key.resolve().is_relative_to(path.resolve())
                              for path in (args.source, ROOT, args.vault)), 'Eigenen Exportschlüssel angeben.')
            transfer = transfer_vault(args.destination, args.transfer_key, settings['installation'], args.tenant)
            vault.verified(name)
            manifest, files, _ = vault.load(name)
            check(args.tenant in manifest['tenants'] and application_id(args.application) == manifest['application'],
                  'Falscher Mandant oder Anwendungsversion.')
            with transfer.lock(), tempfile.TemporaryDirectory(prefix='craftos-export-') as scratch:
                payload = isolated(Path(scratch) / 'source', args.application, manifest, files, True, transfer)
                transfer.seal(TRANSFER, payload)
                check(transfer.open(TRANSFER)[0] == payload, 'Exportprüfung fehlgeschlagen.')
            return {'result': 'exported', 'snapshot': manifest['snapshot']}
        result = rehearse(vault, name, args.application, args.destination)
        if args.action == 'tick':
            vault.prune()
        return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('keygen', 'snapshot', 'drill', 'restore', 'tick', 'status', 'export', 'stage'))
    parser.add_argument('--key', required=True, type=Path)
    parser.add_argument('--policy', type=Path)
    parser.add_argument('--vault', type=Path)
    parser.add_argument('--source', type=Path, default=ROOT)
    parser.add_argument('--application', type=Path, default=ROOT / 'src/Host/Web/bin/Release/net10.0')
    parser.add_argument('--destination', type=Path)
    parser.add_argument('--archive')
    parser.add_argument('--tenant')
    parser.add_argument('--installation')
    parser.add_argument('--transfer-key', type=Path)
    args = parser.parse_args()
    for field in ('source', 'key', 'policy', 'vault', 'destination', 'application', 'transfer_key'):
        value = getattr(args, field)
        if value is not None:
            setattr(args, field, value.absolute())
    try:
        result = execute(args)
    except RecoveryError as error:
        print(str(error), file=sys.stderr)
        return 1
    except (InvalidTag, OSError, TypeError, ValueError, KeyError, AttributeError, IndexError, zipfile.BadZipFile,
            ElementTree.ParseError, subprocess.SubprocessError):
        print('Sicherung oder Prüfung fehlgeschlagen. Ziel, Schlüssel, Kontext und Bestandteile prüfen.', file=sys.stderr)
        return 1
    print(json.dumps(result, sort_keys=True))
    return 0


if __name__ == '__main__':
    sys.exit(main())
