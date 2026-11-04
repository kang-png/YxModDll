"""Disable the startup selector only in a disposable, graphical test Player."""
import hashlib
import sys
from pathlib import Path

import UnityPy


source, target = map(Path, sys.argv[1:])
if target.is_symlink() or source.resolve() == target.resolve():
    raise ValueError("Test Player settings must be an independent copy")
before = hashlib.sha256(source.read_bytes()).hexdigest()
environment = UnityPy.load(str(source))
settings = next(obj for obj in environment.objects if obj.type.name == "PlayerSettings")
data = settings.read_typetree()
data["displayResolutionDialog"] = 0
data["runInBackground"] = True
settings.save_typetree(data)
target.write_bytes(environment.file.save())
check = UnityPy.load(str(target))
actual = next(obj for obj in check.objects if obj.type.name == "PlayerSettings").read_typetree()
assert actual == data
assert hashlib.sha256(source.read_bytes()).hexdigest() == before
print("Independent test Player: startup selector disabled, background rendering enabled")
