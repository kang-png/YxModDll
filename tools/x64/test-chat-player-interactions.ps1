$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64/ChatPlayerInteractionTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut" "$taskRoot/tests/ChatPlayerInteractionTests.cs" "$taskRoot/YxModDll/Mod/ChatPlayerInteractions.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Chat interaction test compilation failed' }
    & $taskOut
    if ($LASTEXITCODE -ne 0) { throw 'Chat interaction checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskOut) { Remove-Item -LiteralPath $taskOut }
}
