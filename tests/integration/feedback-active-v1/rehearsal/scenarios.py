"""Full rehearsal, reachable only through the rootless entry point."""
from archives import FullSets, distinct, rows
from history import known_open, matrix, once, process
from negatives import before_target, readiness, stale_proof, unchanged_dispatch, wrong_dumps
from prepare import inventory, require
from projects import installation, resources, restored
from recovery.source import application_id


def historical(sets):
    with installation(sets) as (source, db):
        generation = sets.snapshot(source, db)
        require(generation.manifest['format'] == (2 if sets.label == 'inert' else 1))
    sets.wrong_pairs(generation)
    sets.recover(generation)
    with restored(sets, generation, 'restored'):
        pass
    print('PASS genuine historical writer, exact Host and offline restore', sets.label, flush=True)


def active(sets):
    worker = sets.work / 'worker'
    with installation(sets) as (source, db):
        unchanged_dispatch(sets, source)
        once(worker, source, 'first')
        with process(worker, source, 'writer', known_open(db, 9)) as (send, expect):
            expect('ready-A')
            matrix(db, False)
            control = known_open(db, 8)
            a = sets.snapshot(source, db)
            send('sealed-A')
            expect('ready-B')
            matrix(db, True)
            require(control == known_open(db, 8))
            b = sets.snapshot(source, db)
            distinct(a, b)
            send('sealed-B')
        b.verify_db(db, sets.profile)
    print('PASS distinct authenticated A/B sets, old writer and source stopped', flush=True)

    require(sets.cli('status', tool=sets.work / 'active', reject=True)
            == 'Unbekanntes oder unvollständiges Portal-Sicherungsprofil.')
    before_target(sets, a)
    wrong_dumps(sets, a, b)
    for generation, later, name in ((a, False, 'A'), (b, True, 'B')):
        sets.wrong_pairs(generation)
        sets.recover(generation)
        with restored(sets, generation, name) as (target, db):
            matrix(db, later)
            require(control == known_open(db, 8))
            once(worker, target, 'verify')
            generation.verify_db(db, sets.profile)
        print('PASS offline drill, restore and denial of all old links', name, flush=True)
    stale_proof(sets, b)

    # A alone cannot know a later consumption. The test deliberately held
    # case 8 open in both generations. No iteration over pending rows.
    with restored(sets, a, 'writing-copy') as (target, db):
        matrix(db, False)
        require(control == known_open(db, 8))
        once(worker, target, 'replace-known-open', control)
        matrix(db, False, replaced=True)
        after = rows(db, sets.profile)
        require(after.keys() == a.manifest['rows'].keys())
        require({k for k, value in after.items() if value != a.manifest['rows'][k]} == {
            'portal.feedback_invitation', 'portal.feedback_terminal_claim',
            'portal.feedback_receipt', 'portal.case_rating'})
        once(worker, target, 'verify')
        require(rows(db, sets.profile) == after)
        readiness(sets, target, db)
        require(rows(db, sets.profile) == after)
    for generation in (a, b):
        generation.confirm(sets.vault, sets.app, sets.profile)
        require(sets.vault.verified(generation.name)['sha256'] == generation.checksum)
    print('PASS deliberate replacement of case 8 only, repeat, restart and original checksums', flush=True)


def rehearse(work, apps):
    require(len(set(map(application_id, apps.values()))) == len(apps) == 4)
    built = [*apps.values(), work / 'reader', work / 'worker']
    fixed = [inventory(path) for path in built]
    before = resources()
    try:
        for label in ('legacy', 'three', 'inert', 'active'):
            sets = FullSets(work, apps, label)
            if label == 'active':
                active(sets)
            else:
                historical(sets)
            require(fixed == [inventory(path) for path in built])
            require(resources() == before)
    finally:
        require(resources() == before)
