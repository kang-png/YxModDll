"""Exercise QQ notification and replacement against a local OneBot fixture."""
import importlib.util
import json
from pathlib import Path
import subprocess
import threading
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('notify_qq', ROOT / '.github/scripts/notify-qq.py')
notify = importlib.util.module_from_spec(spec)
spec.loader.exec_module(notify)


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_HEAD(self):
        self.send_response(200)
        self.send_header('Content-Length', '100')
        self.end_headers()

    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers['Content-Length'])).decode('utf-8-sig'))
        action = self.path.strip('/')
        self.server.calls.append((action, body))
        data = {}
        if action == 'get_group_root_files':
            data = {'files': self.server.files}
        if action == 'upload_group_file' and self.server.mode == 'success':
            self.server.files.append({'file_name': body['name'], 'file_id': 'new', 'busid': 102})
        if action == 'delete_group_file':
            self.server.files = [f for f in self.server.files if f['file_id'] != body['file_id']]
        failed = self.server.mode == 'rejected' and action in ('upload_group_file', 'send_group_msg')
        result = {'status': 'failed' if failed else 'ok', 'retcode': 100 if failed else 0, 'data': data}
        self.send_response(200)
        self.send_header('Content-Type', 'application/json')
        self.end_headers()
        self.wfile.write(json.dumps(result, ensure_ascii=False).encode('utf-8'))


class QqTests(unittest.TestCase):
    def setUp(self):
        self.server = ThreadingHTTPServer(('127.0.0.1', 0), Handler)
        self.server.mode, self.server.calls = 'success', []
        self.server.files = [
            {'file_name': 'YxModRelease.zip', 'file_id': 'x32', 'busid': 102},
            {'file_name': 'YxModRelease-x64.zip', 'file_id': 'old', 'busid': 102}]
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.base = f'http://127.0.0.1:{self.server.server_port}'

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join()

    def upload(self):
        return subprocess.run([
            'pwsh', '-NoProfile', '-NonInteractive', '-File',
            str(ROOT / '.github/scripts/upload-qq-group-file.ps1'),
            '-Token', 'fixture-token', '-BaseUrl', self.base,
            '-FileSource', self.base + '/fixture.zip', '-GroupId', '385272989',
            '-FileName', 'YxModRelease-x64.zip', '-SkipNotification'],
            capture_output=True, encoding='utf-8', timeout=30)

    def test_upload_before_delete_and_preserve_x32(self):
        result = self.upload()
        self.assertEqual(result.returncode, 0, result.stderr + result.stdout)
        actions = [action for action, _ in self.server.calls]
        self.assertLess(actions.index('upload_group_file'), actions.index('delete_group_file'))
        self.assertEqual({f['file_id'] for f in self.server.files}, {'x32', 'new'})
        self.assertNotIn('send_group_msg', actions)

    def test_http_200_api_failure_retains_previous_files(self):
        self.server.mode = 'rejected'
        result = self.upload()
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn('delete_group_file', [a for a, _ in self.server.calls])
        self.assertEqual({f['file_id'] for f in self.server.files}, {'x32', 'old'})

    def test_unconfirmed_upload_fails_without_deleting_old(self):
        self.server.mode = 'unconfirmed'
        result = self.upload()
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn('delete_group_file', [a for a, _ in self.server.calls])

    def test_notice_preserves_utf8_quotes_and_cq_as_plain_text(self):
        title = '中文 "引号" $([System.IO.File]::Delete("x")) [CQ:at,qq=all]'
        message = notify.commit_message({'commits': [{'message': title, 'author': {'name': '作者'}}]},
                                        'kang-png/YxModDll', 'x64', 'a' * 40)
        notify.send(message, self.base, 'fixture-token', '385272989')
        body = self.server.calls[-1][1]
        self.assertEqual(body['message'][0]['type'], 'text')
        self.assertIn(title, body['message'][0]['data']['text'])
        self.assertIn('x64 / 64位', message)
        self.assertIn('x32 / 32位', notify.commit_message({}, 'repo', 'master', 'b' * 40))

    def test_rejected_notice_fails_the_workflow(self):
        self.server.mode = 'rejected'
        with self.assertRaises(RuntimeError):
            notify.send('fixture', self.base, 'fixture-token', '385272989')

    def test_release_lists_separate_packages(self):
        text = notify.release_message('kang-png/YxModDll', 'c' * 40)
        self.assertIn('YxMod-x64-Setup.exe', text)
        self.assertIn('YxModRelease-x64.zip', text)
        self.assertIn('32位版保持独立', text)


if __name__ == '__main__':
    unittest.main(verbosity=2)
