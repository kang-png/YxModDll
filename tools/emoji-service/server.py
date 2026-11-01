"""Public PNG/GIF upload endpoint. Gitee credentials remain on this server."""
from collections import OrderedDict
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from io import BytesIO
from pathlib import Path
import hashlib
import json
import re
import threading
import time
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen
from PIL import Image

MAX_BYTES = 256 * 1024
MAX_GIF_BYTES = 8 * 1024 * 1024
MAX_PANORAMA_BYTES = 32 * 1024 * 1024
Image.MAX_IMAGE_PIXELS = 8192 * 4096


def normalize(data, panorama=False):
    if not panorama and data.startswith((b'GIF87a', b'GIF89a')):
        return normalize_gif(data)
    limit = MAX_PANORAMA_BYTES if panorama else MAX_BYTES
    if not 24 <= len(data) <= limit or not data.startswith(b'\x89PNG\r\n\x1a\n'):
        raise ValueError('Invalid PNG size')
    with Image.open(BytesIO(data)) as image:
        dimensions = (0 < image.height <= 4096 and image.width == image.height * 2) if panorama else (0 < image.width <= 512 and 0 < image.height <= 512)
        if image.format != 'PNG' or not dimensions:
            raise ValueError('Invalid image dimensions')
        image.load()
        clean = image if panorama and image.mode in ('RGB', 'RGBA') else image.convert('RGBA')
        clean.info.clear()
        result = BytesIO()
        clean.save(result, format='PNG')
        if not panorama and result.tell() > MAX_BYTES:
            clean.thumbnail((256, 256))
            result = BytesIO()
            clean.save(result, format='PNG')
        if result.tell() > limit:
            raise ValueError('Encoded image too large')
        return result.getvalue()


def normalize_gif(data):
    if not 13 <= len(data) <= MAX_GIF_BYTES:
        raise ValueError('Invalid GIF size')
    with Image.open(BytesIO(data)) as image:
        if image.format != 'GIF' or not (0 < image.width <= 2048 and 0 < image.height <= 2048):
            raise ValueError('Invalid GIF dimensions')
        if image.n_frames > 300 or image.width * image.height * image.n_frames > 64 * 1024 * 1024:
            raise ValueError('GIF has too many frames or pixels')
        loop = image.info.get('loop')
        frames, durations = [], []
        for index in range(image.n_frames):
            image.seek(index)
            durations.append(max(20, image.info.get('duration', 100)))
            # Pillow composes source disposal modes before converting each frame.
            frame = image.convert('RGBA')
            frame.thumbnail((512, 512))
            frame.info.clear()
            frames.append(frame)
        result = BytesIO()
        options = {} if loop is None else {'loop': loop}
        frames[0].save(result, format='GIF', save_all=True, append_images=frames[1:],
                       duration=durations, disposal=2, optimize=False, **options)
        if result.tell() > MAX_GIF_BYTES:
            raise ValueError('Encoded GIF too large')
        return result.getvalue()


class Storage:
    def __init__(self, config):
        self.config = config
        self.cache = OrderedDict()
        self.lock = threading.Lock()
        self.upload_lock = threading.Lock()

    def upload(self, source, panorama=False):
        data = normalize(source, panorama)
        digest = hashlib.sha256(data).hexdigest()
        key = (panorama, digest)
        with self.lock:
            if key in self.cache:
                self.cache.move_to_end(key)
                return self.cache[key]
        # Gitee commits to one branch must be serialized to avoid branch-update conflicts.
        with self.upload_lock:
            with self.lock:
                if key in self.cache:
                    return self.cache[key]
            return self._upload(data, digest, panorama)

    def _upload(self, data, digest, panorama):
        import base64
        cfg = self.config
        gif = data.startswith((b'GIF87a', b'GIF89a'))
        path = ('panorama/' if panorama else 'upload/') + digest + ('.gif' if gif else '.png')
        raw = f"https://gitee.com/{cfg['owner']}/{cfg['repo']}/raw/{cfg['branch']}/{path}"
        api = f"https://gitee.com/api/v5/repos/{cfg['owner']}/{cfg['repo']}/contents/{path}"
        body = urlencode({'access_token': cfg['token'], 'content': base64.b64encode(data).decode(),
                          'message': '上传 YxMod 全景图' if panorama else '上传 YxMod 图片表情', 'branch': cfg['branch']}).encode()
        request = Request(api, data=body, headers={'Content-Type': 'application/x-www-form-urlencoded'}, method='POST')
        try:
            with urlopen(request, timeout=120 if panorama else 35) as response:
                if response.status not in (200, 201):
                    raise RuntimeError('Gitee rejected upload')
        except HTTPError as error:
            if error.code not in (400, 409):
                raise RuntimeError('Gitee upload unavailable') from None
        with urlopen(raw, timeout=45 if panorama else 15) as response:
            verified = response.read((MAX_PANORAMA_BYTES if panorama else MAX_GIF_BYTES if gif else MAX_BYTES) + 1)
        if hashlib.sha256(verified).hexdigest() != digest:
            raise RuntimeError('Public image verification failed')
        result = {'url': raw, 'sha256': digest}
        with self.lock:
            self.cache[(panorama, digest)] = result
            while len(self.cache) > 1024:
                self.cache.popitem(last=False)
        return result


class Handler(BaseHTTPRequestHandler):
    storage = None
    slots = threading.BoundedSemaphore(4)
    panorama_slot = threading.BoundedSemaphore(1)
    recent = OrderedDict()
    rate_lock = threading.Lock()

    def log_message(self, *_):
        pass  # Never log payloads or upstream credential-bearing requests.

    def reply(self, status, value):
        body = json.dumps(value, ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header('Content-Type', 'application/json; charset=utf-8')
        self.send_header('Content-Length', str(len(body)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path == '/api/emoji/health':
            return self.reply(200, {'ok': True, 'provider': 'gitee', 'panorama': True, 'gif': True})
        match = re.fullmatch(r'/api/panorama/image/([0-9a-f]{64})\.png', self.path)
        if not match:
            return self.reply(404, {'error': 'Not found'})
        if not self.slots.acquire(blocking=False):
            return self.reply(503, {'error': 'Image server busy'})
        cfg = self.storage.config
        raw = f"https://gitee.com/{cfg['owner']}/{cfg['repo']}/raw/{cfg['branch']}/panorama/{match[1]}.png"
        try:
            with urlopen(raw, timeout=45) as upstream:
                data = upstream.read(MAX_PANORAMA_BYTES + 1)
            if len(data) > MAX_PANORAMA_BYTES or hashlib.sha256(data).hexdigest() != match[1]:
                return self.reply(502, {'error': 'Image verification failed'})
            self.send_response(200)
            self.send_header('Content-Type', 'image/png')
            self.send_header('Content-Length', str(len(data)))
            self.send_header('Access-Control-Allow-Origin', '*')
            self.send_header('Cache-Control', 'public, max-age=31536000, immutable')
            self.send_header('X-Content-Type-Options', 'nosniff')
            self.end_headers()
            self.wfile.write(data)
        except HTTPError as error:
            self.reply(404 if error.code == 404 else 502, {'error': 'Image unavailable'})
        except Exception:
            self.reply(502, {'error': 'Image unavailable'})
        finally:
            self.slots.release()

    def do_POST(self):
        panorama = self.path == '/api/panorama/upload'
        if self.path != '/api/emoji/upload' and not panorama:
            return self.reply(404, {'error': 'Not found'})
        try:
            length = int(self.headers.get('Content-Length', '0'))
        except ValueError:
            length = 0
        if not 13 <= length <= (MAX_PANORAMA_BYTES if panorama else MAX_GIF_BYTES):
            return self.reply(413, {'error': 'Image too large or empty'})
        ip = self.headers.get('X-Real-IP', self.client_address[0])
        now = time.monotonic()
        with self.rate_lock:
            if now - self.recent.get(ip, -10) < 2:
                return self.reply(429, {'error': 'Please retry shortly'})
            self.recent[ip] = now
            self.recent.move_to_end(ip)
            while len(self.recent) > 4096:
                self.recent.popitem(last=False)
        if not self.slots.acquire(blocking=False):
            return self.reply(503, {'error': 'Uploader busy'})
        if panorama and not self.panorama_slot.acquire(blocking=False):
            self.slots.release()
            return self.reply(503, {'error': 'Panorama uploader busy'})
        try:
            self.connection.settimeout(60 if panorama else 15)
            data = self.rfile.read(length)
            if len(data) != length:
                return self.reply(400, {'error': 'Incomplete upload'})
            result = self.storage.upload(data, panorama)
            self.reply(200, result)
        except (ValueError, OSError, Image.DecompressionBombError):
            self.reply(400, {'error': 'Invalid PNG/GIF image'})
        except Exception:
            self.reply(502, {'error': 'Image hosting temporarily unavailable'})
        finally:
            if panorama:
                self.panorama_slot.release()
            self.slots.release()


if __name__ == '__main__':
    Handler.storage = Storage(json.loads(Path('/etc/yxmod-emoji/config.json').read_text()))
    ThreadingHTTPServer(('127.0.0.1', 18276), Handler).serve_forever()
