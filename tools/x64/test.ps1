$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Web.Extensions.dll "/r:$taskOut\YxMod-x64-Setup.exe" "/out:$taskOut\X64BootstrapTests.exe" "$taskRoot\tests\X64BootstrapTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Bootstrap test compilation failed' }
& "$taskOut\X64BootstrapTests.exe" $taskRoot
if ($LASTEXITCODE -ne 0) { throw 'Bootstrap checks failed' }
python "$PSScriptRoot/test-components.py"
if ($LASTEXITCODE -ne 0) { throw 'Companion component version checks failed' }
