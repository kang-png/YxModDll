param([switch]$Protected)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot $(if ($Protected) { 'artifacts/map-points-release' } else { 'artifacts/map-points' })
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
        if ($taskItem.Name -eq 'Managed') { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data" $taskItem.Name
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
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
    $taskDisabled = @{ 'SteamManager' = @('Awake','OnEnable','Update','OnDestroy'); 'Multiplayer.App' = @('Initialize','BeginStartup'); 'Multiplayer.NetGame' = @('Awake'); 'StartupExperienceController' = @('Start') }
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
    foreach ($taskDependency in Get-ChildItem "$taskRoot/YxModDll/bin/Release" -Filter '*.dll') {
        if ($taskDependency.Name -like 'YxMod*') { continue }
        Copy-Item -LiteralPath $taskDependency.FullName -Destination $taskRuntime
    }
    Set-Content -LiteralPath "$taskOut/UpdaterStub.cs" -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
    & $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskOut/UpdaterStub.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Updater stub compilation failed' }
    $taskRefs = Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:' + $_.FullName }
    foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path "$taskRuntime/Human_Data/Managed" $taskName) }
    $taskProbeSource = "$taskRoot/tests/MapPointsProbe.cs"
    $taskRefs += '/r:' + (Join-Path $taskRuntime '0Harmony.dll')
    if ($Protected) {
        & $taskCompiler /nologo "/r:$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll" "/out:$taskOut/MapPointProbeNames.exe" "$taskRoot/tools/x64/MapPointProbeNames.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Probe reflection-name mapper compilation failed' }
        $taskProbeSource = "$taskOut/MapPointsProbe.protected.cs"
        & "$taskOut/MapPointProbeNames.exe" "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll" $taskProduct "$taskRoot/tests/MapPointsProbe.cs" $taskProbeSource "$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll"
        if ($LASTEXITCODE -ne 0) { throw 'Probe reflection-name mapping failed' }
    }
    & $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskOut/MapPointsProbe.dll" @taskRefs $taskProbeSource
    if ($LASTEXITCODE -ne 0) { throw 'Map-points probe compilation failed' }
    Copy-Item -LiteralPath "$taskOut/MapPointsProbe.dll" -Destination "$taskRuntime/YxModDll-x64.dll"
    # 使用隔离的隐藏窗口验证物理触发、重生与实际 F10 IMGUI。
    $taskProcess = Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList @('-force-d3d11','-popupwindow','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',"$taskOut/engine.txt") -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit(55000)) { $taskProcess.Kill(); $taskProcess.WaitForExit(); throw 'Map-points probe timed out' }
    Get-Content -LiteralPath "$taskOut/results.txt"
    if ((Get-Content -LiteralPath "$taskOut/results.txt" -Tail 1) -notmatch '^DONE ') { throw 'Map-points probe failed' }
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
    foreach ($taskTemporary in @('UpdaterStub.cs','MapPointsProbe.dll','MapPointsProbe.protected.cs','MapPointProbeNames.exe')) {
        $taskPath = Join-Path $taskOut $taskTemporary
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
