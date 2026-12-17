"""Offline PDF/A-3B packaging and extraction of the German EN 16931 Factur-X profile."""
import base64
import json
from pathlib import Path
import re
import subprocess
import tempfile
import xml.etree.ElementTree as ET

NAME = 'factur-x.xml'
FX = 'urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#'
PDFA = 'http://www.aiim.org/pdfa/ns/id/'
PROFILE = {'DocumentFileName': NAME, 'DocumentType': 'INVOICE', 'Version': '1.0', 'ConformanceLevel': 'EN 16931'}
MAX_XML = 524288


def qpdf(*args, limit=4194304):
    # Fixed paths and bounded output, including during decompression.
    with tempfile.TemporaryFile() as output:
        subprocess.run(['qpdf', *args], check=True, stdout=output, stderr=subprocess.DEVNULL,
                       stdin=subprocess.DEVNULL, timeout=12)
        output.seek(0)
        data = output.read(limit + 1)
        if len(data) > limit:
            raise ValueError
        return data


def metadata(objects, catalog, filename):
    reference = catalog['/Metadata']
    entry = objects['obj:' + reference]['stream']['dict']
    if (entry.get('/Type') != '/Metadata' or entry.get('/Subtype') != '/XML'
            or not re.fullmatch(r'[1-9]\d{0,7} 0 R', reference)):
        raise ValueError
    data = qpdf('--show-object=' + reference.split()[0], '--filtered-stream-data', filename, limit=131072)
    text = data.decode('utf-8-sig')
    if '\0' in text or '<!' in text:
        raise ValueError
    return text


def xmp(text):
    if text.count('</rdf:RDF>') != 1:
        raise ValueError
    properties = ''.join(f'<fx:{name}>{value}</fx:{name}>' for name, value in PROFILE.items())
    schema = ''.join(f'''
        <rdf:li rdf:parseType="Resource">
          <pdfaProperty:name>{name}</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType>
          <pdfaProperty:category>external</pdfaProperty:category>
          <pdfaProperty:description>Factur-X {name}</pdfaProperty:description>
        </rdf:li>''' for name in PROFILE)
    description = f'''<rdf:Description rdf:about="" xmlns:pdfaid="{PDFA}" xmlns:fx="{FX}">
      <pdfaid:part>3</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance>{properties}
    </rdf:Description>
    <rdf:Description rdf:about="" xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/"
        xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#"
        xmlns:pdfaProperty="http://www.aiim.org/pdfa/ns/property#">
      <pdfaExtension:schemas><rdf:Bag><rdf:li rdf:parseType="Resource">
        <pdfaSchema:schema>Factur-X PDF/A Extension Schema</pdfaSchema:schema>
        <pdfaSchema:namespaceURI>{FX}</pdfaSchema:namespaceURI>
        <pdfaSchema:prefix>fx</pdfaSchema:prefix>
        <pdfaSchema:property><rdf:Seq>{schema}</rdf:Seq></pdfaSchema:property>
      </rdf:li></rdf:Bag></pdfaExtension:schemas>
    </rdf:Description>'''
    return text.replace('</rdf:RDF>', description + '\n    </rdf:RDF>').encode()


def inspect(filename):
    qpdf('--check', filename)
    doc = json.loads(qpdf('--json', '--json-key=qpdf', '--json-key=attachments',
                          '--json-key=encrypt', '--json-stream-data=none', filename))
    header, objects = doc['qpdf']
    if doc['encrypt']['encrypted'] or header['maxobjectid'] > 4096:
        raise ValueError
    root = objects['trailer']['value']['/Root']
    catalog = objects['obj:' + root]['value']
    if catalog['/Type'] != '/Catalog':
        raise ValueError
    return doc, objects, root, catalog


def stream(data, **entries):
    return {'stream': {'dict': {'/' + k: v for k, v in entries.items()}, 'data': base64.b64encode(data).decode()}}


def pack(data):
    packet = json.loads(data)
    pdf, xml, icc = (base64.b64decode(packet[key], validate=True) for key in ('pdf', 'xml', 'icc'))
    if len(xml) > MAX_XML or icc[36:40] != b'acsp':
        raise ValueError
    Path('source.pdf').write_bytes(pdf)
    doc, objects, root, catalog = inspect('source.pdf')
    if doc['attachments'] or '/Names' in catalog or '/AF' in catalog:
        raise ValueError
    created = objects['obj:' + objects['trailer']['value']['/Info']]['value']['/CreationDate']
    old_xmp = metadata(objects, catalog, 'source.pdf')
    first = doc['qpdf'][0]['maxobjectid'] + 1
    color, embedded, spec = (f'{number} 0 R' for number in range(first, first + 3))
    catalog['/OutputIntents'] = [{'/Type': '/OutputIntent', '/S': '/GTS_PDFA1',
                                  '/OutputConditionIdentifier': 'u:sRGB', '/DestOutputProfile': color}]
    catalog['/AF'] = [spec]
    catalog['/Names'] = {'/EmbeddedFiles': {'/Names': ['u:' + NAME, spec]}}
    updates = {
        'obj:' + root: {'value': catalog},
        'obj:' + color: stream(icc, N=3),
        'obj:' + catalog['/Metadata']: stream(xmp(old_xmp), Type='/Metadata', Subtype='/XML'),
        'obj:' + embedded: stream(xml, Type='/EmbeddedFile', Subtype='/text/xml',
                                   Params={'/ModDate': created, '/Size': len(xml)}),
        'obj:' + spec: {'value': {'/Type': '/Filespec', '/F': 'u:' + NAME, '/UF': 'u:' + NAME,
                                  '/Desc': 'u:Factur-X EN 16931', '/AFRelationship': '/Alternative',
                                  '/EF': {'/F': embedded, '/UF': embedded}}},
    }
    Path('update.json').write_text(json.dumps({'qpdf': [{'jsonversion': 2}, updates]}), encoding='utf-8')
    qpdf('--update-from-json=update.json', '--force-version=1.7', '--stream-data=preserve',
         '--object-streams=disable', '--newline-before-endstream', 'source.pdf', 'result.pdf')
    if Path('result.pdf').stat().st_size > 3000000 or extract('result.pdf') != xml:
        raise ValueError
    return {'state': 'packed', 'text': base64.b64encode(Path('result.pdf').read_bytes()).decode()}


def check_profile(text):
    tree = ET.fromstring(text)
    for namespace, fields in ((FX, PROFILE), (PDFA, {'part': '3', 'conformance': 'B'})):
        for name, value in fields.items():
            tag = '{' + namespace + '}' + name
            entries = [node.text for node in tree.iter(tag)]
            entries.extend(node.attrib[tag] for node in tree.iter() if tag in node.attrib)
            if entries != [value]:
                raise ValueError


def extract(path):
    doc, objects, _, catalog = inspect(path)
    if set(doc['attachments']) != {NAME}:
        raise ValueError
    attachment = doc['attachments'][NAME]
    spec = attachment['filespec']
    file = objects['obj:' + spec]['value']
    stream_ref = attachment['preferredcontents']
    binary = objects['obj:' + stream_ref]['stream']['dict']
    if (catalog['/AF'] != [spec] or file.get('/AFRelationship') != '/Alternative'
            or file.get('/Type') != '/Filespec' or file.get('/F') != 'u:' + NAME
            or file.get('/UF') != 'u:' + NAME or file['/EF']['/F'] != stream_ref
            or set(file['/EF'].values()) != {stream_ref} or binary.get('/Type') != '/EmbeddedFile'
            or binary.get('/Subtype') not in ('/text/xml', '/application/xml')):
        raise ValueError
    for key, entry in objects.items():
        fields = entry.get('value', entry.get('stream', {}).get('dict', {}))
        if not isinstance(fields, dict):
            continue
        if (fields.get('/Type') == '/EmbeddedFile' and key != 'obj:' + stream_ref
                or fields.get('/Type') == '/Filespec' and key != 'obj:' + spec
                or fields.keys() & {'/AA', '/OpenAction', '/JavaScript', '/JS', '/AcroForm', '/RichMediaContent'}
                or fields.get('/S') in ('/JavaScript', '/Launch', '/SubmitForm', '/ImportData', '/GoToR')):
            raise ValueError
    check_profile(metadata(objects, catalog, path))
    payload = qpdf('--show-attachment=' + NAME, path, limit=MAX_XML)
    if len(payload) < 8 or binary.get('/Params', {}).get('/Size', len(payload)) != len(payload):
        raise ValueError
    return payload


def process(kind, data):
    try:
        if kind == 'zugferd':
            return pack(data)
        if not data.startswith(b'%PDF-'):
            raise ValueError
        Path('incoming.pdf').write_bytes(data)
        return {'state': 'extracted', 'text': base64.b64encode(extract('incoming.pdf')).decode()}
    except (KeyError, AttributeError, IndexError, TypeError, RecursionError, ValueError,
            ET.ParseError, subprocess.CalledProcessError):
        return {'state': 'rejected'}
