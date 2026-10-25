"""Publication is atomic and cannot write outside the isolated x64 channel."""
import hashlib
import importlib.util
import io
import json
import os
from pathlib import Path
import tarfile
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('receiver', ROOT / 'tools/x64/download-receiver.py')
receiver = importlib.util.module_from_spec(spec)
spec.loader.exec_module(receiver)


def bundle(version='a' * 40, extra=None, corrupt=False, omit=False):
    files = {name: name.encode() for name in receiver.ALIASES}
    files['YxModDll-x64.manifest'] = f'channel=x64\nversion={version}\n'.encode()
    files['versions/fixture/file.dll'] = b'immutable'
    files.update(extra or {})
    records = {name: {'size': len(data), 'sha256': hashlib.sha256(data).hexdigest()}
               for name, data in files.items()}
    if corrupt:
        records['YxMod-x64-Setup.exe']['sha256'] = '0' * 64
    receipt = json.dumps({'version': version, 'files': records}).encode()
    stream = io.BytesIO()
    with tarfile.open(fileobj=stream, mode='w:gz') as archive:
        for name, data in [('publication.json', receipt)] + list(files.items()):
            if omit and name == 'YxMod-x64-Setup.exe':
                continue
            member = tarfile.TarInfo(name)
            member.size = len(data)
            archive.addfile(member, io.BytesIO(data))
    stream.seek(0)
    return stream


@unittest.skipUnless(os.name == 'posix', 'Receiver uses Linux atomic directory symlink replacement')
class PublicationTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / 'public').mkdir()
        (self.root / 'public/YxModRelease.zip').write_bytes(b'legacy-x32')

    def tearDown(self):
        self.temporary.cleanup()

    def test_publish_repeat_and_preserve_old_immutable_files(self):
        receiver.receive(bundle(), self.root)
        first = (self.root / 'public/x64').resolve()
        self.assertEqual(receiver.receive(bundle(), self.root)['files'], 5)
        receiver.receive(bundle('b' * 40, {'assets/new/file.dll': b'new'}), self.root)
        self.assertNotEqual((self.root / 'public/x64').resolve(), first)
        self.assertEqual((self.root / 'public/x64/versions/fixture/file.dll').read_bytes(), b'immutable')
        self.assertEqual((self.root / 'public/YxModRelease.zip').read_bytes(), b'legacy-x32')

    def test_rejected_archive_keeps_previous_publication(self):
        receiver.receive(bundle(), self.root)
        first = (self.root / 'public/x64').resolve()
        for stream in [bundle(corrupt=True), bundle(omit=True),
                       bundle(extra={'../escape': b'x'}),
                       bundle(extra={'YxModRelease.zip': b'x32 overwrite'}),
                       bundle(extra={'versions/fixture/file.dll': b'changed'})]:
            with self.assertRaises(ValueError):
                receiver.receive(stream, self.root)
            self.assertEqual((self.root / 'public/x64').resolve(), first)
        self.assertFalse((self.root.parent / 'escape').exists())
        self.assertFalse(list(self.root.glob('.incoming-*')))


if __name__ == '__main__':
    unittest.main(verbosity=2)
