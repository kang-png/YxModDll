param([Parameter(Mandatory)][string]$RepositoryPath, [Parameter(Mandatory)][string]$Version, [switch]$StageOnly)
$ErrorActionPreference = 'Stop'
if ($Version -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid x64 release version' }
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskArtifacts = Join-Path $taskRoot 'artifacts/x64'
$taskRepository = (Resolve-Path -LiteralPath $RepositoryPath).Path
$taskManifest = Get-Content -LiteralPath "$taskArtifacts/YxModDll-x64.manifest" -Raw
if ($taskManifest -notmatch "(?m)^version=$Version`r?$") { throw 'Manifest/source version mismatch' }
$taskHash = (Get-FileHash "$taskArtifacts/YxModDll-x64.dll" -Algorithm SHA256).Hash.ToLowerInvariant()
$taskChannel = Join-Path $taskRepository 'x64'
$taskVersionDirectory = Join-Path $taskChannel "versions/$Version/$taskHash"
New-Item -ItemType Directory -Force -Path $taskVersionDirectory | Out-Null
foreach ($taskName in @('YxModDll-x64.dll','YxMod-x64-Setup.exe','YxModRelease-x64.zip')) {
    Copy-Item -LiteralPath (Join-Path $taskArtifacts $taskName) -Destination (Join-Path $taskChannel $taskName) -Force
}
Copy-Item -LiteralPath "$taskArtifacts/YxModDll-x64.dll" -Destination "$taskVersionDirectory/YxModDll-x64.dll" -Force
$taskInstallerHash = (Get-FileHash "$taskArtifacts/YxMod-x64-Setup.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
$taskInstallerDirectory = Join-Path $taskChannel "versions/$Version/$taskInstallerHash"
New-Item -ItemType Directory -Force -Path $taskInstallerDirectory | Out-Null
Copy-Item -LiteralPath "$taskArtifacts/YxMod-x64-Setup.exe" -Destination "$taskInstallerDirectory/YxMod-x64-Setup.exe" -Force
. "$PSScriptRoot/component-payloads.ps1"
foreach ($taskPayload in Get-ComponentPayloads $taskArtifacts) {
    $taskDestination = Join-Path $taskChannel $taskPayload.Url
    New-Item -ItemType Directory -Force -Path (Split-Path $taskDestination -Parent) | Out-Null
    Copy-Item -LiteralPath $taskPayload.File -Destination $taskDestination -Force
}
Copy-Item -LiteralPath "$taskRoot/distribution/x64/README.txt" -Destination "$taskChannel/README.txt" -Force
# The manifest becomes visible together with the immutable version in one commit.
Copy-Item -LiteralPath "$taskArtifacts/YxModDll-x64.manifest" -Destination "$taskChannel/YxModDll-x64.manifest" -Force
if ($StageOnly) { return }
Push-Location $taskRepository
try {
    git config user.name 'github-actions[bot]'
    git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
    git add -- x64
    if ($LASTEXITCODE -ne 0) { throw 'Cannot stage x64 files' }
    git diff --cached --quiet -- x64
    if ($LASTEXITCODE -eq 0) { Write-Host 'x64 static files already current'; return }
    git commit -m "发布 YxMod x64 $Version" -- x64
    if ($LASTEXITCODE -ne 0) { throw 'Cannot commit x64 static files' }
    # Existing x32 publishers may update main concurrently. Rebase only our
    # isolated x64 commit and fail clearly on conflicts; never force-push.
    git pull --rebase origin main
    if ($LASTEXITCODE -ne 0) { throw 'Cannot rebase static x64 publication' }
    git push origin HEAD:main
    if ($LASTEXITCODE -ne 0) { throw 'Cannot publish x64 static files' }
} finally { Pop-Location }
