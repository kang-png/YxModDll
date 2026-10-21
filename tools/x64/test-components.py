"""Verify component identity stays stable for Mod-only releases."""
import tempfile
from pathlib import Path
from component_version import component_version, updater_version

root = Path(__file__).resolve().parents[2]
with tempfile.TemporaryDirectory(prefix='component-test-', dir=root / 'artifacts/x64') as directory:
    fixture = Path(directory)
    files = ['distribution/x64/runtime.zip', 'distribution/x64/Bootstrap.cs', 'distribution/x64/UpdateProtocol.cs', 'distribution/x64/ComponentFiles.cs', 'distribution/x64/SteamFinder.cs',
             'distribution/x64/app.manifest', 'distribution/x64/Human.ico', 'tools/x64/package.py', 'tools/x64/component_version.py',
             'tools/x64/build-native.ps1', 'tools/x64/compiler-env.ps1', 'native/gate.c']
    for name in files:
        target = fixture / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(b'initial\n')
    before = component_version(fixture)
    updater_before = updater_version(fixture)
    (fixture / 'distribution/x64/Human.ico').write_bytes(b'changed icon')
    assert component_version(fixture) == before and updater_version(fixture) != updater_before
    (fixture / 'distribution/x64/Human.ico').write_bytes(b'initial\n')
    (fixture / 'distribution/x64/Human.ico').write_bytes(b'initial\r\n')
    assert updater_version(fixture) != updater_before  # Icon bytes are binary, not normalized text.
    (fixture / 'distribution/x64/Human.ico').write_bytes(b'initial\n')
    mod = fixture / 'YxModDll/bin/Release/YxModDll-x64.dll'
    mod.parent.mkdir(parents=True)
    mod.write_bytes(b'new Mod release')
    assert component_version(fixture) == before
    assert updater_version(fixture) == updater_before
    asset = fixture / 'YxModDll/Mod/Emoji/UnicodeAssets/atlas-0.png'
    asset.parent.mkdir(parents=True)
    asset.write_bytes(b'changed offline emoji page')
    assert component_version(fixture) == before and updater_version(fixture) == updater_before
    (fixture / 'distribution/x64/component-files.json').write_bytes(b'new arbitrary resource entry')
    assert component_version(fixture) == before and updater_version(fixture) == updater_before
    (fixture / 'distribution/x64/Bootstrap.cs').write_bytes(b'initial\r\n')
    assert component_version(fixture) == before
    assert updater_version(fixture) == updater_before
    (fixture / 'distribution/x64/Bootstrap.cs').write_bytes(b'new updater logic')
    assert component_version(fixture) == before and updater_version(fixture) != updater_before
    (fixture / 'distribution/x64/Bootstrap.cs').write_bytes(b'initial\n')
    (fixture / 'distribution/x64/runtime.zip').write_bytes(b'changed firstpass/runtime')
    assert component_version(fixture) != before
    (fixture / 'distribution/x64/runtime.zip').write_bytes(b'initial\n')
    (fixture / 'native/gate.c').write_bytes(b'new loader logic')
    assert component_version(fixture) != before
    assert updater_version(fixture) == updater_before
print('PASS: Mod, assets, updater and native/runtime versions are independent; updater source and binary icons are tracked; line endings are stable.')
