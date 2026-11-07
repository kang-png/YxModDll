param([Parameter(Mandatory = $true)][string]$Runtime)
$ErrorActionPreference = 'Stop'
$taskRepo = (Resolve-Path "$PSScriptRoot/../..").Path
$taskGame = 'E:\SteamLibrary\steamapps\common\Human Fall Flat'
$taskCompiler = 'D:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\Roslyn\csc.exe'
[void][Reflection.Assembly]::LoadFrom("$taskRepo/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll")
$taskResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$taskResolver.AddSearchDirectory("$Runtime/Human_Data/Managed")
$taskParameters = [Mono.Cecil.ReaderParameters]::new()
$taskParameters.AssemblyResolver = $taskResolver
$taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskGame/Human_Data/Managed/Assembly-CSharp.dll", $taskParameters)
$taskDisabled = @{ 'SteamManager'=@('Awake','OnEnable','Update','OnDestroy'); 'Multiplayer.App'=@('Initialize','BeginStartup'); 'Multiplayer.NetGame'=@('Awake'); 'Multiplayer.NetGamePre'=@('FixedUpdate','Update','LateUpdate'); 'Multiplayer.NetGamePost'=@('FixedUpdate','Update','LateUpdate'); 'StartupExperienceController'=@('Start') }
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
$taskAssembly.Write("$Runtime/Human_Data/Managed/Assembly-CSharp.dll")
$taskAssembly.Dispose()
$taskStub = Join-Path (Split-Path $Runtime) 'UpdaterStub.cs'
Set-Content -LiteralPath $taskStub -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
& $taskCompiler /nologo /optimize+ /target:winexe "/out:$Runtime/YxMod-x64.exe" $taskStub
if ($LASTEXITCODE -ne 0) { throw 'Stub build failed' }
$taskRefs = Get-ChildItem "$Runtime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:' + $_.FullName }
foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path "$Runtime/Human_Data/Managed" $taskName) }
& $taskCompiler /nologo /optimize+ /target:library /codepage:65001 "/out:$Runtime/ChatUiProbe.dll" @taskRefs "$PSScriptRoot/ChatUiProbe.cs" "$PSScriptRoot/ChatPerfProbe.cs" "$taskRepo/YxModDll/Mod/Pets/PetJson.cs"
if ($LASTEXITCODE -ne 0) { throw 'UI probe build failed' }
Copy-Item -LiteralPath "$Runtime/ChatUiProbe.dll" -Destination "$Runtime/YxModDll-x64.dll" -Force
