"""Check the release's actual PE architectures, import names and channel isolation."""
import hashlib
import json
import struct
import zipfile
from pathlib import Path
from component_version import component_version, updater_version
from pe_icons import assert_original_icon

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'artifacts/x64'


def machine(data):
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    assert data[pe:pe + 4] == b'PE\0\0'
    return struct.unpack_from('<H', data, pe + 4)[0]


with zipfile.ZipFile(OUT / 'YxModRelease-x64.zip') as archive:
    assert archive.testzip() is None
    names = archive.namelist()
    assert 'YxModDll.dll' not in names and not any(Path(name).name == 'skip_update.flag' for name in names)
    assert machine(archive.read('winhttp.dll')) == 0x14c
    for name in ['YXWIN64.dll', 'Human.exe', 'UnityPlayer.dll', 'Human_Data/Plugins/steam_api.dll']:
        assert machine(archive.read(name)) == 0x8664, name
    engine = archive.read('UnityPlayer.dll')
    assert b'YXWIN64.dll\0' in engine and b'WINHTTP.dll\0' not in engine
    assert 'YxMod-x64.exe' in names and 'YxModDll-x64.dll' in names
    assert archive.read('.yxmod-x64/YxModDll-x64.manifest') == (OUT / 'YxModDll-x64.manifest').read_bytes()
    icon = (ROOT / 'distribution/x64/Human.ico').read_bytes()
    assert hashlib.sha256(icon).hexdigest() == '7f0b097b1868a9e1a094be4f7a9f1fa276b9f2371d6ee2f4b11f7f8f8d868394'
    assert_original_icon(archive.read('Human.exe'), icon)
    assert_original_icon(archive.read('YxMod-x64.exe'), icon)
assert_original_icon((OUT / 'YxMod-x64-Setup.exe').read_bytes(), icon)
manifest = dict(line.split('=', 1) for line in (OUT / 'YxModDll-x64.manifest').read_text().splitlines())
assert manifest['channel'] == 'x64' and manifest['file'] == 'YxModDll-x64.dll'
assert hashlib.sha256((OUT / manifest['file']).read_bytes()).hexdigest() == manifest['sha256']
assert int(manifest['size']) == (OUT / manifest['file']).stat().st_size
assert manifest['components'] == component_version(ROOT)
native = (OUT / 'native/YXWIN64.dll').read_bytes()
assert manifest['components'].encode() in native
assert manifest['updater'] == updater_version(ROOT)
assert int(manifest['installer_size']) == (OUT / 'YxMod-x64-Setup.exe').stat().st_size
assert manifest['installer_sha256'] == hashlib.sha256((OUT / 'YxMod-x64-Setup.exe').read_bytes()).hexdigest()
assets = (OUT / 'YxModAssets-x64.dll').read_bytes()
assert manifest['assets_file'] == 'YxModAssets-x64.dll'
assert manifest['assets_sha256'] == hashlib.sha256(assets).hexdigest()
assert int(manifest['assets_size']) == len(assets)
with zipfile.ZipFile(OUT / 'YxModRelease-x64.zip') as archive:
    assert archive.read(f'.yxmod-x64/assets/{manifest["assets_sha256"]}/YxModAssets-x64.dll') == assets
catalog = json.loads((OUT / 'component-files.json').read_text())
assert manifest['component_format'] == '1'
with zipfile.ZipFile(OUT / 'YxModRelease-x64.zip') as archive:
    for item in catalog:
        data = (OUT / item['artifact']).read_bytes()
        assert hashlib.sha256(data).hexdigest() == item['sha256'] and len(data) == item['size']
        assert archive.read(item['path']) == data
        for key in ('path', 'url', 'size', 'sha256', 'when'):
            assert manifest[f'entry.{item["id"]}.{key}'] == str(item[key])
for name in ('publish-static.ps1', 'publish-oss.ps1'):
    assert 'Get-ComponentPayloads $taskArtifacts' in (ROOT / 'tools/x64' / name).read_text(encoding='utf-8')
workflow = (ROOT / '.github/workflows/dotnet.yml').read_text(encoding='utf-8')
assert 'branches: [x64]' in workflow and 'tag_name: x64-latest' in workflow
assert 'YxModRelease.zip' not in workflow and 'refs/heads/master' not in workflow
publisher = (ROOT / 'tools/x64/publish-oss.ps1').read_text(encoding='utf-8')
assert "'oss://fxclient/YxModDll/x64'" in publisher
assert 'oss://fxclient/YxModDll/YxModDll.dll' not in publisher
assert 'git add -- x64' in (ROOT / 'tools/x64/publish-static.ps1').read_text(encoding='utf-8')
print(json.dumps({'passed': True, 'channel': 'x64', 'x86_guard': True, 'x64_runtime': True,
                  'custom_import': 'YXWIN64.dll', 'legacy_release_paths_absent': True}))
