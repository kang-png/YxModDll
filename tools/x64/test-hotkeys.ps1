param([string]$PreviewDataPath = '')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskCecil = Join-Path $taskRoot 'packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll'
$taskRun = Join-Path $taskOut ('hotkey-run-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $taskRun | Out-Null
$taskTest = Join-Path $taskRun 'HotKeyEditorTests.exe'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "/r:$taskCecil" "$taskRoot/tests/HotKeyEditorTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Hotkey test compilation failed' }
    Copy-Item -LiteralPath $taskCecil -Destination "$taskRun/Mono.Cecil.dll"
    & $taskTest "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll" "$taskRoot/YxModDll/libs" $taskOut $PreviewDataPath
    if ($LASTEXITCODE -ne 0) { throw 'Hotkey regression checks failed' }
} finally {
    $taskResolved = (Resolve-Path -LiteralPath $taskRun).Path
    if (-not $taskResolved.StartsWith([IO.Path]::GetFullPath($taskOut) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected test cleanup path' }
    Remove-Item -LiteralPath $taskResolved -Recurse -Force
}
