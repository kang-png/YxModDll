"""YxMod crash intake and private viewer. Run behind nginx with Gunicorn."""
from contextlib import closing
from io import BytesIO
from pathlib import Path
from urllib.parse import parse_qs
import argparse
import gzip
import hashlib
import json
import logging
import os
import re
import sqlite3
import time
import uuid
import zlib

MAX_WIRE_BYTES = 2 * 1024 * 1024
MAX_LOG_BYTES = 8 * 1024 * 1024
STATIC = Path(__file__).with_name('web')
CRASH_LINE = re.compile(r'(?m)^\s*(?:Crash!!!|={5,} OUTPUTTING STACK TRACE ={5,}|A crash has been intercepted by the crash handler\.[^\r\n]*)\s*$')
SECRET = re.compile(r'(?i)((?:access[_-]?token|token|api[_-]?key|authorization|password|secret|securitytoken|accesskeysecret)\s*[=:]\s*["\']?)([^\s"\'&<>]+)')


def redact(text):
    text = re.sub(r'(?i)\b(Bearer|Basic)\s+[A-Za-z0-9+/=._~-]+', r'\1 [REDACTED]', text)
    text = SECRET.sub(r'\1[REDACTED]', text)
    text = re.sub(r'(?i)([A-Z]:[\\/]Users[\\/])[^\\/\r\n]+', r'\1[USER]', text)
    text = re.sub(r'(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])', '[IP]', text)
    return re.sub(r'(?<!\d)7656119\d{10}(?!\d)', '[STEAM_ID]', text)


def summarize(text):
    version = re.search(r'(?m)^\[YxMod\] Crash diagnostics build: ([0-9a-f]{64})\s*$', text)
    engine = re.search(r'Initialize engine version:\s*([^\r\n]{1,100})', text)
    crash_time = re.search(r'Error occurred at ([0-9_:-]+)', text)
    # Addresses change with ASLR; retain module/function names for grouping.
    start = CRASH_LINE.search(text)
    section = text[start.start():] if start else text
    frames = []
    for line in section.splitlines():
        if re.match(r'^0x[0-9a-fA-F]+\s+\(', line.strip()):
            frame = re.sub(r'^0x[0-9a-fA-F]+\s+', '', line.strip())
            frame = re.sub(r'\b0x[0-9a-fA-F]+\b', '<address>', frame)
            frames.append(frame[:240])
            if len(frames) == 3:
                break
    title = frames[0] if frames else 'Unity 原生崩溃（日志内未解析到函数名）'
    signature = hashlib.sha256('\n'.join(frames or [title]).encode()).hexdigest()[:16]
    return {'mod_version': version[1] if version else 'unknown',
            'engine_version': engine[1] if engine else 'unknown',
            'crash_time': crash_time[1] if crash_time else '',
            'title': title, 'signature': signature,
            'truncated': '[YxMod] Middle of oversized log omitted.' in text}


class Store:
    def __init__(self, path, retention_days=30, quota_bytes=512 * 1024 * 1024):
        self.path = Path(path)
        self.retention_days = retention_days
        self.quota_bytes = quota_bytes
        self.path.parent.mkdir(parents=True, exist_ok=True)
        with closing(self.connect()) as db:
            db.execute('PRAGMA auto_vacuum=INCREMENTAL')
            db.execute('PRAGMA journal_mode=WAL')
            db.executescript('''
                CREATE TABLE IF NOT EXISTS reports (
                    id TEXT PRIMARY KEY, client_id TEXT NOT NULL, digest TEXT NOT NULL,
                    created REAL NOT NULL, log_time REAL NOT NULL,
                    mod_version TEXT NOT NULL, engine_version TEXT NOT NULL,
                    crash_time TEXT NOT NULL, title TEXT NOT NULL, signature TEXT NOT NULL,
                    truncated INTEGER NOT NULL, log_bytes INTEGER NOT NULL,
                    stored_bytes INTEGER NOT NULL, content BLOB NOT NULL,
                    UNIQUE(client_id, digest)
                );
                CREATE INDEX IF NOT EXISTS reports_created ON reports(created DESC);
                CREATE INDEX IF NOT EXISTS reports_signature ON reports(signature);
            ''')

    def connect(self):
        db = sqlite3.connect(self.path, timeout=10)
        db.row_factory = sqlite3.Row
        db.execute('PRAGMA secure_delete=ON')
        return db

    def receive(self, client_id, digest, content, log_time):
        text = content.decode('utf-8-sig')
        if '\x00' in text or not CRASH_LINE.search(text):
            raise ValueError('No native crash marker in log')
        if hashlib.sha256(content).hexdigest() != digest:
            raise ValueError('Log checksum mismatch')
        text = redact(text)
        metadata = summarize(text)
        clean = text.encode('utf-8')
        if len(clean) > MAX_LOG_BYTES:
            raise ValueError('Redacted log exceeds 8 MiB')
        compressed = gzip.compress(clean, mtime=0)
        with closing(self.connect()) as db, db:
            db.execute('BEGIN IMMEDIATE')
            existing = db.execute('SELECT id FROM reports WHERE client_id=? AND digest=?', (client_id, digest)).fetchone()
            if existing:
                return {'ok': True, 'id': existing['id'], 'sha256': digest, 'duplicate': True}
            usage = db.execute('SELECT COUNT(*), COALESCE(SUM(stored_bytes),0) FROM reports').fetchone()
            if usage[0] >= 50000 or usage[1] + len(compressed) > self.quota_bytes:
                raise OverflowError('Crash storage quota reached')
            report_id = uuid.uuid4().hex
            db.execute('INSERT INTO reports VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?)',
                       (report_id, client_id, digest, time.time(), log_time,
                        metadata['mod_version'], metadata['engine_version'], metadata['crash_time'],
                        metadata['title'], metadata['signature'], metadata['truncated'],
                        len(clean), len(compressed), compressed))
        return {'ok': True, 'id': report_id, 'sha256': digest, 'duplicate': False}

    def cleanup(self, now=None):
        cutoff = (time.time() if now is None else now) - self.retention_days * 86400
        with closing(self.connect()) as db, db:
            count = db.execute('DELETE FROM reports WHERE created < ?', (cutoff,)).rowcount
        with closing(self.connect()) as db:
            db.execute('PRAGMA wal_checkpoint(TRUNCATE)')
            db.execute('PRAGMA incremental_vacuum(10000)')
        return count

    def listing(self, query, offset):
        where, parameters = '', []
        if query:
            where = ' WHERE (id LIKE ? OR mod_version LIKE ? OR title LIKE ? OR signature LIKE ?)'
            parameters = ['%' + query + '%'] * 4
        with closing(self.connect()) as db:
            total = db.execute('SELECT COUNT(*) FROM reports' + where, parameters).fetchone()[0]
            rows = db.execute('SELECT id,created,log_time,mod_version,engine_version,crash_time,title,signature,truncated,log_bytes FROM reports' +
                              where + ' ORDER BY created DESC,id LIMIT 50 OFFSET ?', parameters + [offset]).fetchall()
        return {'items': [dict(row) for row in rows], 'total': total, 'offset': offset, 'limit': 50}

    def stats(self):
        now = time.time()
        with closing(self.connect()) as db:
            row = db.execute('SELECT COUNT(*),COALESCE(SUM(created>=?),0),COUNT(DISTINCT signature),COALESCE(SUM(stored_bytes),0) FROM reports',
                             (now - 86400,)).fetchone()
        return {'total': row[0], 'last_24h': row[1], 'signatures': row[2], 'stored_bytes': row[3],
                'retention_days': self.retention_days, 'quota_bytes': self.quota_bytes}

    def report(self, report_id):
        with closing(self.connect()) as db:
            row = db.execute('SELECT * FROM reports WHERE id=?', (report_id,)).fetchone()
        if not row:
            return None
        result = dict(row)
        result['log'] = gzip.decompress(result.pop('content')).decode('utf-8')
        result.pop('client_id')
        return result


class App:
    def __init__(self, store):
        self.store = store

    def __call__(self, env, start_response):
        try:
            status, mime, body, extra = self.route(env)
        except (ValueError, UnicodeError, gzip.BadGzipFile, EOFError, zlib.error):
            status, mime, body, extra = 400, 'application/json', {'error': 'Invalid crash report'}, []
        except OverflowError:
            status, mime, body, extra = 507, 'application/json', {'error': 'Crash storage full; retry later'}, []
        except Exception:
            logging.exception('Crash service request failed')
            status, mime, body, extra = 500, 'application/json', {'error': 'Service unavailable'}, []
        if isinstance(body, (dict, list)):
            body = json.dumps(body, ensure_ascii=False).encode('utf-8')
        elif isinstance(body, str):
            body = body.encode('utf-8')
        headers = [('Content-Type', mime + '; charset=utf-8'), ('Content-Length', str(len(body))),
                   ('Cache-Control', 'no-store'), ('X-Content-Type-Options', 'nosniff'),
                   ('Content-Security-Policy', "default-src 'self'; style-src 'self'; script-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'")]
        from http import HTTPStatus
        start_response(f'{status} {HTTPStatus(status).phrase}', headers + extra)
        return [body]

    def route(self, env):
        path, method = env.get('PATH_INFO', ''), env.get('REQUEST_METHOD', 'GET')
        if path == '/api/crash/health' and method == 'GET':
            return 200, 'application/json', {'ok': True, 'retention_days': self.store.retention_days}, []
        if path == '/api/crash/upload' and method == 'POST':
            length = int(env.get('CONTENT_LENGTH') or 0)
            if not 1 <= length <= MAX_WIRE_BYTES:
                return 413, 'application/json', {'error': 'Upload exceeds 2 MiB'}, []
            if env.get('HTTP_ORIGIN') or env.get('HTTP_CONTENT_ENCODING') != 'gzip' or env.get('CONTENT_TYPE', '').split(';')[0] != 'text/plain':
                return 415, 'application/json', {'error': 'Expected gzip-compressed text log'}, []
            client_id = env.get('HTTP_X_YXMOD_CLIENT', '')
            digest = env.get('HTTP_X_YXMOD_SHA256', '')
            if not re.fullmatch(r'[0-9a-f]{32}', client_id) or not re.fullmatch(r'[0-9a-f]{64}', digest):
                raise ValueError('Invalid report identity')
            log_time = float(env.get('HTTP_X_YXMOD_LOG_TIME', '0'))
            if not 0 <= log_time <= time.time() + 86400:
                raise ValueError('Invalid log timestamp')
            body = env['wsgi.input'].read(length)
            if len(body) != length:
                raise ValueError('Incomplete request')
            with gzip.GzipFile(fileobj=BytesIO(body)) as stream:
                content = stream.read(MAX_LOG_BYTES + 1)
            if len(content) > MAX_LOG_BYTES:
                return 413, 'application/json', {'error': 'Expanded log exceeds 8 MiB'}, []
            return 200, 'application/json', self.store.receive(client_id, digest, content, log_time), []
        if not path.startswith('/crashes/'):
            return 404, 'application/json', {'error': 'Not found'}, []
        # nginx authenticates /crashes/ and overwrites this header, never trusting the caller.
        if not env.get('HTTP_X_YXMOD_ADMIN'):
            return 401, 'application/json', {'error': 'Authentication required'}, []
        if method != 'GET':
            return 405, 'application/json', {'error': 'Method not allowed'}, [('Allow', 'GET')]
        files = {'/crashes/': ('index.html', 'text/html'), '/crashes/app.js': ('app.js', 'text/javascript'),
                 '/crashes/style.css': ('style.css', 'text/css')}
        if path in files:
            name, mime = files[path]
            return 200, mime, (STATIC / name).read_bytes(), []
        if path == '/crashes/api/stats':
            return 200, 'application/json', self.store.stats(), []
        if path == '/crashes/api/reports':
            args = parse_qs(env.get('QUERY_STRING', ''))
            offset = max(0, min(int(args.get('offset', ['0'])[0]), 50000))
            query = args.get('q', [''])[0][:160].strip()
            return 200, 'application/json', self.store.listing(query, offset), []
        match = re.fullmatch(r'/crashes/api/reports/([0-9a-f]{32})(/log)?', path)
        if match:
            report = self.store.report(match[1])
            if report:
                if match[2]:
                    return 200, 'text/plain', report['log'], [('Content-Disposition', f'attachment; filename="crash-{match[1]}.txt"')]
                return 200, 'application/json', report, []
        return 404, 'application/json', {'error': 'Not found'}, []


def create_app():
    return App(Store(os.environ.get('YXMOD_CRASH_DB', '/var/lib/yxmod-crash/reports.sqlite3'),
                     int(os.environ.get('YXMOD_CRASH_RETENTION_DAYS', '30')),
                     int(os.environ.get('YXMOD_CRASH_QUOTA_BYTES', str(512 * 1024 * 1024)))))


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--cleanup', action='store_true')
    parser.add_argument('--dev-port', type=int)
    args = parser.parse_args()
    app = create_app()
    if args.cleanup:
        print(json.dumps({'deleted': app.store.cleanup(), 'retention_days': app.store.retention_days}))
    elif args.dev_port:
        from wsgiref.simple_server import make_server
        def preview(env, start_response):
            if env.get('REMOTE_ADDR') in ('127.0.0.1', '::1'):
                env['HTTP_X_YXMOD_ADMIN'] = 'local-preview'
            return app(env, start_response)
        print(f'Local URL: http://127.0.0.1:{args.dev_port}/crashes/', flush=True)
        make_server('127.0.0.1', args.dev_port, preview).serve_forever()
    else:
        parser.error('Use Gunicorn in production, or --cleanup / --dev-port locally')
