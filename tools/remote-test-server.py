"""Skúšobné servery SFTP, FTP, FTPS a WebDAV pre testy (RemoteServerTests) a screenshoty.

Potrebuje: pip install asyncssh pyftpdlib pyopenssl wsgidav cheroot
Použitie:  python tools/remote-test-server.py <priečinok> [prvý port]
Porty: SFTP = prvý (predvolene 42022), FTP = +1, FTPS = +2, WebDAV cez HTTP = +3, cez HTTPS = +4. Meno aj heslo: skuska.
Počúva len na 127.0.0.1. Priečinok sa pri testoch mení, preto dávať kópiu.
"""
import asyncio
import datetime
import os
import sys
import tempfile
import threading

import asyncssh
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from cryptography.x509.oid import NameOID
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler, TLS_FTPHandler
from pyftpdlib.ioloop import IOLoop
from pyftpdlib.servers import ThreadedFTPServer
from cheroot import wsgi
from cheroot.ssl.builtin import BuiltinSSLAdapter
from wsgidav.wsgidav_app import WsgiDAVApp

HOST, USER, PASSWORD = "127.0.0.1", "skuska", "skuska"


class SshServer(asyncssh.SSHServer):
    def begin_auth(self, username):
        return True

    def password_auth_supported(self):
        return True

    def validate_password(self, username, password):
        return username == USER and password == PASSWORD

    def public_key_auth_supported(self):
        return True

    def validate_public_key(self, username, key):
        allowed = os.environ.get("FINDER_TEST_PUBLIC_KEY")
        return username == USER and bool(allowed) and key == asyncssh.import_public_key(allowed)


def certificate(folder):
    key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, "Finder test")])
    now = datetime.datetime.now(datetime.timezone.utc)
    cert = (x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key())
            .serial_number(x509.random_serial_number()).not_valid_before(now - datetime.timedelta(days=1))
            .not_valid_after(now + datetime.timedelta(days=30)).sign(key, hashes.SHA256()))
    path = os.path.join(folder, "test.pem")
    with open(path, "wb") as f:
        f.write(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.TraditionalOpenSSL, serialization.NoEncryption()))
        f.write(cert.public_bytes(serialization.Encoding.PEM))
    return path


def serve_ftp(root, port, pem=None):
    authorizer = DummyAuthorizer()
    authorizer.add_user(USER, PASSWORD, root, perm="elradfmwMT")
    base = TLS_FTPHandler if pem else FTPHandler
    options = {"authorizer": authorizer, "use_gmt_times": True}
    if pem:
        options.update(certfile=pem, tls_control_required=True, tls_data_required=True)
    handler = type("Handler", (base,), options)
    # Vlastná slučka: predvolená je spoločná pre všetky servery a dve vlákna by si v nej kradli spojenia.
    server = ThreadedFTPServer((HOST, port), handler, ioloop=IOLoop())
    threading.Thread(target=server.serve_forever, daemon=True).start()


def serve_webdav(root, port, pem=None):
    app = WsgiDAVApp({
        "provider_mapping": {"/": root},
        "simple_dc": {"user_mapping": {"*": {USER: {"password": PASSWORD}}}},
        "http_authenticator": {"accept_basic": True, "accept_digest": False, "default_to_digest": False},
        "verbose": 1,
        "property_manager": True,
        "lock_storage": True,
    })
    server = wsgi.Server((HOST, port), app)
    if pem:
        server.ssl_adapter = BuiltinSSLAdapter(pem, pem)
    server.prepare()
    threading.Thread(target=server.serve, daemon=True).start()


async def main():
    root = os.path.abspath(sys.argv[1])
    port = int(sys.argv[2]) if len(sys.argv) > 2 else 42022
    serve_ftp(root, port + 1)
    pem = certificate(tempfile.mkdtemp())
    serve_ftp(root, port + 2, pem)
    serve_webdav(root, port + 3)
    serve_webdav(root, port + 4, pem)
    await asyncssh.listen(HOST, port, server_factory=SshServer, server_host_keys=[asyncssh.generate_private_key("ssh-ed25519")],
                          sftp_factory=lambda chan: asyncssh.SFTPServer(chan, chroot=root.encode()))
    print(f"SFTP {port}, FTP {port + 1}, FTPS {port + 2}, WebDAV {port + 3} a {port + 4}: {root}", flush=True)
    await asyncio.Event().wait()


asyncio.run(main())
