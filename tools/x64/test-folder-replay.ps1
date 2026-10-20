param([string[]]$LegacyRecordings = @())
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
New-Item -ItemType Directory -Path $taskOut -Force | Out-Null
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Visual Studio C# compiler is required.' }
& $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut\FolderReplayTests.exe" "$taskRoot\tests\FolderReplayTests.cs" "$taskRoot\YxModDll\Mod\Features\FolderReplay.cs"
if ($LASTEXITCODE -ne 0) { throw 'Folder replay test compilation failed' }
& "$taskOut\FolderReplayTests.exe" @LegacyRecordings
if ($LASTEXITCODE -ne 0) { throw 'Folder replay regression checks failed' }
