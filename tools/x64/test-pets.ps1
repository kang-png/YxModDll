param(
    [switch]$Protected,
    [switch]$LiveAuthorReadOnly,
    [string]$HumanModRoot = 'D:/Documents/ChatGPT/Yxmod/参考/testdify',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot $(if ($Protected) { 'artifacts/pets-release' } else { 'artifacts/pets' })
if ($OutputDirectory) { $taskOut = [IO.Path]::GetFullPath((Join-Path $taskRoot $OutputDirectory)) }
$taskRuntime = Join-Path $taskOut 'runtime'
$taskGame = 'E:\SteamLibrary\steamapps\common\Human Fall Flat'
$taskPrefs = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\NoBrakesGames\Human', $true)
$taskScreenPrefs = @{}
foreach ($taskName in $taskPrefs.GetValueNames()) {
    if ($taskName -like 'Screenmanager*') { $taskScreenPrefs[$taskName] = @($taskPrefs.GetValue($taskName), $taskPrefs.GetValueKind($taskName)) }
}
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (Test-Path -LiteralPath $taskRuntime) { throw "Test runtime already exists: $taskRuntime" }
New-Item -ItemType Directory -Path "$taskRuntime/Human_Data/Managed" -Force | Out-Null
try {
    foreach ($taskName in @('Human.exe', 'UnityPlayer.dll', 'HumanMono.dll', 'YXWIN64.dll')) {
        Copy-Item -LiteralPath "$taskGame/$taskName" -Destination $taskRuntime
    }
    foreach ($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data") {
        if ($taskItem.Name -eq 'globalgamemanagers') { continue }
        if ($taskItem.Name -eq 'Managed') { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data" $taskItem.Name
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
    python "$taskRoot/tools/x64/prepare-hidden-player.py" "$taskGame/Human_Data/globalgamemanagers" "$taskRuntime/Human_Data/globalgamemanagers"
    if ($LASTEXITCODE -ne 0) { throw 'Hidden test Player preparation failed' }
    foreach ($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data/Managed") {
        if ($taskItem.Name -eq 'Assembly-CSharp.dll') { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data/Managed" $taskItem.Name
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
    # 独立的启动副本关闭 Steam 和联网入口，不进入大厅或修改用户存档。
    [void][Reflection.Assembly]::LoadFrom("$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll")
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
    $taskHumanSource = Join-Path $HumanModRoot 'HumanMod/bin/Release/HumanMod.dll'
    if (Test-Path -LiteralPath $taskHumanSource) {
        Copy-Item -LiteralPath $taskHumanSource -Destination "$taskRuntime/HumanPeer.dll"
        $taskInputs = Get-Content -LiteralPath "$taskOut/verification-inputs.json" -Raw | ConvertFrom-Json
        $taskInputs | Add-Member -NotePropertyName human_product_sha256 -NotePropertyValue (Get-FileHash -LiteralPath $taskHumanSource).Hash
        $taskInputs | Add-Member -NotePropertyName human_source_commit -NotePropertyValue (git -C $HumanModRoot rev-parse HEAD)
        $taskInputs | Add-Member -NotePropertyName live_author_read_only -NotePropertyValue ([bool]$LiveAuthorReadOnly)
        $taskInputs | ConvertTo-Json | Set-Content -LiteralPath "$taskOut/verification-inputs.json" -Encoding utf8
        Copy-Item -LiteralPath 'D:/Documents/ChatGPT/Yxmod/参考/testdify/lib/BepInEx/BepInEx.dll' -Destination $taskRuntime
    }
    foreach ($taskDependency in Get-ChildItem "$taskRoot/YxModDll/bin/Release" -Filter '*.dll') {
        if ($taskDependency.Name -like 'YxMod*') { continue }
        Copy-Item -LiteralPath $taskDependency.FullName -Destination $taskRuntime
    }
    Set-Content -LiteralPath "$taskOut/UpdaterStub.cs" -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
    & $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskOut/UpdaterStub.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Updater stub compilation failed' }
    $taskRefs = Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:' + $_.FullName }
    foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path "$taskRuntime/Human_Data/Managed" $taskName) }
    $taskProbeSource = "$taskRoot/tests/PetRuntimeProbe.cs"
    $taskRefs += '/r:' + (Join-Path $taskRuntime '0Harmony.dll')
    $taskAssetHash = (Get-FileHash -LiteralPath "$taskRoot/YxModAssets/bin/Release/YxModAssets-x64.dll" -Algorithm SHA256).Hash.ToLowerInvariant()
    $taskAssetDir = Join-Path $taskRuntime ".yxmod-x64/assets/$taskAssetHash"
    New-Item -ItemType Directory -Path $taskAssetDir -Force | Out-Null
    Copy-Item -LiteralPath "$taskRoot/YxModAssets/bin/Release/YxModAssets-x64.dll" -Destination $taskAssetDir
    Set-Content -LiteralPath "$taskRuntime/skip_update.flag" -Value ''
    if ($Protected) {
        $taskCecil = "$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll"
        & $taskCompiler /nologo "/r:$taskCecil" "/out:$taskOut/ProbeSymbols.exe" "$taskRoot/tools/pets/ProbeSymbols.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Pet symbol mapper compilation failed' }
        & "$taskOut/ProbeSymbols.exe" "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll" "$taskRuntime/Product.dll" "$taskRuntime/pet-symbols.tsv" $taskCecil
        if ($LASTEXITCODE -ne 0) { throw 'Pet symbol mapping failed' }
    }
    & $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskOut/PetRuntimeProbe.dll" @taskRefs $taskProbeSource "$taskRoot/tests/PetCrossModChecks.cs" "$taskRoot/tests/PetCloudServer.cs" "$taskRoot/tests/PetManifestInputChecks.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Pet probe compilation failed' }
    Copy-Item -LiteralPath "$taskOut/PetRuntimeProbe.dll" -Destination "$taskRuntime/YxModDll-x64.dll"
    if ($LiveAuthorReadOnly) { Set-Content -LiteralPath "$taskRuntime/live-author-readonly.flag" -Value '' }
    # 隔离的隐藏窗口运行原版网络管线、脚边渲染、养成与宠物 IMGUI。
    $taskProcess = Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList @('-force-d3d11','-popupwindow','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',"$taskOut/engine.txt") -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit(55000)) { $taskProcess.Kill(); $taskProcess.WaitForExit(); throw 'Pet probe timed out' }
    Get-Content -LiteralPath "$taskOut/results.txt"
    if ((Get-Content -LiteralPath "$taskOut/results.txt" -Tail 1) -notmatch '^DONE ') { throw 'Pet probe failed' }
    if (Select-String -LiteralPath "$taskOut/engine.txt" -Pattern '^Crash!!!' -Quiet) { throw 'Pet probe crashed during shutdown' }
    if (Select-String -LiteralPath "$taskOut/engine.txt" -Pattern '^[A-Za-z_][A-Za-z0-9_.]*Exception:' -Quiet) { throw 'Pet probe logged an unhandled Unity exception' }
} finally {
    if ($taskProcess -and -not $taskProcess.HasExited) { $taskProcess.Kill(); $taskProcess.WaitForExit() }
    foreach ($taskName in $taskPrefs.GetValueNames()) {
        if ($taskName -like 'Screenmanager*' -and -not $taskScreenPrefs.ContainsKey($taskName)) { $taskPrefs.DeleteValue($taskName) }
    }
    foreach ($taskName in $taskScreenPrefs.Keys) { $taskPrefs.SetValue($taskName, $taskScreenPrefs[$taskName][0], $taskScreenPrefs[$taskName][1]) }
    $taskPrefs.Dispose()
    # 先移除链接本身，再清理已核对的独立目录；不递归进入游戏目录的链接。
    $taskExpected = [IO.Path]::GetFullPath((Join-Path $taskOut 'runtime'))
    if ([IO.Path]::GetFullPath($taskRuntime) -ne $taskExpected) { throw 'Unexpected runtime cleanup target' }
    if (Test-Path -LiteralPath $taskRuntime) {
        foreach ($taskLink in Get-ChildItem -LiteralPath $taskRuntime -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
            if ($taskLink.PSIsContainer) { [IO.Directory]::Delete($taskLink.FullName) }
            else { [IO.File]::Delete($taskLink.FullName) }
        }
        Remove-Item -LiteralPath $taskRuntime -Recurse -Force
    }
    foreach ($taskTemporary in @('UpdaterStub.cs','PetRuntimeProbe.dll','ProbeSymbols.exe')) {
        $taskPath = Join-Path $taskOut $taskTemporary
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
