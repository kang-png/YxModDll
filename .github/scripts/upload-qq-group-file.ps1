param(
  [Parameter(Mandatory = $true)]
  [string]$Token,

  [Parameter(Mandatory = $true)]
  [string]$FileSource,

  [string]$BaseUrl = "http://a.mc1.top:8083",
  [string]$GroupId = "385272989",
  [string]$FileName = "YxModRelease.zip",
  [string]$PublicPageUrl = "https://yxmod.cc/",
  [int]$RootFileCount = 500,
  [int]$SourceReadyRetries = 5,
  [int]$SourceReadyDelaySeconds = 3,
  [switch]$SkipNotification
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Token)) {
  throw "Missing NapCat token. Configure the GitHub secret ONEBOT_TOKEN."
}

if ([string]::IsNullOrWhiteSpace($FileSource)) {
  throw "FileSource is required."
}

if ([string]::IsNullOrWhiteSpace($BaseUrl)) {
  $BaseUrl = "http://a.mc1.top:8083"
}

$BaseUrl = $BaseUrl.TrimEnd("/")

$headers = @{
  Authorization = "Bearer $Token"
}

function ConvertTo-Utf8JsonBytes {
  param(
    [Parameter(Mandatory = $true)]
    [object]$InputObject
  )

  $json = $InputObject | ConvertTo-Json -Depth 10 -Compress
  return [System.Text.Encoding]::UTF8.GetBytes($json)
}

function Get-PropertyValue {
  param(
    [AllowNull()]
    [object]$InputObject,

    [Parameter(Mandatory = $true)]
    [string]$Name
  )

  if ($null -eq $InputObject) {
    return $null
  }

  if ($InputObject -is [System.Collections.IDictionary]) {
    if ($InputObject.Contains($Name)) {
      return $InputObject[$Name]
    }

    return $null
  }

  if ($InputObject -is [System.Array]) {
    return $null
  }

  $property = $InputObject.PSObject.Properties[$Name]
  if ($null -ne $property) {
    return $property.Value
  }

  return $null
}

function Test-IsHttpUrl {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Value
  )

  return $Value -match '^https?://'
}

function Invoke-NapCatApi {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Action,

    [Parameter(Mandatory = $true)]
    [hashtable]$Body,

    [switch]$AllowInvalidJson
  )

  $uri = "$BaseUrl/$Action"
  $json = $Body | ConvertTo-Json -Depth 10 -Compress
  $requestFile = Join-Path $env:TEMP ("napcat-request-" + [guid]::NewGuid().ToString("N") + ".json")
  $responseFile = Join-Path $env:TEMP ("napcat-response-" + [guid]::NewGuid().ToString("N") + ".txt")

  Write-Host "Calling $uri"

  try {
    Set-Content -LiteralPath $requestFile -Value $json -Encoding utf8

    $curlArgs = @(
      "-sS"
      "-X", "POST"
      $uri
      "-H", "Authorization: Bearer $Token"
      "-H", "Content-Type: application/json; charset=utf-8"
      "--data-binary", "@$requestFile"
      "--output", $responseFile
      "--write-out", "%{http_code}"
      "--connect-timeout", "10"
      "--max-time", "120"
    )

    $statusCode = [int]((& curl.exe @curlArgs).Trim())
    if ($LASTEXITCODE -ne 0) { throw "NapCat transport failed for '$Action'." }
    $content = if (Test-Path -LiteralPath $responseFile) {
      Get-Content -LiteralPath $responseFile -Raw
    } else {
      ""
    }

    if ($content) {
      $content = $content.Trim()
      if ($content.Length -gt 0 -and [int][char]$content[0] -eq 0xFEFF) {
        $content = $content.Substring(1)
      }
    }

    if ($statusCode -lt 200 -or $statusCode -ge 300) {
      if ([string]::IsNullOrWhiteSpace($content)) {
        throw "HTTP $statusCode with empty response body."
      }

      throw "HTTP ${statusCode}: $content"
    }

    if ([string]::IsNullOrWhiteSpace($content)) {
      return $null
    }

    try {
      $parsed = $content | ConvertFrom-Json -Depth 20
    } catch {
      if ($AllowInvalidJson) {
        Write-Warning "NapCat returned non-standard JSON for '$Action'. Continuing without parsing. Raw response: $content"
        return $null
      }

      throw "NapCat returned invalid JSON for '$Action': $content"
    }
    $apiStatus = Get-PropertyValue -InputObject $parsed -Name "status"
    $apiCode = Get-PropertyValue -InputObject $parsed -Name "retcode"
    if ($apiStatus -ne 'ok' -or $null -eq $apiCode -or [int]$apiCode -ne 0) {
      throw "NapCat rejected '$Action': status=$apiStatus, retcode=$apiCode"
    }
    return $parsed
  } finally {
    Remove-Item -LiteralPath $requestFile -ErrorAction Ignore
    Remove-Item -LiteralPath $responseFile -ErrorAction Ignore
  }
}

function Get-GroupRootFiles {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Stage
  )

  try {
    $rootResponse = Invoke-NapCatApi -Action "get_group_root_files" -Body @{
      group_id   = [int64]$GroupId
      file_count = $RootFileCount
    }

    $rootData = Get-PropertyValue -InputObject $rootResponse -Name "data"
    $rootFiles = Get-PropertyValue -InputObject $rootData -Name "files"
    if ($null -eq $rootFiles) {
      return @()
    }

    return @($rootFiles)
  } catch {
    throw "Failed to read group root files ${Stage}: $($_.Exception.Message)"
  }
}

function Send-GroupText {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Text
  )

  if ($SkipNotification) { return }
  try {
    Invoke-NapCatApi -Action "send_group_msg" -Body @{
      group_id = [int64]$GroupId
      message  = @(@{ type = 'text'; data = @{ text = $Text } })
    } | Out-Null
  } catch {
    Write-Warning "Failed to send QQ group message: $($_.Exception.Message)"
  }
}

function Wait-ForRemoteFile {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Source
  )

  if ($Source -notmatch '^https?://') {
    return
  }

  for ($attempt = 1; $attempt -le $SourceReadyRetries; $attempt++) {
    try {
      $response = Invoke-WebRequest -Uri $Source -Method Head -MaximumRedirection 5
      if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 400) {
        Write-Host "Verified remote file is reachable: $Source"
        return
      }
    } catch {
      Write-Host "Remote file is not ready yet (attempt $attempt/$SourceReadyRetries): $($_.Exception.Message)"
    }

    if ($attempt -lt $SourceReadyRetries) {
      Start-Sleep -Seconds $SourceReadyDelaySeconds
    }
  }

  throw "Remote file did not become reachable in time: $Source"
}

function Upload-LocalFileToNapCatStream {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Path,

    [Parameter(Mandatory = $true)]
    [string]$TargetFileName
  )

  $resolvedPath = (Resolve-Path -LiteralPath $Path -ErrorAction Stop).ProviderPath
  if (-not (Test-Path -LiteralPath $resolvedPath -PathType Leaf)) {
    throw "Local file does not exist: $resolvedPath"
  }

  $fileBytes = [System.IO.File]::ReadAllBytes($resolvedPath)
  if ($fileBytes.Length -le 0) {
    throw "Local file is empty: $resolvedPath"
  }

  $chunkSize = 256KB
  $totalChunks = [Math]::Max(1, [int][Math]::Ceiling($fileBytes.Length / [double]$chunkSize))
  $streamId = [guid]::NewGuid().ToString("N")

  Write-Host "Uploading local file via upload_file_stream: $resolvedPath ($($fileBytes.Length) bytes, $totalChunks chunks)"

  for ($chunkIndex = 0; $chunkIndex -lt $totalChunks; $chunkIndex++) {
    $offset = $chunkIndex * $chunkSize
    $length = [Math]::Min($chunkSize, $fileBytes.Length - $offset)
    $chunkBytes = New-Object byte[] $length
    [System.Array]::Copy($fileBytes, $offset, $chunkBytes, 0, $length)

    $chunkResponse = Invoke-NapCatApi -Action "upload_file_stream" -Body @{
      stream_id    = $streamId
      filename     = $TargetFileName
      chunk_index  = $chunkIndex
      total_chunks = $totalChunks
      chunk_data   = [System.Convert]::ToBase64String($chunkBytes)
    }

    $chunkStatus = [string](Get-PropertyValue -InputObject $chunkResponse -Name "status")
    if ($chunkStatus -eq "failed") {
      $chunkMessage = [string](Get-PropertyValue -InputObject $chunkResponse -Name "msg")
      throw "NapCat upload_file_stream failed at chunk $chunkIndex/${totalChunks}: $chunkMessage"
    }
  }

  $completeResponse = Invoke-NapCatApi -Action "upload_file_stream" -Body @{
    stream_id   = $streamId
    is_complete = $true
  }

  $completeStatus = [string](Get-PropertyValue -InputObject $completeResponse -Name "status")
  if ($completeStatus -eq "failed") {
    $completeMessage = [string](Get-PropertyValue -InputObject $completeResponse -Name "msg")
    throw "NapCat upload_file_stream completion failed: $completeMessage"
  }

  $completeData = Get-PropertyValue -InputObject $completeResponse -Name "data"
  $filePath = [string](Get-PropertyValue -InputObject $completeData -Name "file_path")
  if ([string]::IsNullOrWhiteSpace($filePath)) {
    throw "NapCat upload_file_stream completed without returning file_path."
  }

  Write-Host "Stream upload completed. NapCat file path: $filePath"
  return $filePath
}

$uploadSource = $FileSource
if (Test-IsHttpUrl -Value $FileSource) {
  Wait-ForRemoteFile -Source $FileSource
} else {
  $uploadSource = Upload-LocalFileToNapCatStream -Path $FileSource -TargetFileName $FileName
}

$rootFiles = @(Get-GroupRootFiles -Stage "before upload")
$oldFiles = @($rootFiles | Where-Object { $_.file_name -eq $FileName })
$oldIds = @($oldFiles | ForEach-Object { [string](Get-PropertyValue -InputObject $_ -Name "file_id") })

# Keep the previous package until a newly uploaded file has been identified.
$uploadResponse = Invoke-NapCatApi -Action "upload_group_file" -Body @{
  group_id = [int64]$GroupId
  file     = $uploadSource
  name     = $FileName
}
$uploadData = Get-PropertyValue -InputObject $uploadResponse -Name "data"
$uploadedFileId = [string](Get-PropertyValue -InputObject $uploadData -Name "file_id")
for ($attempt = 0; [string]::IsNullOrWhiteSpace($uploadedFileId) -and $attempt -lt 3; $attempt++) {
  if ($attempt -gt 0) { Start-Sleep -Seconds 2 }
  $postFiles = @(Get-GroupRootFiles -Stage "after upload")
  $newFile = $postFiles | Where-Object {
    $_.file_name -eq $FileName -and [string](Get-PropertyValue -InputObject $_ -Name "file_id") -notin $oldIds
  } | Select-Object -First 1
  $uploadedFileId = [string](Get-PropertyValue -InputObject $newFile -Name "file_id")
}
if ([string]::IsNullOrWhiteSpace($uploadedFileId)) {
  throw "Upload of '$FileName' could not be confirmed. The previous group file was retained."
}
foreach ($oldFile in $oldFiles) {
  $oldId = [string](Get-PropertyValue -InputObject $oldFile -Name "file_id")
  if ([string]::IsNullOrWhiteSpace($oldId) -or $oldId -eq $uploadedFileId) { continue }
  $busId = Get-PropertyValue -InputObject $oldFile -Name "busid"
  if ($null -eq $busId) { $busId = 102 }
  Invoke-NapCatApi -Action "delete_group_file" -Body @{
    group_id = [int64]$GroupId
    file_id = $oldId
    busid = [int]$busId
  } | Out-Null
}
Send-GroupText -Text "上传完成：$FileName`n发布页面：$PublicPageUrl"
Write-Host "Confirmed group file: $FileName (file_id=$uploadedFileId)"
