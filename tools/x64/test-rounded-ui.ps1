param([string]$PreviewDirectory = '')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskTest = Join-Path $taskRoot 'artifacts/x64/RoundedUiTests.exe'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/RoundedUiTests.cs" "$taskRoot/YxModDll/Mod/RoundedUI.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Rounded UI test compilation failed' }
    & $taskTest $PreviewDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Rounded UI regression checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskTest) { Remove-Item -LiteralPath $taskTest }
}
