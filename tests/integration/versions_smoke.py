"""Version history, isolated recognition and local Office handoff on a real HTTP and S3 fixture."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import subprocess
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4
from zipfile import ZipFile, ZIP_DEFLATED

from document_scanner import MARKER
from tenancy_smoke import client


def fixture_scan(label, device='pnggray'):
    if label not in ('HALLE NORD 472', 'HALLE WEST 835', 'HALLE OST 586', ''):
        raise ValueError('Unknown test label')
    page = f"""%!PS
<< /PageSize [800 220] >> setpagedevice
/Helvetica-Bold findfont 62 scalefont setfont
40 80 moveto
({label}) show
showpage
"""
    return subprocess.run(['gs', '-q', '-dSAFER', '-dBATCH', '-dNOPAUSE', '-r100', '-sDEVICE=' + device,
                           '-sOutputFile=-', '-'], input=page.encode(), capture_output=True, check=True, timeout=10).stdout


def office_file(text, extra=None):
    output = BytesIO()
    mime = 'application/vnd.oasis.opendocument.text'
    office = 'urn:oasis:names:tc:opendocument:xmlns:office:1.0'
    manifest = 'urn:oasis:names:tc:opendocument:xmlns:manifest:1.0'
    body = f"""<office:document-content xmlns:office="{office}" office:version="1.3"
        xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0">
        <office:body><office:text><text:p>{text}</text:p></office:text></office:body></office:document-content>"""
    with ZipFile(output, 'w') as package:
        package.writestr('mimetype', mime)
        package.writestr('content.xml', body, compress_type=ZIP_DEFLATED)
        package.writestr('META-INF/manifest.xml', f"""<manifest:manifest xmlns:manifest="{manifest}" manifest:version="1.3">
            <manifest:file-entry manifest:full-path="/" manifest:media-type="{mime}"/>
            <manifest:file-entry manifest:full-path="content.xml" manifest:media-type="text/xml"/>
            </manifest:manifest>""")
        if extra:
            package.writestr(extra, 'plain test entry')
    return output.getvalue()


def verify_versions(base, accounts, sql, require, processor_path, scanner_path):
    call = client(base, accounts)

    def post(path, body=None, expected=200, account='a'):
        return call(account, path, method='POST', body=body or {}, expected=expected)

    def download(path):
        request = Request(base + '/api/v1/tenants' + path + '/content',
                          headers={'Authorization': 'Bearer ' + (accounts / 'a').read_text().strip()})
        with build_opener(ProxyHandler({})).open(request, timeout=5) as response:
            assert response.headers.get_content_disposition() == 'attachment'
            assert 'no-store' in response.headers['Cache-Control']
            return response.read()

    tid = post('', {'requestId': str(uuid4()), 'name': 'Projektunterlagen'}, 201)['id']
    root = '/' + tid
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    call('a', root + '/permissions/members/' + peer, method='PUT',
         body={'membershipId': member['membershipId'], 'revision': 0, 'roleIds': [], 'allow': [
             'crm.customers.read', 'documents.files.read', 'documents.team.read'], 'deny': []})
    customer = post(root + '/crm/customers', {'requestId': str(uuid4()), 'customer': {
        'number': 'M14', 'kind': 'private', 'name': 'Montagekontor'}}, 201)['customer']['id']
    files = root + '/documents'

    def upload(kind, content, title='Plan'):
        return post(files, {'title': title, 'links': {'customerId': customer}, 'fileName': 'Anlage.' + kind,
                            'format': kind, 'content': b64encode(content).decode(), 'team': True})

    def submit(entry, data, reason='Plan korrigiert'):
        current = entry['file']
        name = f"CraftOS-{current['id']}.odt" if current['format'] == 'odt' else current['fileName']
        return {'revision': entry['revision'], 'parentId': current['id'], 'format': current['format'],
                'fileName': name, 'reason': reason, 'content': b64encode(data).decode()}

    north, west = fixture_scan('HALLE NORD 472'), fixture_scan('HALLE WEST 835')
    first = upload('png', north)
    path = files + '/' + first['id']
    versions = path + '/versions'
    one = versions + '/' + first['file']['id']
    require(first['canEdit'] and first['file']['version'] == 1 and first['file']['parentId'] is None,
            'First released original is editable only through an explicit successor')
    call('a', one + '/ocr', expected=404)
    post(one + '/ocr', account='b', expected=403)
    result = post(one + '/ocr')
    require(result['text'] == 'HALLE NORD 472' and 0 <= result['confidence'] <= 100 and result['pages'] == 1
            and result['digest'] == sha256(north).hexdigest() and result['versionId'] == first['file']['id']
            and result['engine'].startswith('tesseract ') and result == post(one + '/ocr'),
            'The same German and English OCR job returns one immutable digest-bound result')
    assigned = post(path + '/classification', {'revision': 1, 'category': 'report', 'documentDate': '2020-01-03'})
    require(len(call('a', files + '/reminders')['items']) == 1, 'Old document is due before its replacement')
    post(versions, submit(first, west), 409)
    edit = submit(assigned, west)
    post(versions, edit, 403, 'b')
    post(versions, edit | {'parentId': str(uuid4())}, 409)
    post(versions, edit | {'reason': '  '}, 400)
    post(versions, submit(assigned, north), 400)
    with ThreadPoolExecutor(2) as pool:
        result_codes = sorted(pool.map(lambda _: post(versions, edit, None), range(2)))
    second = call('a', path)
    two = versions + '/' + second['file']['id']
    require(result_codes == [200, 409] and second['file']['parentId'] == first['file']['id']
            and second['revision'] == 3 and second['file']['version'] == 2 and second['category'] is None
            and not call('a', files + '/reminders')['items'],
            'Two parallel successors release once and reset the previous classification in the same commit')
    call('a', two + '/ocr', expected=404)
    later = post(two + '/ocr')
    require(later['text'] == 'HALLE WEST 835' and later == call('a', two + '/ocr')
            and later['digest'] == sha256(west).hexdigest() and call('a', one + '/ocr') == result
            and download(one) == north and download(two) == west and download(path) == west,
            'Both scan versions keep different text and their own original bytes')
    page = call('a', versions)
    require([v['file']['version'] for v in page['items']] == [2, 1] and page['before'] is None
            and all(v['recognized'] for v in page['items']) and call('a', versions + '?before=2')['items'] == page['items'][1:]
            and call('b', one + '/ocr') == result and not call('b', path)['canEdit'],
            'History in descending order supports a strict cursor and read-only team access')
    call('a', versions + '?before=0', expected=400)
    blank = fixture_scan('')
    third = post(versions, submit(second, blank, 'Leerseite'))
    three = versions + '/' + third['file']['id']
    post(three + '/ocr', expected=400)
    call('a', three + '/ocr', expected=404)
    require(download(three) == blank and download(path) == blank and call('a', two + '/ocr') == later,
            'Unrecognizable input cannot replace another version or remove its own original')
    pdf = fixture_scan('HALLE OST 586', 'pdfwrite')
    sheet = upload('pdf', pdf)
    sheet_path = files + '/' + sheet['id'] + '/versions/' + sheet['file']['id']
    call('a', versions + '/' + sheet['file']['id'] + '/content', expected=404)
    call('a', versions + '/' + sheet['file']['id'] + '/ocr', expected=404)
    processor = Path(processor_path)
    parked = processor.with_suffix('.paused')
    processor.rename(parked)
    try:
        post(sheet_path + '/ocr', expected=503)
        require(download(sheet_path) == pdf and call('a', one + '/ocr') == result,
                'Missing worker preserves the PDF and previously recognized text')
        waiting = upload('odt', office_file('Technischer Stand'))
        require(waiting['file']['state'] == 'unavailable', 'Office input is unavailable while package validation is offline')
    finally:
        parked.rename(processor)
    require(post(sheet_path + '/ocr')['text'] == 'HALLE OST 586', 'PDF rasterization passes the page to the isolated OCR engine')
    document = upload('odt', office_file('Vereinbarung'), 'Vereinbarung')
    office = files + '/' + document['id']
    original = document['file']['id']
    handoff = office + '/versions/' + original
    with ZipFile(BytesIO(download(handoff))) as opened:
        require(b'Vereinbarung' in opened.read('content.xml'), 'Office returns a readable private ODT package for editing')
    post(handoff + '/ocr', expected=400)
    edited = office_file('Vereinbarung zu Halle 7')
    office_edit = submit(document, edited, 'Anlage ergänzt')
    post(office + '/versions', office_edit | {'fileName': 'OhneZuordnung.odt'}, 409)
    changed = post(office + '/versions', office_edit)
    post(office + '/versions', submit(document, office_file('Parallele Fassung')), 409)
    require(changed['file']['parentId'] == original and changed['file']['version'] == 2
            and changed['file']['fileName'] == document['file']['fileName'] and download(office) == edited
            and download(handoff) != edited, 'Office handoff links one new version and refuses a stale return')
    for data in [office_file('Text', 'extra.txt'), office_file('Text', 'Basic/empty.xml'), b'PK\x03\x04unvollstaendig']:
        invalid = post(office + '/versions', submit(changed, data))
        require(invalid['file']['state'] == 'rejected' and download(office) == edited
                and len(call('a', office + '/versions')['items']) == 2,
                'Unsupported Office package cannot displace the current approved copy')
        call('a', office + '/versions/' + invalid['file']['id'] + '/content', expected=404)
    note = upload('txt', b'Erster Stand')
    note_path = files + '/' + note['id']
    refused = post(note_path + '/versions', submit(note, MARKER))
    require(refused['file']['state'] == 'rejected' and download(note_path) == b'Erster Stand'
            and call('b', note_path)['file']['id'] == note['file']['id'],
            'A failed scanner check keeps the approved file available to readers')
    daemon = Path(scanner_path)
    parked = daemon.with_suffix('.paused')
    daemon.rename(parked)
    try:
        suspended = post(note_path + '/versions', submit(note, b'Zweiter Stand'))
        pending = note_path + '/versions/' + suspended['file']['id']
        require(suspended['file']['state'] == 'unavailable' and call('a', note_path)['incoming']
                and call('a', note_path + '?intake=true')['file'] == suspended['file'] and download(note_path) == b'Erster Stand',
                'A suspended successor stays in the owner intake while its predecessor remains readable')
        call('a', pending + '/content', expected=404)
        call('a', pending + '/ocr', expected=404)
        post(note_path + '/versions', submit(note, b'Dritter Stand'), 409)
        post(note_path + '/retry', expected=409)
        post(note_path + '/versions/' + refused['file']['id'] + '/retry', expected=409)
    finally:
        parked.rename(daemon)
    confirmed = post(pending + '/retry')
    require(confirmed['file']['parentId'] == note['file']['id'] and not confirmed['incoming']
            and confirmed['file']['version'] == 3 and download(note_path) == b'Zweiter Stand'
            and download(note_path + '/versions/' + note['file']['id']) == b'Erster Stand',
            'Only an explicit retry can release the exact pending version without recycling numbers')
    post(pending + '/retry', expected=409)
    daemon.rename(parked)
    try:
        extra = post(note_path + '/versions', submit(confirmed, b'Stand zur Pruefung'))
        require(extra['file']['state'] == 'unavailable' and call('a', note_path)['incoming'],
                'Full recovery includes a pending edit while tenant transfer excludes its lock')
    finally:
        parked.rename(daemon)
    require(sql("SELECT count(*) FROM documents.recognized_text", role='craftos_host_runtime').stdout.splitlines()[-1] == '0',
            'Unscoped runtime cannot read OCR results')
    outsider = post('', {'requestId': str(uuid4()), 'name': 'Andere Baustelle'}, 201)['id']
    checks = [call('a', route.replace(root, '/' + outsider), expected=None)
              for route in (versions, one + '/content', one + '/ocr')]
    require(checks == [404, 404, 404], 'Version and text routes do not cross tenant boundaries')
