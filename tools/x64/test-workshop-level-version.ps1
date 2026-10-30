param([string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskRun = Join-Path $taskOut ('workshop-version-run-' + [Guid]::NewGuid().ToString('N'))
$taskCecil = Join-Path $taskRoot 'packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll'
$taskHarmony = Join-Path $taskRoot 'packages/HarmonyX.2.9.0/lib/net45/0Harmony.dll'
New-Item -ItemType Directory -Force -Path $taskRun | Out-Null
try {
    $taskTest = Join-Path $taskRun 'WorkshopLevelVersionTests.exe'
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "/r:$taskCecil" "/r:$taskHarmony" `
        "$taskRoot/tests/WorkshopLevelVersionTests.cs" "$taskRoot/YxModDll/Patches/Patcher_WorkshopLevelVersion.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Workshop version test compilation failed' }
    Copy-Item -LiteralPath $taskCecil -Destination $taskRun
    Copy-Item -LiteralPath $taskHarmony -Destination $taskRun
    Copy-Item -LiteralPath "$taskRoot/YxModDll/app.config" -Destination "$taskTest.config"
    foreach ($taskDependency in @('MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath "$taskRoot/YxModDll/bin/Release/$taskDependency" -Destination $taskRun
    }
    & $taskTest "$taskRoot/YxModDll/libs/Assembly-CSharp.dll" "$GameDirectory/Human_Data/Managed/Assembly-CSharp.dll" `
        "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll"
    if ($LASTEXITCODE -ne 0) { throw 'Workshop version regression checks failed' }
} finally {
    $taskResolved = (Resolve-Path -LiteralPath $taskRun).Path
    if (-not $taskResolved.StartsWith([IO.Path]::GetFullPath($taskOut) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Unexpected test cleanup path'
    }
    Remove-Item -LiteralPath $taskResolved -Recurse -Force
}
