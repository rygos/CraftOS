"""Single-use document processor, invoked only inside the private Bubblewrap environment."""
from io import BytesIO
import json
from pathlib import Path
import re
import resource
import runpy
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

ODT = 'application/vnd.oasis.opendocument.text'
OFFICE = '{urn:oasis:names:tc:opendocument:xmlns:office:1.0}'
MANIFEST = '{urn:oasis:names:tc:opendocument:xmlns:manifest:1.0}'
MEMBERS = {'mimetype', 'content.xml', 'styles.xml', 'settings.xml', 'meta.xml', 'manifest.rdf',
           'META-INF/manifest.xml', 'Thumbnails/thumbnail.png', 'Configurations2/'}
BLOCKED = {'script', 'event-listeners', 'event-listener', 'form', 'forms', 'object', 'object-ole',
           'applet', 'plugin', 'floating-frame', 'section-source', 'file-source', 'database-source',
           'encryption-data', 'image-map', 'execute-macro', 'binary-data', 'include', 'data-pilot-table'}


def safe_xml(data):
    text = data.decode('utf-8-sig')
    if '\0' in text or '<!' in text or '<?' in text.removeprefix('<?xml '):
        raise ValueError
    root = ET.fromstring(text)
    for node in root.iter():
        local = node.tag.split('}')[-1].lower()
        if (local in BLOCKED or local.startswith(('dde-', 'database-', 'script-'))
                or (local == 'scripts' and (len(node) or (node.text or '').strip()))):
            raise ValueError
        for key, value in node.attrib.items():
            name = key.split('}')[-1].lower()
            if (name in ('href', 'src', 'macro-name', 'script', 'formula', 'connection-resource', 'action')
                    or value.lstrip().lower().startswith(('file:', 'javascript:', 'vnd.sun.star.script:'))):
                raise ValueError
    return root


def validate_odt(data):
    # No archive member is extracted or dispatched by its supplied filename.
    with zipfile.ZipFile(BytesIO(data)) as package:
        members = package.infolist()
        names = {m.filename for m in members}
        if (not members or len(names) != len(members) or not names <= MEMBERS
                or not {'mimetype', 'content.xml', 'META-INF/manifest.xml'} <= names
                or members[0].filename != 'mimetype' or members[0].header_offset != 0
                or members[0].compress_type != zipfile.ZIP_STORED or package.comment
                or sum(m.file_size for m in members) > 8388608):
            raise ValueError
        xml = {}
        for member in members:
            if (member.flag_bits & 1 or member.compress_type not in (zipfile.ZIP_STORED, zipfile.ZIP_DEFLATED)
                    or member.orig_filename != member.filename or member.file_size > 4194304):
                raise ValueError
            item = package.read(member)
            if member.filename == 'mimetype' and item != ODT.encode():
                raise ValueError
            if member.filename.endswith(('.xml', '.rdf')):
                xml[member.filename] = safe_xml(item)
            if member.is_dir() and item:
                raise ValueError
            if member.filename.endswith('.png') and not item.startswith(b'\x89PNG\r\n\x1a\n'):
                raise ValueError
        document = xml['content.xml']
        manifest = xml['META-INF/manifest.xml']
        if (document.tag != OFFICE + 'document-content'
                or document.find(OFFICE + 'body/' + OFFICE + 'text') is None
                or manifest.tag != MANIFEST + 'manifest'):
            raise ValueError
        listed = {}
        for entry in manifest.findall(MANIFEST + 'file-entry'):
            path = entry.get(MANIFEST + 'full-path')
            if path in listed or (path != '/' and path not in names):
                raise ValueError
            listed[path] = entry.get(MANIFEST + 'media-type')
        if listed.get('/') != ODT or listed.get('content.xml') != 'text/xml':
            raise ValueError
    return {'state': 'valid'}


def run(*arguments):
    return subprocess.run(arguments, check=True, capture_output=True, timeout=15, stdin=subprocess.DEVNULL).stdout


def images(kind, data):
    if kind == 'png':
        if not data.startswith(b'\x89PNG\r\n\x1a\n') or len(data) < 33:
            raise ValueError
        width, height = (int.from_bytes(data[i:i + 4], 'big') for i in (16, 20))
        if not (1 <= width <= 8192 and 1 <= height <= 8192 and width * height <= 20000000):
            raise ValueError
        Path('page.png').write_bytes(data)
        yield 'page.png'
        return
    Path('scan.pdf').write_bytes(data)
    details = run('pdfinfo', 'scan.pdf')
    pages = re.search(rb'^Pages:\s+([0-9]+)\s*$', details, re.MULTILINE)
    if not pages or not 1 <= int(pages[1]) <= 10 or re.search(rb'^Encrypted:\s+yes', details, re.MULTILINE):
        raise ValueError
    for page in range(1, int(pages[1]) + 1):
        run('pdftoppm', '-f', str(page), '-l', str(page), '-scale-to', '2400',
            '-singlefile', '-gray', '-png', 'scan.pdf', 'page')
        yield 'page.png'
        Path('page.png').unlink()


def recognize(kind, data):
    version = run('tesseract', '--version').decode().splitlines()[0]
    texts, scores = [], []
    for image in images(kind, data):
        words = run('tesseract', image, 'stdout', '-l', 'deu+eng', '--psm', '6', 'tsv').decode('utf-8')
        lines = {}
        for row in words.splitlines()[1:]:
            fields = row.split('\t', 11)
            if len(fields) != 12 or fields[0] != '5' or not fields[11].strip():
                continue
            score = float(fields[10])
            if not 0 <= score <= 100:
                raise ValueError
            scores.append(score)
            lines.setdefault(tuple(fields[1:5]), []).append(fields[11].strip())
        page = '\n'.join(' '.join(line) for line in lines.values())
        if not page:
            raise ValueError
        texts.append(page)
    value = '\n\n'.join(texts)
    if not scores or len(value.encode('utf-8')) > 131072:
        raise ValueError
    return {'state': 'recognized', 'text': value, 'confidence': round(sum(scores) / len(scores)),
            'pages': len(texts), 'engine': version}


if __name__ == '__main__':
    for limit, value in ((resource.RLIMIT_AS, 768 * 1024 * 1024), (resource.RLIMIT_CPU, 30),
                         (resource.RLIMIT_NOFILE, 64), (resource.RLIMIT_FSIZE, 32 * 1024 * 1024),
                         (resource.RLIMIT_CORE, 0)):
        resource.setrlimit(limit, (value, value))
    payload = sys.stdin.buffer.read(4194305)
    kind = sys.argv[1]
    if not 8 <= len(payload) <= 4194304 or kind not in ('png', 'pdf', 'odt', 'zugferd', 'extract'):
        raise ValueError
    try:
        if kind in ('zugferd', 'extract'):
            result = runpy.run_path('/hybrid.py')['process'](kind, payload)
        else:
            result = validate_odt(payload) if kind == 'odt' else recognize(kind, payload)
    except (ValueError, ET.ParseError, zipfile.BadZipFile, subprocess.CalledProcessError):
        result = {'state': 'rejected'}
    print(json.dumps(result, ensure_ascii=False))
