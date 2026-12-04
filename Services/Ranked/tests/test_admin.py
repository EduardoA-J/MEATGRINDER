import json
import os
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from ranked import Principal, RankedService


class AdminTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.database = str(Path(self.temp.name) / 'ranked.sqlite')
        self.service = RankedService(self.database)
        self.now = int(time.time())
        self.service.create_season('current', self.now - 20, self.now + 100, 'private-user')

    def tearDown(self):
        self.temp.cleanup()

    def cli(self, *arguments):
        environment = dict(os.environ, PYTHONDONTWRITEBYTECODE='1')
        result = subprocess.run([sys.executable, str(Path(__file__).resolve().parents[1] / 'admin.py'), '--database', self.database, *arguments],
                                capture_output=True, text=True, timeout=10, env=environment)
        return result.returncode, json.loads(result.stdout)

    def test_health_and_redacted_audit(self):
        self.service.enqueue(Principal('private-player'), 'current', 'east', 2, 40, now=self.now)
        code, health = self.cli('health')
        self.assertEqual(code, 0)
        self.assertTrue(health['database_ok'])
        self.assertEqual(health['queued_players'], 1)
        self.assertFalse(health['ranked_operational'])
        code, report = self.cli('audit', '--limit', '5')
        self.assertEqual(code, 0)
        self.assertIn('queued', [event['action'] for event in report['events']])
        self.assertNotIn('private-player', json.dumps(report))
        self.assertNotIn('private-user', json.dumps(report))
        self.assertEqual(self.cli('audit', '--limit', '101')[0], 1)

    def test_cancel_is_audited_and_invalid_cancellation_is_sanitized(self):
        for i in range(4):
            self.service.enqueue(Principal(f'p{i}'), 'current', 'east', 2, 40, now=self.now)
        match = self.service.matchmake('current', 'east', 2, now=self.now)
        code, result = self.cli('cancel-assignment', '--match', match, '--reason', 'private-reason')
        self.assertEqual((code, result['action']), (0, 'assignment_cancelled'))
        self.assertEqual(self.cli('cancel-assignment', '--match', match, '--reason', 'private-reason')[0], 1)
        code, audit = self.cli('audit')
        self.assertNotIn('private-reason', json.dumps(audit))
        self.assertEqual(audit['events'][0]['action'], 'assignment_cancelled')

    def test_create_and_close_season_using_real_clock(self):
        self.assertEqual(self.cli('close-season', '--season', 'current')[0], 1)
        self.assertEqual(self.cli('create-season', '--season', 'future', '--starts', str(self.now + 100), '--ends', str(self.now + 200))[0], 0)
        self.assertEqual(self.cli('create-season', '--season', 'overlap', '--starts', str(self.now + 199), '--ends', str(self.now + 300))[0], 1)
        with self.service.connection() as db:
            self.assertEqual(db.execute('SELECT COUNT(*) FROM seasons').fetchone()[0], 2)

    def test_does_not_create_or_modify_missing_database(self):
        self.database = str(Path(self.temp.name) / 'missing.sqlite')
        code, output = self.cli('health')
        self.assertEqual((code, output['error']), (1, 'operation_failed'))
        self.assertFalse(Path(self.database).exists())


if __name__ == '__main__':
    unittest.main()
