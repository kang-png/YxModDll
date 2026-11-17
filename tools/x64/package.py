"""Build the isolated x64 setup, portable package and updater manifest."""
import argparse
import hashlib
import json
import re
import subprocess
import time
import zipfile
from pathlib import Path
from component_version import component_version, updater_version

ROOT = Path(__file__).resolve().parents[2]


def digest(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--version', required=True)
    parser.add_argument('--published', type=int, default=int(time.time()))
    args = parser.parse_args()
    if not re.fullmatch('[0-9a-f]{40}', args.version):
        raise SystemExit('Version must be the complete source commit SHA.')
    out = ROOT / 'artifacts/x64'
    source = ROOT / 'distribution/x64'
    runtime = (source / 'runtime.zip').read_bytes()
    assert digest(runtime) == (source / 'runtime.sha256').read_text().strip()
    guard = (out / 'native/winhttp.dll').read_bytes()
    loader = (out / 'native/YXWIN64.dll').read_bytes()
    mod = (ROOT / 'YxModDll/bin/Release/YxModDll-x64.dll').read_bytes()
    assets = (ROOT / 'YxModAssets/bin/Release/YxModAssets-x64.dll').read_bytes()
    assets_hash = digest(assets)
    assert assets_hash in (ROOT / 'YxModDll/obj/Release/EmojiAssetVersion.g.cs').read_text(encoding='utf-8-sig')
    components = component_version(ROOT)
    updater = updater_version(ROOT)
    values = dict(RuntimeHash=digest(runtime), GuardHash=digest(guard), LoaderHash=digest(loader), ModHash=digest(mod), AssetsHash=assets_hash, Components=components, Updater=updater)
    generated = out / 'BuildInfo.g.cs'
    generated.write_text('namespace YxMod64 { internal static class BuildInfo { ' +
                         ' '.join(f'public const string {key} = "{value}";' for key, value in values.items()) +
                         f' public const long AssetsSize = {len(assets)}L; public const long Published = {args.published}L;' + ' } }', encoding='utf-8')
    compiler = Path(__import__('os').environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    exe = out / 'YxMod-x64-Setup.exe'
    command = [str(compiler), '/nologo', '/optimize+', '/platform:x64', '/codepage:65001', '/target:winexe',
               '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll',
               '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
               f'/out:{exe}', f'/win32manifest:{source / "app.manifest"}', f'/win32icon:{source / "Human.ico"}',
               f'/resource:{source / "runtime.zip"},Runtime', f'/resource:{out / "native/winhttp.dll"},Guard',
               f'/resource:{out / "native/YXWIN64.dll"},Loader',
               f'/resource:{ROOT / "YxModDll/bin/Release/YxModDll-x64.dll"},InitialMod',
               f'/resource:{ROOT / "YxModAssets/bin/Release/YxModAssets-x64.dll"},Assets',
               str(source / 'Bootstrap.cs'), str(source / 'UpdateProtocol.cs'), str(source / 'ComponentFiles.cs'), str(source / 'SteamFinder.cs'), str(generated)]
    subprocess.run(command, check=True)
    (out / 'YxModDll-x64.dll').write_bytes(mod)
    (out / 'YxModAssets-x64.dll').write_bytes(assets)
    manifest = ('format=1\nchannel=x64\nfile=YxModDll-x64.dll\n' +
                f'version={args.version}\npublished={args.published}\nsize={len(mod)}\nsha256={digest(mod)}\n' +
                f'components={components}\nupdater={updater}\ninstaller_size={exe.stat().st_size}\ninstaller_sha256={digest(exe.read_bytes())}\n' +
                f'assets_file=YxModAssets-x64.dll\nassets_size={len(assets)}\nassets_sha256={assets_hash}\n')
    # Adding an ordinary component is data-only; no Bootstrap switch/case.
    catalog = json.loads((source / 'component-files.json').read_text(encoding='utf-8'))
    file_entries = []
    ids, targets, urls = set(), set(), set()
    for item in catalog:
        relative = item['source']
        payload = (ROOT / relative).resolve()
        if not payload.is_relative_to(ROOT) or not re.fullmatch('[a-z][a-z0-9_-]{0,47}', item['id']):
            raise ValueError('Invalid component source or ID')
        content = payload.read_bytes()
        content_hash = digest(content)
        entry = dict(id=item['id'], source=relative, path=item['path'].replace('{sha256}', content_hash),
                     url=item['url'].replace('{sha256}', content_hash), size=len(content), sha256=content_hash, when=item['when'])
        for key in ('path', 'url'):
            value = entry[key]
            if len(value) > 512 or re.search(r'[:?#%<>|*"\\\x00-\x1f]', value) or any(
                    p in ('', '.', '..') or p.endswith(('.', ' ')) or re.match(r'^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)', p, re.I) for p in value.split('/')):
                raise ValueError('Invalid component path/URL')
        if entry['when'] not in ('startup', 'runtime') or not 0 < len(content) <= 64 * 1024 * 1024:
            raise ValueError('Invalid component timing/size')
        if entry['when'] == 'runtime' and (not entry['path'].startswith('.yxmod-x64/') or content_hash not in entry['path'].split('/')):
            raise ValueError('Runtime components require content-addressed cache paths')
        if entry['path'].split('/')[0].lower() in ('human.exe', 'unityplayer.dll', 'winhttp.dll', 'yxwin64.dll', 'yxmod-x64.exe', 'yxmoddll-x64.dll'):
            raise ValueError('Core files require their specialized migration')
        if entry['id'] in ids or entry['path'].lower() in targets or entry['url'].lower() in urls:
            raise ValueError('Duplicate component ID, path or URL')
        ids.add(entry['id']); targets.add(entry['path'].lower()); urls.add(entry['url'].lower())
        entry['artifact'] = f'components/{entry["id"]}/{payload.name}'
        target = out / entry['artifact']
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(content)
        file_entries.append(entry)
    if len(file_entries) > 64 or sum(e['size'] for e in file_entries) > 128 * 1024 * 1024:
        raise ValueError('Component catalog exceeds limits')
    manifest += 'component_format=1\n'
    for item in file_entries:
        for key in ('path', 'url', 'size', 'sha256', 'when'):
            manifest += f'entry.{item["id"]}.{key}={item[key]}\n'
    (out / 'component-files.json').write_text(json.dumps(file_entries, indent=2), encoding='utf-8')
    if len(manifest.encode('utf-8')) > 65536:
        raise ValueError('Component manifest exceeds 64 KiB')
    (out / 'YxModDll-x64.manifest').write_text(manifest, encoding='utf-8')
    readme = (source / 'README.txt').read_bytes()
    with zipfile.ZipFile(out / 'YxModRelease-x64.zip', 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        with zipfile.ZipFile(source / 'runtime.zip') as base:
            for entry in base.infolist():
                if entry.filename != 'runtime-manifest.json':
                    z.writestr(entry.filename, base.read(entry))
        for name, blob in {'winhttp.dll': guard, 'YXWIN64.dll': loader, 'YxModDll-x64.dll': mod,
                           'YxMod-x64.exe': exe.read_bytes(), 'YxMod-x64-安装说明.txt': readme}.items():
            z.writestr(name, blob)
        z.writestr(f'.yxmod-x64/assets/{assets_hash}/YxModAssets-x64.dll', assets)
        z.writestr('.yxmod-x64/YxModDll-x64.manifest', (out / 'YxModDll-x64.manifest').read_bytes())
        for item in file_entries:
            if item['path'] != f'.yxmod-x64/assets/{assets_hash}/YxModAssets-x64.dll':
                z.writestr(item['path'], (ROOT / item['source']).read_bytes())
    receipt = {name: {'bytes': (out / name).stat().st_size, 'sha256': digest((out / name).read_bytes())}
               for name in ['YxMod-x64-Setup.exe', 'YxModDll-x64.dll', 'YxModAssets-x64.dll', 'YxModRelease-x64.zip', 'YxModDll-x64.manifest']}
    (out / 'build-receipt.json').write_text(json.dumps(receipt, indent=2), encoding='utf-8')
    print(json.dumps(receipt, indent=2))


if __name__ == '__main__':
    main()
