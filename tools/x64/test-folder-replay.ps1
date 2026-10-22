param([string[]]$LegacyRecordings = @())
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
New-Item -ItemType Directory -Path $taskOut -Force | Out-Null
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Visual Studio C# compiler is required.' }
$taskInputSource = Get-Content -LiteralPath "$taskRoot/YxModDll/Mod/Features/FeatureManager.cs" -Raw
$taskInputMethod = [regex]::Match($taskInputSource, '(?s)        public static bool PreFixedUpdateReplace\(.*?\r?\n        \}')
if (-not $taskInputMethod.Success) { throw 'Actual replay input patch was not found.' }
$taskExtracted = Join-Path $taskOut 'FolderReplayInputPatch.g.cs'
try {
    Set-Content -LiteralPath $taskExtracted -Encoding utf8 -Value ("using Multiplayer; namespace YxModDll.Mod.Features { public partial class FeatureManager {`n" + $taskInputMethod.Value + "`n} }")
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut\FolderReplayTests.exe" "$taskRoot\tests\FolderReplayTests.cs" "$taskRoot\tests\FolderReplayInputTests.cs" "$taskRoot\tests\ReplayLibraryTests.cs" "$taskRoot\YxModDll\Mod\Features\FolderReplay.cs" "$taskRoot\YxModDll\Mod\Features\ReplayLibrary.cs" $taskExtracted
    if ($LASTEXITCODE -ne 0) { throw 'Folder replay test compilation failed' }
    & "$taskOut\FolderReplayTests.exe" @LegacyRecordings
    if ($LASTEXITCODE -ne 0) { throw 'Folder replay regression checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskExtracted) { Remove-Item -LiteralPath $taskExtracted }
}
