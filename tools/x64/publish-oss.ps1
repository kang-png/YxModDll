param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid x64 release version' }
if (-not $env:OSS_ACCESS_KEY_ID -or -not $env:OSS_ACCESS_KEY_SECRET) { throw 'Missing OSS credentials' }
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskArtifacts = Join-Path $taskRoot 'artifacts/x64'
$taskTemporary = Join-Path $env:RUNNER_TEMP 'yxmod-x64-oss'
New-Item -ItemType Directory -Force -Path $taskTemporary | Out-Null
$taskZip = Join-Path $taskTemporary 'ossutil.zip'
$taskConfiguration = Join-Path $taskTemporary 'ossutil.ini'
Invoke-WebRequest 'https://gosspublic.alicdn.com/ossutil/1.7.19/ossutil-v1.7.19-windows-amd64.zip' -OutFile $taskZip
if ((Get-FileHash -LiteralPath $taskZip -Algorithm SHA256).Hash.ToLowerInvariant() -ne '8e9176aedc87d230ccd97dc7236b16564f2a068609ed301acdc73dc27faf7e77') { throw 'ossutil checksum mismatch' }
Expand-Archive -LiteralPath $taskZip -DestinationPath $taskTemporary -Force
$taskOssUtil = Get-ChildItem -LiteralPath $taskTemporary -Filter 'ossutil*.exe' -Recurse | Select-Object -First 1 -ExpandProperty FullName
if (-not $taskOssUtil) { throw 'ossutil binary missing' }
$taskManifest = Get-Content -LiteralPath "$taskArtifacts/YxModDll-x64.manifest" -Raw
if ($taskManifest -notmatch "(?m)^version=$Version`r?$") { throw 'Manifest/source version mismatch' }
$taskHash = (Get-FileHash "$taskArtifacts/YxModDll-x64.dll" -Algorithm SHA256).Hash.ToLowerInvariant()
# This is the only writable OSS namespace in this publisher.
$taskPrefix = 'oss://fxclient/YxModDll/x64'
try {
    Set-Content -LiteralPath $taskConfiguration -Encoding ascii -Value @(
        '[Credentials]', 'language=EN', 'endpoint=oss-cn-beijing.aliyuncs.com',
        "accessKeyID=$env:OSS_ACCESS_KEY_ID", "accessKeySecret=$env:OSS_ACCESS_KEY_SECRET"
    )
    & $taskOssUtil cp "$taskArtifacts/YxModDll-x64.dll" "$taskPrefix/versions/$Version/$taskHash/YxModDll-x64.dll" --config-file $taskConfiguration --force
    if ($LASTEXITCODE -ne 0) { throw 'Immutable x64 DLL upload failed' }
    $taskInstallerHash = (Get-FileHash "$taskArtifacts/YxMod-x64-Setup.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
    & $taskOssUtil cp "$taskArtifacts/YxMod-x64-Setup.exe" "$taskPrefix/versions/$Version/$taskInstallerHash/YxMod-x64-Setup.exe" --config-file $taskConfiguration --force
    if ($LASTEXITCODE -ne 0) { throw 'Immutable x64 installer upload failed' }
    . "$PSScriptRoot/component-payloads.ps1"
    foreach ($taskPayload in Get-ComponentPayloads $taskArtifacts) {
        & $taskOssUtil cp $taskPayload.File "$taskPrefix/$($taskPayload.Url)" --config-file $taskConfiguration --force
        if ($LASTEXITCODE -ne 0) { throw "Component upload failed: $($taskPayload.Id)" }
    }
    foreach ($taskName in @('YxModDll-x64.dll','YxMod-x64-Setup.exe','YxModRelease-x64.zip')) {
        & $taskOssUtil cp (Join-Path $taskArtifacts $taskName) "$taskPrefix/$taskName" --config-file $taskConfiguration --force
        if ($LASTEXITCODE -ne 0) { throw "x64 upload failed: $taskName" }
    }
    # Publish the pointer only after all versioned content is uploaded.
    & $taskOssUtil cp "$taskArtifacts/YxModDll-x64.manifest" "$taskPrefix/YxModDll-x64.manifest" --config-file $taskConfiguration --force
    if ($LASTEXITCODE -ne 0) { throw 'x64 manifest upload failed' }
} finally {
    if (Test-Path -LiteralPath $taskConfiguration) { Remove-Item -LiteralPath $taskConfiguration -Force }
}
