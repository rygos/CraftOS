import os
import socket
import signal
import sys

signal.signal(signal.SIGTERM, lambda *_: sys.exit(0))

with socket.socket(socket.AF_UNIX) as server:
    server.bind("/view/probe.sock")
    os.chmod("/view/probe.sock", 0o600)
    server.listen(4)
    while True:
        conn, _ = server.accept()
        with conn:
            while data := conn.recv(4096):
                conn.sendall(data)
