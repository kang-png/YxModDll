param(
    [string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat',
    [ValidateSet('default','mt','jobs','direct')][string]$RenderMode = 'default',
    [switch]$WithMod,
    [switch]$EngineDiagnosis,
    [switch]$CaptureCpuTrace,
    [switch]$Interactive,
    [switch]$NativeCopies,
    [switch]$NativeJobs,
    [switch]$NativeWake,
    [ValidateRange(0,128)][int]$EngineWorkers = 0,
    [switch]$TunedBootstrap,
    [switch]$NativeProduct,
    [switch]$AutoCamera,
    [switch]$OriginalScheduler,
    [switch]$NativeDefaults,
    [UInt64]$MapId = 3575850864,
    [string]$ProductDll
)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/performance'
$taskDll = Join-Path $GameDirectory 'YxModDll-x64.dll'
$taskMarker = Join-Path $GameDirectory 'YxModDenseMapProbePath.txt'
$taskBackup = Join-Path $taskOut 'DenseMapProduct.dll'
$taskProbe = Join-Path $taskOut 'DenseMapRenderProbe.dll'
$taskTag = $RenderMode
if ($WithMod) { $taskTag += '-mod' }
if ($EngineDiagnosis) { $taskTag += '-engine-diagnosis' }
if ($CaptureCpuTrace) { $taskTag += '-cpu'; if (-not $EngineDiagnosis) { throw 'CaptureCpuTrace requires EngineDiagnosis.' } }
if ($NativeCopies) { $taskTag += '-native-copies'; if (-not $EngineDiagnosis) { throw 'NativeCopies requires EngineDiagnosis.' } }
if ($NativeJobs) { $taskTag += '-native-jobs'; if (-not $EngineDiagnosis -or $NativeCopies) { throw 'NativeJobs requires EngineDiagnosis and cannot combine with NativeCopies.' } }
if ($NativeWake) { $taskTag += '-native-wake'; if (-not $EngineDiagnosis -or $NativeCopies -or $NativeJobs) { throw 'NativeWake requires a separate EngineDiagnosis run.' } }
if ($EngineWorkers) { $taskTag += "-workers$EngineWorkers"; if (-not $EngineDiagnosis -or $NativeJobs -or $NativeWake) { throw 'EngineWorkers requires EngineDiagnosis without other scheduler experiments.' } }
if ($TunedBootstrap) { $taskTag += '-tuned'; if ($EngineWorkers -or -not $EngineDiagnosis) { throw 'TunedBootstrap requires EngineDiagnosis without a worker override.' } }
if ($OriginalScheduler) { if (-not $TunedBootstrap) { throw 'OriginalScheduler requires TunedBootstrap.' }; $taskTag += '-original-scheduler' }
if ($NativeProduct) { $taskTag += '-native-product'; if (-not $WithMod -or -not $EngineDiagnosis -or $NativeCopies -or $NativeJobs -or $NativeWake) { throw 'NativeProduct requires an independent WithMod EngineDiagnosis run.' } }
if ($NativeDefaults) { $taskTag += '-native-defaults'; if (-not $WithMod -or -not $EngineDiagnosis -or $NativeProduct -or $NativeCopies -or $NativeJobs -or $NativeWake) { throw 'NativeDefaults requires an independent WithMod EngineDiagnosis run.' } }
if ($AutoCamera) { if ($Interactive) { throw 'AutoCamera is a headless render-path diagnostic.' }; $taskTag += '-auto-camera' }
if ($MapId -ne 3575850864) { if (-not $EngineDiagnosis) { throw 'Additional maps require EngineDiagnosis.' }; $taskTag += "-map$MapId" }
if (-not $Interactive) { if (-not $AutoCamera) { $taskTag += '-camera-enabled' }; $taskTag += '-headless' }
$taskLog = Join-Path $taskOut "dense-map-$taskTag.txt"
$taskSkip = Join-Path $GameDirectory 'skip_update.flag'
$taskHadSkip = Test-Path -LiteralPath $taskSkip
if (Get-Process Human -ErrorAction SilentlyContinue) { throw 'Exit the running game before this opt-in diagnostic.' }
if ((Test-Path -LiteralPath $taskMarker) -or (Test-Path -LiteralPath $taskBackup)) { throw 'A previous diagnostic needs restoration.' }
$taskNativeDll = Join-Path $GameDirectory 'YXWIN64.dll'
$taskNativeBackup = Join-Path $taskOut 'DenseMapNativeProduct.dll'
$taskWorkerConfig = Join-Path $GameDirectory 'YxModEngineWorkerProbe.ini'
$taskWorkerResult = Join-Path $GameDirectory 'YxModEngineWorkerProbeResult.txt'
if ((Test-Path -LiteralPath $taskNativeBackup) -or (Test-Path -LiteralPath $taskWorkerConfig) -or (Test-Path -LiteralPath $taskWorkerResult)) { throw 'A previous native worker diagnostic needs restoration.' }
New-Item -ItemType Directory -Force -Path $taskOut | Out-Null
if ($EngineWorkers -or $TunedBootstrap) { & "$taskRoot/tools/x64/build-native.ps1"; if ($LASTEXITCODE -ne 0) { throw 'Native bootstrap build failed.' } }
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskManaged = Join-Path $GameDirectory 'Human_Data/Managed'
$taskRefs = Get-ChildItem -LiteralPath $taskManaged -Filter 'UnityEngine*.dll' | ForEach-Object { '/r:' + $_.FullName }
foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path $taskManaged $taskName) }
& $taskCompiler /nologo /target:library /optimize+ /codepage:65001 "/out:$taskProbe" @taskRefs "$taskRoot/tests/DenseMapRenderProbe.cs" "$taskRoot/tests/NativeTreeCopyExperiment.cs" "$taskRoot/tests/NativeJobGranularityExperiment.cs" "$taskRoot/tests/NativeJobWakeExperiment.cs" "$taskRoot/YxModDll/Mod/NativeEngineCopies.cs"
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic compilation failed.' }
$taskOriginalHash = (Get-FileHash -LiteralPath $taskDll).Hash
Copy-Item -LiteralPath $taskDll -Destination $taskBackup
$taskCandidate = Join-Path $taskOut 'DenseMapCandidate.dll'
$taskProcess = $null
$taskOwnedProcess = $null
$taskCompleted = $false
$taskForcedExit = $false
$taskTracing = $false
$taskTraceCaptured = $false
$taskNativeBackedUp = $false
$taskTuningConfig = Join-Path $GameDirectory 'YxModEngine.ini'
$taskTuningChanged = $false
$taskTuningOriginal = $null
$taskTracePath = Join-Path $taskOut "dense-map-$taskTag.etl"
try {
    if ($CaptureCpuTrace) {
        $taskWprStatus = & wpr -status 2>&1 | Out-String
        if ($taskWprStatus -notmatch 'WPR is not recording') { throw 'An existing WPR recording must finish before this diagnostic.' }
    }
    if ($ProductDll) { Copy-Item -LiteralPath (Resolve-Path -LiteralPath $ProductDll).Path -Destination $taskCandidate }
    if (Test-Path -LiteralPath $taskLog) { Remove-Item -LiteralPath $taskLog }
    Set-Content -LiteralPath $taskMarker -Value @($taskOut,$taskTag,'none',$(if ($WithMod) { 'mod' } else { 'vanilla' }),'normal',$(if ($ProductDll) { 'DenseMapCandidate.dll' } else { 'DenseMapProduct.dll' }),'normal',$(if ($EngineDiagnosis) { 'engine-diagnosis' } else { 'normal' }),$(if ($NativeCopies) { 'native-copies' } else { 'normal' }),$MapId.ToString(),$(if ($NativeJobs) { 'native-jobs' } else { 'normal' }),$(if ($NativeWake) { 'native-wake' } else { 'normal' }),$EngineWorkers.ToString()) -Encoding utf8NoBOM
    if (-not $taskHadSkip) { Set-Content -LiteralPath $taskSkip -Value '' }
    Copy-Item -LiteralPath $taskProbe -Destination $taskDll
    if ($EngineWorkers -or $TunedBootstrap) {
        $taskNativeHash = (Get-FileHash -LiteralPath $taskNativeDll).Hash
        Copy-Item -LiteralPath $taskNativeDll -Destination $taskNativeBackup
        $taskNativeBackedUp = $true
        if ($EngineWorkers) { Set-Content -LiteralPath $taskWorkerConfig -Value "[Renderer]`nWorkerCount=$EngineWorkers" -Encoding ascii }
        Copy-Item -LiteralPath (Join-Path $taskRoot 'artifacts/x64/native/YXWIN64.dll') -Destination $taskNativeDll
    }
    if ($OriginalScheduler) {
        if (Test-Path -LiteralPath $taskTuningConfig) { $taskTuningOriginal = [IO.File]::ReadAllBytes($taskTuningConfig) }
        $taskTuningChanged = $true
        Set-Content -LiteralPath $taskTuningConfig -Value "[Performance]`nOptimizeJobQueue=0" -Encoding ascii
    }
    $taskSteam = (Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam').SteamExe
    $taskLaunchArguments = @('-applaunch','477160')
    # WindowStyle on Steam does not control the child game's window or cursor.
    # Unity batch mode creates no interactive game window and accepts no input.
    if (-not $Interactive) { $taskLaunchArguments += '-batchmode' }
    if ($RenderMode -ne 'default') { $taskLaunchArguments += "-force-gfx-$RenderMode" }
    Start-Process -FilePath $taskSteam -ArgumentList $taskLaunchArguments -WindowStyle Hidden
    $taskDeadline = [DateTime]::UtcNow.AddSeconds(420)
    $taskSeenProcess = $false
    $taskLaunchDeadline = [DateTime]::UtcNow.AddSeconds(90)
    while ([DateTime]::UtcNow -lt $taskDeadline) {
        $taskProcess = Get-Process Human -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $GameDirectory 'Human.exe') | Select-Object -First 1
        if ($taskProcess) {
            $taskSeenProcess = $true
            if ($null -eq $taskOwnedProcess) { $taskOwnedProcess = $taskProcess; $null = $taskOwnedProcess.Handle }
        }
        elseif ($taskSeenProcess) { break }
        elseif ([DateTime]::UtcNow -gt $taskLaunchDeadline) { throw 'Steam did not start the game within 90 seconds.' }
        if ((Test-Path -LiteralPath $taskLog) -and ([DateTime]::UtcNow - (Get-Item -LiteralPath $taskLog).LastWriteTimeUtc).TotalSeconds -gt 70) { throw 'No diagnostic progress for 70 seconds.' }
        if ($CaptureCpuTrace -and -not $taskTraceCaptured -and (Test-Path -LiteralPath $taskLog) -and (Select-String -LiteralPath $taskLog -Pattern '^SAMPLERS ' -Quiet)) {
            & wpr -start "$PSScriptRoot/cpu-sampling.wprp!YxCpu" -filemode
            if ($LASTEXITCODE -ne 0) { throw 'WPR CPU capture could not start.' }
            $taskTracing = $true
            $taskTraceCaptured = $true
            $taskTraceUntil = [DateTime]::UtcNow.AddSeconds(8)
        }
        if ($taskTracing -and [DateTime]::UtcNow -ge $taskTraceUntil) {
            & wpr -stop $taskTracePath
            if ($LASTEXITCODE -ne 0) { throw 'WPR CPU capture could not stop.' }
            $taskTracing = $false
        }
        if ((Test-Path -LiteralPath $taskLog) -and (Select-String -LiteralPath $taskLog -Pattern '^(DONE|FAIL)\b' -Quiet)) { break }
        Start-Sleep -Milliseconds 500
    }
    if (Test-Path -LiteralPath $taskLog) { Get-Content -LiteralPath $taskLog }
    if (-not (Test-Path -LiteralPath $taskLog) -or (Get-Content -LiteralPath $taskLog -Tail 1) -ne 'DONE') { throw 'Diagnostic failed or timed out.' }
    if ($EngineWorkers -and (Get-Content -LiteralPath $taskWorkerResult -Raw) -notmatch "requested=$EngineWorkers; applied=1;") { throw 'The early engine worker configuration was not applied.' }
    $taskCompleted = $true
    Get-Content -LiteralPath (Join-Path $GameDirectory 'output_log.txt') -TotalCount 12 |
        Set-Content -LiteralPath (Join-Path $taskOut "dense-map-$taskTag-engine.txt") -Encoding utf8NoBOM
} finally {
    if ($taskTracing) { & wpr -stop $taskTracePath }
    if ($taskOwnedProcess) { $taskProcess = $taskOwnedProcess }
    if ($taskProcess -and -not $taskProcess.HasExited -and -not $taskProcess.WaitForExit(5000)) { $taskForcedExit = $true; $taskProcess.Kill(); $taskProcess.WaitForExit() }
    $taskExitCode = if ($taskProcess -and $taskProcess.HasExited) { $taskProcess.ExitCode } else { $null }
    Copy-Item -LiteralPath $taskBackup -Destination $taskDll
    if ((Get-FileHash -LiteralPath $taskDll).Hash -ne $taskOriginalHash) { throw 'Product DLL restoration hash differs. Preserve the backup.' }
    if ($taskNativeBackedUp) {
        if (Test-Path -LiteralPath $taskWorkerResult) { Copy-Item -LiteralPath $taskWorkerResult -Destination (Join-Path $taskOut "dense-map-$taskTag-worker-bootstrap.txt") }
        Copy-Item -LiteralPath $taskNativeBackup -Destination $taskNativeDll
        if ((Get-FileHash -LiteralPath $taskNativeDll).Hash -ne $taskNativeHash) { throw 'Native bootstrap restoration hash differs. Preserve the backup.' }
        foreach ($taskFile in @($taskNativeBackup,$taskWorkerConfig,$taskWorkerResult)) { if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile } }
    }
    if ($taskTuningChanged) {
        if ($null -eq $taskTuningOriginal) { if (Test-Path -LiteralPath $taskTuningConfig) { Remove-Item -LiteralPath $taskTuningConfig } }
        else { [IO.File]::WriteAllBytes($taskTuningConfig,$taskTuningOriginal) }
    }
    if (-not $taskHadSkip -and (Test-Path -LiteralPath $taskSkip)) { Remove-Item -LiteralPath $taskSkip }
    foreach ($taskFile in @($taskMarker, $taskProbe, $taskBackup, $taskCandidate)) { if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile } }
    @{ exit_code=$taskExitCode; forced=$taskForcedExit; completed=$taskCompleted } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskOut "dense-map-$taskTag-exit.json") -Encoding utf8NoBOM
    if ($taskOwnedProcess) { $taskOwnedProcess.Dispose() }
    if ($taskCompleted -and ($taskForcedExit -or $null -eq $taskExitCode -or $taskExitCode -ne 0)) { throw 'The completed game diagnostic did not exit cleanly.' }
}
