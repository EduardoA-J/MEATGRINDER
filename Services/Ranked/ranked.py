"""Ranked domain service. Adapters must authenticate identities and verify results.

This module intentionally exposes no network listener or development authentication.
"""
import hashlib
import itertools
import json
import sqlite3
import time
import uuid
from contextlib import contextmanager
from dataclasses import dataclass
from pathlib import Path
from typing import Protocol


class RankedError(Exception):
    pass


@dataclass(frozen=True)
class Principal:
    # Supplied by an authentication adapter, never from a request body.
    subject: str


@dataclass(frozen=True)
class VerifiedResult:
    match_id: str
    participants: tuple[tuple[str, int], ...]
    winner: int | None
    abandoned: tuple[str, ...]
    valid: bool
    evidence_id: str


class ResultVerifier(Protocol):
    def verify(self, match_id: str, evidence_reference: str) -> VerifiedResult:
        """Retrieve and independently verify evidence, or raise RankedError."""
        ...


class IdentityProvider(Protocol):
    def authenticate(self, bearer_token: str) -> Principal:
        """Validate issuer, audience, signature, expiry and revocation, or reject."""
        ...


class DenyAllVerifier:
    def verify(self, match_id: str, evidence_reference: str) -> VerifiedResult:
        raise RankedError("Independent result verification is not configured")


class RankedService:
    def __init__(self, database: str, verifier: ResultVerifier | None = None,
                 rules_path: str | None = None):
        self.database = database
        self.verifier = verifier or DenyAllVerifier()
        self.rules = json.loads(Path(rules_path or Path(__file__).with_name("rules.json")).read_text(encoding="utf-8"))
        self._validate_rules(self.rules)
        with self.connection() as db:
            db.executescript("""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS seasons(id TEXT PRIMARY KEY, starts INTEGER NOT NULL, ends INTEGER NOT NULL,
                rules_version TEXT NOT NULL, rules_json TEXT NOT NULL, CHECK(starts < ends));
            CREATE TABLE IF NOT EXISTS players(season TEXT NOT NULL, player TEXT NOT NULL, mmr INTEGER NOT NULL,
                peak INTEGER NOT NULL, PRIMARY KEY(season,player), FOREIGN KEY(season) REFERENCES seasons(id));
            CREATE TABLE IF NOT EXISTS queue(season TEXT NOT NULL, player TEXT NOT NULL, region TEXT NOT NULL,
                size INTEGER NOT NULL, latency INTEGER NOT NULL, queued INTEGER NOT NULL,
                PRIMARY KEY(season,player));
            CREATE TABLE IF NOT EXISTS matches(id TEXT PRIMARY KEY, season TEXT NOT NULL, size INTEGER NOT NULL,
                region TEXT NOT NULL, created INTEGER NOT NULL, status TEXT NOT NULL, result_hash TEXT,
                evidence_id TEXT UNIQUE, FOREIGN KEY(season) REFERENCES seasons(id));
            CREATE TABLE IF NOT EXISTS roster(match_id TEXT NOT NULL, player TEXT NOT NULL, team INTEGER NOT NULL,
                PRIMARY KEY(match_id,player), FOREIGN KEY(match_id) REFERENCES matches(id));
            CREATE TABLE IF NOT EXISTS history(match_id TEXT NOT NULL, player TEXT NOT NULL, before_mmr INTEGER NOT NULL,
                delta INTEGER NOT NULL, after_mmr INTEGER NOT NULL, abandoned INTEGER NOT NULL,
                PRIMARY KEY(match_id,player), FOREIGN KEY(match_id) REFERENCES matches(id));
            CREATE TABLE IF NOT EXISTS rewards(season TEXT NOT NULL, player TEXT NOT NULL, cosmetic TEXT NOT NULL,
                PRIMARY KEY(season,player,cosmetic));
            CREATE TABLE IF NOT EXISTS season_closures(season TEXT PRIMARY KEY, closed INTEGER NOT NULL,
                FOREIGN KEY(season) REFERENCES seasons(id));
            CREATE TABLE IF NOT EXISTS audit(id INTEGER PRIMARY KEY AUTOINCREMENT, at INTEGER NOT NULL,
                action TEXT NOT NULL, actor TEXT NOT NULL, detail TEXT NOT NULL);
            """)

    @staticmethod
    def _validate_rules(rules):
        fields = {"version", "initial_mmr", "carryover_percent", "k_factor", "rating_scale", "minimum_mmr", "maximum_mmr", "initial_window", "window_per_minute", "maximum_window", "maximum_latency_ms", "abandon_penalty", "reconnect_grace_seconds", "ranks"}
        if not isinstance(rules, dict) or set(rules) != fields or not isinstance(rules['version'], str) or not rules['version']:
            raise RankedError("Invalid rules fields")
        numbers = fields - {"version", "ranks"}
        if any(type(rules[k]) is not int or not 0 <= rules[k] <= 100000 for k in numbers):
            raise RankedError("Invalid rules values")
        if not (rules['minimum_mmr'] <= rules['initial_mmr'] <= rules['maximum_mmr'] and
                rules['minimum_mmr'] < rules['maximum_mmr'] and rules['rating_scale'] > 0 and
                rules['k_factor'] > 0 and rules['initial_window'] <= rules['maximum_window'] and rules['carryover_percent'] <= 100):
            raise RankedError("Inconsistent rules")
        ranks = rules['ranks']
        if not isinstance(ranks, list) or not ranks:
            raise RankedError("Ranks are required")
        previous = -1
        names = set()
        for rank in ranks:
            if not isinstance(rank, dict) or set(rank) != {"name", "minimum"} or not isinstance(rank['name'], str) or not rank['name'] or type(rank['minimum']) is not int or not previous < rank['minimum'] <= rules['maximum_mmr'] or rank['name'] in names:
                raise RankedError("Invalid ranks")
            previous = rank['minimum']
            names.add(rank['name'])
        if ranks[0]['minimum'] > rules['minimum_mmr']:
            raise RankedError("Ranks do not cover minimum rating")

    @contextmanager
    def connection(self):
        db = sqlite3.connect(self.database, timeout=10, isolation_level=None)
        db.row_factory = sqlite3.Row
        db.execute("PRAGMA foreign_keys=ON")
        try:
            yield db
        finally:
            db.close()

    @staticmethod
    def _audit(db, action, actor, detail):
        db.execute("INSERT INTO audit(at,action,actor,detail) VALUES(?,?,?,?)",
                   (int(time.time()), action, actor, json.dumps(detail, sort_keys=True)))

    def create_season(self, season, starts, ends, actor):
        if not season or starts >= ends:
            raise RankedError("Invalid season")
        rules = json.dumps(self.rules, sort_keys=True)
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                latest = db.execute("SELECT MAX(ends) AS ends FROM seasons").fetchone()['ends']
                if latest is not None and starts < latest:
                    raise RankedError("Seasons must be chronological and non-overlapping")
                db.execute("INSERT INTO seasons VALUES(?,?,?,?,?)", (season, starts, ends, self.rules['version'], rules))
                self._audit(db, "season_created", actor, {"season": season})
                db.commit()
            except Exception:
                db.rollback()
                raise

    def enqueue(self, principal: Principal, season: str, region: str, size: int,
                latency_ms: int, now: int | None = None):
        now = int(time.time()) if now is None else now
        if not principal.subject or not region or size not in (2, 4) or latency_ms < 0:
            raise RankedError("Invalid queue request")
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                row = db.execute("SELECT * FROM seasons WHERE id=? AND starts<=? AND ends>?", (season, now, now)).fetchone()
                if not row:
                    raise RankedError("Season is not active")
                rules = json.loads(row['rules_json'])
                previous = db.execute("SELECT id FROM seasons WHERE ends<=? AND id<>? ORDER BY ends DESC LIMIT 1", (row['starts'], season)).fetchone()
                if previous and not db.execute("SELECT 1 FROM season_closures WHERE season=?", (previous['id'],)).fetchone():
                    raise RankedError("Previous season has not closed")
                if latency_ms > rules['maximum_latency_ms']:
                    raise RankedError("Latency exceeds region limit")
                if db.execute("SELECT 1 FROM roster r JOIN matches m ON m.id=r.match_id WHERE r.player=? AND m.status='assigned'", (principal.subject,)).fetchone():
                    raise RankedError("Player already has an assigned match")
                previous_player = db.execute("SELECT mmr FROM players WHERE season=? AND player=?", (previous['id'], principal.subject)).fetchone() if previous else None
                initial = rules['initial_mmr']
                if previous_player:
                    initial += round((previous_player['mmr'] - initial) * rules['carryover_percent'] / 100)
                initial = min(rules['maximum_mmr'], max(rules['minimum_mmr'], initial))
                db.execute("INSERT OR IGNORE INTO players VALUES(?,?,?,?)", (season, principal.subject, initial, initial))
                try:
                    db.execute("INSERT INTO queue VALUES(?,?,?,?,?,?)", (season, principal.subject, region, size, latency_ms, now))
                except sqlite3.IntegrityError as error:
                    raise RankedError("Player already queued") from error
                self._audit(db, "queued", principal.subject, {"season": season, "region": region, "size": size})
                db.commit()
            except Exception:
                db.rollback()
                raise

    def dequeue(self, principal: Principal, season: str):
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            count = db.execute("DELETE FROM queue WHERE season=? AND player=?", (season, principal.subject)).rowcount
            if count:
                self._audit(db, "dequeued", principal.subject, {"season": season})
            db.commit()
            return bool(count)

    def queue_status(self, principal: Principal, season: str):
        with self.connection() as db:
            assigned = db.execute("SELECT m.id,m.region,m.size,r.team FROM matches m JOIN roster r ON r.match_id=m.id WHERE m.season=? AND r.player=? AND m.status='assigned'", (season, principal.subject)).fetchone()
            if assigned:
                return {"state": "assigned", "match_id": assigned['id'], "region": assigned['region'], "size": assigned['size'], "team": assigned['team']}
            queued = db.execute("SELECT region,size,queued FROM queue WHERE season=? AND player=?", (season, principal.subject)).fetchone()
            if queued:
                return {"state": "queued", "region": queued['region'], "size": queued['size'], "queued_at": queued['queued']}
            return {"state": "idle"}

    def matchmake(self, season: str, region: str, size: int, now: int | None = None):
        now = int(time.time()) if now is None else now
        if size not in (2, 4):
            raise RankedError("Unsupported team size")
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                season_row = db.execute("SELECT * FROM seasons WHERE id=? AND starts<=? AND ends>?", (season, now, now)).fetchone()
                if not season_row:
                    raise RankedError("Season is not active")
                rules = json.loads(season_row['rules_json'])
                candidates = db.execute("SELECT q.*,p.mmr FROM queue q JOIN players p ON p.season=q.season AND p.player=q.player WHERE q.season=? AND q.region=? AND q.size=? ORDER BY q.queued,q.player", (season, region, size)).fetchall()
                # Anchor the oldest player; bound search to avoid an unbounded combinatorial workload.
                candidates = candidates[:24]
                if len(candidates) < 2 * size:
                    db.commit()
                    return None
                anchor = candidates[0]
                pool = [anchor] + [p for p in candidates[1:] if abs(p['mmr'] - anchor['mmr']) <= min(
                    rules['maximum_window'], rules['initial_window'] + max(0, now - p['queued']) // 60 * rules['window_per_minute'],
                    rules['initial_window'] + max(0, now - anchor['queued']) // 60 * rules['window_per_minute'])]
                if len(pool) < 2 * size:
                    db.commit()
                    return None
                # Select closest opponents first, then minimize team average difference.
                chosen = [anchor] + sorted(pool[1:], key=lambda p: (abs(p['mmr'] - anchor['mmr']), p['queued'], p['player']))[:2*size-1]
                teams = min(itertools.combinations(chosen[1:], size-1), key=lambda group: abs(
                    sum(p['mmr'] for p in (anchor, *group)) * 2 - sum(p['mmr'] for p in chosen)))
                team_zero = {anchor['player'], *(p['player'] for p in teams)}
                match_id = uuid.uuid4().hex
                db.execute("INSERT INTO matches(id,season,size,region,created,status) VALUES(?,?,?,?,?,'assigned')", (match_id, season, size, region, now))
                for p in chosen:
                    db.execute("INSERT INTO roster VALUES(?,?,?)", (match_id, p['player'], 0 if p['player'] in team_zero else 1))
                    db.execute("DELETE FROM queue WHERE season=? AND player=?", (season, p['player']))
                self._audit(db, "match_assigned", "matchmaker", {"match": match_id, "season": season})
                db.commit()
                return match_id
            except Exception:
                db.rollback()
                raise

    def accept_result(self, match_id: str, evidence_reference: str):
        # Verification happens outside the write transaction; the adapter must perform an
        # independent trusted check, not merely accept a signature from a player host.
        result = self.verifier.verify(match_id, evidence_reference)
        if result.match_id != match_id or result.winner not in (None, 0, 1) or not result.evidence_id:
            raise RankedError("Invalid verified result")
        payload = json.dumps({"participants": sorted(result.participants), "winner": result.winner,
                              "abandoned": sorted(result.abandoned), "valid": result.valid,
                              "evidence_id": result.evidence_id}, sort_keys=True)
        digest = hashlib.sha256(payload.encode()).hexdigest()
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                match = db.execute("SELECT * FROM matches WHERE id=?", (match_id,)).fetchone()
                if not match:
                    raise RankedError("Unknown match")
                if match['status'] != 'assigned':
                    if match['result_hash'] == digest:
                        db.commit()
                        return False
                    raise RankedError("Conflicting result for completed match")
                roster = db.execute("SELECT player,team FROM roster WHERE match_id=?", (match_id,)).fetchall()
                expected = sorted((p['player'], p['team']) for p in roster)
                if sorted(result.participants) != expected or not set(result.abandoned).issubset({p[0] for p in expected}) or len(set(result.abandoned)) != len(result.abandoned):
                    raise RankedError("Verified roster does not match assignment")
                season = db.execute("SELECT rules_json FROM seasons WHERE id=?", (match['season'],)).fetchone()
                rules = json.loads(season['rules_json'])
                if result.valid:
                    ratings = {p['player']: db.execute("SELECT mmr FROM players WHERE season=? AND player=?", (match['season'], p['player'])).fetchone()['mmr'] for p in roster}
                    averages = [sum(ratings[p['player']] for p in roster if p['team'] == team) / match['size'] for team in (0, 1)]
                    for p in roster:
                        team = p['team']
                        exponent = max(-30, min(30, (averages[1-team] - averages[team]) / rules['rating_scale']))
                        expected_score = 1 / (1 + 10 ** exponent)
                        score = 0.5 if result.winner is None else float(result.winner == team)
                        penalty = rules['abandon_penalty'] if p['player'] in result.abandoned else 0
                        before = ratings[p['player']]
                        after = min(rules['maximum_mmr'], max(rules['minimum_mmr'], before + round(rules['k_factor'] * (score - expected_score)) - penalty))
                        db.execute("UPDATE players SET mmr=?,peak=max(peak,?) WHERE season=? AND player=?", (after, after, match['season'], p['player']))
                        db.execute("INSERT INTO history VALUES(?,?,?,?,?,?)", (match_id, p['player'], before, after-before, after, int(bool(penalty))))
                db.execute("UPDATE matches SET status=?,result_hash=?,evidence_id=? WHERE id=?", ('complete' if result.valid else 'invalid', digest, result.evidence_id, match_id))
                self._audit(db, "result_accepted" if result.valid else "match_invalidated", "independent_verifier", {"match": match_id, "evidence": result.evidence_id})
                db.commit()
                return True
            except sqlite3.IntegrityError as error:
                db.rollback()
                raise RankedError("Result evidence has already been used") from error
            except Exception:
                db.rollback()
                raise

    def profile(self, principal: Principal, season: str):
        with self.connection() as db:
            player = db.execute("SELECT * FROM players WHERE season=? AND player=?", (season, principal.subject)).fetchone()
            season_row = db.execute("SELECT rules_json FROM seasons WHERE id=?", (season,)).fetchone()
            if not player or not season_row:
                return None
            rules = json.loads(season_row['rules_json'])
            ranks = sorted(rules['ranks'], key=lambda r: r['minimum'])
            rank_index = max(i for i, r in enumerate(ranks) if r['minimum'] <= player['mmr'])
            rank = ranks[rank_index]['name']
            division = None
            if rank_index + 1 < len(ranks):
                lower, upper = ranks[rank_index]['minimum'], ranks[rank_index + 1]['minimum']
                division = ("III", "II", "I")[min(2, (player['mmr'] - lower) * 3 // (upper - lower))]
            history = [dict(row) for row in db.execute("SELECT * FROM history WHERE player=? AND match_id IN (SELECT id FROM matches WHERE season=?) ORDER BY rowid DESC", (principal.subject, season))]
            rewards = [r['cosmetic'] for r in db.execute("SELECT cosmetic FROM rewards WHERE season=? AND player=? ORDER BY cosmetic", (season, principal.subject))]
            return {"mmr": player['mmr'], "peak": player['peak'], "rank": rank, "division": division, "history": history, "rewards": rewards}

    def close_season(self, season: str, actor: str, now: int | None = None):
        """Idempotently grant cosmetic entitlements after the configured end.

        The calling administrative transport must authenticate and authorize actor.
        Cosmetic identifiers are entitlements, not game inventory assets.
        """
        now = int(time.time()) if now is None else now
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                row = db.execute("SELECT * FROM seasons WHERE id=?", (season,)).fetchone()
                if not row or now < row['ends']:
                    raise RankedError("Season has not ended")
                if db.execute("SELECT 1 FROM season_closures WHERE season=?", (season,)).fetchone():
                    db.commit()
                    return False
                if db.execute("SELECT 1 FROM matches WHERE season=? AND status='assigned'", (season,)).fetchone():
                    raise RankedError("Unresolved matches remain")
                rules = json.loads(row['rules_json'])
                for player in db.execute("SELECT * FROM players WHERE season=?", (season,)).fetchall():
                    rank = max((r for r in rules['ranks'] if r['minimum'] <= player['peak']), key=lambda r: r['minimum'])['name']
                    cosmetic = "season:" + season + ":" + rank.lower()
                    db.execute("INSERT OR IGNORE INTO rewards VALUES(?,?,?)", (season, player['player'], cosmetic))
                db.execute("DELETE FROM queue WHERE season=?", (season,))
                db.execute("INSERT INTO season_closures VALUES(?,?)", (season, now))
                self._audit(db, "season_closed", actor, {"season": season})
                db.commit()
                return True
            except Exception:
                db.rollback()
                raise

    def cancel_assignment(self, match_id: str, actor: str, reason: str):
        """Cancel an unresolved assignment without awarding or penalizing players."""
        if not reason.strip():
            raise RankedError("A cancellation reason is required")
        with self.connection() as db:
            db.execute("BEGIN IMMEDIATE")
            try:
                count = db.execute("UPDATE matches SET status='cancelled' WHERE id=? AND status='assigned'", (match_id,)).rowcount
                if not count:
                    raise RankedError("No unresolved assignment")
                self._audit(db, "assignment_cancelled", actor, {"match": match_id, "reason": reason})
                db.commit()
            except Exception:
                db.rollback()
                raise
