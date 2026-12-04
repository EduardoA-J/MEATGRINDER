"""Verify authenticated verdicts from a separately operated match adjudicator.

An HMAC identifies a holder of a shared secret; it cannot prove gameplay was fair
or that the keyholder is independent. No trusted producer is supplied by default.
"""
import hashlib
import hmac
import json
import time
from dataclasses import dataclass
from typing import Protocol

from ranked import RankedError, VerifiedResult


@dataclass(frozen=True)
class AttestationEnvelope:
    producer_id: str
    key_id: str
    payload: bytes
    mac: bytes


class AttestationStore(Protocol):
    def fetch(self, reference: str) -> AttestationEnvelope:
        """Fetch from a trusted service-side store, never directly from the host."""
        ...


def _unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate JSON key")
        result[key] = value
    return result


class AttestationVerifier:
    def __init__(self, service, store: AttestationStore, trusted_keys=None, clock=None):
        # Keys must belong only to an independently operated adjudicator, not players.
        self.service = service
        self.store = store
        self.trusted_keys = dict(trusted_keys or {})
        if any(not isinstance(k, tuple) or len(k) != 2 or not all(isinstance(v, str) and v for v in k)
               or not isinstance(secret, bytes) or len(secret) < 32 for k, secret in self.trusted_keys.items()):
            raise ValueError("Invalid producer key configuration")
        self.clock = clock or time.time

    def verify(self, match_id: str, evidence_reference: str) -> VerifiedResult:
        if not isinstance(evidence_reference, str) or not evidence_reference or len(evidence_reference) > 256:
            raise RankedError("Invalid evidence reference")
        envelope = self.store.fetch(evidence_reference)
        if not isinstance(envelope, AttestationEnvelope):
            raise RankedError("Invalid attestation envelope")
        if not isinstance(envelope.producer_id, str) or not isinstance(envelope.key_id, str):
            raise RankedError("Invalid attestation identity")
        key = self.trusted_keys.get((envelope.producer_id, envelope.key_id))
        if key is None or not isinstance(envelope.payload, bytes) or len(envelope.payload) > 65536 or not isinstance(envelope.mac, bytes):
            raise RankedError("Untrusted attestation producer")
        # Domain separation binds the protocol, identity and key version to the MAC.
        prefix = b"MEATGRINDER-RANKED-ATTESTATION-v1\0" + envelope.producer_id.encode() + b"\0" + envelope.key_id.encode() + b"\0"
        expected_mac = hmac.new(key, prefix + envelope.payload, hashlib.sha256).digest()
        if not hmac.compare_digest(expected_mac, envelope.mac):
            raise RankedError("Attestation authentication failed")
        try:
            payload = json.loads(envelope.payload, object_pairs_hook=_unique_object)
        except (ValueError, UnicodeDecodeError) as error:
            raise RankedError("Malformed attestation") from error
        fields = {"match_id", "evidence_id", "season", "rules_version", "rules_sha256", "issued_at", "participants", "winner", "abandoned", "valid"}
        if not isinstance(payload, dict) or set(payload) != fields or payload['match_id'] != match_id:
            raise RankedError("Invalid attestation claims")
        if not all(isinstance(payload[k], str) and 0 < len(payload[k]) <= 256 for k in ("evidence_id", "season", "rules_version", "rules_sha256")):
            raise RankedError("Invalid attestation identifiers")
        if len(payload['rules_sha256']) != 64 or any(c not in '0123456789abcdef' for c in payload['rules_sha256']):
            raise RankedError("Invalid rules digest")
        if type(payload['issued_at']) is not int or payload['issued_at'] > int(self.clock()) + 60 or type(payload['valid']) is not bool or (payload['winner'] is not None and (type(payload['winner']) is not int or payload['winner'] not in (0, 1))):
            raise RankedError("Invalid attestation result")
        participants = payload['participants']
        abandoned = payload['abandoned']
        if not isinstance(participants, list) or not isinstance(abandoned, list) or any(not isinstance(p, list) or len(p) != 2 or not isinstance(p[0], str) or type(p[1]) is not int or p[1] not in (0, 1) for p in participants) or any(not isinstance(p, str) for p in abandoned):
            raise RankedError("Invalid attestation roster")
        with self.service.connection() as db:
            match = db.execute("SELECT m.*,s.rules_version,s.rules_json FROM matches m JOIN seasons s ON s.id=m.season WHERE m.id=?", (match_id,)).fetchone()
            if not match or match['status'] not in ('assigned', 'complete', 'invalid'):
                raise RankedError("Unknown or cancelled assignment")
            rules_hash = hashlib.sha256(match['rules_json'].encode('utf-8')).hexdigest()
            if payload['season'] != match['season'] or payload['rules_version'] != match['rules_version'] or not hmac.compare_digest(payload['rules_sha256'], rules_hash) or payload['issued_at'] < match['created']:
                raise RankedError("Attestation does not match assigned rules")
            roster = sorted((r['player'], r['team']) for r in db.execute("SELECT player,team FROM roster WHERE match_id=?", (match_id,)))
            if sorted(map(tuple, participants)) != roster or len(set(abandoned)) != len(abandoned) or not set(abandoned).issubset({p[0] for p in roster}):
                raise RankedError("Attestation does not match assigned roster")
            reused = db.execute("SELECT id FROM matches WHERE evidence_id=? AND id<>?", (payload['evidence_id'], match_id)).fetchone()
            if reused:
                raise RankedError("Evidence already used")
        return VerifiedResult(match_id, tuple(map(tuple, participants)), payload['winner'], tuple(abandoned), payload['valid'], payload['evidence_id'])
