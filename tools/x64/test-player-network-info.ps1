param([switch]$Protected, [switch]$CapturePreview, [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot $(if ($Protected) { 'artifacts/player-network-info-release' } else { 'artifacts/player-network-info' })
if ($OutputDirectory) { $taskOut = [IO.Path]::GetFullPath((Join-Path $taskRoot $OutputDirectory)) }
$taskRuntime = Join-Path $taskOut 'runtime'
$taskGame = 'E:\SteamLibrary\steamapps\common\Human Fall Flat'
$taskPrefs = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\NoBrakesGames\Human', $true)
$taskScreenPrefs = @{}
foreach ($taskName in $taskPrefs.GetValueNames()) {
    if ($taskName -like 'Screenmanager*') { $taskScreenPrefs[$taskName] = @($taskPrefs.GetValue($taskName), $taskPrefs.GetValueKind($taskName)) }
}
$taskCompiler = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (Test-Path -LiteralPath $taskRuntime) { throw "Test runtime already exists: $taskRuntime" }
New-Item -ItemType Directory -Path "$taskRuntime/Human_Data/Managed" -Force | Out-Null
try {
    foreach ($taskName in @('Human.exe', 'UnityPlayer.dll', 'HumanMono.dll', 'YXWIN64.dll')) {
        Copy-Item -LiteralPath "$taskGame/$taskName" -Destination $taskRuntime
    }
    foreach ($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data") {
        if ($taskItem.Name -in @('globalgamemanagers', 'Managed')) { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data" $taskItem.Name
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
    python "$taskRoot/tools/x64/prepare-hidden-player.py" "$taskGame/Human_Data/globalgamemanagers" "$taskRuntime/Human_Data/globalgamemanagers"
    if ($LASTEXITCODE) { throw 'Hidden test Player preparation failed' }
    foreach ($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data/Managed") {
        if ($taskItem.Name -eq 'Assembly-CSharp.dll') { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data/Managed" $taskItem.Name
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
    # 仅修改独立的游戏程序集，禁用 Steam/大厅和启动流程。
    $taskCecil = "$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll"
    [void][Reflection.Assembly]::LoadFrom($taskCecil)
    $taskResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $taskResolver.AddSearchDirectory("$taskGame/Human_Data/Managed")
    $taskParameters = [Mono.Cecil.ReaderParameters]::new(); $taskParameters.AssemblyResolver = $taskResolver
    $taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskGame/Human_Data/Managed/Assembly-CSharp.dll", $taskParameters)
    $taskDisabled = @{ 'SteamManager' = @('Awake','OnEnable','Update','OnDestroy'); 'Multiplayer.App' = @('Initialize','BeginStartup'); 'Multiplayer.NetGame' = @('Awake'); 'Multiplayer.NetGamePre' = @('Update','FixedUpdate','LateUpdate'); 'Multiplayer.NetGamePost' = @('Update','FixedUpdate','LateUpdate'); 'StartupExperienceController' = @('Start') }
    foreach ($taskType in $taskAssembly.MainModule.Types) {
        if (-not $taskDisabled.ContainsKey($taskType.FullName)) { continue }
        foreach ($taskMethod in $taskType.Methods) {
            if ($taskMethod.Name -notin $taskDisabled[$taskType.FullName]) { continue }
            $taskMethod.Body.Instructions.Clear(); $taskMethod.Body.ExceptionHandlers.Clear(); $taskMethod.Body.Variables.Clear()
            $taskIL = $taskMethod.Body.GetILProcessor()
            if ($taskMethod.ReturnType.FullName -ne 'System.Void') { $taskIL.Append($taskIL.Create([Mono.Cecil.Cil.OpCodes]::Ldnull)) }
            $taskIL.Append($taskIL.Create([Mono.Cecil.Cil.OpCodes]::Ret))
        }
    }
    $taskAssembly.Write("$taskRuntime/Human_Data/Managed/Assembly-CSharp.dll"); $taskAssembly.Dispose()
    $taskProduct = if ($Protected) { "$taskRoot/YxModDll/bin/Release/YxModDll-x64.dll" } else { "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll" }
    Copy-Item -LiteralPath $taskProduct -Destination "$taskRuntime/Product.dll"
    [ordered]@{ product_sha256 = (Get-FileHash -LiteralPath "$taskRuntime/Product.dll").Hash; protected = [bool]$Protected } | ConvertTo-Json | Set-Content -LiteralPath "$taskOut/verification-inputs.json" -Encoding utf8
    foreach ($taskDependency in Get-ChildItem "$taskRoot/YxModDll/bin/Release" -Filter '*.dll') {
        if ($taskDependency.Name -notlike 'YxMod*') { Copy-Item -LiteralPath $taskDependency.FullName -Destination $taskRuntime }
    }
    $taskAssetHash = (Get-FileHash -LiteralPath "$taskRoot/YxModAssets/bin/Release/YxModAssets-x64.dll").Hash.ToLowerInvariant()
    $taskAssetDir = Join-Path $taskRuntime ".yxmod-x64/assets/$taskAssetHash"
    New-Item -ItemType Directory -Path $taskAssetDir -Force | Out-Null
    Copy-Item -LiteralPath "$taskRoot/YxModAssets/bin/Release/YxModAssets-x64.dll" -Destination $taskAssetDir
    Set-Content -LiteralPath "$taskOut/UpdaterStub.cs" -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
    & $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskOut/UpdaterStub.cs"
    if ($LASTEXITCODE) { throw 'Updater stub compilation failed' }
    if ($Protected) {
        & $taskCompiler /nologo "/r:$taskCecil" "/out:$taskOut/ProbeSymbols.exe" "$taskRoot/tools/pets/ProbeSymbols.cs"
        if ($LASTEXITCODE) { throw 'Symbol mapper compilation failed' }
        & "$taskOut/ProbeSymbols.exe" "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll" "$taskRuntime/Product.dll" "$taskRuntime/network-symbols.tsv" $taskCecil 'YxModDll.Mod.UI' 'YxModDll.Mod.UI_WanJia' 'YxModDll.Mod.IPUtils' 'YxModDll.Mod.Chat'
        if ($LASTEXITCODE) { throw 'Network info symbol mapping failed' }
    }
    $taskRefs = Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:' + $_.FullName }
    foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path "$taskRuntime/Human_Data/Managed" $taskName) }
    $taskRefs += '/r:' + (Join-Path $taskRuntime '0Harmony.dll')
    & $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskOut/PlayerNetworkInfoProbe.dll" @taskRefs "$taskRoot/tests/PlayerNetworkInfoProbe.cs"
    if ($LASTEXITCODE) { throw 'Network info probe compilation failed' }
    Copy-Item -LiteralPath "$taskOut/PlayerNetworkInfoProbe.dll" -Destination "$taskRuntime/YxModDll-x64.dll"
    if ($CapturePreview) { Set-Content -LiteralPath "$taskOut/capture.flag" -Value '' }
    $taskProcess = Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList @('-force-d3d11','-popupwindow','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',"$taskOut/engine.txt") -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit(55000)) { $taskProcess.Kill(); $taskProcess.WaitForExit(); throw 'Network info probe timed out' }
    Get-Content -LiteralPath "$taskOut/results.txt"
    if ((Get-Content -LiteralPath "$taskOut/results.txt" -Tail 1) -notmatch '^DONE ') { throw 'Network info probe failed' }
    if (Select-String -LiteralPath "$taskOut/engine.txt" -Pattern '^Crash!!!|^[A-Za-z_][A-Za-z0-9_.]*Exception:' -Quiet) { throw 'Network info probe logged an unhandled Unity exception' }
} finally {
    if ($taskProcess -and -not $taskProcess.HasExited) { $taskProcess.Kill(); $taskProcess.WaitForExit() }
    foreach ($taskName in $taskPrefs.GetValueNames()) {
        if ($taskName -like 'Screenmanager*' -and -not $taskScreenPrefs.ContainsKey($taskName)) { $taskPrefs.DeleteValue($taskName) }
    }
    foreach ($taskName in $taskScreenPrefs.Keys) { $taskPrefs.SetValue($taskName, $taskScreenPrefs[$taskName][0], $taskScreenPrefs[$taskName][1]) }
    $taskPrefs.Dispose()
    # 路径先核验，链接先移除，避免递归进入游戏目录。
    $taskExpected = [IO.Path]::GetFullPath((Join-Path $taskOut 'runtime'))
    if ([IO.Path]::GetFullPath($taskRuntime) -ne $taskExpected) { throw 'Unexpected runtime cleanup target' }
    if (Test-Path -LiteralPath $taskRuntime) {
        foreach ($taskLink in Get-ChildItem -LiteralPath $taskRuntime -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
            if ($taskLink.PSIsContainer) { [IO.Directory]::Delete($taskLink.FullName) }
            else { [IO.File]::Delete($taskLink.FullName) }
        }
        Remove-Item -LiteralPath $taskRuntime -Recurse -Force
    }
    foreach ($taskName in @('UpdaterStub.cs','PlayerNetworkInfoProbe.dll','ProbeSymbols.exe','capture.flag')) {
        $taskPath = Join-Path $taskOut $taskName
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
