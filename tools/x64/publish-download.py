"""Publish the built x64 channel through a restricted SSH deployment key."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tarfile
import tempfile
import io

ROOT = Path(__file__).resolve().parents[2]
HOST = 'yxmod-publish@download.mc1.top'


def payloads(artifacts, version):
    manifest = dict(line.split('=', 1) for line in
                    (artifacts / 'YxModDll-x64.manifest').read_text().splitlines())
    if manifest['channel'] != 'x64' or manifest['version'] != version:
        raise ValueError('Manifest/source version mismatch')
    files = {}
    for name, size, digest in [
        ('YxModDll-x64.dll', manifest['size'], manifest['sha256']),
        ('YxMod-x64-Setup.exe', manifest['installer_size'], manifest['installer_sha256'])
    ]:
        path = artifacts / name
        if path.stat().st_size != int(size) or hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            raise ValueError('Invalid release file: ' + name)
        files[f'versions/{version}/{digest}/{name}'] = path
    for item in json.loads((artifacts / 'component-files.json').read_text()):
        path = (artifacts / item['artifact']).resolve()
        url = item['url']
        if (not path.is_relative_to(artifacts.resolve()) or
                not url.startswith(('assets/', 'components/')) or
                any(part in ('', '.', '..') for part in url.split('/')) or
                any(c in url for c in '\\:%?#') or
                path.stat().st_size != item['size'] or
                hashlib.sha256(path.read_bytes()).hexdigest() != item['sha256']):
            raise ValueError('Invalid component: ' + item['id'])
        files[url] = path
    for name in ('YxModDll-x64.dll', 'YxMod-x64-Setup.exe', 'YxModRelease-x64.zip', 'YxModDll-x64.manifest'):
        files[name] = artifacts / name
    return files


def archive(artifacts, version, stream):
    files = payloads(artifacts, version)
    receipt = {'version': version, 'files': {
        name: {'size': path.stat().st_size, 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
        for name, path in files.items()}}
    data = json.dumps(receipt, separators=(',', ':')).encode()
    with tarfile.open(fileobj=stream, mode='w:gz') as bundle:
        record = tarfile.TarInfo('publication.json')
        record.size = len(data)
        bundle.addfile(record, io.BytesIO(data))
        for name, path in files.items():
            bundle.add(path, arcname=name, recursive=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--version', required=True)
    parser.add_argument('--artifacts', type=Path, default=ROOT / 'artifacts/x64')
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix='yxmod-download-') as directory:
        key = Path(directory) / 'key'
        key.write_text(os.environ['DOWNLOAD_SSH_KEY'].strip() + '\n')
        key.chmod(0o600)
        if os.name == 'nt':
            account = os.environ['USERDOMAIN'] + '\\' + os.environ['USERNAME']
            # Hosted Windows runners can add an explicit OWNER RIGHTS entry;
            # removing inheritance alone leaves it behind and OpenSSH rejects the key.
            subprocess.run(['icacls', str(key), '/inheritance:r', '/remove:g', '*S-1-3-4',
                            '/grant:r', account + ':(R)'],
                           stdout=subprocess.DEVNULL, check=True)
        known = Path(directory) / 'known_hosts'
        known.write_text(os.environ['DOWNLOAD_SSH_KNOWN_HOSTS'].strip() + '\n')
        with tempfile.TemporaryFile() as bundle:
            archive(args.artifacts, args.version, bundle)
            bundle.seek(0)
            subprocess.run(['ssh', '-T', '-i', str(key), '-o', 'BatchMode=yes',
                            '-o', 'IdentitiesOnly=yes', '-o', 'StrictHostKeyChecking=yes',
                            '-o', 'UserKnownHostsFile=' + str(known), HOST], stdin=bundle, check=True)


if __name__ == '__main__':
    main()
