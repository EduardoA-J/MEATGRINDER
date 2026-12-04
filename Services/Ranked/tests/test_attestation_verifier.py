import hashlib
import hmac
import json
import tempfile
import unittest
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from attestation_verifier import AttestationEnvelope, AttestationVerifier
from ranked import Principal, RankedError, RankedService


class FixtureStore:
    def __init__(self):
        self.envelope = None

    def fetch(self, reference):
        if reference != 'trusted-store-reference':
            raise RankedError('Missing evidence')
        return self.envelope


class AttestationTests(unittest.TestCase):
    # This test-only key identifies a fixture, not a real trusted producer.
    key = b'fixture-only-key-do-not-use-1234567890'

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.service = RankedService(str(Path(self.temp.name) / 'ranked.sqlite'))
        self.service.create_season('season', 1, 10000, 'admin')
        for i in range(8):
            self.service.enqueue(Principal(f'p{i}'), 'season', 'east', 2, 40, now=10)
        self.match = self.service.matchmake('season', 'east', 2, now=20)
        self.second_match = self.service.matchmake('season', 'east', 2, now=20)
        self.store = FixtureStore()
        self.verifier = AttestationVerifier(self.service, self.store, {('fixture-adjudicator', 'test-key'): self.key}, clock=lambda: 100)
        self.service.verifier = self.verifier
        self.claims = self.make_claims(self.match)

    def tearDown(self):
        self.temp.cleanup()

    def make_claims(self, match):
        with self.service.connection() as db:
            row = db.execute('SELECT rules_json,rules_version FROM seasons WHERE id=?', ('season',)).fetchone()
            roster = [[p['player'], p['team']] for p in db.execute('SELECT player,team FROM roster WHERE match_id=?', (match,))]
        return {'match_id': match, 'evidence_id': 'verdict-1', 'season': 'season', 'rules_version': row['rules_version'],
                'rules_sha256': hashlib.sha256(row['rules_json'].encode()).hexdigest(), 'issued_at': 50,
                'participants': roster, 'winner': 0, 'abandoned': [], 'valid': True}

    def sign(self, claims=None, raw=None):
        payload = raw if raw is not None else json.dumps(claims if claims is not None else self.claims).encode()
        prefix = b'MEATGRINDER-RANKED-ATTESTATION-v1\0fixture-adjudicator\0test-key\0'
        mac = hmac.new(self.key, prefix + payload, hashlib.sha256).digest()
        self.store.envelope = AttestationEnvelope('fixture-adjudicator', 'test-key', payload, mac)

    def test_verified_verdict_applies_once_and_retries_are_idempotent(self):
        self.sign()
        self.assertTrue(self.service.accept_result(self.match, 'trusted-store-reference'))
        self.assertFalse(self.service.accept_result(self.match, 'trusted-store-reference'))
        self.assertEqual(len(self.service.profile(Principal(self.claims['participants'][0][0]), 'season')['history']), 1)

    def test_fails_closed_without_trusted_key_and_on_tampering(self):
        self.sign()
        with self.assertRaises(RankedError):
            AttestationVerifier(self.service, self.store).verify(self.match, 'trusted-store-reference')
        original = self.store.envelope
        self.store.envelope = AttestationEnvelope(original.producer_id, original.key_id, original.payload + b' ', original.mac)
        with self.assertRaises(RankedError):
            self.verifier.verify(self.match, 'trusted-store-reference')
        self.store.envelope = AttestationEnvelope('player-host', original.key_id, original.payload, original.mac)
        with self.assertRaises(RankedError):
            self.verifier.verify(self.match, 'trusted-store-reference')

    def test_rejects_mismatched_assignment_rules_and_invalid_claims(self):
        changes = [
            {'rules_version': 'other'}, {'rules_sha256': '0' * 64}, {'season': 'other'},
            {'participants': self.claims['participants'][:-1]}, {'abandoned': ['unknown']},
            {'issued_at': 19}, {'issued_at': 161}, {'winner': True}, {'valid': 1},
        ]
        for change in changes:
            with self.subTest(change=change):
                self.sign(dict(self.claims, **change))
                with self.assertRaises(RankedError):
                    self.verifier.verify(self.match, 'trusted-store-reference')
        self.sign(raw=b'{"match_id":"a","match_id":"b"}')
        with self.assertRaises(RankedError):
            self.verifier.verify(self.match, 'trusted-store-reference')

    def test_cannot_reuse_evidence_or_submit_cancelled_match(self):
        self.sign()
        self.assertTrue(self.service.accept_result(self.match, 'trusted-store-reference'))
        self.sign(self.make_claims(self.second_match))
        with self.assertRaises(RankedError):
            self.service.accept_result(self.second_match, 'trusted-store-reference')
        self.service.cancel_assignment(self.second_match, 'admin', 'cancelled')
        self.sign(dict(self.make_claims(self.second_match), evidence_id='other'))
        with self.assertRaises(RankedError):
            self.verifier.verify(self.second_match, 'trusted-store-reference')


if __name__ == '__main__':
    unittest.main()
