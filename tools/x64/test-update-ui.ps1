$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$taskOut\YxMod-x64-Setup.exe" "/out:$taskOut\X64UpdateUiTests.exe" "$taskRoot\tests\X64UpdateUiTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Update UI test compilation failed' }
& "$taskOut\X64UpdateUiTests.exe" $taskOut
if ($LASTEXITCODE -ne 0) { throw 'Update UI checks failed' }
