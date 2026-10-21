param([switch]$GameMono, [string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$taskOut\BridgeHuman.exe" "$taskRoot\tests\BridgeGameFixture.cs"
if ($LASTEXITCODE -ne 0) { throw 'Fake game compilation failed' }
& $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 "/r:$taskOut\YxMod-x64-Setup.exe" "/out:$taskOut\UpdaterBridgeTests.exe" "$taskRoot\tests\UpdaterBridgeTests.cs" "$taskRoot\YxModDll\Mod\UpdaterBridge.cs"
if ($LASTEXITCODE -ne 0) { throw 'Bridge test compilation failed' }
& "$taskOut\UpdaterBridgeTests.exe" $taskRoot
if ($LASTEXITCODE -ne 0) { throw 'Bridge regression failed' }
if ($GameMono) {
    $taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $taskVs = & $taskVsWhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    . "$PSScriptRoot/compiler-env.ps1"
    Set-YxCompilerEnvironment (Join-Path $taskVs 'VC/Auxiliary/Build/vcvarsall.bat') 'x64'
    $taskHost = Join-Path $taskOut 'BridgeMonoHost.exe'
    & cl.exe /nologo /O2 /MT "$taskRoot/tests/GameMonoTestHost.c" "/Fo:$taskOut/BridgeMonoHost.obj" /link "/OUT:$taskHost"
    if ($LASTEXITCODE -ne 0) { throw 'Bridge Mono host compilation failed' }
    & $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 /define:BRIDGE_STANDALONE "/out:$taskOut\BridgeMonoTests.exe" "$taskRoot\tests\UpdaterBridgeTests.cs" "$taskRoot\YxModDll\Mod\UpdaterBridge.cs" "$taskRoot\distribution\x64\UpdateProtocol.cs" "$taskRoot\distribution\x64\ComponentFiles.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Bridge Mono tests compilation failed' }
    & $taskHost $GameDirectory "$taskOut\BridgeMonoTests.exe" $taskRoot
    if ($LASTEXITCODE -ne 0) { throw 'Game Mono bridge checks failed' }
    Remove-Item -LiteralPath $taskHost,"$taskOut/BridgeMonoHost.obj"
}
