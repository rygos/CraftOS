"""Isolated test issuers. Redirects and signed replies are limited to the current loopback fixture."""
import base64
from contextlib import contextmanager, ExitStack
from datetime import datetime, timedelta, timezone
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import html
import json
import re
import secrets
from threading import Thread
import time
from urllib.parse import parse_qs, urlsplit
from uuid import uuid4
import zlib

from lxml import etree

from provider_keys import b64, signature, url64


def signed(element, keys, signer):
    ns = 'http://www.w3.org/2000/09/xmldsig#'
    canonical = 'http://www.w3.org/2001/10/xml-exc-c14n#'

    def serialize(node):
        return etree.tostring(node, method='c14n', exclusive=True, with_comments=False)

    def child(node, tag, **attributes):
        return etree.SubElement(node, '{' + ns + '}' + tag, **attributes)

    digest = b64(hashlib.sha256(serialize(element)).digest())
    block = etree.Element('{' + ns + '}Signature', nsmap={'ds': ns})
    info = child(block, 'SignedInfo')
    child(info, 'CanonicalizationMethod', Algorithm=canonical)
    child(info, 'SignatureMethod', Algorithm='http://www.w3.org/2001/04/xmldsig-more#rsa-sha256')
    reference = child(info, 'Reference', URI='#' + element.get('ID'))
    transforms = child(reference, 'Transforms')
    child(transforms, 'Transform', Algorithm=ns + 'enveloped-signature')
    child(transforms, 'Transform', Algorithm=canonical)
    child(reference, 'DigestMethod', Algorithm='http://www.w3.org/2001/04/xmlenc#sha256')
    child(reference, 'DigestValue').text = digest
    child(block, 'SignatureValue').text = b64(signature(keys.signing[signer], serialize(info)))
    child(child(child(block, 'KeyInfo'), 'X509Data'), 'X509Certificate').text = keys.public[signer]
    element.insert(1, block)


def saml_reply(keys, relay, destination, client, issuer, mode):
    now = datetime.now(timezone.utc)

    def stamp(seconds):
        return (now + timedelta(seconds=seconds)).strftime('%Y-%m-%dT%H:%M:%SZ')

    until = stamp(-30 if mode == 'expired' else 120)
    request_id = '_' + (uuid4().hex if mode == 'unrelated' else relay)
    data = f"""<samlp:Response xmlns:samlp="urn:oasis:names:tc:SAML:2.0:protocol"
      xmlns:saml="urn:oasis:names:tc:SAML:2.0:assertion" ID="_{uuid4().hex}" Version="2.0"
      IssueInstant="{stamp(0)}" Destination="{destination}" InResponseTo="{request_id}">
      <saml:Issuer>{issuer}</saml:Issuer>
      <samlp:Status><samlp:StatusCode Value="urn:oasis:names:tc:SAML:2.0:status:Success"/></samlp:Status>
      <saml:Assertion ID="_{uuid4().hex}" Version="2.0" IssueInstant="{stamp(0)}">
        <saml:Issuer>{issuer}</saml:Issuer>
        <saml:Subject>
          <saml:NameID Format="urn:oasis:names:tc:SAML:2.0:nameid-format:persistent">test-person</saml:NameID>
          <saml:SubjectConfirmation Method="urn:oasis:names:tc:SAML:2.0:cm:bearer">
            <saml:SubjectConfirmationData NotOnOrAfter="{until}" Recipient="{destination}" InResponseTo="{request_id}"/>
          </saml:SubjectConfirmation>
        </saml:Subject>
        <saml:Conditions NotBefore="{stamp(-60)}" NotOnOrAfter="{until}">
          <saml:AudienceRestriction><saml:Audience>{client}</saml:Audience></saml:AudienceRestriction>
        </saml:Conditions>
        <saml:AuthnStatement AuthnInstant="{stamp(0)}">
          <saml:AuthnContext><saml:AuthnContextClassRef>urn:oasis:names:tc:SAML:2.0:ac:classes:PasswordProtectedTransport</saml:AuthnContextClassRef></saml:AuthnContext>
        </saml:AuthnStatement>
      </saml:Assertion>
    </samlp:Response>"""
    response = etree.fromstring(data.encode(), parser=etree.XMLParser(remove_blank_text=True))
    if mode != 'unsigned':
        signer = 'oidc' if mode == 'other-key' else 'saml'
        signed(response[2], keys, signer)
        signed(response, keys, signer)
    return b64(etree.tostring(response))


class TestIssuers:
    def __init__(self, keys, origin, front, back, user):
        self.keys = keys
        self.front = f'http://127.0.0.1:{front}'
        self.back = f'https://127.0.0.1:{back}'
        self.target = origin + '/api/v1/auth/sso/return/'
        self.secret = secrets.token_urlsafe(34)
        self.client = 'https://craftos.example.test'
        self.codes = {}
        self.options = []
        self.sensitive = [self.secret]
        for kind, name in (('oidc', 'OpenID Test'), ('saml', 'SAML Test')):
            item = {'id': kind, 'kind': kind, 'name': name, 'clientId': self.client,
                    'certificate': keys.public[kind], 'issuer': self.back + '/' + kind,
                    'endpoint': self.front + '/' + kind,
                    'accounts': [{'userId': user, 'subject': 'test-person'}]}
            if kind == 'oidc':
                item.update(clientSecret=self.secret, tokenEndpoint=self.back + '/token')
            self.options.append(item)

    def respond(self, url, mode='ok'):
        parsed = urlsplit(url)
        query = {k: v[0] for k, v in parse_qs(parsed.query).items()}
        if parsed.path == '/oidc':
            if (query.get('redirect_uri') != self.target + 'oidc' or query.get('client_id') != self.client
                    or query.get('code_challenge_method') != 'S256' or query.get('scope') != 'openid'
                    or query.get('response_mode') != 'form_post' or query.get('response_type') != 'code'):
                raise ValueError('OIDC request does not match fixture')
            code = secrets.token_urlsafe(24)
            self.codes[code] = (query, mode)
            self.sensitive.append(code)
            return {'state': query['state'], 'code': code, 'iss': self.back + '/oidc'}
        if parsed.path != '/saml' or not re.fullmatch('[a-f0-9]{32}', query['RelayState']):
            raise ValueError('Unknown test issuer')
        request = etree.fromstring(zlib.decompress(base64.b64decode(query['SAMLRequest']), -15),
                                   parser=etree.XMLParser(resolve_entities=False, no_network=True))
        relay = query['RelayState']
        if (request.get('ID') != '_' + relay or request.get('AssertionConsumerServiceURL') != self.target + 'saml'
                or request.get('Destination') != self.front + '/saml'):
            raise ValueError('SAML request does not match fixture')
        value = saml_reply(self.keys, relay, self.target + 'saml', self.client, self.back + '/saml', mode)
        self.sensitive.append(value)
        return {'RelayState': relay, 'SAMLResponse': value}

    def exchange(self, body, authorization):
        from urllib.parse import quote_plus
        data = {k: v[0] for k, v in parse_qs(body).items()}
        expected = 'Basic ' + b64((quote_plus(self.client) + ':' + self.secret).encode())
        query, mode = self.codes.pop(data['code'])
        if (authorization != expected or data.get('grant_type') != 'authorization_code'
                or data.get('redirect_uri') != self.target + 'oidc'
                or url64(hashlib.sha256(data['code_verifier'].encode()).digest()) != query['code_challenge']):
            raise ValueError('Unverified exchange')
        now = int(time.time())
        claims = {'iss': self.back + '/oidc', 'aud': self.client, 'sub': 'test-person',
                  'iat': now, 'exp': now + 90, 'nonce': query['nonce'], 'role': 'admin'}
        if mode in ('iss', 'aud', 'sub', 'nonce'):
            claims[mode] = 'unrelated'
        header = {'alg': 'RS256', 'typ': 'JWT'}
        signing_input = '.'.join(url64(json.dumps(item).encode()) for item in (header, claims))
        signer = 'saml' if mode == 'other-key' else 'oidc'
        token = signing_input + '.' + url64(signature(self.keys.signing[signer], signing_input.encode()))
        self.sensitive.append(token)
        return json.dumps({'id_token': token, 'token_type': 'Bearer', 'access_token': secrets.token_urlsafe(24)}).encode()


@contextmanager
def serve(issuer, front, back):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def send(self, value, content_type):
            self.send_response(200)
            self.send_header('Content-Type', content_type)
            self.send_header('Cache-Control', 'no-store')
            self.send_header('Content-Length', str(len(value)))
            self.end_headers()
            self.wfile.write(value)

        def do_GET(self):
            if self.server.server_port == front and self.path == '/test.crl':
                return self.send(issuer.keys.crl, 'application/pkix-crl')
            if self.server.server_port != front or urlsplit(self.path).path not in ('/oidc', '/saml'):
                return self.send_error(404)
            try:
                fields = issuer.respond(self.path)
            except (KeyError, ValueError):
                return self.send_error(400)
            target = issuer.target + urlsplit(self.path).path[1:]
            form = ''.join(f'<input type="hidden" name="{key}" value="{html.escape(value)}">' for key, value in fields.items())
            self.send(f'<form action="{target}" method="post">{form}</form><script>document.forms[0].submit()</script>'.encode(),
                      'text/html; charset=utf-8')

        def do_POST(self):
            if self.server.server_port != back or self.path != '/token':
                return self.send_error(404)
            try:
                body = self.rfile.read(min(8192, int(self.headers['Content-Length']))).decode('ascii')
                reply = issuer.exchange(body, self.headers['Authorization'])
            except (ValueError, KeyError):
                return self.send_error(400)
            self.send(reply, 'application/json')

    with ExitStack() as cleanup:
        for port in (front, back):
            server = cleanup.enter_context(ThreadingHTTPServer(('127.0.0.1', port), Handler))
            if port == back:
                server.socket = issuer.keys.ssl.wrap_socket(server.socket, server_side=True)
            thread = Thread(target=server.serve_forever, kwargs={'poll_interval': .1}, daemon=True)
            thread.start()
            cleanup.callback(thread.join, timeout=2)
            cleanup.callback(server.shutdown)
        yield
