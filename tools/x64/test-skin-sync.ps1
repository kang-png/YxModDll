$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64/SkinSyncTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
try {
    & $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 "/r:$taskRoot/packages/HarmonyX.2.9.0/lib/net45/0Harmony.dll" "/out:$taskOut" "$taskRoot/tests/SkinSyncTests.cs" "$taskRoot/YxModDll/Mod/SkinSync.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Skin sync test compilation failed.' }
    & $taskOut $taskRoot
    if ($LASTEXITCODE -ne 0) { throw 'Skin sync regression failed.' }
} finally {
    if (Test-Path -LiteralPath $taskOut) { Remove-Item -LiteralPath $taskOut }
}
