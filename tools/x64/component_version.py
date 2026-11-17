"""Stable companion-component identity; deliberately excludes the managed Mod."""
import hashlib
import json
from pathlib import Path


def component_version(root: Path) -> str:
    paths = [root / 'distribution/x64' / name for name in ('runtime.zip', 'native.manifest', 'Human.ico')]
    paths += [root / 'tools/x64' / name for name in ('build-native.ps1', 'compiler-env.ps1')]
    paths += sorted(path for path in (root / 'native').rglob('*') if path.suffix in ('.c', '.h', '.def', '.rc'))
    return identity(root, paths)


def updater_version(root: Path) -> str:
    paths = [root / 'distribution/x64' / name for name in ('Bootstrap.cs', 'UpdateProtocol.cs', 'ComponentFiles.cs', 'SteamFinder.cs', 'app.manifest', 'Human.ico')]
    paths += [root / 'tools/x64' / name for name in ('package.py', 'component_version.py')]
    return identity(root, paths)


def identity(root: Path, paths) -> str:
    records = []
    for path in sorted(paths):
        data = path.read_bytes()
        if path.suffix not in ('.zip', '.ico'):
            data = data.replace(b'\r\n', b'\n')
        records.append((path.relative_to(root).as_posix(), hashlib.sha256(data).hexdigest()))
    return hashlib.sha256(json.dumps(records, separators=(',', ':')).encode()).hexdigest()
