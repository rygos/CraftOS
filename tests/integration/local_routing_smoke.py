"""Exercise the actual optional OSRM service on the lab's private loopback network."""

import json
import os
from pathlib import Path
import re
import subprocess


def record_image(cli, router):
    """Tie both the scanner input and the OSRM binary to the already verified live container."""
    target = os.environ.get('CRAFTOS_ROUTING_IMAGE_RECORD')
    if not target:
        return
    image = subprocess.check_output([*cli, 'inspect', '--format', '{{.Image}}', router],
                                    text=True, timeout=10).strip()
    if not re.fullmatch(r'(?:sha256:)?[0-9a-f]{64}', image):
        raise RuntimeError('Missing immutable routing image ID')
    metadata, = json.loads(subprocess.check_output([*cli, 'image', 'inspect', image], timeout=15))
    if __package__:
        from .routing_binary import evidence_hash, inspect_native
    else:
        from routing_binary import evidence_hash, inspect_native
    docs = Path(target).with_suffix('.native')
    digest, closure = inspect_native(cli, router, docs)
    with Path(target).open('x', encoding='utf-8') as output:
        json.dump({'image': image, 'layers': metadata['RootFS']['Layers'],
                   'osrm': digest, 'libraries': closure, 'buildEvidenceSha256': evidence_hash(docs)}, output)
    print(f'ok - routing image={image} osrm-routed sha256={digest}', flush=True)


def inspect_routing(call, owner, member, tenant, enabled, browser, address, *, lab=None):
    company, = call(None, f'/{tenant}/organization/search', method='POST',
                    body={'query': ''}, access=owner)['items']
    root = f"/{tenant}/scheduling/companies/{company['id']}"
    target = root + '/routes/local'
    call(None, target, access=member, expected=403)
    profile = call(None, target, access=owner)
    if not enabled:
        if profile != {'version': None, 'addresses': []}:
            raise RuntimeError('Fresh default lab unexpectedly enabled routing')
        call(None, target, method='POST', access=owner, body={'day': '2031-04-17', 'stops': []}, expected=503)
        print('ok - OSRM disabled after fresh lab restart', flush=True)
        return
    if profile['version'] != 'monaco-2026-01' or len(profile['addresses']) != 3:
        raise RuntimeError('Expected three distinct public OSM addresses')

    def stop(label, street, number):
        return {'window': {'stop': label, 'earliestStart': '08:00' if label == 'A' else '08:30',
                           'latestEnd': '08:30' if label == 'A' else '09:45', 'serviceMinutes': 15},
                'address': {'postcode': '98000', 'street': street, 'houseNumber': number}}

    a = stop('A', 'Place du Campanin', '3')
    b = stop('B', 'Avenue du Port', '11')
    c = stop('C', 'Route de la Piscine', '54')
    day = '2031-04-17'
    book = root + '/appointments?from=' + day + '&days=1'
    before = call(None, book, access=owner)

    def check(stops, status=200, account=owner):
        return call(None, target, method='POST', access=account, body={'day': day, 'stops': stops}, expected=status)

    check([a, b, c], 403, member)
    check([a, b | {'url': 'https://invalid.example'}], 400)
    check([a, b | {'address': b['address'] | {'customer': 'unzulässig'}}], 400)
    tight = b | {'window': b['window'] | {'latestEnd': '09:00'}}
    for stops, order, travel, total, wait in [
            ([a, b, c], 'ACB', [0, 116.6, 121.2], 237.8, 783.4),
            ([a, tight, c], 'ABC', [0, 195.1, 44.8], 239.9, 704.9),
            ([a, b | {'address': a['address']}], 'AB', [0, 0], 0, 900)]:
        result = check(stops)
        plan = result['plan']
        if (result['source'] != profile['version'] or result['state'] != 'complete' or not plan
                or ''.join(v['stop'] for v in plan['visits']) != order
                or [v['travelSeconds'] for v in plan['visits']] != travel
                or plan['travelSeconds'] != total or plan['waitSeconds'] != wait):
            raise RuntimeError('Unexpected directed OSRM itinerary or time window')
    for candidate, state in [(stop('B', "Avenue d'Ostende", '12'), 'invalid'),
                             (stop('B', 'Place du Campanin', '9999'), 'missing')]:
        if check([a, candidate]) != {'source': profile['version'], 'state': state, 'plan': None}:
            raise RuntimeError('Missing or ambiguous address returned a proposal')
    if browser:
        run = subprocess.run(['node', 'lab-routing.ts'], cwd=Path(__file__).resolve().parents[1] / 'e2e',
                             timeout=60, input=json.dumps({'address': address, 'owner': owner}), text=True,
                             stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                             env={k: os.environ[k] for k in ('HOME', 'PATH', 'PLAYWRIGHT_BROWSERS_PATH')
                                  if k in os.environ})
        if run.returncode:
            raise RuntimeError(f'Local routing Chromium check failed in stage {run.returncode}')
    if lab:
        # Use the already verified, isolated local CLI. Stop only this run's labelled sidecar.
        name, show = lab
        cli = show[:show.index('exec')]
        router = name + '-osrm'
        label = '{{index .Config.Labels "org.craftos.lab"}}'
        found = subprocess.check_output([*cli, 'inspect', '--format', label, router], text=True, timeout=10)
        if found.strip() != name:
            raise RuntimeError('Unexpected routing container owner')
        if __package__:
            from .regional_graph_proof import inspect_regional_proof
        else:
            from regional_graph_proof import inspect_regional_proof
        inspect_regional_proof(cli, router)
        record_image(cli, router)
        subprocess.run([*cli, 'stop', '--time', '5', router], check=True, timeout=15, stdout=subprocess.DEVNULL)
        if check([a, b, c]) != {'source': profile['version'], 'state': 'unavailable', 'plan': None}:
            raise RuntimeError('OSRM outage produced a stale or estimated proposal')
        print('ok - actual OSRM outage returned no itinerary', flush=True)
    if call(None, book, access=owner) != before:
        raise RuntimeError('Local routing changed appointments')
    print('ok - local OSM + OSRM 26.5.0, directed ACB 237.8s / ABC 239.9s, duplicate destination, '
          'scope, ambiguity, no booking' + (', Chromium' if browser else ''), flush=True)
