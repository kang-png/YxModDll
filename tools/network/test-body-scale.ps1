$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn C# compiler is required.' }
$taskTempRoot = Join-Path $env:USERPROFILE ('Documents\Codex\_cleanup\' + (Get-Date -Format 'yyyy-MM-dd'))
$taskTestDir = Join-Path $taskTempRoot ('body-scale-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $taskTestDir -Force | Out-Null
try {
    $taskTestExe = Join-Path $taskTestDir 'BodyScaleTests.exe'
    & $taskCompiler /nologo /target:exe /optimize+ "/out:$taskTestExe" `
        "$taskRoot/shared/ModChannel.cs" `
        "$taskRoot/YxModDll/Mod/ModNetwork.cs" `
        "$taskRoot/YxModDll/Mod/BodyScaleSync.cs" `
        "$PSScriptRoot/BodyScaleTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Body-scale integration tests did not compile.' }
    & $taskTestExe
    if ($LASTEXITCODE -ne 0) { throw 'Body-scale integration tests failed.' }
} finally {
    $taskResolvedDir = [IO.Path]::GetFullPath($taskTestDir)
    if (-not $taskResolvedDir.StartsWith([IO.Path]::GetFullPath($taskTempRoot) + '\body-scale-', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected test directory.' }
    Remove-Item -LiteralPath $taskResolvedDir -Recurse -Force
}
