$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
$taskOut = Join-Path $taskRoot 'artifacts/x64'
New-Item -ItemType Directory -Force -Path $taskOut | Out-Null
$taskTest = Join-Path $taskOut 'ObjectCameraFollowTests.exe'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "/r:$taskRoot/packages/HarmonyX.2.9.0/lib/net45/0Harmony.dll" "$taskRoot/tests/ObjectCameraFollowTests.cs" "$taskRoot/YxModDll/Mod/ObjectCameraFollow.cs" "$taskRoot/YxModDll/Patches/Patcher_CameraController3.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Object-camera test compilation failed' }
    & $taskTest $taskRoot
    if ($LASTEXITCODE -ne 0) { throw 'Object-camera regression checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskTest) { Remove-Item -LiteralPath $taskTest }
}
