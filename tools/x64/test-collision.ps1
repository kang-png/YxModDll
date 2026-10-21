param([string]$Runtime = '', [string[]]$RuntimeArguments = @())
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64/HumanCollisionTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut" "$taskRoot/tests/HumanCollisionTests.cs" "$taskRoot/YxModDll/Mod/HumanCollision.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Collision policy test compilation failed' }
    if ($Runtime) { & $Runtime @RuntimeArguments $taskOut } else { & $taskOut }
    if ($LASTEXITCODE -ne 0) { throw 'Collision policy regression failed' }
} finally {
    if (Test-Path -LiteralPath $taskOut) { Remove-Item -LiteralPath $taskOut }
}
