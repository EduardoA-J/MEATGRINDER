"""Local-only operator CLI; OS access to the database is the authorization boundary."""
import argparse
import json
import sqlite3
import sys
from pathlib import Path

from ranked import RankedError, RankedService


def build_parser():
    parser = argparse.ArgumentParser(description="Local development Ranked administration")
    parser.add_argument('--database', required=True, help='Existing local Ranked SQLite database')
    commands = parser.add_subparsers(dest='command', required=True)
    commands.add_parser('health')
    audit = commands.add_parser('audit')
    audit.add_argument('--limit', type=int, default=20)
    create = commands.add_parser('create-season')
    create.add_argument('--season', required=True)
    create.add_argument('--starts', type=int, required=True, help='UTC Unix seconds')
    create.add_argument('--ends', type=int, required=True, help='UTC Unix seconds')
    close = commands.add_parser('close-season')
    close.add_argument('--season', required=True)
    cancel = commands.add_parser('cancel-assignment')
    cancel.add_argument('--match', required=True)
    cancel.add_argument('--reason', required=True)
    return parser


def open_existing(path):
    target = Path(path).resolve(strict=True)
    if not target.is_file():
        raise RankedError('Expected an existing database file')
    # Check a recognizable schema read-only before the domain service may open it.
    with sqlite3.connect(target.as_uri() + '?mode=ro', uri=True) as db:
        names = {r[0] for r in db.execute("SELECT name FROM sqlite_master WHERE type='table'")}
        if not {'seasons', 'players', 'queue', 'matches', 'roster', 'history', 'audit', 'season_closures'}.issubset(names):
            raise RankedError('Not a Ranked database')
    return RankedService(str(target))


def health(service):
    with service.connection() as db:
        integrity = db.execute('PRAGMA quick_check').fetchone()[0]
        status = {row['status']: row['count'] for row in db.execute('SELECT status,COUNT(*) AS count FROM matches GROUP BY status')}
        return {'database_ok': integrity == 'ok', 'seasons': db.execute('SELECT COUNT(*) FROM seasons').fetchone()[0],
                'queued_players': db.execute('SELECT COUNT(*) FROM queue').fetchone()[0],
                'matches_by_status': status, 'audit_events': db.execute('SELECT COUNT(*) FROM audit').fetchone()[0],
                'ranked_operational': False}


def audit(service, limit):
    if not 1 <= limit <= 100:
        raise RankedError('Audit limit must be between 1 and 100')
    with service.connection() as db:
        # Actor and detail may contain identifiers or operator-supplied text.
        return {'events': [{'at': row['at'], 'action': row['action']} for row in
                           db.execute('SELECT at,action FROM audit ORDER BY id DESC LIMIT ?', (limit,))]}


def run(argv=None):
    args = build_parser().parse_args(argv)
    try:
        service = open_existing(args.database)
        if args.command == 'health':
            result = health(service)
        elif args.command == 'audit':
            result = audit(service, args.limit)
        elif args.command == 'create-season':
            service.create_season(args.season, args.starts, args.ends, 'local-operator')
            result = {'ok': True, 'action': 'season_created'}
        elif args.command == 'close-season':
            changed = service.close_season(args.season, 'local-operator')
            result = {'ok': True, 'action': 'season_closed', 'changed': changed}
        else:
            service.cancel_assignment(args.match, 'local-operator', args.reason)
            result = {'ok': True, 'action': 'assignment_cancelled'}
        print(json.dumps(result, sort_keys=True))
        return 0
    except (OSError, sqlite3.Error, ValueError, RankedError):
        # Do not echo paths, operator input or database error text to logs/stdout.
        print(json.dumps({'ok': False, 'error': 'operation_failed'}))
        return 1


if __name__ == '__main__':
    sys.exit(run())
