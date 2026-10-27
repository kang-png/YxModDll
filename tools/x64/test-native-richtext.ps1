$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/native-richtext-20261026'
$taskRuntime = Join-Path $taskOut 'runtime'
$taskGame = 'E:\SteamLibrary\steamapps\common\Human Fall Flat'
if (Test-Path -LiteralPath $taskRuntime) { throw 'An isolated rich-text runtime already exists' }
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
New-Item -ItemType Directory -Path "$taskRuntime/Human_Data/Managed" -Force | Out-Null
$taskProcess = $null
try {
    foreach ($taskName in @('Human.exe','UnityPlayer.dll','HumanMono.dll','YXWIN64.dll')) { Copy-Item -LiteralPath "$taskGame/$taskName" -Destination $taskRuntime }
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
    # Only the isolated Assembly-CSharp is changed. Disable game and Steam startup.
    [void][Reflection.Assembly]::LoadFrom("$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll")
    $taskResolver=[Mono.Cecil.DefaultAssemblyResolver]::new();$taskResolver.AddSearchDirectory("$taskGame/Human_Data/Managed")
    $taskParameters=[Mono.Cecil.ReaderParameters]::new();$taskParameters.AssemblyResolver=$taskResolver
    $taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskGame/Human_Data/Managed/Assembly-CSharp.dll",$taskParameters)
    $taskDisabled = @{ 'SteamManager'=@('Awake','OnEnable','Update','OnDestroy'); 'Multiplayer.App'=@('Initialize','BeginStartup'); 'Multiplayer.NetGame'=@('Awake'); 'StartupExperienceController'=@('Start') }
    foreach ($taskType in $taskAssembly.MainModule.Types) {
        if (-not $taskDisabled.ContainsKey($taskType.FullName)) { continue }
        foreach ($taskMethod in $taskType.Methods) {
            if ($taskMethod.Name -notin $taskDisabled[$taskType.FullName]) { continue }
            $taskMethod.Body.Instructions.Clear();$taskMethod.Body.ExceptionHandlers.Clear();$taskMethod.Body.Variables.Clear()
            $taskIL=$taskMethod.Body.GetILProcessor()
            if ($taskMethod.ReturnType.FullName -ne 'System.Void') { $taskIL.Append($taskIL.Create([Mono.Cecil.Cil.OpCodes]::Ldnull)) }
            $taskIL.Append($taskIL.Create([Mono.Cecil.Cil.OpCodes]::Ret))
        }
    }
    $taskAssembly.Write("$taskRuntime/Human_Data/Managed/Assembly-CSharp.dll");$taskAssembly.Dispose()
    Set-Content -LiteralPath "$taskOut/UpdaterStub.cs" -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
    & $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskOut/UpdaterStub.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Updater stub compilation failed' }
    $taskRefs=Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:'+ $_.FullName }
    $taskData=Join-Path $taskRoot 'YxModDll/Mod/Emoji/UnicodeAssets'
    & $taskCompiler /nologo /optimize+ /target:library /codepage:65001 "/out:$taskRuntime/YxModDll-x64.dll" @taskRefs "$taskRoot/tests/NativeRichTextProbe.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiUnicode.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiLayout.cs" "/resource:$taskData/sequences.tsv,YxModDll.EmojiAssets.sequences.tsv" "/resource:$taskData/properties.tsv,YxModDll.EmojiAssets.properties.tsv"
    if ($LASTEXITCODE -ne 0) { throw 'Native rich-text probe compilation failed' }
    $taskProcess=Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList @('-batchmode','-force-d3d11','-logFile',"$taskOut/engine.txt") -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit(55000)) { $taskProcess.Kill();$taskProcess.WaitForExit();throw 'Isolated native rich-text probe timed out' }
    Get-Content -LiteralPath "$taskOut/native-richtext.txt"
    if ((Get-Content -LiteralPath "$taskOut/native-richtext.txt" -Tail 1) -notmatch '^DONE ') { throw 'Native rich-text probe failed' }
} finally {
    if ($taskProcess -and -not $taskProcess.HasExited) { $taskProcess.Kill();$taskProcess.WaitForExit() }
    $taskExpected=[IO.Path]::GetFullPath((Join-Path $taskRoot 'artifacts/native-richtext-20261026/runtime'))
    if ([IO.Path]::GetFullPath($taskRuntime) -ne $taskExpected) { throw 'Unexpected runtime cleanup target' }
    if (Test-Path -LiteralPath $taskRuntime) {
        foreach ($taskLink in Get-ChildItem -LiteralPath $taskRuntime -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
            if ($taskLink.PSIsContainer) { [IO.Directory]::Delete($taskLink.FullName) } else { [IO.File]::Delete($taskLink.FullName) }
        }
        Remove-Item -LiteralPath $taskRuntime -Recurse -Force
    }
    if (Test-Path -LiteralPath "$taskOut/UpdaterStub.cs") { Remove-Item -LiteralPath "$taskOut/UpdaterStub.cs" }
}
