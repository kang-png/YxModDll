$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskTest = Join-Path $taskRoot 'artifacts/x64/EmojiMediaProtocolTests.exe'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/EmojiMediaProtocolTests.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiMediaProtocol.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Media test compilation failed' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'Media checks failed' }
} finally { if (Test-Path -LiteralPath $taskTest) { Remove-Item -LiteralPath $taskTest } }
