$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/component-payloads.ps1"
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskFixture = Join-Path $taskRoot ('artifacts/x64/component-publisher-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $taskFixture | Out-Null
$taskPayload = Join-Path $taskFixture 'new.bin'
$taskCatalog = Join-Path $taskFixture 'component-files.json'
try {
    [IO.File]::WriteAllBytes($taskPayload, [byte[]](1,2,3,4))
    $taskEntry = @{ id='future_resource'; artifact='new.bin'; url='assets/future-resource.bin'; size=4; sha256=(Get-FileHash $taskPayload).Hash.ToLowerInvariant() }
    ConvertTo-Json -InputObject @($taskEntry) | Set-Content -LiteralPath $taskCatalog
    $taskResult = @(Get-ComponentPayloads $taskFixture)
    if ($taskResult.Count -ne 1 -or $taskResult[0].Id -ne 'future_resource' -or $taskResult[0].File -ne $taskPayload) { throw 'Generic publisher did not accept a new component ID' }
    foreach ($taskCase in @('hash', 'size', 'artifact', 'url')) {
        $taskBad = $taskEntry.Clone()
        switch ($taskCase) {
            'hash' { $taskBad.sha256 = '0' * 64 }
            'size' { $taskBad.size = 5 }
            'artifact' { $taskBad.artifact = '../outside.bin' }
            'url' { $taskBad.url = '../outside.bin' }
        }
        ConvertTo-Json -InputObject @($taskBad) | Set-Content -LiteralPath $taskCatalog
        $taskRejected = $false
        try { $null = Get-ComponentPayloads $taskFixture } catch { $taskRejected = $true }
        if (-not $taskRejected) { throw "Publisher accepted invalid $taskCase" }
    }
    Write-Host 'PASS: 5 generic publisher checks (new ID, hash, size, source and URL bounds)'
} finally {
    Remove-Item -LiteralPath $taskPayload,$taskCatalog
    Remove-Item -LiteralPath $taskFixture
}
