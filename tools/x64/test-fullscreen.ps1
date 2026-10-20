$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
$taskOut = Join-Path $taskRoot 'artifacts/x64'
New-Item -ItemType Directory -Force -Path $taskOut | Out-Null
$taskTest = Join-Path $taskOut 'FullscreenMediaBlockerTests.exe'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/FullscreenMediaBlockerTests.cs" "$taskRoot/YxModDll/Mod/FullscreenMediaBlocker.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Fullscreen test compilation failed' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'Fullscreen media regression checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskTest) { Remove-Item -LiteralPath $taskTest }
}
