"""Local development identity provider. Not a production identity service."""
import hashlib
import hmac
import re
import secrets
import sqlite3
import time
import uuid
from contextlib import contextmanager

from ranked import Principal, RankedError


class LocalIdentity:
    # These parameters are deliberately fixed for the initial hash version.
    # Changing them requires per-record versioning and a migration.
    n, r, p = 16384, 8, 1
    dummy_salt = b'local-identity-missing-user-v1!!'

    def __init__(self, database: str, clock=None, session_seconds=3600):
        if type(session_seconds) is not int or not 60 <= session_seconds <= 86400:
            raise ValueError("Invalid session lifetime")
        self.database = database
        self.clock = clock or time.time
        self.session_seconds = session_seconds
        self.dummy_hash = self._derive(b'not-a-valid-password', self.dummy_salt)
        with self.connection() as db:
            db.executescript("""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS identities(
                subject TEXT PRIMARY KEY, username TEXT NOT NULL UNIQUE, salt BLOB NOT NULL,
                password_hash BLOB NOT NULL, hash_version INTEGER NOT NULL, disabled INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS sessions(
                token_hash BLOB PRIMARY KEY, subject TEXT NOT NULL, expires INTEGER NOT NULL,
                revoked INTEGER NOT NULL DEFAULT 0,
                FOREIGN KEY(subject) REFERENCES identities(subject));
            CREATE INDEX IF NOT EXISTS sessions_subject ON sessions(subject);
            """)

    @contextmanager
    def connection(self):
        db = sqlite3.connect(self.database, timeout=10, isolation_level=None)
        db.row_factory = sqlite3.Row
        db.execute("PRAGMA foreign_keys=ON")
        try:
            yield db
        finally:
            db.close()

    @classmethod
    def _derive(cls, password: bytes, salt: bytes) -> bytes:
        return hashlib.scrypt(password, salt=salt, n=cls.n, r=cls.r, p=cls.p, dklen=32, maxmem=64 * 1024 * 1024)

    @staticmethod
    def _username(value):
        if not isinstance(value, str) or not re.fullmatch(r'[A-Za-z0-9_.-]{3,32}', value, flags=re.ASCII):
            raise RankedError("Invalid account details")
        return value.lower()

    @staticmethod
    def _password(value):
        if not isinstance(value, str) or len(value) > 1024:
            raise RankedError("Invalid account details")
        try:
            encoded = value.encode('utf-8')
        except UnicodeEncodeError as error:
            raise RankedError("Invalid account details") from error
        if not 12 <= len(encoded) <= 1024:
            raise RankedError("Invalid account details")
        return encoded

    def register(self, username: str, password: str) -> Principal:
        name = self._username(username)
        password_bytes = self._password(password)
        salt = secrets.token_bytes(16)
        derived = self._derive(password_bytes, salt)
        subject = uuid.uuid4().hex
        with self.connection() as db:
            try:
                db.execute("INSERT INTO identities(subject,username,salt,password_hash,hash_version) VALUES(?,?,?,?,1)",
                           (subject, name, salt, derived))
            except sqlite3.IntegrityError as error:
                raise RankedError("Account already exists") from error
        return Principal(subject)

    def login(self, username: str, password: str) -> str:
        # No detailed errors distinguish an unknown name from a wrong password.
        try:
            name, password_bytes = self._username(username), self._password(password)
        except RankedError as error:
            raise RankedError("Authentication failed") from error
        with self.connection() as db:
            row = db.execute("SELECT * FROM identities WHERE username=?", (name,)).fetchone()
            valid_record = (row is not None and row['hash_version'] == 1 and
                            isinstance(row['salt'], bytes) and len(row['salt']) == 16 and
                            isinstance(row['password_hash'], bytes) and len(row['password_hash']) == 32)
            salt = row['salt'] if valid_record else self.dummy_salt
            expected = row['password_hash'] if valid_record else self.dummy_hash
            candidate = self._derive(password_bytes, salt)
            if not valid_record or row['disabled'] or not hmac.compare_digest(candidate, expected):
                raise RankedError("Authentication failed")
            token = secrets.token_urlsafe(32)
            digest = hashlib.sha256(token.encode('ascii')).digest()
            db.execute("INSERT INTO sessions(token_hash,subject,expires) VALUES(?,?,?)",
                       (digest, row['subject'], int(self.clock()) + self.session_seconds))
            return token

    def authenticate(self, bearer_token: str) -> Principal:
        if not isinstance(bearer_token, str) or not re.fullmatch(r'[A-Za-z0-9_-]{43}', bearer_token, flags=re.ASCII):
            raise RankedError("Authentication failed")
        digest = hashlib.sha256(bearer_token.encode('ascii')).digest()
        with self.connection() as db:
            row = db.execute("SELECT s.subject FROM sessions s JOIN identities i ON i.subject=s.subject WHERE s.token_hash=? AND s.revoked=0 AND s.expires>? AND i.disabled=0", (digest, int(self.clock()))).fetchone()
            if row is None:
                raise RankedError("Authentication failed")
            return Principal(row['subject'])

    def revoke(self, bearer_token: str):
        # Authenticate first so only a valid session can revoke itself.
        self.authenticate(bearer_token)
        digest = hashlib.sha256(bearer_token.encode('ascii')).digest()
        with self.connection() as db:
            db.execute("UPDATE sessions SET revoked=1 WHERE token_hash=?", (digest,))

    def revoke_all(self, bearer_token: str):
        principal = self.authenticate(bearer_token)
        with self.connection() as db:
            db.execute("UPDATE sessions SET revoked=1 WHERE subject=?", (principal.subject,))
