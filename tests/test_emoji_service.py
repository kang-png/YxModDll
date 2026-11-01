import importlib.util
from io import BytesIO
from pathlib import Path
import hashlib
import unittest
from types import SimpleNamespace
from unittest.mock import patch
from PIL import Image, ImageDraw, PngImagePlugin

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


def gif(size=(64, 32), loop=0, disposal=2):
    frames = [Image.new('RGBA', size, color) for color in ('red', 'blue', 'green')]
    result = BytesIO()
    frames[0].save(result, format='GIF', save_all=True, append_images=frames[1:],
                   duration=[40, 120, 80], loop=loop, disposal=disposal, comment=b'private metadata')
    return result.getvalue()


class Response(BytesIO):
    status = 201


class UploadTests(unittest.TestCase):
    def test_gif_keeps_animation_timing_loop_and_removes_metadata(self):
        source = gif(loop=2) + b'private trailing payload'
        result = server.normalize(source)
        with Image.open(BytesIO(result)) as image:
            self.assertEqual(image.n_frames, 3)
            self.assertEqual(image.info['loop'], 2)
            self.assertNotIn('comment', image.info)
            for i, (color, duration) in enumerate(zip([(255, 0, 0), (0, 0, 255), (0, 128, 0)], [40, 120, 80])):
                image.seek(i)
                self.assertEqual(image.convert('RGB').getpixel((10, 10)), color)
                self.assertEqual(image.info['duration'], duration)
        self.assertNotIn(b'private', result)

    def test_gif_scales_all_frames_and_rejects_invalid_limits(self):
        with Image.open(BytesIO(server.normalize(gif((1024, 256))))) as image:
            self.assertEqual(image.size, (512, 128))
            self.assertEqual(image.n_frames, 3)
        for source in (gif((2049, 1)), gif() + b'0' * server.MAX_GIF_BYTES, b'GIF89a' + b'0' * 50):
            with self.assertRaises((ValueError, OSError)):
                server.normalize(source)
        with self.assertRaises(ValueError):
            server.normalize(gif(), panorama=True)

    def test_gif_storage_uses_gif_extension_and_verifies_full_animation(self):
        source = gif()
        normalized = server.normalize(source)
        store = server.Storage({'owner': 'fixture', 'repo': 'images', 'branch': 'master', 'token': 'fixture-secret'})
        with patch.object(server, 'urlopen', side_effect=[Response(b'{}'), Response(normalized)]):
            result = store.upload(source)
        self.assertTrue(result['url'].endswith('.gif'))
        self.assertEqual(result['sha256'], hashlib.sha256(normalized).hexdigest())

    def test_gif_normalization_preserves_transparent_disposal_compositing(self):
        for disposal in (2, [1, 3, 1]):
            frames = []
            for index, color in enumerate(('red', 'blue', 'lime')):
                frame = Image.new('RGBA', (48, 32))
                ImageDraw.Draw(frame).rectangle((index * 12, index * 6, index * 12 + 11, index * 6 + 10), fill=color)
                frames.append(frame)
            source = BytesIO()
            frames[0].save(source, format='GIF', save_all=True, append_images=frames[1:], disposal=disposal, duration=40)
            with Image.open(BytesIO(source.getvalue())) as original, Image.open(BytesIO(server.normalize(source.getvalue()))) as clean:
                self.assertNotIn('loop', clean.info)
                for index in range(original.n_frames):
                    original.seek(index)
                    clean.seek(index)
                    expected, actual = original.convert('RGBA'), clean.convert('RGBA')
                    self.assertEqual(expected.getchannel('A').tobytes(), actual.getchannel('A').tobytes())
                    for left, right in zip(expected.getdata(), actual.getdata()):
                        if left[3]:
                            self.assertEqual(left, right)

    def test_gif_rejects_more_than_300_frames(self):
        frames = [Image.new('RGB', (1, 1), (i % 256, i // 256, 0)) for i in range(301)]
        source = BytesIO()
        frames[0].save(source, format='GIF', save_all=True, append_images=frames[1:])
        with self.assertRaises(ValueError):
            server.normalize(source.getvalue())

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
