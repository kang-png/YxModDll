$ErrorActionPreference='Stop'
$taskRoot=(Resolve-Path "$PSScriptRoot/../..").Path
$taskOut=Join-Path $taskRoot 'artifacts/collision-visual'
$taskRuntime=Join-Path $taskOut 'runtime'
$taskGame='E:\SteamLibrary\steamapps\common\Human Fall Flat'
New-Item -ItemType Directory -Force "$taskRuntime/Human_Data/Managed" | Out-Null
foreach($taskName in @('Human.exe','UnityPlayer.dll','HumanMono.dll')) { Copy-Item -LiteralPath "$taskGame/$taskName" -Destination $taskRuntime }
foreach($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data") {
    $taskTarget=Join-Path "$taskRuntime/Human_Data" $taskItem.Name
    if($taskItem.Name -eq 'Managed') { continue }
    if(Test-Path -LiteralPath $taskTarget){continue}
    if($taskItem.Name -eq 'boot.config') { Copy-Item -LiteralPath $taskItem.FullName -Destination $taskTarget }
    elseif($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
}
Copy-Item "$taskGame/Human_Data/Managed/*" "$taskRuntime/Human_Data/Managed" -Force
# Patch only this private copy: never initialize Steam, join a lobby, or run startup gameplay.
[void][Reflection.Assembly]::LoadFrom("$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll")
$taskResolver=[Mono.Cecil.DefaultAssemblyResolver]::new();$taskResolver.AddSearchDirectory("$taskGame/Human_Data/Managed")
$taskParameters=[Mono.Cecil.ReaderParameters]::new();$taskParameters.AssemblyResolver=$taskResolver
$taskAssembly=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskGame/Human_Data/Managed/Assembly-CSharp.dll",$taskParameters)
$taskDisabled=@{ 'SteamManager'=@('Awake','OnEnable','Update','OnDestroy'); 'Multiplayer.App'=@('Initialize','BeginStartup'); 'Multiplayer.NetGame'=@('Awake'); 'StartupExperienceController'=@('Start') }
foreach($taskType in $taskAssembly.MainModule.Types) {
    if(-not $taskDisabled.ContainsKey($taskType.FullName)){continue}
    foreach($taskMethod in $taskType.Methods) {
        if($taskMethod.Name -notin $taskDisabled[$taskType.FullName]){continue}
        $taskMethod.Body.Instructions.Clear();$taskMethod.Body.ExceptionHandlers.Clear();$taskMethod.Body.Variables.Clear()
        $taskIL=$taskMethod.Body.GetILProcessor()
        if($taskMethod.ReturnType.FullName -ne 'System.Void') { $taskIL.Append($taskIL.Create([Mono.Cecil.Cil.OpCodes]::Ldnull)) }
        $taskIL.Append($taskIL.Create([Mono.Cecil.Cil.OpCodes]::Ret))
    }
}
$taskAssembly.Write("$taskRuntime/Human_Data/Managed/Assembly-CSharp.dll");$taskAssembly.Dispose()
Set-Content "$taskRuntime/doorstop_config.ini" "[General]`nenabled=true`ntarget_assembly=CollisionVisualProbe.dll`nredirect_output_log=false" -Encoding ascii
$taskVsWhere="${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler=& $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
# The installed loader uses this fixed assembly filename. Its updater is a private no-op stub.
Copy-Item -LiteralPath "$taskGame/YXWIN64.dll" -Destination "$taskRuntime/YXWIN64.dll"
Set-Content "$taskOut/UpdaterStub.cs" 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
& $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskOut/UpdaterStub.cs"
if($LASTEXITCODE -ne 0){throw 'Private updater stub compilation failed'}
$taskRefs=Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:'+ $_.FullName }
foreach($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs+='/r:'+(Join-Path "$taskRuntime/Human_Data/Managed" $taskName) }
& $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskRuntime/YxModDll-x64.dll" @taskRefs "$taskRoot/tests/CollisionVisualProbe.cs"
if($LASTEXITCODE -ne 0){throw 'Visual probe compilation failed'}
$taskProcess=Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList @('-batchmode','-force-d3d11','-logFile',"$taskOut/engine.txt") -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
Write-Output "Isolated process PID=$($taskProcess.Id); outputs=$taskOut"
if(-not $taskProcess.WaitForExit(60000)) { Write-Output 'Still running; check visual.txt and allow up to 90 seconds before stopping only this isolated PID.' }
elseif(-not (Test-Path "$taskOut/visual.txt") -or (Get-Content "$taskOut/visual.txt" -Tail 1) -ne 'DONE') { throw 'Visual probe failed; inspect visual.txt' }