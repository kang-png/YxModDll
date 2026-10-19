"""Build the isolated x64 setup, portable package and updater manifest."""
import argparse
import hashlib
import json
import re
import subprocess
import time
import zipfile
from pathlib import Path
from component_version import component_version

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
    components = component_version(ROOT)
    values = dict(RuntimeHash=digest(runtime), GuardHash=digest(guard), LoaderHash=digest(loader), ModHash=digest(mod), Components=components)
    generated = out / 'BuildInfo.g.cs'
    generated.write_text('namespace YxMod64 { internal static class BuildInfo { ' +
                         ' '.join(f'public const string {key} = "{value}";' for key, value in values.items()) +
                         f' public const long Published = {args.published}L;' + ' } }', encoding='utf-8')
    compiler = Path(__import__('os').environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    exe = out / 'YxMod-x64-Setup.exe'
    command = [str(compiler), '/nologo', '/optimize+', '/platform:x64', '/codepage:65001', '/target:winexe',
               '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll',
               '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
               f'/out:{exe}', f'/win32manifest:{source / "app.manifest"}', f'/win32icon:{source / "Human.ico"}',
               f'/resource:{source / "runtime.zip"},Runtime', f'/resource:{out / "native/winhttp.dll"},Guard',
               f'/resource:{out / "native/YXWIN64.dll"},Loader',
               f'/resource:{ROOT / "YxModDll/bin/Release/YxModDll-x64.dll"},InitialMod',
               str(source / 'Bootstrap.cs'), str(source / 'SteamFinder.cs'), str(generated)]
    subprocess.run(command, check=True)
    (out / 'YxModDll-x64.dll').write_bytes(mod)
    manifest = ('format=1\nchannel=x64\nfile=YxModDll-x64.dll\n' +
                f'version={args.version}\npublished={args.published}\nsize={len(mod)}\nsha256={digest(mod)}\n' +
                f'components={components}\ninstaller_size={exe.stat().st_size}\ninstaller_sha256={digest(exe.read_bytes())}\n')
    (out / 'YxModDll-x64.manifest').write_text(manifest, encoding='ascii')
    readme = (source / 'README.txt').read_bytes()
    with zipfile.ZipFile(out / 'YxModRelease-x64.zip', 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        with zipfile.ZipFile(source / 'runtime.zip') as base:
            for entry in base.infolist():
                if entry.filename != 'runtime-manifest.json':
                    z.writestr(entry.filename, base.read(entry))
        for name, blob in {'winhttp.dll': guard, 'YXWIN64.dll': loader, 'YxModDll-x64.dll': mod,
                           'YxMod-x64.exe': exe.read_bytes(), 'YxMod-x64-安装说明.txt': readme}.items():
            z.writestr(name, blob)
    receipt = {name: {'bytes': (out / name).stat().st_size, 'sha256': digest((out / name).read_bytes())}
               for name in ['YxMod-x64-Setup.exe', 'YxModDll-x64.dll', 'YxModRelease-x64.zip', 'YxModDll-x64.manifest']}
    (out / 'build-receipt.json').write_text(json.dumps(receipt, indent=2), encoding='utf-8')
    print(json.dumps(receipt, indent=2))


if __name__ == '__main__':
    main()
