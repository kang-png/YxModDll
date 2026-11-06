$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64/SkinListTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
try {
    & $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$taskOut" "$taskRoot/tests/SkinListTests.cs" "$taskRoot/YxModDll/Mod/SkinModule.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Skin list test compilation failed.' }
    & $taskOut
    if ($LASTEXITCODE -ne 0) { throw 'Skin list regression failed.' }
} finally {
    if (Test-Path -LiteralPath $taskOut) { Remove-Item -LiteralPath $taskOut }
}
