param([switch]$Benchmark)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot $(if ($Benchmark) { 'artifacts/workshop-preview-benchmark' } else { 'artifacts/workshop-preview' })
$taskRuntime = Join-Path $taskOut 'runtime'
$taskGame = 'E:\SteamLibrary\steamapps\common\Human Fall Flat'
$taskWorkshop = Join-Path (Split-Path (Split-Path $taskGame)) 'workshop/content/477160'
$taskThumbnail = Get-ChildItem -Path "$taskWorkshop/*/thumbnail.png" -File | Sort-Object Length -Descending | Select-Object -First 1
if (-not $taskThumbnail) { throw 'An installed workshop thumbnail is required' }
if (Test-Path -LiteralPath $taskRuntime) { throw 'An isolated preview runtime already exists' }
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
    # Disable game/Steam startup only in the isolated copy.
    [void][Reflection.Assembly]::LoadFrom("$taskRoot/packages/Mono.Cecil.0.11.4/lib/net40/Mono.Cecil.dll")
    $taskResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $taskResolver.AddSearchDirectory("$taskGame/Human_Data/Managed")
    $taskParameters = [Mono.Cecil.ReaderParameters]::new()
    $taskParameters.AssemblyResolver = $taskResolver
    $taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskGame/Human_Data/Managed/Assembly-CSharp.dll", $taskParameters)
    $taskDisabled = @{ 'SteamManager'=@('Awake','OnEnable','Update','OnDestroy'); 'Multiplayer.App'=@('Initialize','BeginStartup'); 'Multiplayer.NetGame'=@('Awake'); 'StartupExperienceController'=@('Start') }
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
    # Give the real unprotected build a separate identity from the Doorstop test entry point.
    $taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll")
    $taskAssembly.Name.Name = 'WorkshopPreviewTarget'
    $taskAssembly.Write("$taskRuntime/WorkshopPreviewTarget.dll"); $taskAssembly.Dispose()
    if ($Benchmark) {
        foreach ($taskLimit in @(16,8)) {
            $taskAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll")
            $taskAssembly.Name.Name = "WorkshopPreviewTarget$taskLimit"
            $taskPreviewType = $taskAssembly.MainModule.Types | Where-Object FullName -eq 'YxModDll.Mod.UI_WorkShop'
            $taskEviction = $taskPreviewType.Methods | Where-Object Name -eq 'TryEvictPreview'
            $taskLimitInstruction = $taskEviction.Body.Instructions | Where-Object { $_.OpCode.Code -eq 'Ldc_I4' -and $_.Operand -eq 128 }
            if (@($taskLimitInstruction).Count -ne 1) { throw 'Expected exactly one preview capacity constant' }
            $taskLimitInstruction.Operand = [int]$taskLimit
            $taskAssembly.Write("$taskRuntime/WorkshopPreviewTarget$taskLimit.dll"); $taskAssembly.Dispose()
        }
        $taskMapFolders = foreach ($taskImage in Get-ChildItem -Path "$taskWorkshop/*/thumbnail.png" -File) {
            if ($taskImage.Directory.Name -notmatch '^\d+$') { continue }
            $taskMetaPath = Join-Path $taskImage.DirectoryName 'metadata.json'
            if (-not (Test-Path -LiteralPath $taskMetaPath)) { continue }
            $taskMeta = Get-Content -LiteralPath $taskMetaPath -Raw | ConvertFrom-Json
            if ($taskMeta.type -in @('Level','Levels','Lobbies')) { $taskImage.DirectoryName }
        }
        Set-Content -LiteralPath "$taskRuntime/benchmark-folders.txt" -Value $taskMapFolders -Encoding utf8
        Set-Content -LiteralPath "$taskRuntime/benchmark.flag" -Value 'benchmark' -Encoding ascii
    }
    Set-Content -LiteralPath "$taskRuntime/ColorProbe.cs" -Encoding utf8 -Value @'
using System;
using System.Reflection;
using UnityEngine;
public static class ColorProbe {
    public static void Run(string assemblyPath) {
        Type type = Assembly.LoadFrom(assemblyPath).GetType("YxModDll.Mod.Emoji.UrlImage", true);
        MethodInfo resize = type.GetMethod("ResizeToMaxSize", BindingFlags.Static | BindingFlags.NonPublic);
        Console.WriteLine("COLOR active=" + QualitySettings.activeColorSpace);
        foreach (bool incoming in new[] { false, true }) {
            Texture2D source = new Texture2D(1024, 576, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[1024 * 576];
            for (int y = 0; y < 576; y++) for (int x = 0; x < 1024; x++) {
                byte value = x < 341 ? (byte)64 : x < 682 ? (byte)128 : (byte)192;
                pixels[y * 1024 + x] = new Color32(value, value, value, 255);
            }
            source.SetPixels32(pixels); source.Apply();
            bool previous = GL.sRGBWrite;
            GL.sRGBWrite = incoming;
            Texture2D result = (Texture2D)resize.Invoke(null, new object[] { source, 512 });
            Color32[] actual = result.GetPixels32();
            byte a = actual[144 * 512 + 85].r, b = actual[144 * 512 + 256].r, c = actual[144 * 512 + 426].r;
            Console.WriteLine("COLOR incoming=" + incoming + "; RT-resize samples=" + a + "," + b + "," + c + "; restored=" + (GL.sRGBWrite == incoming));
            if (Math.Abs(a - 64) > 1 || Math.Abs(b - 128) > 1 || Math.Abs(c - 192) > 1)
                throw new Exception("Thumbnail resizing changed sRGB pixel values");
            if (GL.sRGBWrite != incoming) throw new Exception("Thumbnail resizing leaked sRGB write state");
            GL.sRGBWrite = previous;
            UnityEngine.Object.Destroy(result); UnityEngine.Object.Destroy(source);
        }
    }
}
'@
    foreach ($taskName in @('0Harmony','Mono.Cecil','Mono.Cecil.Mdb','Mono.Cecil.Pdb','Mono.Cecil.Rocks','MonoMod.RuntimeDetour','MonoMod.Utils')) {
        Copy-Item -LiteralPath "$taskRoot/YxModDll/bin/Release/$taskName.dll" -Destination $taskRuntime
    }
    Set-Content -LiteralPath "$taskRuntime/UpdaterStub.cs" -Value 'class UpdaterStub { static int Main() { return 0; } }' -Encoding utf8
    & $taskCompiler /nologo /target:winexe "/out:$taskRuntime/YxMod-x64.exe" "$taskRuntime/UpdaterStub.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Updater stub compilation failed' }
    Set-Content -LiteralPath "$taskRuntime/PreviewProbe.cs" -Encoding utf8 -Value @'
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace Doorstop {
    public static class Entrypoint {
        public static void Start() {
            bool started = false;
            SceneManager.sceneLoaded += (a,b) => {
                if (started) return;
                started = true;
                new GameObject("WorkshopPreviewProbe").AddComponent<WorkshopPreviewProbe>();
            };
        }
    }
}
public sealed class WorkshopPreviewProbe : MonoBehaviour {
    System.Collections.IEnumerator Start() {
        string runtime = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
        if (File.Exists(Path.Combine(runtime,"benchmark.flag"))) {
            foreach (MonoBehaviour other in FindObjectsOfType<MonoBehaviour>()) if (other != this) other.enabled = false;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            yield return WorkshopPreviewBenchmark.Run(runtime);
            Application.Quit();
            yield break;
        }
        string log = Path.GetFullPath(Path.Combine(runtime, "..", "results.txt"));
        using (var output = new StringWriter()) {
            TextWriter previous = Console.Out;
            Console.SetOut(output);
            try {
                ColorProbe.Run(Path.Combine(runtime,"WorkshopPreviewTarget.dll"));
                int result = WorkshopPreviewTests.Main(new[] { Path.Combine(runtime,"WorkshopPreviewTarget.dll"), Path.Combine(runtime,"Human_Data","Managed"), "--lifecycle", File.ReadAllText(Path.Combine(runtime,"fixture.txt")) });
                Console.WriteLine(result == 0 ? "DONE Unity=" + Application.unityVersion : "FAIL preview regression");
            } catch (Exception error) { Console.WriteLine("FAIL " + error); }
            finally { Console.SetOut(previous); File.WriteAllText(log, output.ToString()); }
        }
        Application.Quit();
    }
}
'@
    Set-Content -LiteralPath "$taskRuntime/fixture.txt" -Value $taskThumbnail.DirectoryName -NoNewline -Encoding utf8
    $taskRefs = Get-ChildItem "$taskRuntime/Human_Data/Managed/UnityEngine*.dll" | ForEach-Object { '/r:' + $_.FullName }
    & $taskCompiler /nologo /optimize+ /target:library /codepage:65001 "/out:$taskRuntime/YxModDll-x64.dll" @taskRefs "$taskRuntime/PreviewProbe.cs" "$taskRuntime/ColorProbe.cs" "$taskRoot/tests/WorkshopPreviewTests.cs" "$taskRoot/tests/WorkshopPreviewBenchmark.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Preview probe compilation failed' }
    if (Test-Path -LiteralPath "$taskOut/results.txt") { Remove-Item -LiteralPath "$taskOut/results.txt" }
    if ($Benchmark -and (Test-Path -LiteralPath "$taskOut/benchmark.jsonl")) { Remove-Item -LiteralPath "$taskOut/benchmark.jsonl" }
    if ($Benchmark -and (Test-Path -LiteralPath "$taskOut/progress.txt")) { Remove-Item -LiteralPath "$taskOut/progress.txt" }
    $taskProcess = Start-Process -FilePath "$taskRuntime/Human.exe" -ArgumentList @('-batchmode','-force-d3d11','-logFile',"$taskOut/engine.txt") -WorkingDirectory $taskRuntime -WindowStyle Hidden -PassThru
    $taskTimeout = if ($Benchmark) { 240000 } else { 55000 }
    if (-not $taskProcess.WaitForExit($taskTimeout)) { $taskProcess.Kill(); $taskProcess.WaitForExit(); throw 'Isolated preview probe timed out' }
    Get-Content -LiteralPath "$taskOut/results.txt"
    if ((Get-Content -LiteralPath "$taskOut/results.txt" -Tail 1) -notmatch '^DONE ') { throw 'Preview regression failed' }
} finally {
    if ($taskProcess -and -not $taskProcess.HasExited) { $taskProcess.Kill(); $taskProcess.WaitForExit() }
    $taskExpected = [IO.Path]::GetFullPath((Join-Path $taskOut 'runtime'))
    if ([IO.Path]::GetFullPath($taskRuntime) -ne $taskExpected) { throw 'Unexpected runtime cleanup target' }
    if (Test-Path -LiteralPath $taskRuntime) {
        foreach ($taskLink in Get-ChildItem -LiteralPath $taskRuntime -Recurse -Force | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
            if ($taskLink.PSIsContainer) { [IO.Directory]::Delete($taskLink.FullName) } else { [IO.File]::Delete($taskLink.FullName) }
        }
        Remove-Item -LiteralPath $taskRuntime -Recurse -Force
    }
}
