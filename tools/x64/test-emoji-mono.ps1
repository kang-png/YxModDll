param([string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskVs = & $taskVsWhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
. "$PSScriptRoot/compiler-env.ps1"
Set-YxCompilerEnvironment (Join-Path $taskVs 'VC/Auxiliary/Build/vcvarsall.bat') 'x64'
$taskHost = Join-Path $taskOut 'GameMonoTestHost.exe'
$taskRect = Join-Path $taskOut 'ChatRectTailcallTests.exe'
$taskCompiler = Join-Path $taskVs 'MSBuild/Current/Bin/Roslyn/csc.exe'
try {
    & cl.exe /nologo /O2 /MT "$taskRoot/tests/GameMonoTestHost.c" "/Fo:$taskOut/GameMonoTestHost.obj" /link "/OUT:$taskHost"
    if ($LASTEXITCODE -ne 0) { throw 'Game Mono host compilation failed' }
    & "$PSScriptRoot/test-emoji.ps1" -Runtime $taskHost -RuntimeArguments @($GameDirectory)
    & "$PSScriptRoot/test-collision.ps1" -Runtime $taskHost -RuntimeArguments @($GameDirectory)
    & $taskCompiler /nologo /codepage:65001 "/out:$taskRect" "/r:$GameDirectory/Human_Data/Managed/UnityEngine.CoreModule.dll" "$taskRoot/tests/ChatRectTailcallTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Chat Rect test compilation failed' }
    & $taskHost $GameDirectory $taskRect
    if ($LASTEXITCODE -ne 0) { throw 'Game Mono chat ABI regression failed' }
} finally {
    foreach ($taskFile in @($taskHost, $taskRect, "$taskOut/GameMonoTestHost.obj")) {
        if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile }
    }
}
