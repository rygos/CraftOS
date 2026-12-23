"""Synthetic bounded byte relay; fixed endpoints, no request-selected destinations."""
import http.server
import os
import select
import socket
import ssl
import subprocess
import sys
import time
from pathlib import Path

os.umask(0o077)
ROOT = Path('/tmp/topology')
SOCK = '/wire/backend.sock'
TOKEN = b'craftos-synthetic-topology-only\n'

def openssl(*args):
    subprocess.run(['openssl', *args], cwd=ROOT, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

def backend():
    ROOT.mkdir(mode=0o700)
    openssl('req','-x509','-newkey','rsa:2048','-nodes','-days','1','-subj','/CN=CraftOS Synthetic QA CA',
            '-addext','basicConstraints=critical,CA:TRUE','-addext','keyUsage=critical,keyCertSign,cRLSign',
            '-keyout','ca.key','-out','ca.pem')
    openssl('req','-new','-newkey','rsa:2048','-nodes','-subj','/CN=10.0.2.2','-keyout','server.key','-out','server.csr')
    (ROOT/'ext').write_text('basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=IP:10.0.2.2\n')
    openssl('x509','-req','-in','server.csr','-CA','ca.pem','-CAkey','ca.key','-CAcreateserial','-days','1','-extfile','ext','-out','server.pem')
    (ROOT/'ca.key').unlink()
    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, *_): pass
        def do_GET(self):
            if self.path != '/probe':
                self.send_error(404)
                return
            self.send_response(200)
            self.send_header('Content-Length',str(len(TOKEN)))
            self.end_headers()
            self.wfile.write(TOKEN)
    server = http.server.HTTPServer(('127.0.0.1',18443), Handler)
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.minimum_version = ssl.TLSVersion.TLSv1_2
    context.load_cert_chain(ROOT/'server.pem', ROOT/'server.key')
    server.socket = context.wrap_socket(server.socket,server_side=True)
    (ROOT/'ready').touch()
    server.serve_forever()

def relay(guest):
    listener=socket.socket(socket.AF_INET if guest else socket.AF_UNIX)
    addr=('127.0.0.1',18444) if guest else SOCK
    listener.bind(addr)
    if not guest: os.chmod(SOCK,0o600)
    listener.listen(4)
    while True:
        incoming,_=listener.accept()
        try:
            with incoming, socket.socket(socket.AF_UNIX if guest else socket.AF_INET) as outgoing:
                outgoing.settimeout(3)
                outgoing.connect(SOCK if guest else ('127.0.0.1',18443))
                incoming.settimeout(3)
                deadline=time.monotonic()+12
                budget=131072
                active=[incoming,outgoing]
                while budget>0 and active and time.monotonic()<deadline:
                    readable,_,_=select.select(active,[],[],min(1,max(0,deadline-time.monotonic())))
                    for source in readable:
                        dest=outgoing if source is incoming else incoming
                        data=source.recv(min(8192,budget))
                        if not data:
                            active.remove(source)
                            dest.shutdown(socket.SHUT_WR)
                        else:
                            budget-=len(data)
                            dest.sendall(data)
        except OSError:
            pass

if __name__=='__main__':
    mode=sys.argv[1]
    if mode=='backend': backend()
    elif mode=='wire': relay(False)
    elif mode=='guest': relay(True)
    else: raise SystemExit(2)
