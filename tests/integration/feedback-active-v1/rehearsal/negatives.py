"""All deliberate damage is confined to throwaway copies."""
import shutil
from uuid import uuid4

from prepare import HOST, MARKER, RELEASE, require
from projects import disposable, local
from recovery.source import application_id, database, sql
from recovery.vault import PORTAL_PROFILE_CURRENT, digest, encode, read_file, write_file


def unchanged_dispatch(sets, root):
    ordinary = sets.work / 'active' / HOST
    ordinary_app = ordinary.parent / RELEASE
    require(sets.cli('snapshot', source=root, tool=sets.work / 'active', reject=True)
            == 'Anwendungsprofilmarkierung ist ungültig.')
    require(sets.cli('snapshot', source=root, app=ordinary_app, reject=True)
            == 'Aktueller Feedback-Migrationsstand stimmt nicht.')
    require(not list(sets.path.iterdir()))


def before_target(sets, generation):
    manifest = generation.manifest
    original = generation.name
    rows = manifest['rows']
    missing = dict(rows)
    del missing['portal.feedback_receipt']
    profile = 'Unbekanntes aktives Portalprofil.'
    inventory = 'Unvollständiges oder unerwartetes Sicherungsinventar.'
    invalid = (
        ({'portal_profile': PORTAL_PROFILE_CURRENT}, 'Unbekanntes oder unvollständiges Portal-Sicherungsprofil.'),
        ({'portal_migrations': manifest['portal_migrations'][:-1]}, profile),
        ({'portal_migrations': manifest['portal_migrations'][::-1]}, profile),
        ({'rows': missing}, inventory),
        ({'rows': rows | {'portal.unexpected': '0|' + digest(b'[]')}}, inventory),
        ({'rows': rows | {'portal.feedback_receipt': '1|' + digest(b'[]')}}, 'Unstimmiger Zeilenfingerabdruck.'),
        ({'format': 1}, 'Ungültiges historisches Vollsicherungsmanifest.'),
    )
    for n, (update, reason) in enumerate(invalid):
        folder = sets.folder / f'invalid-{n}'
        sets.negative_copy(generation, folder, update=update)
        sets.reject_before_target(generation, folder, reason=reason)

    # Even a matching recomputed application ID cannot make an invalid
    # marker acceptable. Never launch a changed copy.
    for label in ('absent', 'changed'):
        app = sets.folder / ('bad-app-' + label)
        shutil.copytree(sets.app, app)
        marker = app / MARKER
        if label == 'absent':
            marker.unlink()
        else:
            write_file(marker, read_file(marker) + b' ', replace=True)
        folder = sets.folder / ('bad-marker-' + label)
        require(application_id(app) != manifest['application'])
        sets.negative_copy(generation, folder, update={'application': application_id(app)})
        reason = 'Anwendungsprofil nicht lesbar.' if label == 'absent' else 'Aktive Anwendungsmarkierung stimmt nicht.'
        sets.reject_before_target(generation, folder, app=app, reason=reason)

    rejected = 'Sicherung oder Prüfung fehlgeschlagen. Ziel, Schlüssel, Kontext und Bestandteile prüfen.'
    bad = sets.folder / 'wrong-context'
    sets.negative_copy(generation, bad)
    key = sets.key.parent / 'second'
    sets.cli('keygen', key=key)
    sets.reject_before_target(generation, bad, key=key, reason=rejected)
    policy = sets.folder / 'wrong-site.json'
    write_file(policy, encode(sets.vault.settings | {'installation': str(uuid4())}))
    sets.reject_before_target(generation, bad, config=policy, reason=rejected)
    data = read_file(bad / original, private=True)
    write_file(bad / original, data[:-1] + bytes([data[-1] ^ 1]), replace=True)
    sets.reject_before_target(generation, bad, reason=rejected)
    generation.confirm(sets.vault, sets.app, sets.profile)


def wrong_dumps(sets, a, b):
    later = b.confirm(sets.vault, sets.app, sets.profile)['database.dump']
    for label, dump in (('swapped', later), ('truncated', later[:-4096])):
        folder = sets.folder / ('bad-dump-' + label)
        sets.negative_copy(a, folder, alternate={'database.dump': dump})
        with disposable(sets.folder / ('failed-' + label)) as target:
            error = sets.cli('restore', vault=folder, archive=a.name, target=target, reject=True)
            require(target.exists() and not (target / 'verified.json').exists()
                    and not (target / '.craftos-dev/identity-keys').exists()
                    and not (folder / (a.name + '.ok')).exists())
            local(target, 'up')
            db = database(target)
            if label == 'swapped':
                require(error == 'Abweichung bei Datenbankzeilen oder Prüfsummen.')
                b.verify_db(db, sets.profile)
            else:
                require(error == 'Dienstaufruf fehlgeschlagen: podman'
                        and sql(db, "SELECT to_regnamespace('portal') IS NULL;") == 't')


def readiness(sets, target, db):
    # Only on the last disposable writing copy. No evidence from a rejected
    # application may be attached to the original vault.
    folder = sets.folder / 'not-ready'
    folder.mkdir(mode=0o700)
    require(sql(db, "SELECT version FROM craftos_host.capability WHERE key='foundation';") == '1')
    sql(db, "UPDATE craftos_host.capability SET version=2 WHERE key='foundation';")
    try:
        pending = sets.cli('snapshot', source=target, vault=folder)
    finally:
        sql(db, "UPDATE craftos_host.capability SET version=1 WHERE key='foundation';")
    error = sets.cli('drill', archive=pending['set'], vault=folder, reject=True)
    require('HTTP 503' in error and not (folder / (pending['set'] + '.ok')).exists())
    sets.cli('status', vault=folder, reject=True)


def stale_proof(sets, generation):
    folder = sets.folder / 'stale'
    sets.negative_copy(generation, folder)
    proof = generation.name + '.ok'
    write_file(folder / proof, read_file(sets.path / proof, private=True))
    sets.reject_before_target(generation, folder, app=sets.apps['inert'], reason='Hostversion stimmt nicht.')
    require(sets.vault.verified(generation.name)['sha256'] == generation.checksum)
