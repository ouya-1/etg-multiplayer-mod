"""Append-only, disk-backed metadata evidence primitives (no native content copies)."""
from __future__ import annotations

import hashlib
import json
import os
import sqlite3
from collections import Counter
from pathlib import Path

SCHEMA = 'etg.offline-audio-inventory.v1'
MAX_RECORD = 16 * 1024 * 1024
POLICY = {'synchronization_required': True, 'terminal': False, 'product_verification': False,
          'network_independent_exclusion': False, 'runtime_ownership': 'unresolved'}


def canonical(value):
    return json.dumps(value, ensure_ascii=True, sort_keys=True, separators=(',', ':'), allow_nan=False)


def identity(*values):
    return hashlib.sha256(canonical(values).encode('utf-8')).hexdigest()


def canonical_path(path):
    """Stable absolute identity path, independent of Windows extended IO spelling."""
    text = os.path.abspath(os.fspath(path))
    if os.name == 'nt' and text.startswith('\\\\?\\'):
        text = '\\\\' + text[8:] if text.startswith('\\\\?\\UNC\\') else text[4:]
    return Path(text)


def filesystem_path(path):
    """Read long Windows paths without changing machine long-path policy."""
    path = canonical_path(path)
    if os.name != 'nt':
        return path
    text = str(path)
    return Path('\\\\?\\UNC\\' + text[2:] if text.startswith('\\\\') else '\\\\?\\' + text)


def digest(path):
    h = hashlib.sha256()
    with filesystem_path(path).open('rb') as f:
        for data in iter(lambda: f.read(1024 * 1024), b''):
            h.update(data)
    return h.hexdigest()


def write_json(path, value):
    with filesystem_path(path).open('x', encoding='utf-8', newline='\n') as f:
        json.dump(value, f, ensure_ascii=True, sort_keys=True, indent=2, allow_nan=False)
        f.write('\n')


def within(path, root):
    # Callers resolve untrusted XML/audit symlink targets before this lexical check.
    # Re-resolving every ancestor for each of 23K manifest rows is very expensive on Windows.
    return canonical_path(path).is_relative_to(canonical_path(root))


class InvalidInput(Exception):
    def __init__(self, code, offset=None):
        super().__init__(code)
        self.code, self.offset = code, offset


class Store:
    def __init__(self, out):
        self.out = filesystem_path(out)
        self.db = sqlite3.connect(self.out / 'metadata.sqlite')
        self.db.executescript('''
            PRAGMA journal_mode=DELETE;
            CREATE TABLE inputs(id TEXT PRIMARY KEY,path TEXT,sha256 TEXT,size INTEGER,
                role TEXT,status TEXT,extra TEXT);
            CREATE TABLE items(id TEXT PRIMARY KEY,kind TEXT,identity_json TEXT);
            CREATE TABLE occurrences(id TEXT PRIMARY KEY,item_id TEXT,input_id TEXT,provenance TEXT,detail TEXT);
            CREATE INDEX occ_item ON occurrences(item_id);
            CREATE TABLE gaps(id INTEGER PRIMARY KEY,kind TEXT,input_id TEXT,severity TEXT,count INTEGER,detail TEXT);
            CREATE TABLE facts(id INTEGER PRIMARY KEY,kind TEXT,input_id TEXT,data TEXT);
            CREATE TABLE banks(input_id TEXT PRIMARY KEY,path TEXT,bank_id INTEGER,version INTEGER);
            CREATE TABLE events(input_id TEXT,bank_id INTEGER,event_id INTEGER,item_id TEXT,object_offset INTEGER);
            CREATE INDEX event_id ON events(event_id);
            CREATE TABLE claims(name TEXT,event_id INTEGER,bank_path TEXT,bank_id INTEGER,input_id TEXT,occ_id TEXT,kind TEXT);
            CREATE INDEX claim_name ON claims(name);
        ''')
        self.paths = {}
        self.commands = []
        self.stats = Counter()
        self.discovery = Counter()
        self.progress_count = 0

    def progress(self, phase, **counts):
        # Fixed phase/count metadata only, capped for bounded console diagnostics.
        if self.progress_count < 128:
            print(canonical({'phase': phase, **counts}), flush=True)
            self.progress_count += 1

    def gap(self, kind, inp=None, severity='gap', count=1, **detail):
        self.db.execute('INSERT INTO gaps(kind,input_id,severity,count,detail) VALUES(?,?,?,?,?)',
                        (kind, inp, severity, count, canonical(detail)))

    def fact(self, kind, inp, **data):
        self.db.execute('INSERT INTO facts(kind,input_id,data) VALUES(?,?,?)', (kind, inp, canonical(data)))

    def add(self, kind, key, inp, provenance, **detail):
        item = identity('item', kind, key)
        self.db.execute('INSERT OR IGNORE INTO items VALUES(?,?,?)', (item, kind, canonical(key)))
        occ = identity('occurrence', item, inp, provenance, detail)
        self.db.execute('INSERT OR IGNORE INTO occurrences VALUES(?,?,?,?,?)',
                        (occ, item, inp, canonical(provenance), canonical(detail)))
        return item, occ

    def register(self, path, role, expected=None):
        path = canonical_path(path)
        pathkey = str(path)
        if pathkey in self.paths:
            inp = self.paths[pathkey]
            self.fact('additional_input_role', inp, role=role)
            row = self.db.execute('SELECT sha256 FROM inputs WHERE id=?', (inp,)).fetchone()
            if expected and row[0] != expected.lower():
                self.gap('linked_input_hash_drift', inp, severity='integrity', expected_sha256=expected.lower(), actual_sha256=row[0])
                self.db.execute('UPDATE inputs SET status=? WHERE id=?', ('hash_mismatch', inp))
            return inp
        try:
            before = filesystem_path(path).stat()
            sha = digest(path)
            after = filesystem_path(path).stat()
            status = 'registered'
            if (before.st_size, before.st_mtime_ns) != (after.st_size, after.st_mtime_ns):
                status = 'hash_mismatch'
            if expected and sha != expected.lower():
                status = 'hash_mismatch'
            inp = identity('input', pathkey, sha)
            extra = {'mtime_ns': after.st_mtime_ns, 'expected_sha256': expected.lower() if expected else None}
            self.db.execute('INSERT INTO inputs VALUES(?,?,?,?,?,?,?)',
                            (inp, pathkey, sha, after.st_size, role, status, canonical(extra)))
            if status == 'hash_mismatch':
                self.gap('linked_input_hash_drift', inp, severity='integrity', expected_sha256=expected, actual_sha256=sha)
        except OSError as exc:
            inp = identity('missing_input', pathkey, expected)
            self.db.execute('INSERT INTO inputs VALUES(?,?,?,?,?,?,?)',
                            (inp, pathkey, None, None, role, 'missing', canonical({'expected_sha256': expected})))
            self.gap('missing_input', inp, severity='integrity', error_type=type(exc).__name__)
        self.paths[pathkey] = inp
        return inp

    def input(self, inp):
        row = self.db.execute('SELECT path,sha256,size,role,status,extra FROM inputs WHERE id=?', (inp,)).fetchone()
        return dict(zip(('path', 'sha256', 'size', 'role', 'status', 'extra'), row))

    def valid(self, inp):
        return self.input(inp)['status'] in ('registered', 'parsed', 'linked_verified', 'metadata_only', 'unsupported')

    def run_parser(self, inp, parser):
        record = self.input(inp)
        if not self.valid(inp):
            return
        self.db.execute('SAVEPOINT parse_input')
        try:
            parser(filesystem_path(record['path']), inp)
            if digest(record['path']) != record['sha256']:
                raise InvalidInput('hash_drift_during_read')
        except (InvalidInput, OSError, UnicodeError, ValueError, KeyError) as exc:
            self.db.execute('ROLLBACK TO parse_input')
            self.db.execute('RELEASE parse_input')
            code = exc.code if isinstance(exc, InvalidInput) else type(exc).__name__
            self.gap('input_parse_failure', inp, severity='integrity', code=code,
                     offset=getattr(exc, 'offset', None))
            self.db.execute('UPDATE inputs SET status=? WHERE id=?', ('invalid', inp))
        else:
            self.db.execute('RELEASE parse_input')
            self.db.execute("UPDATE inputs SET status='parsed' WHERE id=? AND status='registered'", (inp,))
        self.db.commit()

    def verify_final(self):
        # Recheck every consumed/linked input, including large JSONL, without buffering it.
        for index, (inp, path, sha, status) in enumerate(self.db.execute('SELECT id,path,sha256,status FROM inputs').fetchall()):
            if index % 1000 == 0:
                self.progress('final_input_hash_verification', inputs=index)
            if not sha:
                continue
            try:
                actual = digest(path)
            except OSError:
                actual = None
            if sha != actual:
                self.gap('hash_drift_after_scan', inp, severity='integrity', before_sha256=sha, after_sha256=actual)
                self.db.execute("UPDATE inputs SET status='hash_mismatch' WHERE id=?", (inp,))
        self.db.commit()

    def export(self, name, rows, chunk_rows):
        chunks = []
        stream = None
        count = 0
        index = 0
        for row in rows:
            if stream is None:
                filename = f'{name}-{index:05d}.jsonl'
                path = self.out / filename
                stream = path.open('x', encoding='utf-8', newline='\n')
                in_chunk = 0
            stream.write(canonical(row) + '\n')
            count += 1
            in_chunk += 1
            if in_chunk == chunk_rows:
                stream.close()
                chunks.append({'path': filename, 'rows': in_chunk, 'size': path.stat().st_size, 'sha256': digest(path)})
                stream = None
                index += 1
        if stream is not None:
            stream.close()
            chunks.append({'path': filename, 'rows': in_chunk, 'size': path.stat().st_size, 'sha256': digest(path)})
        return {'rows': count, 'chunks': chunks}

    def exports(self, chunk_rows):
        def inputs():
            for row in self.db.execute('SELECT id,path,sha256,size,role,status,extra FROM inputs ORDER BY path,id'):
                keys = ('id', 'path', 'sha256', 'size', 'role', 'status', 'extra')
                item = dict(zip(keys, row))
                item['extra'] = json.loads(item['extra'])
                yield item

        def items():
            for item, kind, key, n in self.db.execute('''SELECT i.id,i.kind,i.identity_json,count(o.id)
                    FROM items i LEFT JOIN occurrences o ON o.item_id=i.id GROUP BY i.id ORDER BY i.kind,i.id'''):
                yield {'id': item, 'kind': kind, 'identity': json.loads(key), 'occurrence_count': n, **POLICY}

        def occurrences():
            for occ, item, inp, loc, detail, status in self.db.execute('''SELECT o.*,i.status FROM occurrences o
                    JOIN inputs i ON o.input_id=i.id ORDER BY o.item_id,o.id'''):
                yield {'id': occ, 'item_id': item, 'input_id': inp, 'provenance': json.loads(loc),
                       'detail': json.loads(detail), 'input_status': status,
                       'parse_valid': status in ('parsed', 'linked_verified', 'metadata_only'), **POLICY}

        def gaps():
            for gid, kind, inp, severity, n, data in self.db.execute('SELECT * FROM gaps ORDER BY id'):
                yield {'id': gid, 'kind': kind, 'input_id': inp, 'severity': severity,
                       'affected_count': n, 'detail': json.loads(data), **POLICY}

        def facts():
            for fid, kind, inp, data in self.db.execute('SELECT * FROM facts ORDER BY id'):
                yield {'id': fid, 'kind': kind, 'input_id': inp, 'data': json.loads(data), **POLICY}
        return {name: self.export(name, rows(), chunk_rows) for name, rows in
                (('inputs', inputs), ('items', items), ('occurrences', occurrences), ('gaps', gaps), ('facts', facts))}


def jsonl_rows(path):
    """A bounded physical JSONL record; rejected large lines are drained, not loaded."""
    with filesystem_path(path).open('rb') as f:
        line = 0
        while True:
            offset = f.tell()
            raw = f.readline(MAX_RECORD + 1)
            if not raw:
                break
            line += 1
            if len(raw) > MAX_RECORD:
                total = len(raw)
                while raw and not raw.endswith(b'\n'):
                    raw = f.readline(MAX_RECORD + 1)
                    total += len(raw)
                yield None, {'line': line, 'byte_offset': offset, 'byte_length': total, 'error': 'oversize_jsonl_record'}
                continue
            loc = {'line': line, 'byte_offset': offset, 'byte_length': len(raw), 'record_sha256': hashlib.sha256(raw).hexdigest()}
            try:
                obj = json.loads(raw)
                if not isinstance(obj, dict):
                    raise ValueError('not_object')
                yield obj, loc
            except (ValueError, RecursionError):
                yield None, {**loc, 'error': 'malformed_jsonl_record'}
