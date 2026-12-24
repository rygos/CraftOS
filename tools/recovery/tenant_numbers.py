"""Validate recorded portable business-number history without reconstructing missing claims."""
from datetime import datetime
import re
from uuid import UUID

from .vault import check

MAX = 999999999999
LIMIT = MAX + 1
CRM = ('crm.number_series_edition', 'crm.number_series_floor',
       'crm.customer_number_claim', 'crm.property_number_claim')
ASSEMBLY = ('catalog.assembly_number_edition', 'catalog.assembly_number_floor',
            'catalog.assembly_number_claim')


def require(condition):
    check(condition, 'Geschützte Nummernhistorie ist unvollständig oder widersprüchlich.')


def natural(value, minimum=1, maximum=2**63 - 1):
    require(type(value) is int and minimum <= value <= maximum)
    return value


def identifier(value, optional=False):
    if optional and value is None:
        return None
    require(isinstance(value, str) and str(UUID(value)) == value and UUID(value).int != 0)
    return value


def timestamp(value):
    require(isinstance(value, str))
    result = datetime.fromisoformat(value)
    require(result.utcoffset() is not None)
    return result


def keyed(rows, key):
    result = {}
    for row in rows:
        k = key(row)
        require(k not in result)
        result[k] = row
    return result


def shape(row, fields):
    require(set(row) == set(fields.split()) | {'tenant_id'})


def pattern_ok(pattern, digits, assembly):
    natural(digits, 1, 12)
    grammar = r'[A-Z0-9][A-Z0-9_./-]{0,47}' if assembly else r'[A-Z0-9][A-Z0-9_.-]{0,31}'
    require(isinstance(pattern, str) and len(pattern) <= 40 and pattern.count('{NR}') == 1
            and re.fullmatch(grammar, pattern.replace('{NR}', str(MAX))) is not None)


def format_number(pattern, digits, sequence):
    return pattern.replace('{NR}', str(sequence).zfill(digits))


def exact(pattern, digits, number):
    prefix, suffix = pattern.split('{NR}')
    if not number.startswith(prefix) or not number.endswith(suffix) or len(number) <= len(prefix) + len(suffix):
        return None
    value = number[len(prefix):len(number) - len(suffix)]
    if not re.fullmatch(r'[0-9]{1,12}', value):
        return None
    sequence = int(value)
    return sequence if 1 <= sequence <= MAX and format_number(pattern, digits, sequence) == number else None


def number_ok(number, assembly):
    grammar = r'[A-Z0-9][A-Z0-9_./-]{0,47}' if assembly else r'[A-Z0-9][A-Z0-9_.-]{0,31}'
    require(isinstance(number, str) and re.fullmatch(grammar, number) is not None)


def crm_structure(data):
    customers = keyed(data['crm.customer'], lambda row: identifier(row['id']))
    properties = keyed(data['crm.property'], lambda row: identifier(row['id']))
    contacts = keyed(data['crm.contact'], lambda row: identifier(row['id']))
    for rows in (customers, properties):
        keyed(rows.values(), lambda row: row['number'])
        for row in rows.values():
            number_ok(row['number'], False)
            natural(row['revision'])
    for row in customers.values():
        identifier(row['creator_id'])
    require(all(identifier(row['customer_id']) in customers for row in properties.values()))
    links = keyed(data['crm.import_link'], lambda row: (row['origin'], row['kind'], row['reference']))
    for row in links.values():
        identifier(row['actor_id'])
        require(row['origin'] in ('craftos', 'tooltime') and isinstance(row['reference'], str) and
                1 <= len(row['reference']) <= 120 and row['reference'].strip())
        if row['kind'] == 'customer':
            require(identifier(row['customer_id']) in customers and row['contact_id'] is None)
        else:
            require(row['kind'] == 'contact' and row['customer_id'] is None and identifier(row['contact_id']) in contacts)
    return customers, properties, links


def crm_history(data, structure):
    customers, properties, imports = structure
    editions = data[CRM[0]]
    floors = data[CRM[1]]
    for row in editions:
        shape(row, 'kind revision mode pattern digits start_floor actor_id reason occurred_at')
        require(row['kind'] in ('customer', 'property') and row['mode'] in ('manual', 'automatic'))
        natural(row['revision'])
        natural(row['start_floor'], 1, LIMIT if row['mode'] == 'manual' else MAX)
        identifier(row['actor_id'])
        timestamp(row['occurred_at'])
        require(isinstance(row['reason'], str) and 1 <= len(row['reason']) <= 240 and row['reason'].strip())
        pattern_ok(row['pattern'], row['digits'], False)
    keyed(editions, lambda r: (r['kind'], r['revision']))
    for row in floors:
        shape(row, 'kind revision next')
        require(row['kind'] in ('customer', 'property'))
        natural(row['revision'])
        natural(row['next'], 1, LIMIT)
    by_kind = keyed(floors, lambda r: r['kind'])
    imports_for_customer = {(r['customer_id'], r['actor_id']) for r in imports.values() if r['kind'] == 'customer'}
    for kind, table, roots in zip(('customer', 'property'), CRM[2:], (customers, properties)):
        claims = keyed(data[table], lambda r: r['number'])
        subject = kind + '_id'
        current = sorted((r for r in editions if r['kind'] == kind), key=lambda r: r['revision'])
        require([r['revision'] for r in current] == list(range(1, len(current) + 1)))
        require(all(a['start_floor'] <= b['start_floor'] for a, b in zip(current, current[1:])))
        final = by_kind.get(kind)
        require(bool(current) == (final is not None))
        if final:
            require(final['revision'] == len(current) and final['next'] >= current[-1]['start_floor'])
        subjects = {}
        sequences = set()
        known_automatic = {}
        for row in claims.values():
            shape(row, f'number {subject} origin actor_id occurred_at kind sequence edition')
            number_ok(row['number'], False)
            root = identifier(row[subject])
            require(root in roots and row['kind'] == kind)
            subjects.setdefault(root, []).append(row)
            origin = row['origin']
            require(origin in ('legacy_current', 'manual', 'automatic', 'import') and
                    (origin != 'import' or kind == 'customer'))
            require((origin == 'legacy_current') == (row['actor_id'] is None))
            identifier(row['actor_id'], optional=True)
            timestamp(row['occurred_at'])
            if origin == 'automatic':
                revision = natural(row['edition'], 1, len(current))
                sequence = natural(row['sequence'], 1, MAX)
                edition = current[revision - 1]
                upper = current[revision]['start_floor'] if revision < len(current) else final['next']
                require(edition['mode'] == 'automatic' and edition['start_floor'] <= sequence < upper
                        and format_number(edition['pattern'], edition['digits'], sequence) == row['number']
                        and sequence not in sequences)
                sequences.add(sequence)
                known_automatic.setdefault(revision, []).append(row['number'])
                if kind == 'customer':
                    require(roots[root]['creator_id'] == row['actor_id'])
            else:
                require(row['sequence'] is None and row['edition'] is None)
                if origin == 'import':
                    require(roots[root]['creator_id'] == row['actor_id'] and
                            (root, row['actor_id']) in imports_for_customer)
            if final:
                matched = exact(current[-1]['pattern'], current[-1]['digits'], row['number'])
                require(matched is None or matched < final['next'])
        # A recorded automatic claim pins its edition; therefore it is
        # known to precede every later configuration, whose start scanned all
        # existing claims in the new format. CRM does not record an exact
        # fence for manual/import events: do not infer their order from clocks.
        earlier = []
        for edition in current:
            require(all((value := exact(edition['pattern'], edition['digits'], number)) is None
                        or value < edition['start_floor'] for number in earlier))
            earlier.extend(known_automatic.get(edition['revision'], ()))
        for root, entity in roots.items():
            number_ok(entity['number'], False)
            require(entity['number'] in claims and claims[entity['number']][subject] == root)
            origins = [row['origin'] for row in subjects[root]]
            if kind == 'property' or 'automatic' in origins:
                require(len(origins) == 1)
            require(len(origins) <= entity['revision'] and
                    origins.count('legacy_current') <= 1 and origins.count('import') <= 1 and
                    not ('legacy_current' in origins and 'import' in origins))
            if kind == 'customer' and all(origin == 'manual' for origin in origins):
                # New manual roots originally receive a creator claim. Later
                # amendments can have different actors; do not infer order.
                require(any(row['actor_id'] == entity['creator_id'] for row in subjects[root]))


def assembly_structure(data):
    heads = keyed(data['catalog.assembly_head'], lambda r: identifier(r['id']))
    keyed(heads.values(), lambda r: r['number'])
    versions = keyed(data['catalog.assembly_version'], lambda r: identifier(r['id']))
    keyed(versions.values(), lambda r: (r['assembly_id'], r['revision']))
    revisions = {}
    for row in versions.values():
        root = identifier(row['assembly_id'])
        require(root in heads)
        revisions.setdefault(root, []).append(natural(row['revision']))
    require(set(revisions) == set(heads) and
            all(sorted(values) == list(range(1, len(values) + 1)) for values in revisions.values()))
    bases = keyed(data['catalog.price_basis'], lambda row: identifier(row['variant_id']))
    packs = keyed(data['catalog.pack_unit'], lambda row: (identifier(row['variant_id']), row['code']))
    require(all(head['variant_id'] is None or identifier(head['variant_id']) in bases for head in heads.values()))
    for row in keyed(data['catalog.assembly_part'], lambda row: (row['edition_id'], row['position'])).values():
        require(identifier(row['edition_id']) in versions)
        natural(row['position'], 1, 100)
        if row['variant_id'] is not None:
            require((identifier(row['variant_id']), row['pack']) in packs and row['child_edition_id'] is None)
        else:
            require(row['pack'] is None and identifier(row['child_edition_id']) in versions and
                    row['child_edition_id'] != row['edition_id'])
    for row in keyed(data['catalog.time_sample'], lambda row: (row['edition_id'], row['position'])).values():
        require(identifier(row['edition_id']) in versions)
        natural(row['position'], 1, 50)
    for row in heads.values():
        number_ok(row['number'], True)
        require(row['kind'] in ('service', 'kit', 'package'))
        identifier(row['actor_id'])
        timestamp(row['occurred_at'])
    return heads, versions


def assembly_history(data, structure):
    heads, versions = structure
    claims = keyed(data[ASSEMBLY[2]], lambda r: identifier(r['id']))
    keyed(claims.values(), lambda r: r['head_id'])
    keyed(claims.values(), lambda r: r['number'])
    keyed((r for r in claims.values() if r['request_id'] is not None),
          lambda r: (identifier(r['actor_id']), identifier(r['request_id'])))
    editions = keyed(data[ASSEMBLY[0]], lambda r: natural(r['revision']))
    history = {}
    for row in heads.values():
        marker = identifier(row['number_claim_id'], optional=True)
        if marker is None:
            history[row['id']] = row['number']
        else:
            require(marker in claims and claims[marker]['head_id'] == row['id'])
    events = keyed([('edition', row) for row in editions.values()] +
                   [('claim', row) for row in claims.values()], lambda item: natural(item[1]['fence_revision']))
    require(sorted(events) == list(range(1, len(events) + 1)))
    floor = 1
    revision = None
    active = None
    automatic_sequences = set()
    for fence in range(1, len(events) + 1):
        category, row = events[fence]
        require(natural(row['prior_fence'], 0) == fence - 1
                and natural(row['prior_floor'], 1, LIMIT) == floor)
        occurred = timestamp(row['occurred_at'])
        identifier(row['actor_id'])
        identifier(row['membership_id'])
        next_floor = floor
        if category == 'edition':
            shape(row, 'revision previous_revision mode pattern digits requested_first historical_maximum '
                       'prior_fence fence_revision prior_floor next_floor actor_id membership_id reason occurred_at')
            if row['previous_revision'] is not None:
                natural(row['previous_revision'])
            if row['historical_maximum'] is not None:
                natural(row['historical_maximum'], 1, MAX)
            require(row['previous_revision'] == revision and row['revision'] == (revision or 0) + 1
                    and row['mode'] in ('manual', 'automatic'))
            pattern_ok(row['pattern'], row['digits'], True)
            reason = row['reason']
            require(isinstance(reason, str) and 1 <= len(reason) <= 240 and reason.strip() == reason
                    and not re.search(r'[\x00-\x1f\x7f]', reason))
            first = row['requested_first']
            if first is not None:
                natural(first, floor, MAX)
            matched = max((value for number in history.values()
                           if (value := exact(row['pattern'], row['digits'], number)) is not None), default=None)
            require(row['historical_maximum'] == matched)
            next_floor = max(floor, first or floor, (matched or 0) + 1)
            require(row['mode'] == 'manual' or next_floor <= MAX)
            revision, active = row['revision'], row
        else:
            shape(row, 'id head_id number kind actor_id membership_id first_version_id first_revision origin '
                       'settings_revision sequence_value request_id prior_fence fence_revision prior_floor next_floor occurred_at')
            head = heads.get(identifier(row['head_id']))
            first = versions.get(identifier(row['first_version_id']))
            require(head is not None and first is not None and row['head_id'] not in history)
            require(head['number_claim_id'] == row['id'] and
                    all(head[key] == row[key] for key in ('number', 'kind', 'actor_id')) and
                    first['assembly_id'] == row['head_id'] and first['actor_id'] == row['actor_id'] and
                    natural(row['first_revision'], 1, 1) == first['revision'] and
                    timestamp(head['occurred_at']) <= occurred and timestamp(first['occurred_at']) <= occurred)
            if row['settings_revision'] is not None:
                natural(row['settings_revision'])
            require(row['settings_revision'] == revision and
                    row['origin'] == (active['mode'] if active else 'manual'))
            identifier(row['request_id'], optional=True)
            if row['origin'] == 'automatic':
                sequence = natural(row['sequence_value'], 1, MAX)
                require(active is not None and row['request_id'] is not None and sequence == floor
                        and sequence not in automatic_sequences and
                        format_number(active['pattern'], active['digits'], sequence) == row['number'])
                automatic_sequences.add(sequence)
                next_floor = floor + 1
            else:
                require(row['sequence_value'] is None)
                if active:
                    matched = exact(active['pattern'], active['digits'], row['number'])
                    next_floor = max(floor, (matched or 0) + 1)
            history[row['head_id']] = row['number']
        require(natural(row['next_floor'], floor, LIMIT) == next_floor)
        floor = next_floor
    require(set(history) == set(heads))
    current = data[ASSEMBLY[1]]
    require(len(current) == (1 if events else 0))
    if current:
        row = current[0]
        shape(row, 'settings_revision fence_revision next_value')
        if row['settings_revision'] is not None:
            natural(row['settings_revision'])
        require(row['settings_revision'] == revision and
                natural(row['fence_revision']) == len(events) and natural(row['next_value'], 1, LIMIT) == floor)
