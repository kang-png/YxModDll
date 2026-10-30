import importlib.util
from io import BytesIO
from pathlib import Path
import hashlib
import unittest
from types import SimpleNamespace
from unittest.mock import patch
from PIL import Image, PngImagePlugin

spec = importlib.util.spec_from_file_location('emoji_service', Path(__file__).parents[1] / 'tools/emoji-service/server.py')
server = importlib.util.module_from_spec(spec)
spec.loader.exec_module(server)


def png(size=(32, 32), metadata=False):
    result = BytesIO()
    info = PngImagePlugin.PngInfo()
    if metadata:
        info.add_text('private-path', 'fixture-local-path')
    Image.new('RGBA', size, (120, 20, 180, 180)).save(result, format='PNG', pnginfo=info)
    return result.getvalue()


class Response(BytesIO):
    status = 201


class UploadTests(unittest.TestCase):
    def test_normalize_preserves_pixels_and_removes_metadata(self):
        result = server.normalize(png(metadata=True) + b'non-image trailing payload')
        image = Image.open(BytesIO(result))
        self.assertEqual(image.getpixel((1, 1)), (120, 20, 180, 180))
        self.assertNotIn('private-path', image.info)
        self.assertNotIn(b'trailing payload', result)

    def test_reject_non_png(self):
        with self.assertRaises(ValueError):
            server.normalize(b'not an image' * 10)

    def test_reject_oversized_body(self):
        with self.assertRaises(ValueError):
            server.normalize(png() + b'0' * server.MAX_BYTES)

    def test_reject_oversized_dimensions_before_full_decode(self):
        with self.assertRaises(ValueError):
            server.normalize(png((513, 32)))

    def test_panorama_keeps_resolution_pixels_and_ratio(self):
        data = server.normalize(png((2048, 1024), metadata=True), panorama=True)
        with Image.open(BytesIO(data)) as image:
            self.assertEqual(image.size, (2048, 1024))
            self.assertEqual(image.getpixel((100, 100)), (120, 20, 180, 180))
            self.assertNotIn('private-path', image.info)

    def test_panorama_rejects_square_and_overlarge_dimensions(self):
        for size in [(512, 512), (8194, 4097)]:
            with self.assertRaises(ValueError):
                server.normalize(png(size), panorama=True)

    def test_panorama_and_emoji_have_separate_storage_paths(self):
        source = png((128, 64))
        data = server.normalize(source, panorama=True)
        store = server.Storage({'owner': 'fixture', 'repo': 'images', 'branch': 'master', 'token': 'fixture-secret'})
        with patch.object(server, 'urlopen', side_effect=[Response(b'{}'), Response(data), Response(b'{}'), Response(data)]):
            emoji = store.upload(source)
            panorama = store.upload(source, panorama=True)
        self.assertIn('/upload/', emoji['url'])
        self.assertIn('/panorama/', panorama['url'])

    def test_storage_verifies_public_bytes_and_reuses_duplicates(self):
        data = png()
        normalized = server.normalize(data)
        store = server.Storage({'owner': 'fixture', 'repo': 'images', 'branch': 'master', 'token': 'fixture-secret'})
        with patch.object(server, 'urlopen', side_effect=[Response(b'{}'), Response(normalized)]) as network:
            result = store.upload(data)
            self.assertEqual(store.upload(data), result)
            self.assertEqual(network.call_count, 2)
        self.assertEqual(result['sha256'], hashlib.sha256(normalized).hexdigest())
        self.assertTrue(result['url'].startswith('https://gitee.com/fixture/images/raw/master/upload/'))
        self.assertNotIn('fixture-secret', str(result))

    def test_storage_rejects_wrong_public_content(self):
        store = server.Storage({'owner': 'fixture', 'repo': 'images', 'branch': 'master', 'token': 'fixture-secret'})
        with patch.object(server, 'urlopen', side_effect=[Response(b'{}'), Response(b'wrong')]):
            with self.assertRaises(RuntimeError):
                store.upload(png())
        self.assertFalse(store.cache)

    def test_panorama_image_proxy_verifies_content_and_allows_webgl(self):
        data = server.normalize(png((128, 64)), panorama=True)
        digest = hashlib.sha256(data).hexdigest()
        handler = server.Handler.__new__(server.Handler)
        handler.path = '/api/panorama/image/' + digest + '.png'
        handler.storage = SimpleNamespace(config={'owner': 'fixture', 'repo': 'images', 'branch': 'master'})
        status, headers = [], {}
        handler.send_response = status.append
        handler.send_header = lambda k, v: headers.update({k: v})
        handler.end_headers = lambda: None
        handler.wfile = BytesIO()
        with patch.object(server, 'urlopen', return_value=Response(data)):
            handler.do_GET()
        self.assertEqual(status, [200])
        self.assertEqual(headers['Access-Control-Allow-Origin'], '*')
        self.assertEqual(handler.wfile.getvalue(), data)

    def test_image_proxy_rejects_arbitrary_urls(self):
        handler = server.Handler.__new__(server.Handler)
        handler.path = '/api/panorama/image/https://example.com/image.png'
        replies = []
        handler.reply = lambda code, body: replies.append(code)
        handler.do_GET()
        self.assertEqual(replies, [404])


if __name__ == '__main__':
    unittest.main()
