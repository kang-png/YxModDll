# Opt-in: starts the installed game through Steam and restores its DLL afterwards.
param([string]$Product='', [string]$Label='current',[string]$Mode='verify',
    [string]$GameDirectory='E:\SteamLibrary\steamapps\common\Human Fall Flat')
$ErrorActionPreference='Stop'
$taskRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$taskOut=Join-Path $taskRoot 'artifacts\body-shape-game'
$taskGame=$GameDirectory
$taskGameDll=Join-Path $taskGame 'YxModDll-x64.dll'
$taskBackup=Join-Path $taskOut 'installed-backup.dll'
$taskMarker=Join-Path $taskGame 'YxModBodyShapeProbePath.txt'
$taskSkip=Join-Path $taskGame 'skip_update.flag'
$taskHadSkip=Test-Path -LiteralPath $taskSkip
if(Get-Process Human -ErrorAction SilentlyContinue){throw 'Exit the game before starting this probe'}
if(Test-Path -LiteralPath $taskMarker){throw 'Previous probe marker remains'}
if(-not $Product){$Product=Join-Path $taskRoot 'YxModDll\bin\Release\YxModDll-x64.dll'}
$taskRun=Join-Path $taskOut $Label
New-Item -ItemType Directory -Path $taskRun -Force | Out-Null
$taskProduct=Join-Path $taskRun 'Product.dll'
Copy-Item -LiteralPath $Product -Destination $taskProduct
$taskVsWhere="${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler=& $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskRefs=Get-ChildItem -LiteralPath "$taskRoot/YxModDll/libs" -Filter 'UnityEngine*.dll' | ForEach-Object {'/r:'+ $_.FullName}
foreach($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')){$taskRefs+='/r:'+(Join-Path "$taskRoot/YxModDll/libs" $taskName)}
$taskRefs+='/r:'+(Join-Path $taskRoot 'packages/HarmonyX.2.9.0/lib/net45/0Harmony.dll')
$taskProbe=Join-Path $taskOut 'BodyShapeGameProbe.dll'
& $taskCompiler /nologo /optimize+ /target:library /codepage:65001 "/out:$taskProbe" @taskRefs "$taskRoot/tests/BodyShapeGameProbe.cs"
if($LASTEXITCODE -ne 0){throw 'Probe compilation failed'}
Copy-Item -LiteralPath $taskGameDll -Destination $taskBackup
$taskProcess=$null
$taskLog=Join-Path $taskRun 'probe.txt'
try{
    if(Test-Path -LiteralPath $taskLog){Remove-Item -LiteralPath $taskLog}
    if(-not $taskHadSkip){Set-Content -LiteralPath $taskSkip -Value ''}
    [IO.File]::WriteAllLines($taskMarker,@($taskRun,$taskProduct,$Mode),[Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $taskProbe -Destination $taskGameDll
    Start-Process -FilePath 'steam://rungameid/477160' -WindowStyle Hidden
    $taskDeadline=[DateTime]::UtcNow.AddSeconds(160)
    while([DateTime]::UtcNow -lt $taskDeadline){
        $taskProcess=Get-Process Human -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $taskGame 'Human.exe') | Select-Object -First 1
        if((Test-Path -LiteralPath $taskLog) -and (Select-String -LiteralPath $taskLog -Pattern '^(DONE|FAIL )' -Quiet)){break}
        Start-Sleep -Milliseconds 500
    }
    if(-not (Test-Path -LiteralPath $taskLog)){throw 'No probe entrypoint log'}
    if($taskProcess -and -not $taskProcess.HasExited -and -not $taskProcess.WaitForExit(5000)){throw 'Game did not exit after probe'}
    Get-Content -LiteralPath $taskLog | Select-String -Pattern '^(ENTRY|API|OFFLINE|SKIN|POSE |RENDER |PASS |IMAGE |DONE|FAIL )'
    if((Get-Content -LiteralPath $taskLog -Tail 1) -ne 'DONE'){throw 'Body shape probe failed; inspect probe.txt'}
}finally{
    if($taskProcess -and -not $taskProcess.HasExited){$taskProcess.Kill();$taskProcess.WaitForExit()}
    Copy-Item -LiteralPath $taskBackup -Destination $taskGameDll
    Remove-Item -LiteralPath $taskMarker -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $taskBackup -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $taskProduct -ErrorAction SilentlyContinue
    if(-not $taskHadSkip){Remove-Item -LiteralPath $taskSkip -ErrorAction SilentlyContinue}
}
