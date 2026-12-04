import concurrent.futures
import json
import sqlite3
import tempfile
import unittest
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from ranked import DenyAllVerifier, Principal, RankedError, RankedService, VerifiedResult


class IndependentVerifierFixture:
    def __init__(self, result):
        self.result = result

    def verify(self, match_id, evidence_reference):
        if evidence_reference != "fixture-verified":
            raise RankedError("Evidence rejected")
        return self.result


class RankedTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.database = str(Path(self.temp.name) / "ranked.sqlite")
        self.service = RankedService(self.database)
        self.service.create_season("s1", 1, 10000, "admin")

    def tearDown(self):
        self.temp.cleanup()

    def assigned(self, size=2):
        for index in range(size * 2):
            self.service.enqueue(Principal(f"p{index}"), "s1", "us-east", size, 40, now=10)
        match = self.service.matchmake("s1", "us-east", size, now=20)
        with self.service.connection() as db:
            roster = tuple((r['player'], r['team']) for r in db.execute("SELECT player,team FROM roster WHERE match_id=?", (match,)))
        return match, roster

    def test_denies_unconfigured_verifier_and_does_not_change_mmr(self):
        match, _ = self.assigned()
        with self.assertRaises(RankedError):
            self.service.accept_result(match, "anything")
        self.assertEqual(self.service.profile(Principal("p0"), "s1")['mmr'], 1000)

    def test_result_is_atomic_and_idempotent_under_concurrent_retries(self):
        match, roster = self.assigned(4)
        result = VerifiedResult(match, roster, 0, (roster[0][0],), True, "evidence-1")
        service = RankedService(self.database, IndependentVerifierFixture(result))
        with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
            outcomes = list(pool.map(lambda _: service.accept_result(match, "fixture-verified"), range(4)))
        self.assertEqual(outcomes.count(True), 1)
        self.assertEqual(outcomes.count(False), 3)
        with service.connection() as db:
            self.assertEqual(db.execute("SELECT count(*) FROM history").fetchone()[0], 8)
        abandoned = service.profile(Principal(roster[0][0]), "s1")['history'][0]
        self.assertEqual(abandoned['abandoned'], 1)
        self.assertEqual(abandoned['delta'], (16 if roster[0][1] == 0 else -16) - 25)

    def test_wrong_roster_conflict_and_invalid_match(self):
        match, roster = self.assigned()
        service = RankedService(self.database, IndependentVerifierFixture(VerifiedResult(match, roster[:-1], 0, (), True, "e1")))
        with self.assertRaises(RankedError):
            service.accept_result(match, "fixture-verified")
        service.verifier = IndependentVerifierFixture(VerifiedResult(match, roster, None, (), False, "e2"))
        self.assertTrue(service.accept_result(match, "fixture-verified"))
        self.assertEqual(service.profile(Principal("p0"), "s1")['history'], [])
        service.verifier = IndependentVerifierFixture(VerifiedResult(match, roster, 0, (), True, "e3"))
        with self.assertRaises(RankedError):
            service.accept_result(match, "fixture-verified")

    def test_queue_constraints_and_cancellation(self):
        match, _ = self.assigned()
        with self.assertRaises(RankedError):
            self.service.enqueue(Principal("p0"), "s1", "us-east", 2, 40, now=30)
        self.service.cancel_assignment(match, "operator", "No trusted session started")
        self.service.enqueue(Principal("p0"), "s1", "us-east", 2, 40, now=30)
        with self.assertRaises(RankedError):
            self.service.enqueue(Principal("p0"), "s1", "us-east", 2, 40, now=30)
        with self.assertRaises(RankedError):
            self.service.enqueue(Principal("p5"), "s1", "us-east", 2, 101, now=30)
        self.assertTrue(self.service.dequeue(Principal("p0"), "s1"))

    def test_season_close_awards_once_and_requires_resolved_matches(self):
        match, _ = self.assigned()
        with self.assertRaises(RankedError):
            self.service.close_season("s1", "admin", now=10000)
        self.service.cancel_assignment(match, "admin", "Session cancelled")
        self.assertTrue(self.service.close_season("s1", "admin", now=10000))
        self.assertFalse(self.service.close_season("s1", "admin", now=10000))
        self.assertEqual(self.service.profile(Principal("p0"), "s1")['rewards'], ["season:s1:silver"])
        with self.service.connection() as db:
            self.assertEqual(db.execute("SELECT count(*) FROM audit WHERE action='season_closed'").fetchone()[0], 1)

    def test_invalid_rules_are_rejected(self):
        source = Path(__file__).resolve().parents[1] / "rules.json"
        rules = json.loads(source.read_text())
        for key, value in [("rating_scale", 0), ("maximum_mmr", -1), ("k_factor", True), ("initial_window", 99999), ("carryover_percent", 101)]:
            broken = dict(rules, **{key: value})
            path = Path(self.temp.name) / "bad.json"
            path.write_text(json.dumps(broken))
            with self.subTest(key=key), self.assertRaises(RankedError):
                RankedService(self.database, rules_path=str(path))

    def test_season_carryover_snapshots_rules_and_preserves_prior_results(self):
        match, roster = self.assigned()
        service = RankedService(self.database, IndependentVerifierFixture(VerifiedResult(match, roster, 0, (), True, 'season-one-evidence')))
        service.accept_result(match, 'fixture-verified')
        player = roster[0][0]
        with service.connection() as db:
            db.execute('UPDATE players SET mmr=1200,peak=1400 WHERE season=? AND player=?', ('s1', player))
        prior_history = service.profile(Principal(player), 's1')['history']
        service.create_season('s2', 10000, 20000, 'admin')
        with self.assertRaises(RankedError):
            service.enqueue(Principal(player), 's2', 'east', 2, 40, now=10001)
        service.close_season('s1', 'admin', now=10000)
        service.rules['carryover_percent'] = 0  # The s2 snapshot still retains 50 percent.
        service.enqueue(Principal(player), 's2', 'east', 2, 40, now=10001)
        service.enqueue(Principal('new-player'), 's2', 'east', 2, 40, now=10001)
        self.assertEqual(service.profile(Principal(player), 's2')['mmr'], 1100)
        self.assertEqual(service.profile(Principal('new-player'), 's2')['mmr'], 1000)
        prior = service.profile(Principal(player), 's1')
        self.assertEqual(prior['history'], prior_history)
        self.assertEqual(prior['peak'], 1400)
        self.assertEqual(prior['rewards'], ['season:s1:platinum'])
        with self.assertRaises(RankedError):
            service.create_season('retroactive', 20000 - 1, 30000, 'admin')
        service.close_season('s2', 'admin', now=20000)
        service.create_season('s3', 20000, 30000, 'admin')
        service.enqueue(Principal(player), 's3', 'east', 2, 40, now=20001)
        self.assertEqual(service.profile(Principal(player), 's3')['mmr'], 1000)

    def test_reused_evidence_rolls_back_and_extreme_ratings_do_not_overflow(self):
        first, roster = self.assigned()
        with self.service.connection() as db:
            db.execute("UPDATE players SET mmr=CASE WHEN player IN (?,?) THEN 0 ELSE 100000 END", (roster[0][0], roster[1][0]))
        service = RankedService(self.database, IndependentVerifierFixture(VerifiedResult(first, roster, 0, (), True, "same-evidence")))
        self.assertTrue(service.accept_result(first, "fixture-verified"))
        for i in range(4, 8):
            service.enqueue(Principal(f"p{i}"), "s1", "east", 2, 40, now=10)
        second = service.matchmake("s1", "east", 2, now=20)
        with service.connection() as db:
            second_roster = tuple((r['player'], r['team']) for r in db.execute("SELECT player,team FROM roster WHERE match_id=?", (second,)))
        service.verifier = IndependentVerifierFixture(VerifiedResult(second, second_roster, 0, (), True, "same-evidence"))
        with self.assertRaises(RankedError):
            service.accept_result(second, "fixture-verified")
        with service.connection() as db:
            self.assertEqual(db.execute("SELECT status FROM matches WHERE id=?", (second,)).fetchone()[0], 'assigned')
            self.assertEqual(db.execute("SELECT count(*) FROM history WHERE match_id=?", (second,)).fetchone()[0], 0)

    def test_region_size_and_time_window(self):
        for i in range(3):
            self.service.enqueue(Principal(f"p{i}"), "s1", "east", 2, 40, now=10)
        self.service.enqueue(Principal("p3"), "s1", "west", 2, 40, now=10)
        self.assertIsNone(self.service.matchmake("s1", "east", 2, now=20))
        self.service.dequeue(Principal("p3"), "s1")
        self.service.enqueue(Principal("p3"), "s1", "east", 2, 40, now=10)
        with self.service.connection() as db:
            db.execute("UPDATE players SET mmr=1200 WHERE player='p3'")
        self.assertIsNone(self.service.matchmake("s1", "east", 2, now=20))
        self.assertIsNotNone(self.service.matchmake("s1", "east", 2, now=140))


if __name__ == "__main__":
    unittest.main()
