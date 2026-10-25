"""Forced SSH command on the download server; only the x64 namespace is writable."""
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import sys
import tarfile
import tempfile

ROOT = Path('/srv/yxmod-download')
ALIASES = {'YxModDll-x64.dll', 'YxMod-x64-Setup.exe', 'YxModRelease-x64.zip', 'YxModDll-x64.manifest'}
OBJECTS = {'versions', 'assets', 'components'}


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def safe_name(name):
    path = PurePosixPath(name)
    return (not path.is_absolute() and str(path) == name and
            not any(c in name for c in '\\:%?#') and '..' not in path.parts and
            (name in ALIASES or (len(path.parts) > 1 and path.parts[0] in OBJECTS)))


def receive(stream, root=ROOT):
    (root / 'releases').mkdir(parents=True, exist_ok=True)
    (root / 'public').mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='.incoming-', dir=root) as temporary:
        staging = Path(temporary)
        with tarfile.open(fileobj=stream, mode='r|gz') as bundle:
            members = iter(bundle)
            first = next(members)
            if first.name != 'publication.json' or not first.isfile() or first.size > 1024 * 1024:
                raise ValueError('Missing publication receipt')
            receipt = json.load(bundle.extractfile(first))
            version, expected = receipt['version'], receipt['files']
            if not re.fullmatch('[0-9a-f]{40}', version) or not ALIASES.issubset(expected):
                raise ValueError('Invalid x64 publication')
            if not all(safe_name(name) for name in expected):
                raise ValueError('Invalid publication path')
            seen = set()
            for member in members:
                if member.name not in expected or member.name in seen or not member.isfile():
                    raise ValueError('Unexpected archive entry: ' + member.name)
                record = expected[member.name]
                if member.size != record['size']:
                    raise ValueError('Archive size mismatch')
                path = staging / member.name
                path.parent.mkdir(parents=True, exist_ok=True)
                with path.open('wb') as output:
                    shutil.copyfileobj(bundle.extractfile(member), output)
                path.chmod(0o644)
                if digest(path) != record['sha256']:
                    raise ValueError('Archive hash mismatch: ' + member.name)
                seen.add(member.name)
        if seen != set(expected):
            raise ValueError('Incomplete publication')
        manifest_path = staging / 'YxModDll-x64.manifest'
        manifest = dict(line.split('=', 1) for line in manifest_path.read_text().splitlines())
        if manifest['channel'] != 'x64' or manifest['version'] != version:
            raise ValueError('Manifest/source version mismatch')
        for name in ('versions', 'assets', 'components'):
            for source in (staging / name).rglob('*'):
                if not source.is_file():
                    continue
                target = root / 'objects' / source.relative_to(staging)
                target.parent.mkdir(parents=True, exist_ok=True)
                if target.exists():
                    if digest(target) != digest(source):
                        raise ValueError('Immutable object conflict: ' + str(source.relative_to(staging)))
                else:
                    os.replace(source, target)
            if (staging / name).exists():
                shutil.rmtree(staging / name)
            (root / 'objects' / name).mkdir(parents=True, exist_ok=True)
            (staging / name).symlink_to('../../objects/' + name, target_is_directory=True)
        release = root / 'releases' / (version + '-' + digest(manifest_path)[:16])
        if release.exists():
            for name in ALIASES:
                if digest(release / name) != digest(staging / name):
                    raise ValueError('Release identity conflict')
        else:
            staging.chmod(0o755)
            os.replace(staging, release)
        pointer = root / 'public' / '.x64-new'
        pointer.unlink(missing_ok=True)
        pointer.symlink_to('../releases/' + release.name, target_is_directory=True)
        os.replace(pointer, root / 'public' / 'x64')
        return {'published': True, 'version': version, 'files': len(expected)}


if __name__ == '__main__':
    import fcntl
    ROOT.mkdir(parents=True, exist_ok=True)
    with (ROOT / '.publish.lock').open('a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        print(json.dumps(receive(sys.stdin.buffer)))
