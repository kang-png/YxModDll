param([string]$OutDir = "$PSScriptRoot/../../artifacts/x64/native")
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force -Path $taskOut | Out-Null
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskVs = & $taskVsWhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $taskVs) { throw 'MSVC x86/x64 build tools are required.' }
$taskVcVars = Join-Path $taskVs 'VC\Auxiliary\Build\vcvarsall.bat'
function Set-CompilerEnvironment([string]$Architecture) {
    $taskEnvironment = & $env:ComSpec /d /s /c "`"`"$taskVcVars`" $Architecture >nul && set`""
    if ($LASTEXITCODE -ne 0) { throw "vcvarsall failed for $Architecture" }
    foreach ($taskLine in $taskEnvironment) {
        if ($taskLine -match '^([^=]+)=(.*)$') { [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process') }
    }
}
$taskFlags = @('/nologo','/LD','/O1','/GS-','/Gs9999999','/utf-8','/std:c11','/DUNICODE','/D_UNICODE')
Push-Location $taskOut
try {
    Set-CompilerEnvironment 'x86'
    & cl.exe @taskFlags "$taskRoot/native/guard.c" "$taskRoot/native/startup_gate.c" /link /NODEFAULTLIB /ENTRY:DllEntry "/DEF:$taskRoot/native/guard.def" /OUT:winhttp.dll kernel32.lib user32.lib
    if ($LASTEXITCODE -ne 0) { throw 'x86 guard compilation failed' }
    Set-CompilerEnvironment 'x64'
    $taskSource = Join-Path $taskRoot 'native/doorstop/src'
    $taskFiles = @()
    foreach ($taskFolder in @('', 'windows', 'config', 'util', 'runtimes')) {
        $taskFiles += Get-ChildItem -LiteralPath (Join-Path $taskSource $taskFolder) -Filter '*.c' -File | ForEach-Object FullName
    }
    & cl.exe @taskFlags @taskFiles "$taskRoot/native/proxy.c" "$taskRoot/native/startup_gate.c" /link /NODEFAULTLIB /ENTRY:DllEntry "/DEF:$taskRoot/native/doorstop.def" /OUT:YXWIN64.dll kernel32.lib user32.lib shell32.lib advapi32.lib
    if ($LASTEXITCODE -ne 0) { throw 'x64 Doorstop compilation failed' }
} finally { Pop-Location }
