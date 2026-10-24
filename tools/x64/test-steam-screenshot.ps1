$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskTest = Join-Path $taskRoot 'artifacts/x64/SteamScreenshotTests.exe'
New-Item -ItemType Directory -Path (Split-Path $taskTest) -Force | Out-Null
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 /r:System.Drawing.dll "/out:$taskTest" "$taskRoot/tests/SteamScreenshotTests.cs" "$taskRoot/YxModDll/Mod/SteamOverlayFallbackScreenshot.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Steam screenshot test compilation failed' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'Steam screenshot regression checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskTest) { Remove-Item -LiteralPath $taskTest }
}
