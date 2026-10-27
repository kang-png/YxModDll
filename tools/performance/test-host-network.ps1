param(
    [string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat',
    [string]$ProductDll = 'YxModDll/bin/Release/YxModDll-x64.dll',
    [ValidateSet(8,16,24)][int]$PeerCount = 8,
    [switch]$CaptureCpuTrace,
    [switch]$MeasureLoad,
    [switch]$TestReceiveSwitch,
    [switch]$TuneThreads
)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/performance'
if ($MeasureLoad) { $taskOut = Join-Path $taskOut 'network-load-20261026'; New-Item -ItemType Directory -Path $taskOut -Force | Out-Null }
if ($TestReceiveSwitch) { $taskOut = Join-Path $taskOut 'receive-switch-20261026'; New-Item -ItemType Directory -Path $taskOut -Force | Out-Null }
if ($TuneThreads) {
    if ($MeasureLoad -or $TestReceiveSwitch -or $CaptureCpuTrace) { throw 'TuneThreads is an independent diagnostic.' }
    $taskOut = Join-Path $taskOut 'thread-tuning-20261027'; New-Item -ItemType Directory -Path $taskOut -Force | Out-Null
}
$taskDll = Join-Path $GameDirectory 'YxModDll-x64.dll'
$taskMarker = Join-Path $GameDirectory 'YxModNetworkProbePath.txt'
$taskBackup = Join-Path $taskOut 'HostNetworkOriginal.dll'
$taskProbe = Join-Path $taskOut 'HostNetworkProbe.dll'
$taskCandidate = Join-Path $taskOut 'HostNetworkCandidate.dll'
$taskLog = Join-Path $taskOut 'host-network-game.txt'
$taskSkip = Join-Path $GameDirectory 'skip_update.flag'
$taskHadSkip = Test-Path -LiteralPath $taskSkip
if (Get-Process Human -ErrorAction SilentlyContinue) { throw 'A game is already running.' }
if ((Test-Path -LiteralPath $taskMarker) -or (Test-Path -LiteralPath $taskBackup)) { throw 'Restore the prior diagnostic first.' }
$taskHash = (Get-FileHash -LiteralPath $taskDll).Hash
$taskRegistry = $null
$taskRegistrySnapshot = @{}
$taskThreadPreferencePattern = '^(clientThreads|serverThreads|yxmodUseCustomSteamReceive|LastLobby|lobbyMaxPlayers)(_|$)'
if ($TuneThreads) {
    $taskRegistry = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\NoBrakesGames\Human', $true)
    foreach ($taskName in $taskRegistry.GetValueNames() | Where-Object { $_ -match $taskThreadPreferencePattern }) {
        $taskRegistrySnapshot[$taskName] = @{ Data=$taskRegistry.GetValue($taskName); Kind=$taskRegistry.GetValueKind($taskName) }
    }
}
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskManaged = Join-Path $GameDirectory 'Human_Data/Managed'
$taskRefs = Get-ChildItem -LiteralPath $taskManaged -Filter 'UnityEngine*.dll' | ForEach-Object { '/r:' + $_.FullName }
foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path $taskManaged $taskName) }
$taskRefs += '/r:' + (Join-Path $taskRoot 'packages/HarmonyX.2.9.0/lib/net45/0Harmony.dll')
& $taskCompiler /nologo /optimize+ /target:library /codepage:65001 "/out:$taskProbe" @taskRefs "$taskRoot/tests/HostNetworkGameProbe.cs" "$taskRoot/tests/HostNetworkLoadMeasure.cs" "$taskRoot/tests/HostNetworkThreadTuning.cs"
if ($LASTEXITCODE -ne 0) { throw 'Network probe compilation failed.' }
if ($CaptureCpuTrace) { $taskWprStatus = & wpr -status 2>&1 | Out-String; if ($taskWprStatus -notmatch "There are no trace profiles running|WPR is not recording|没有正在运行") { throw "WPR recording already active: $taskWprStatus" } }
Copy-Item -LiteralPath $taskDll -Destination $taskBackup
$taskProcess = $null
$taskTracing = $false
$taskTraceCaptured = $false
$taskTracePath = Join-Path $taskOut "host-network-$PeerCount.etl"
$taskCompleted = $false
$taskForced = $false
try {
    Set-Content -LiteralPath (Join-Path $taskOut 'host-network-peer-count.txt') -Value $PeerCount
    if ($MeasureLoad) { Set-Content -LiteralPath (Join-Path $taskOut 'measure-load.flag') -Value '' }
    if ($TestReceiveSwitch) { Set-Content -LiteralPath (Join-Path $taskOut 'receive-switch.flag') -Value '' }
    if ($TuneThreads) { Set-Content -LiteralPath (Join-Path $taskOut 'thread-tuning.flag') -Value '' }
    if ($TuneThreads) {
        @{ server_thread_counts=@(0,1,2,4,8); peer_counts=@(8,24); rounds=2; sample_seconds=5; warmup_seconds=30; original_receive=$true; source_sha256=(Get-FileHash -LiteralPath "$taskRoot/tests/HostNetworkThreadTuning.cs").Hash; initial_saved_client_or_server_keys=@($taskRegistrySnapshot.Keys | Where-Object { $_ -match '^(clientThreads|serverThreads)(_|$)' }) } |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskOut 'thread-tuning-inputs.json') -Encoding utf8NoBOM
    }
    Copy-Item -LiteralPath (Resolve-Path -LiteralPath $ProductDll) -Destination $taskCandidate
    @{ peer_count=$PeerCount; measure_load=[bool]$MeasureLoad; peer_counts=$(if ($MeasureLoad) { @(8,16,20,24) } else { @($PeerCount) }); product_sha256=(Get-FileHash -LiteralPath $taskCandidate).Hash; assembly_csharp_sha256=(Get-FileHash -LiteralPath (Join-Path $taskManaged 'Assembly-CSharp.dll')).Hash; probe_source_sha256=(Get-FileHash -LiteralPath "$taskRoot/tests/HostNetworkGameProbe.cs").Hash; load_probe_source_sha256=(Get-FileHash -LiteralPath "$taskRoot/tests/HostNetworkLoadMeasure.cs").Hash } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskOut 'host-network-inputs.json') -Encoding utf8NoBOM
    if (Test-Path -LiteralPath $taskLog) { Remove-Item -LiteralPath $taskLog }
    Set-Content -LiteralPath $taskMarker -Value $taskOut -Encoding utf8NoBOM
    if (-not $taskHadSkip) { Set-Content -LiteralPath $taskSkip -Value '' }
    Copy-Item -LiteralPath $taskProbe -Destination $taskDll
    $taskSteam = (Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam').SteamExe
    Start-Process -FilePath $taskSteam -ArgumentList @('-applaunch','477160','-batchmode') -WindowStyle Hidden
    $taskDeadline = [DateTime]::UtcNow.AddSeconds($(if ($MeasureLoad -or $TuneThreads) { 600 } else { 300 }))
    while ([DateTime]::UtcNow -lt $taskDeadline) {
        if (-not $taskProcess) {
            $taskProcess = Get-Process Human -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $GameDirectory 'Human.exe') | Select-Object -First 1
            if ($taskProcess) { $null = $taskProcess.Handle }
        }
        if ($CaptureCpuTrace -and -not $taskTraceCaptured -and (Test-Path -LiteralPath $taskLog) -and (Select-String -LiteralPath $taskLog -Pattern '^HOST_ENTITIES ' -Quiet)) {
            & wpr -start "$PSScriptRoot/cpu-sampling.wprp!YxCpu" -filemode
            if ($LASTEXITCODE -ne 0) { throw 'WPR start failed' }
            $taskTracing=$true; $taskTraceCaptured=$true
        }
        if ($taskTracing -and (Select-String -LiteralPath $taskLog -Pattern '^HOST_TIMING ' -Quiet)) { & wpr -stop $taskTracePath; $taskTracing=$false }
        if ($taskProcess -and $taskProcess.HasExited) { break }
        if ($taskProcess -and $taskProcess.MainWindowHandle -ne 0) { throw 'The diagnostic unexpectedly created an interactive window.' }
        if ((Test-Path -LiteralPath $taskLog) -and (Select-String -LiteralPath $taskLog -Pattern '^(DONE|FAIL)' -Quiet)) { break }
        Start-Sleep -Milliseconds 500
    }
    if (Test-Path -LiteralPath $taskLog) { Get-Content -LiteralPath $taskLog }
    if (-not (Test-Path -LiteralPath $taskLog) -or (Get-Content -LiteralPath $taskLog -Tail 1) -ne 'DONE') { throw 'Network game diagnostic failed.' }
    Copy-Item -LiteralPath (Join-Path $GameDirectory 'output_log.txt') -Destination (Join-Path $taskOut 'host-network-engine.txt')
    $taskCompleted = $true
} finally {
    if ($taskTracing) { & wpr -stop $taskTracePath }
    if ($taskProcess -and -not $taskProcess.HasExited -and -not $taskProcess.WaitForExit(30000)) { $taskForced = $true; $taskProcess.Kill(); $taskProcess.WaitForExit() }
    $taskExit = if ($taskProcess -and $taskProcess.HasExited) { $taskProcess.ExitCode } else { $null }
    if ($taskRegistry) {
        foreach ($taskName in $taskRegistry.GetValueNames() | Where-Object { $_ -match $taskThreadPreferencePattern }) {
            if (-not $taskRegistrySnapshot.ContainsKey($taskName)) { $taskRegistry.DeleteValue($taskName) }
        }
        foreach ($taskName in $taskRegistrySnapshot.Keys) {
            $taskRegistry.SetValue($taskName, $taskRegistrySnapshot[$taskName].Data, $taskRegistrySnapshot[$taskName].Kind)
        }
        $taskRegistry.Flush()
        $taskNamesAfter = @($taskRegistry.GetValueNames() | Where-Object { $_ -match $taskThreadPreferencePattern })
        if ($taskNamesAfter.Count -ne $taskRegistrySnapshot.Count) { throw 'Thread tuning registry restoration differs.' }
        foreach ($taskName in $taskRegistrySnapshot.Keys) {
            if (($taskRegistry.GetValue($taskName) | ConvertTo-Json -Compress) -ne ($taskRegistrySnapshot[$taskName].Data | ConvertTo-Json -Compress)) { throw "Registry value restoration differs: $taskName" }
        }
        @{ restored=$true; selected_key_count=$taskNamesAfter.Count; saved_client_or_server_keys=@($taskNamesAfter | Where-Object { $_ -match '^(clientThreads|serverThreads)(_|$)' }) } |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskOut 'thread-tuning-registry-restoration.json') -Encoding utf8NoBOM
        $taskRegistry.Dispose()
    }
    Copy-Item -LiteralPath $taskBackup -Destination $taskDll
    if ((Get-FileHash -LiteralPath $taskDll).Hash -ne $taskHash) { throw 'Original DLL restoration failed; preserve backup.' }
    if (-not $taskHadSkip -and (Test-Path -LiteralPath $taskSkip)) { Remove-Item -LiteralPath $taskSkip }
    foreach ($taskFile in @($taskMarker,$taskProbe,$taskBackup,$taskCandidate,(Join-Path $taskOut 'measure-load.flag'),(Join-Path $taskOut 'receive-switch.flag'),(Join-Path $taskOut 'thread-tuning.flag'))) { if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile } }
    @{completed=$taskCompleted;forced=$taskForced;exit_code=$taskExit} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskOut 'host-network-exit.json') -Encoding utf8NoBOM
    if ($taskProcess) { $taskProcess.Dispose() }
    if ($taskCompleted -and ($taskForced -or $null -eq $taskExit -or $taskExit -ne 0)) { throw 'Game did not exit cleanly.' }
}
