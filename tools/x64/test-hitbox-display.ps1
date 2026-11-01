param([string]$WorkshopData = '', [switch]$Protected, [switch]$Gui)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot $(if ($Protected) { 'artifacts/hitbox-display-protected' } else { 'artifacts/hitbox-display' })
$taskRuntime = Join-Path $taskOut 'runtime'
$taskGame = 'E:\SteamLibrary\steamapps\common\Human Fall Flat'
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
    $taskProbeSource = "$taskRoot/tests/HitboxDisplayProbe.cs"
    if ($Protected) {
        & $taskCompiler /nologo "/r:$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll" "/out:$taskOut/HitboxProbeNames.exe" "$taskRoot/tools/x64/HitboxProbeNames.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Probe reflection-name mapper compilation failed' }
        $taskProbeSource = "$taskOut/HitboxDisplayProbe.protected.cs"
        & "$taskOut/HitboxProbeNames.exe" "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll" $taskProduct "$taskRoot/tests/HitboxDisplayProbe.cs" $taskProbeSource "$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll"
        if ($LASTEXITCODE -ne 0) { throw 'Probe reflection-name mapping failed' }
    }
    & $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskOut/HitboxDisplayProbe.dll" @taskRefs $taskProbeSource
    if ($LASTEXITCODE -ne 0) { throw 'Hitbox probe compilation failed' }
    Copy-Item -LiteralPath "$taskOut/HitboxDisplayProbe.dll" -Destination "$taskRuntime/YxModDll-x64.dll"
    if ($WorkshopData) { Set-Content -LiteralPath "$taskRuntime/WorkshopData.txt" -Value (Resolve-Path -LiteralPath $WorkshopData).Path -Encoding utf8NoBOM }
    $taskArguments = @('-force-d3d11','-logFile',"$taskOut/engine.txt")
    if ($Gui) { $taskArguments += @('-screen-fullscreen','0','-screen-width','820','-screen-height','660') }
    else { $taskArguments += '-batchmode' }
    $taskProcess = Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList $taskArguments -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit(55000)) { Stop-Process -Id $taskProcess.Id; throw 'Hitbox probe timed out' }
    Get-Content -LiteralPath "$taskOut/results.txt"
    if ((Get-Content -LiteralPath "$taskOut/results.txt" -Tail 1) -notmatch '^DONE ') { throw 'Hitbox probe failed' }
} finally {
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
    foreach ($taskTemporary in @('UpdaterStub.cs','HitboxDisplayProbe.dll','HitboxProbeNames.exe','HitboxDisplayProbe.protected.cs')) {
        $taskPath = Join-Path $taskOut $taskTemporary
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
