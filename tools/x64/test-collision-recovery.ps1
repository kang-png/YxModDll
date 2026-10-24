$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64/CollisionRecoveryTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut" "$taskRoot/tests/CollisionRecoveryTests.cs" "$taskRoot/YxModDll/Mod/CollisionRecovery.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Collision recovery test compilation failed' }
    & $taskOut
    if ($LASTEXITCODE -ne 0) { throw 'Collision recovery regression failed' }
} finally {
    if (Test-Path -LiteralPath $taskOut) { Remove-Item -LiteralPath $taskOut }
}
