# Load the exact built catalog; publishing has no per-component switch/case.
function Get-ComponentPayloads([string]$Artifacts) {
    $taskBase = [IO.Path]::GetFullPath($Artifacts) + [IO.Path]::DirectorySeparatorChar
    $taskCatalog = @(Get-Content -LiteralPath (Join-Path $Artifacts 'component-files.json') -Raw | ConvertFrom-Json)
    foreach ($taskEntry in $taskCatalog) {
        $taskFile = [IO.Path]::GetFullPath((Join-Path $Artifacts $taskEntry.artifact))
        if (-not $taskFile.StartsWith($taskBase, [StringComparison]::OrdinalIgnoreCase) -or
            $taskEntry.url -match '(^/|\\|:|\?|#|%|(^|/)\.{1,2}(/|$))' -or
            (Get-Item -LiteralPath $taskFile).Length -ne $taskEntry.size -or
            (Get-FileHash -LiteralPath $taskFile -Algorithm SHA256).Hash.ToLowerInvariant() -ne $taskEntry.sha256) {
            throw "Invalid component payload: $($taskEntry.id)"
        }
        [pscustomobject]@{ File = $taskFile; Url = $taskEntry.url; Id = $taskEntry.id }
    }
}
