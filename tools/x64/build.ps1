param([string]$Version = '', [switch]$SkipManagedBuild)
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
Push-Location $taskRoot
try {
    if (-not $Version) { $Version = git rev-parse HEAD }
    if (-not $SkipManagedBuild) {
        $taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
        $taskMSBuild = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if (-not $taskMSBuild) { throw 'MSBuild is required.' }
        & $taskMSBuild 'YxModDll/YxModDll.csproj' /t:Build /p:Configuration=Release /p:DeployToGame=false /verbosity:minimal
        if ($LASTEXITCODE -ne 0) { throw 'Protected Release build failed' }
    }
    & "$PSScriptRoot/build-native.ps1"
    python "$PSScriptRoot/package.py" --version $Version
    if ($LASTEXITCODE -ne 0) { throw 'x64 packaging failed' }
} finally { Pop-Location }
