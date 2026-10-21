param([string]$GameDirectory = 'E:\SteamLibrary\steamapps\common\Human Fall Flat', [switch]$RuntimeDownload)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskGameDll = Join-Path $GameDirectory 'YxModDll-x64.dll'
$taskMarker = Join-Path $GameDirectory 'YxModEmojiSmokePath.txt'
$taskProbe = Join-Path $taskOut 'EmojiGameSmoke.dll'
$taskProduct = Join-Path $taskOut 'EmojiGameSmokeProduct.dll'
$taskLog = Join-Path $taskOut 'emoji-game-smoke.txt'
$taskSkip = Join-Path $GameDirectory 'skip_update.flag'
$taskHadSkip = Test-Path -LiteralPath $taskSkip
if (Get-Process Human -ErrorAction SilentlyContinue) { throw 'Exit the running game before this opt-in smoke test.' }
if (Test-Path -LiteralPath $taskMarker) { throw 'A previous test marker remains; restore its DLL before starting another test.' }
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskRefs = Get-ChildItem -LiteralPath "$taskRoot/YxModDll/libs" -Filter 'UnityEngine*.dll' | ForEach-Object { '/r:' + $_.FullName }
$taskRefs += '/r:' + (Join-Path $taskRoot 'YxModDll/libs/Assembly-CSharp.dll')
$taskRefs += '/r:' + (Join-Path $taskRoot 'YxModDll/libs/HumanAPI.dll')
& $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskProbe" @taskRefs "$taskRoot/tests/EmojiGameSmoke.cs" "$taskRoot/tests/RuntimeDownloadProbe.cs"
if ($LASTEXITCODE -ne 0) { throw 'Game smoke probe compilation failed' }
Copy-Item -LiteralPath $taskGameDll -Destination $taskProduct
$taskProcess = $null
$taskRuntimeFlag = Join-Path $taskOut 'runtime-download-test.flag'
$taskAssetHash = (Get-Content -LiteralPath "$taskOut/YxModDll-x64.manifest" | Where-Object { $_ -match '^assets_sha256=' }).Split('=')[1]
$taskAsset = [IO.Path]::GetFullPath((Join-Path $GameDirectory ".yxmod-x64/assets/$taskAssetHash/YxModAssets-x64.dll"))
if (-not $taskAsset.StartsWith([IO.Path]::GetFullPath($GameDirectory) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected test asset path' }
if (Test-Path -LiteralPath "$taskAsset.smoke-backup") { throw 'Previous runtime probe backup remains' }
try {
    if ($RuntimeDownload) { Set-Content -LiteralPath $taskRuntimeFlag -Value '' }
    if (Test-Path -LiteralPath $taskLog) { Remove-Item -LiteralPath $taskLog }
    Set-Content -LiteralPath $taskMarker -Value $taskOut -Encoding utf8NoBOM
    if (-not $taskHadSkip) { Set-Content -LiteralPath $taskSkip -Value '' }
    Copy-Item -LiteralPath $taskProbe -Destination $taskGameDll
    Start-Process -FilePath 'steam://rungameid/477160' -WindowStyle Hidden
    $taskDeadline = [DateTime]::UtcNow.AddSeconds(90)
    while ([DateTime]::UtcNow -lt $taskDeadline) {
        $taskProcess = Get-Process Human -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $GameDirectory 'Human.exe') | Select-Object -First 1
        if ((Test-Path -LiteralPath $taskLog) -and (Select-String -LiteralPath $taskLog -Pattern '^DONE ' -Quiet)) { break }
        Start-Sleep -Milliseconds 500
    }
    if (-not (Test-Path -LiteralPath $taskLog)) { throw 'The game did not run the smoke entrypoint.' }
    if ($taskProcess -and -not $taskProcess.HasExited -and -not $taskProcess.WaitForExit(5000)) { throw 'Probe reported completion but the game did not exit.' }
    Get-Content -LiteralPath $taskLog
    if ((Get-Content -LiteralPath $taskLog -Tail 1) -notmatch '^DONE failures=0;' -or (Select-String -LiteralPath $taskLog -Pattern '^FAIL ' -Quiet)) { throw 'Real-game emoji smoke test failed or timed out.' }
} finally {
    if ($taskProcess -and -not $taskProcess.HasExited) {
        if (-not $taskProcess.WaitForExit(5000)) { $taskProcess.Kill(); $taskProcess.WaitForExit() }
    }
    Copy-Item -LiteralPath $taskProduct -Destination $taskGameDll
    if ($RuntimeDownload -and (Test-Path -LiteralPath "$taskAsset.smoke-backup")) {
        Copy-Item -LiteralPath "$taskAsset.smoke-backup" -Destination $taskAsset -Force
        Remove-Item -LiteralPath "$taskAsset.smoke-backup"
    }
    if (-not $taskHadSkip -and (Test-Path -LiteralPath $taskSkip)) { Remove-Item -LiteralPath $taskSkip }
    foreach ($taskFile in @($taskMarker, $taskProbe, $taskProduct, $taskRuntimeFlag)) {
        if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile }
    }
}
