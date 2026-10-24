param([string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskVs = & $taskVsWhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
. "$PSScriptRoot/compiler-env.ps1"
Set-YxCompilerEnvironment (Join-Path $taskVs 'VC/Auxiliary/Build/vcvarsall.bat') 'x64'
$taskHost = Join-Path $taskOut 'CollisionMonoHost.exe'
$taskProbe = Join-Path $taskOut 'CollisionSerializationProbe.exe'
$taskCompiler = Join-Path $taskVs 'MSBuild/Current/Bin/Roslyn/csc.exe'
try {
    & cl.exe /nologo /O2 /MT "$taskRoot/tests/GameMonoTestHost.c" "/Fo:$taskOut/CollisionMonoHost.obj" /link "/OUT:$taskHost"
    if ($LASTEXITCODE -ne 0) { throw 'Mono host compilation failed' }
    & $taskCompiler /nologo /codepage:65001 "/out:$taskProbe" "/r:$GameDirectory/Human_Data/Managed/Assembly-CSharp.dll" "/r:$GameDirectory/Human_Data/Managed/UnityEngine.CoreModule.dll" "$taskRoot/tests/CollisionSerializationProbe.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Serialization probe compilation failed' }
    & $taskHost $GameDirectory $taskProbe | Tee-Object -FilePath "$taskOut/collision-serialization.txt"
    if ($LASTEXITCODE -ne 0) { throw 'Serialization probe failed' }
} finally {
    foreach ($taskFile in @($taskHost,$taskProbe,"$taskOut/CollisionMonoHost.obj")) {
        if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile }
    }
}
