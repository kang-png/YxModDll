param([string]$OutDir = "$PSScriptRoot/../../artifacts/x64/native")
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force -Path $taskOut | Out-Null
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskVs = & $taskVsWhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $taskVs) { throw 'MSVC x86/x64 build tools are required.' }
$taskVcVars = Join-Path $taskVs 'VC\Auxiliary\Build\vcvarsall.bat'
. "$PSScriptRoot/compiler-env.ps1"
$taskFlags = @('/nologo','/LD','/O1','/GS-','/Gs9999999','/utf-8','/std:c11','/DUNICODE','/D_UNICODE')
Push-Location $taskOut
try {
    Set-YxCompilerEnvironment $taskVcVars 'x86'
    & cl.exe @taskFlags "$taskRoot/native/guard.c" "$taskRoot/native/startup_gate.c" /link /Brepro /NODEFAULTLIB /ENTRY:DllEntry "/DEF:$taskRoot/native/guard.def" /OUT:winhttp.dll kernel32.lib user32.lib
    if ($LASTEXITCODE -ne 0) { throw 'x86 guard compilation failed' }
    Set-YxCompilerEnvironment $taskVcVars 'x64'
    $taskComponents = python -B -c "import sys; from pathlib import Path; sys.path.insert(0, sys.argv[1]); from component_version import component_version; print(component_version(Path(sys.argv[2])))" "$taskRoot/tools/x64" $taskRoot
    if ($LASTEXITCODE -ne 0 -or $taskComponents -notmatch '^[0-9a-f]{64}$') { throw 'Native component identity failed' }
    $taskHeader = Join-Path $taskOut 'NativeBuildInfo.g.h'
    Set-Content -LiteralPath $taskHeader -Value ('#define YX_NATIVE_COMPONENTS "' + $taskComponents + '"') -Encoding utf8
    & rc.exe /nologo /I "$taskRoot/native" /fo native_update.res "$taskRoot/native/native_update.rc"
    if ($LASTEXITCODE -ne 0) { throw 'Native updater resources failed' }
    $taskSource = Join-Path $taskRoot 'native/doorstop/src'
    $taskFiles = @()
    foreach ($taskFolder in @('', 'windows', 'config', 'util', 'runtimes')) {
        $taskFiles += Get-ChildItem -LiteralPath (Join-Path $taskSource $taskFolder) -Filter '*.c' -File | Sort-Object Name | ForEach-Object FullName
    }
    & cl.exe @taskFlags "/FI$taskHeader" @taskFiles "$taskRoot/native/proxy.c" "$taskRoot/native/startup_gate.c" "$taskRoot/native/engine_jobs.c" "$taskRoot/native/native_update.c" native_update.res /link /Brepro /NODEFAULTLIB /ENTRY:DllEntry "/DEF:$taskRoot/native/doorstop.def" /OUT:YXWIN64.dll kernel32.lib user32.lib shell32.lib advapi32.lib bcrypt.lib comctl32.lib gdi32.lib shlwapi.lib
    if ($LASTEXITCODE -ne 0) { throw 'x64 Doorstop compilation failed' }
} finally { Pop-Location }
