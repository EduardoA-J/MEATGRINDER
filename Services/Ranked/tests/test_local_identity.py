import hashlib
import json
import tempfile
import threading
import unittest
import urllib.error
import urllib.request
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from local_http import LocalRankedServer
from local_identity import LocalIdentity
from ranked import RankedError, RankedService


class LocalIdentityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.database = str(Path(self.temp.name) / 'identity.sqlite')
        self.now = 1000
        self.identity = LocalIdentity(self.database, clock=lambda: self.now, session_seconds=60)

    def tearDown(self):
        self.temp.cleanup()

    def test_persistent_identity_login_expiry_and_revocation(self):
        principal = self.identity.register('TestUser', 'long password one')
        token1 = self.identity.login('testuser', 'long password one')
        token2 = self.identity.login('TESTUSER', 'long password one')
        self.assertNotEqual(token1, token2)
        reopened = LocalIdentity(self.database, clock=lambda: self.now, session_seconds=60)
        self.assertEqual(reopened.authenticate(token1), principal)
        reopened.revoke(token1)
        with self.assertRaises(RankedError):
            self.identity.authenticate(token1)
        self.assertEqual(reopened.authenticate(token2), principal)
        self.now = 1060
        with self.assertRaises(RankedError):
            reopened.authenticate(token2)

    def test_revoke_all_and_invalid_credentials(self):
        self.identity.register('alice', 'long password one')
        for name, password in [('alice', 'long password wrong'), ('missing', 'long password one')]:
            with self.assertRaisesRegex(RankedError, 'Authentication failed'):
                self.identity.login(name, password)
        first = self.identity.login('alice', 'long password one')
        second = self.identity.login('alice', 'long password one')
        self.identity.revoke_all(first)
        for token in (first, second):
            with self.assertRaises(RankedError):
                self.identity.authenticate(token)

    def test_passwords_are_salted_and_tokens_are_only_stored_as_hashes(self):
        self.identity.register('alice', 'long password one')
        self.identity.register('bobby', 'long password one')
        token = self.identity.login('alice', 'long password one')
        with self.identity.connection() as db:
            rows = db.execute('SELECT salt,password_hash FROM identities ORDER BY username').fetchall()
            self.assertNotEqual(rows[0]['salt'], rows[1]['salt'])
            self.assertNotEqual(rows[0]['password_hash'], rows[1]['password_hash'])
            stored = db.execute('SELECT token_hash FROM sessions').fetchone()[0]
            self.assertEqual(stored, hashlib.sha256(token.encode()).digest())
            self.assertNotIn(token, '\n'.join(db.iterdump()))

    def test_case_insensitive_duplicate_and_malformed_credentials_fail_closed(self):
        self.identity.register('Alice', 'long password one')
        with self.assertRaises(RankedError):
            self.identity.register('ALICE', 'another password')
        for password in ('x' * 1025, '\ud800' * 12):
            with self.assertRaises(RankedError):
                self.identity.login('alice', password)
        with self.identity.connection() as db:
            db.execute('UPDATE identities SET salt=? WHERE username=?', (b'broken', 'alice'))
        with self.assertRaisesRegex(RankedError, 'Authentication failed'):
            self.identity.login('alice', 'long password one')

    def test_http_auth_is_real_but_queue_remains_closed(self):
        self.identity.register('alice', 'long password one')
        token = self.identity.login('alice', 'long password one')
        service = RankedService(str(Path(self.temp.name) / 'ranked.sqlite'))
        server = LocalRankedServer(('127.0.0.1', 0), service, identity=self.identity)
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            base = f'http://127.0.0.1:{server.server_port}'
            request = urllib.request.Request(base + '/v1/readiness', headers={'Authorization': 'Bearer ' + token})
            with urllib.request.urlopen(request, timeout=3) as response:
                self.assertEqual(json.load(response), {'ranked_available': False})
            self.identity.revoke(token)
            with self.assertRaises(urllib.error.HTTPError) as caught:
                urllib.request.urlopen(request, timeout=3)
            self.assertEqual(caught.exception.code, 401)
        finally:
            server.shutdown()
            server.server_close()
            thread.join()


if __name__ == '__main__':
    unittest.main()
