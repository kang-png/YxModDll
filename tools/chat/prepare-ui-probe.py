"""Create one isolated Unity fixture; live game files and preferences stay separate."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import UnityPy
from native_chat_reference import export_reference

parser = argparse.ArgumentParser()
parser.add_argument('--work', type=Path, required=True)
parser.add_argument('--report', type=Path, required=True)
args = parser.parse_args()
repo = Path(__file__).resolve().parents[2]
game = Path(r'E:\SteamLibrary\steamapps\common\Human Fall Flat')
work = args.work.resolve()
runtime = work / 'runtime'
data = runtime / 'Human_Data'
managed = data / 'Managed'
managed.mkdir(parents=True, exist_ok=True)
args.report.mkdir(parents=True, exist_ok=True)
native_reference = export_reference(game, args.report / 'native-reference.json')
shutil.copy2(args.report / 'native-reference.json', runtime / 'NativeChatReference.json')
for name in ['Human.exe', 'UnityPlayer.dll', 'HumanMono.dll', 'YXWIN64.dll']:
    shutil.copy2(game / name, runtime / name)
for item in (game / 'Human_Data').iterdir():
    if item.name in {'Managed', 'globalgamemanagers', 'app.info'}:
        continue
    target = data / item.name
    if not target.exists():
        os.symlink(item, target, target_is_directory=item.is_dir())
for item in (game / 'Human_Data/Managed').iterdir():
    if item.is_file():
        shutil.copy2(item, managed / item.name)
env = UnityPy.load(str(game / 'Human_Data/globalgamemanagers'))
obj = next(o for o in env.objects if o.type.name == 'PlayerSettings')
settings = obj.read_typetree()
settings.update(companyName='CodexTests', productName='HFFChatUiProbe', displayResolutionDialog=0, runInBackground=True)
obj.save_typetree(settings)
(data / 'globalgamemanagers').write_bytes(env.file.save())
(data / 'app.info').write_text('CodexTests\nHFFChatUiProbe', encoding='utf-8')
shutil.copy2(repo / 'YxModDll/bin/Release/YxModDll-x64.dll', runtime / 'Product.dll')
for item in (repo / 'YxModDll/bin/Release').glob('*.dll'):
    if not item.name.startswith('YxMod'):
        shutil.copy2(item, runtime / item.name)
assets = repo / 'YxModAssets/bin/Release/YxModAssets-x64.dll'
asset_hash = hashlib.sha256(assets.read_bytes()).hexdigest()
destination = runtime / '.yxmod-x64/assets' / asset_hash
destination.mkdir(parents=True, exist_ok=True)
shutil.copy2(assets, destination / assets.name)
(runtime / 'skip_update.flag').write_text('isolated UI test\n')
(args.report / 'fixture.json').write_text(json.dumps({
    'runtime': str(runtime), 'product_sha256': hashlib.sha256((runtime / 'Product.dll').read_bytes()).hexdigest(),
    'preference_identity': 'CodexTests/HFFChatUiProbe', 'protected': True,
    'live_game_managed_sha256': hashlib.sha256((game / 'Human_Data/Managed/Assembly-CSharp.dll').read_bytes()).hexdigest(),
    'native_reference': native_reference,
}, indent=2), encoding='utf-8')
subprocess.run(['pwsh', '-NoProfile', '-File', str(Path(__file__).with_name('prepare-ui-probe.ps1')), '-Runtime', str(runtime)], check=True)
print('PREPARED', runtime)
