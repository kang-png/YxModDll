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
  [int]$SourceReadyDelaySeconds = 3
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
    )

    $statusCode = [int]((& curl.exe @curlArgs).Trim())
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
      return $content | ConvertFrom-Json -Depth 20
    } catch {
      if ($AllowInvalidJson) {
        Write-Warning "NapCat returned non-standard JSON for '$Action'. Continuing without parsing. Raw response: $content"
        return $null
      }

      throw "NapCat returned invalid JSON for '$Action': $content"
    }
  } finally {
    Remove-Item -LiteralPath $requestFile -ErrorAction Ignore
    Remove-Item -LiteralPath $responseFile -ErrorAction Ignore
  }
}

function Send-GroupText {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Text
  )

  try {
    Invoke-NapCatApi -Action "send_group_msg" -Body @{
      group_id = [int64]$GroupId
      message  = $Text
    } | Out-Null
  } catch {
    Write-Warning "Failed to send QQ group message: $($_.Exception.Message)"
  }
}

function Decode-Utf8Base64 {
  param(
    [Parameter(Mandatory = $true)]
    [string]$Base64Text
  )

  return [System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String($Base64Text))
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

Wait-ForRemoteFile -Source $FileSource

$rootFiles = @()
try {
  $rootResponse = Invoke-NapCatApi -Action "get_group_root_files" -Body @{
    group_id   = [int64]$GroupId
    file_count = $RootFileCount
  } -AllowInvalidJson

  if ($null -ne $rootResponse -and $null -ne $rootResponse.data -and $null -ne $rootResponse.data.files) {
    $rootFiles = @($rootResponse.data.files)
  }
} catch {
  Write-Warning "Failed to read group root files before upload: $($_.Exception.Message)"
}

$existingFile = $rootFiles | Where-Object { $_.file_name -eq $FileName } | Select-Object -First 1

if ($null -ne $existingFile) {
  try {
    $existingBusId = if ($null -ne $existingFile.busid) { [int]$existingFile.busid } else { 102 }

    Write-Host "Deleting existing root file '$FileName' (file_id=$($existingFile.file_id), busid=$existingBusId)"
    Invoke-NapCatApi -Action "delete_group_file" -Body @{
      group_id = [int64]$GroupId
      file_id  = $existingFile.file_id
      busid    = $existingBusId
    } | Out-Null

    Send-GroupText -Text ((Decode-Utf8Base64 -Base64Text "5qOA5rWL5Yiw5a6i5oi356uv5pu05paw77yM5q2j5Zyo6KaG55uW576k5paH5Lu277ya") + $FileName)
  } catch {
    Write-Warning "Failed to delete existing group file '$FileName': $($_.Exception.Message)"
  }
} else {
  Write-Host "Existing root file '$FileName' was not found or could not be listed. Upload will continue."
}

$uploadResponse = Invoke-NapCatApi -Action "upload_group_file" -Body @{
  group_id = [int64]$GroupId
  file     = $FileSource
  name     = $FileName
}

$uploadedFileId = $null
$uploadedBusId = 102

$uploadedFile = $null
try {
  # NapCat may return a transient upload token rather than the real group file_id.
  # Re-read the group root files and use the persisted file record for follow-up APIs.
  $postUploadRootResponse = Invoke-NapCatApi -Action "get_group_root_files" -Body @{
    group_id   = [int64]$GroupId
    file_count = $RootFileCount
  } -AllowInvalidJson

  if ($null -ne $postUploadRootResponse -and $null -ne $postUploadRootResponse.data -and $null -ne $postUploadRootResponse.data.files) {
    $uploadedFile = @($postUploadRootResponse.data.files | Where-Object { $_.file_name -eq $FileName } | Select-Object -First 1)
  }
} catch {
  Write-Warning "Failed to re-read group root files after upload: $($_.Exception.Message)"
}

if ($null -ne $uploadedFile) {
  $uploadedFileId = [string]$uploadedFile.file_id
  if ($null -ne $uploadedFile.busid) {
    $uploadedBusId = [int]$uploadedFile.busid
  }
} elseif ($null -ne $uploadResponse.data -and $null -ne $uploadResponse.data.file_id) {
  $uploadedFileId = [string]$uploadResponse.data.file_id
  if ($null -ne $uploadResponse.data.busid) {
    $uploadedBusId = [int]$uploadResponse.data.busid
  }
}

if ([string]::IsNullOrWhiteSpace($uploadedFileId)) {
  Send-GroupText -Text (
    (Decode-Utf8Base64 -Base64Text "5paw5a6i5oi356uv5LiK5Lyg5a6M5oiQ77ya") +
    $FileName +
    (Decode-Utf8Base64 -Base64Text "77yI5LiK5Lyg5oiQ5Yqf77yM5L2G5o6l5Y+j5pyq6L+U5ZueIGZpbGVfaWTvvIk=")
  )
  Write-Warning "upload_group_file did not return file_id."
  exit 0
}

$downloadUrl = $null

try {
  $urlResponse = Invoke-NapCatApi -Action "get_group_file_url" -Body @{
    group_id = [int64]$GroupId
    file_id  = $uploadedFileId
    busid    = $uploadedBusId
  }

  if ($null -ne $urlResponse.data -and $null -ne $urlResponse.data.url) {
    $downloadUrl = [string]$urlResponse.data.url
  }
} catch {
  Write-Warning "Failed to resolve uploaded group file URL: $($_.Exception.Message)"
}

if (-not [string]::IsNullOrWhiteSpace($downloadUrl)) {
  if ($downloadUrl -match 'fname=$' -or $downloadUrl -notmatch 'fname=') {
    $encodedName = [System.Uri]::EscapeDataString($FileName)
    if ($downloadUrl -match 'fname=$') {
      $downloadUrl = $downloadUrl + $encodedName
    } elseif ($downloadUrl -match '\?') {
      $downloadUrl = $downloadUrl + "&fname=$encodedName"
    } else {
      $downloadUrl = $downloadUrl + "?fname=$encodedName"
    }
  }

  $message = (Decode-Utf8Base64 -Base64Text "5paw5a6i5oi356uv5LiK5Lyg5a6M5oiQ77ya") + $FileName
  if (-not [string]::IsNullOrWhiteSpace($PublicPageUrl)) {
    $message += "`n" + (Decode-Utf8Base64 -Base64Text "6aG16Z2i5LiL6L2977ya") + $PublicPageUrl
  }
  $message += "`n" + (Decode-Utf8Base64 -Base64Text "576k5paH5Lu255u06ZO+77ya") + $downloadUrl
  Send-GroupText -Text $message
} else {
  $message = (
    (Decode-Utf8Base64 -Base64Text "5paw5a6i5oi356uv5LiK5Lyg5a6M5oiQ77ya") +
    $FileName +
    (Decode-Utf8Base64 -Base64Text "77yI6I635Y+W576k5paH5Lu255u06ZO+5aSx6LSl77yJ")
  )
  if (-not [string]::IsNullOrWhiteSpace($PublicPageUrl)) {
    $message += "`n" + (Decode-Utf8Base64 -Base64Text "6aG16Z2i5LiL6L2977ya") + $PublicPageUrl
  }
  Send-GroupText -Text $message
}
