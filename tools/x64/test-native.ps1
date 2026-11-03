$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskVs = & $taskVsWhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$taskVcVars = Join-Path $taskVs 'VC\Auxiliary\Build\vcvarsall.bat'
. "$PSScriptRoot/compiler-env.ps1"
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$taskReports = @()
function Wait-NativeFixtureHelper([string]$Path) {
    $taskHelperPath = [IO.Path]::GetFullPath($Path)
    $taskHelperName = [IO.Path]::GetFileNameWithoutExtension($taskHelperPath)
    foreach ($taskHelper in @(Get-Process -Name $taskHelperName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $taskHelperPath })) {
        try {
            if (-not $taskHelper.WaitForExit(10000)) { throw "Native fixture helper did not exit: $taskHelperPath" }
        } finally { $taskHelper.Dispose() }
    }
}
foreach ($taskArch in @('x86','x64')) {
    $taskFixture = Join-Path $taskOut "native-fixture-$taskArch"
    New-Item -ItemType Directory -Force -Path $taskFixture | Out-Null
    Set-YxCompilerEnvironment $taskVcVars $taskArch
    Push-Location $taskFixture
    try {
        Copy-Item -LiteralPath "$taskOut/native/winhttp.dll" -Destination .
        Copy-Item -LiteralPath "$taskOut/native/YXWIN64.dll" -Destination .
        & $taskCompiler /nologo /target:exe /platform:x64 /out:YxMod-x64.exe "$taskRoot\tests\NativeHelperFixture.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Helper fixture compilation failed' }
        $taskProxyLib = if ($taskArch -eq 'x86') { "$taskOut/native/guard.lib" } else { "$taskOut/native/bootstrap.lib" }
        $taskExport = if ($taskArch -eq 'x86') { 'UnityMain=_UnityMain@16' } else { 'UnityMain' }
        @('LIBRARY UnityPlayer','EXPORTS',"  $taskExport") | Set-Content -LiteralPath engine.def -Encoding ascii
        & cl.exe /nologo /LD /MT /O1 /DUNICODE /D_UNICODE "$taskRoot/tests/native_engine.c" /link "/DEF:$taskFixture/engine.def" "/OUT:$taskFixture/UnityPlayer.dll" /IMPLIB:UnityPlayer.lib $taskProxyLib kernel32.lib user32.lib
        if ($LASTEXITCODE -ne 0) { throw 'Engine fixture compilation failed' }
        & cl.exe /nologo /MT /O1 /DUNICODE /D_UNICODE "$taskRoot/tests/native_human.c" /link /OUT:Human.exe UnityPlayer.lib kernel32.lib user32.lib /SUBSYSTEM:WINDOWS
        if ($LASTEXITCODE -ne 0) { throw 'Player fixture compilation failed' }
        if ($taskArch -eq 'x64') { Set-Content -LiteralPath YxModEngineWorkerProbe.ini -Value "[Renderer]`nWorkerCount=4" -Encoding ascii }
        $taskProcess = Start-Process -FilePath "$taskFixture/Human.exe" -WorkingDirectory $taskFixture -WindowStyle Hidden -PassThru
        if (-not $taskProcess.WaitForExit(15000)) { $taskProcess.Kill(); throw 'Native startup gate hung' }
        $taskDeadline = [DateTime]::UtcNow.AddSeconds(10)
        while (-not (Test-Path -LiteralPath helper-result.txt) -and [DateTime]::UtcNow -lt $taskDeadline) { Start-Sleep -Milliseconds 100 }
        if (-not (Test-Path -LiteralPath helper-result.txt)) { throw "Native $taskArch helper was not called; exit=$($taskProcess.ExitCode)" }
        Wait-NativeFixtureHelper "$taskFixture/YxMod-x64.exe"
        $taskResult = Get-Content -LiteralPath helper-result.txt -Raw
        if ($taskArch -eq 'x86') {
            if ($taskProcess.ExitCode -ne 0 -or (Test-Path engine-entered.txt) -or -not $taskResult.StartsWith('--repair|')) { throw 'x86 guard did not block UnityMain' }
        } else {
            if ($taskProcess.ExitCode -ne 37 -or -not (Test-Path engine-entered.txt) -or -not $taskResult.StartsWith('--update|')) { throw 'x64 loader did not invoke updater then UnityMain' }
            if ((Get-Content -LiteralPath YxModEngineWorkerProbeResult.txt -Raw) -notmatch 'requested=4; applied=0;') { throw 'An unknown engine must reject the worker-count patch.' }
        }
        $taskReports += @{ architecture = $taskArch; exit_code = $taskProcess.ExitCode; helper = $taskResult.Trim(); passed = $true }
        if ($taskArch -eq 'x64') {
            $taskOverride = Start-Process -FilePath "$taskFixture/Human.exe" -ArgumentList @('--doorstop-target-assembly', 'HumanModTest/BepInEx/core/BepInEx.Preloader.dll', '--doorstop-mono-debug-address', '127.0.0.1:12601') -WorkingDirectory $taskFixture -WindowStyle Hidden -PassThru
            if (-not $taskOverride.WaitForExit(15000)) { $taskOverride.Kill(); throw 'Doorstop command-line override hung' }
            if ($taskOverride.ExitCode -ne 37) { throw 'Doorstop string override corrupted the heap or failed to enter UnityMain' }
            Wait-NativeFixtureHelper "$taskFixture/YxMod-x64.exe"
            $taskReports += @{ architecture = 'x64-command-line-target'; exit_code = $taskOverride.ExitCode; passed = $true }
            Remove-Item -LiteralPath "$taskFixture/engine-entered.txt"
            Move-Item -LiteralPath "$taskFixture/YxMod-x64.exe" -Destination "$taskFixture/YxMod-helper-disabled.exe"
            try {
                $taskHeadlessFailure = Start-Process -FilePath "$taskFixture/Human.exe" -ArgumentList '-batchmode' -WorkingDirectory $taskFixture -WindowStyle Hidden -PassThru
                if (-not $taskHeadlessFailure.WaitForExit(5000)) { $taskHeadlessFailure.Kill(); throw 'Headless startup failure displayed a blocking dialog.' }
                if ($taskHeadlessFailure.ExitCode -ne 1 -or (Test-Path engine-entered.txt)) { throw 'Headless startup failure did not exit before Unity.' }
                $taskReports += @{ architecture = 'x64-headless-startup-failure'; exit_code = 1; passed = $true }
            } finally { Move-Item -LiteralPath "$taskFixture/YxMod-helper-disabled.exe" -Destination "$taskFixture/YxMod-x64.exe" }
            $taskSelfPending = Join-Path $taskFixture '.yxmod-x64/pending/updater'
            New-Item -ItemType Directory -Force -Path $taskSelfPending | Out-Null
            Copy-Item -LiteralPath "$taskFixture/YxMod-x64.exe" -Destination "$taskSelfPending/YxMod-x64-Setup.exe"
            if (Test-Path -LiteralPath "$taskFixture/engine-entered.txt") { Remove-Item -LiteralPath "$taskFixture/engine-entered.txt" }
            Set-Content -LiteralPath "$taskFixture/self-update.flag" -Value ''
            $taskSelfGame = Start-Process -FilePath "$taskFixture/Human.exe" -WorkingDirectory $taskFixture -WindowStyle Hidden -PassThru
            if (-not $taskSelfGame.WaitForExit(15000)) { $taskSelfGame.Kill(); throw 'Self-update gate hung' }
            if ($taskSelfGame.ExitCode -ne 37 -or -not (Test-Path engine-entered.txt) -or -not (Test-Path self-result.txt)) { throw 'Self-update did not release the old helper and resume UnityMain' }
            Wait-NativeFixtureHelper "$taskSelfPending/YxMod-x64-Setup.exe"
            $taskReports += @{ architecture = 'x64-self-update'; exit_code = $taskSelfGame.ExitCode; passed = $true }
            Remove-Item -LiteralPath "$taskFixture/self-update.flag"
            $taskPending = Join-Path $taskFixture '.yxmod-x64/pending'
            New-Item -ItemType Directory -Force -Path $taskPending | Out-Null
            Copy-Item -LiteralPath "$taskFixture/YxMod-x64.exe" -Destination "$taskPending/YxMod-x64-Setup.exe"
            Remove-Item -LiteralPath "$taskFixture/engine-entered.txt"
            Set-Content -LiteralPath "$taskFixture/component-update.flag" -Value ''
            $taskUpgradeGame = Start-Process -FilePath "$taskFixture/Human.exe" -WorkingDirectory $taskFixture -WindowStyle Hidden -PassThru
            if (-not $taskUpgradeGame.WaitForExit(15000)) { $taskUpgradeGame.Kill(); throw 'Upgrade gate hung' }
            $taskDeadline = [DateTime]::UtcNow.AddSeconds(10)
            while (-not (Test-Path -LiteralPath upgrade-result.txt) -and [DateTime]::UtcNow -lt $taskDeadline) { Start-Sleep -Milliseconds 100 }
            if ($taskUpgradeGame.ExitCode -ne 0 -or (Test-Path engine-entered.txt) -or -not (Test-Path upgrade-result.txt)) { throw 'Component upgrade did not wait for game exit' }
            Wait-NativeFixtureHelper "$taskPending/YxMod-x64-Setup.exe"
            $taskReports += @{ architecture = 'x64-upgrade'; exit_code = $taskUpgradeGame.ExitCode; helper = (Get-Content upgrade-result.txt -Raw).Trim(); passed = $true }
        }
    } finally { Pop-Location }
    # Only remove the verified per-architecture fixture below our artifacts path.
    $taskResolvedFixture = [IO.Path]::GetFullPath($taskFixture)
    if (-not $taskResolvedFixture.StartsWith([IO.Path]::GetFullPath($taskOut) + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected fixture path' }
    Remove-Item -LiteralPath $taskResolvedFixture -Recurse -Force
}
$taskReports | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$taskOut/native-tests.json" -Encoding utf8
Write-Host 'PASS: x86 guard and x64 loader execute outside loader lock; mixed-architecture DLLs coexist.'
