param([switch]$SkipUploads, [switch]$ReuseRuntime, [switch]$RebuildOnly, [switch]$GuiOnly, [switch]$FunBoxOnly, [string]$ProductDll,
    [ValidateSet('default','mt','jobs')][string]$RenderMode = 'jobs', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/emoji-media'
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
if ((Test-Path -LiteralPath $taskRuntime) -and -not $ReuseRuntime) { throw 'Test runtime already exists' }
New-Item -ItemType Directory -Path "$taskRuntime/Human_Data/Managed" -Force | Out-Null
try {
    if (-not $RebuildOnly -and -not $GuiOnly -and -not $FunBoxOnly) {
        py -B "$taskRoot/tests/create_emoji_media_fixtures.py" "$taskRuntime/fixtures"
        if ($LASTEXITCODE -ne 0) { throw 'Media fixture generation failed' }
    }
    if ($RebuildOnly) { New-Item -ItemType File -Path "$taskOut/rebuild-only.flag" -Force | Out-Null }
    if ($GuiOnly) { New-Item -ItemType File -Path "$taskOut/gui-only.flag" -Force | Out-Null }
    if ($FunBoxOnly) { New-Item -ItemType File -Path "$taskOut/funbox-only.flag" -Force | Out-Null }
    if ($SkipUploads) { New-Item -ItemType File -Path "$taskOut/skip-uploads.flag" -Force | Out-Null }
    foreach ($taskName in @('Human.exe','UnityPlayer.dll','HumanMono.dll','YXWIN64.dll')) { Copy-Item -LiteralPath "$taskGame/$taskName" -Destination $taskRuntime }
    foreach ($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data") {
        if ($taskItem.Name -eq 'globalgamemanagers') { continue }
        if ($taskItem.Name -eq 'Managed') { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data" $taskItem.Name
        if ($ReuseRuntime -and (Test-Path -LiteralPath $taskTarget)) { continue }
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
    python "$taskRoot/tools/x64/prepare-hidden-player.py" "$taskGame/Human_Data/globalgamemanagers" "$taskRuntime/Human_Data/globalgamemanagers"
    if ($LASTEXITCODE -ne 0) { throw 'Hidden test Player preparation failed' }
    foreach ($taskItem in Get-ChildItem -LiteralPath "$taskGame/Human_Data/Managed") {
        if ($taskItem.Name -eq 'Assembly-CSharp.dll') { continue }
        $taskTarget = Join-Path "$taskRuntime/Human_Data/Managed" $taskItem.Name
        if ($ReuseRuntime -and (Test-Path -LiteralPath $taskTarget)) { continue }
        if ($taskItem.PSIsContainer) { New-Item -ItemType Junction -Path $taskTarget -Target $taskItem.FullName | Out-Null }
        else { New-Item -ItemType SymbolicLink -Path $taskTarget -Target $taskItem.FullName | Out-Null }
    }
    [void][Reflection.Assembly]::LoadFrom("$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll")
    $taskResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $taskResolver.AddSearchDirectory("$taskGame/Human_Data/Managed")
    $taskParameters = [Mono.Cecil.ReaderParameters]::new(); $taskParameters.AssemblyResolver = $taskResolver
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
    $taskAssembly.Write("$taskRuntime/Human_Data/Managed/Assembly-CSharp.dll"); $taskAssembly.Dispose()
    if (-not $ProductDll) { $ProductDll = "$taskRoot/YxModDll/bin/Release/YxModDll-x64.dll" }
    Copy-Item -LiteralPath $ProductDll -Destination "$taskRuntime/Product.dll"
    $taskAssetSource = Join-Path $taskRoot 'YxModAssets/bin/Release/YxModAssets-x64.dll'
    $taskAssetHash = (Get-FileHash -LiteralPath $taskAssetSource -Algorithm SHA256).Hash.ToLowerInvariant()
    $taskAssetFolder = Join-Path $taskRuntime ".yxmod-x64/assets/$taskAssetHash"
    New-Item -ItemType Directory -Path $taskAssetFolder -Force | Out-Null
    Copy-Item -LiteralPath $taskAssetSource -Destination "$taskAssetFolder/YxModAssets-x64.dll"
    foreach ($taskDependency in Get-ChildItem "$taskRoot/YxModDll/bin/Release" -Filter '*.dll') {
        if ($taskDependency.Name -like 'YxMod*') { continue }
        if ($FunBoxOnly -and $taskDependency.Name -eq 'System.Numerics.dll') { continue }
        Copy-Item -LiteralPath $taskDependency.FullName -Destination $taskRuntime
    }
    Set-Content -LiteralPath "$taskOut/UpdaterStub.cs" -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding ascii
    & $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskOut/UpdaterStub.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Updater stub compilation failed' }
    $taskRefs = @('/r:' + (Join-Path $taskRoot 'packages/HarmonyX.2.9.0/lib/net45/0Harmony.dll'))
    $taskRefs += Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:' + $_.FullName }
    foreach ($taskName in @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','HumanAPI.dll')) { $taskRefs += '/r:' + (Join-Path "$taskRuntime/Human_Data/Managed" $taskName) }
    & $taskCompiler /nologo /target:library /codepage:65001 "/out:$taskOut/EmojiMediaProbe.dll" @taskRefs "$taskRoot/tests/EmojiMediaProbe.cs" "$taskRoot/tests/EmojiTextScaleChecks.cs" "$taskRoot/tests/EmojiGuiScaleChecks.cs" "$taskRoot/tests/EmojiRebuildChecks.cs" "$taskRoot/tests/EmojiImageColorChecks.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Media probe compilation failed' }
    Copy-Item -LiteralPath "$taskOut/EmojiMediaProbe.dll" -Destination "$taskRuntime/YxModDll-x64.dll"
    $taskArguments = @('-popupwindow','-screen-fullscreen','0','-screen-width','800','-screen-height','640','-logFile',"$taskOut/engine.txt")
    if ($RebuildOnly) {
        $taskArguments += '-batchmode'
        if ($RenderMode -ne 'default') { $taskArguments += "-force-gfx-$RenderMode" }
    }
    $taskProcess = Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList $taskArguments -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    if (-not $taskProcess.WaitForExit(240000)) { Stop-Process -Id $taskProcess.Id; $taskProcess.WaitForExit(); throw 'Media probe timed out' }
    Get-Content -LiteralPath "$taskOut/results.txt"
    if ((Get-Content -LiteralPath "$taskOut/results.txt" -Tail 1) -notmatch '^DONE ') { throw 'Media probe failed' }
    if ($taskProcess.ExitCode -ne 0) { throw "Media probe exited abnormally: $($taskProcess.ExitCode)" }
} finally {
    foreach ($taskName in $taskPrefs.GetValueNames()) {
        if ($taskName -like 'Screenmanager*' -and -not $taskScreenPrefs.ContainsKey($taskName)) { $taskPrefs.DeleteValue($taskName) }
    }
    foreach ($taskName in $taskScreenPrefs.Keys) { $taskPrefs.SetValue($taskName, $taskScreenPrefs[$taskName][0], $taskScreenPrefs[$taskName][1]) }
    $taskPrefs.Dispose()
    $taskExpected = [IO.Path]::GetFullPath((Join-Path $taskOut 'runtime'))
    if ([IO.Path]::GetFullPath($taskRuntime) -ne $taskExpected) { throw 'Unexpected runtime cleanup target' }
    if (-not $ReuseRuntime -and (Test-Path -LiteralPath $taskRuntime)) {
        foreach ($taskLink in Get-ChildItem -LiteralPath $taskRuntime -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
            if ($taskLink.PSIsContainer) { [IO.Directory]::Delete($taskLink.FullName) }
            else { [IO.File]::Delete($taskLink.FullName) }
        }
        Remove-Item -LiteralPath $taskRuntime -Recurse -Force
    }
    if (-not $ReuseRuntime) {
        if (Test-Path -LiteralPath "$taskOut/UpdaterStub.cs") { Remove-Item -LiteralPath "$taskOut/UpdaterStub.cs" }
        if (Test-Path -LiteralPath "$taskOut/EmojiMediaProbe.dll") { Remove-Item -LiteralPath "$taskOut/EmojiMediaProbe.dll" }
        if (Test-Path -LiteralPath "$taskOut/skip-uploads.flag") { Remove-Item -LiteralPath "$taskOut/skip-uploads.flag" }
    }
    if (Test-Path -LiteralPath "$taskOut/rebuild-only.flag") { Remove-Item -LiteralPath "$taskOut/rebuild-only.flag" }
    if (Test-Path -LiteralPath "$taskOut/gui-only.flag") { Remove-Item -LiteralPath "$taskOut/gui-only.flag" }
    if (Test-Path -LiteralPath "$taskOut/funbox-only.flag") { Remove-Item -LiteralPath "$taskOut/funbox-only.flag" }
}
