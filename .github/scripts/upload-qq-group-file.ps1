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
    [hashtable]$Body
  )

  $uri = "$BaseUrl/$Action"
  $bodyBytes = ConvertTo-Utf8JsonBytes -InputObject $Body

  Write-Host "Calling $uri"

  return Invoke-RestMethod `
    -Method Post `
    -Uri $uri `
    -Headers $headers `
    -ContentType "application/json; charset=utf-8" `
    -Body $bodyBytes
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

$rootResponse = Invoke-NapCatApi -Action "get_group_root_files" -Body @{
  group_id   = [int64]$GroupId
  file_count = $RootFileCount
}

$rootFiles = @()
if ($null -ne $rootResponse.data -and $null -ne $rootResponse.data.files) {
  $rootFiles = @($rootResponse.data.files)
}

$existingFile = $rootFiles | Where-Object { $_.file_name -eq $FileName } | Select-Object -First 1

if ($null -ne $existingFile) {
  $existingBusId = if ($null -ne $existingFile.busid) { [int]$existingFile.busid } else { 102 }

  Write-Host "Deleting existing root file '$FileName' (file_id=$($existingFile.file_id), busid=$existingBusId)"
  Invoke-NapCatApi -Action "delete_group_file" -Body @{
    group_id = [int64]$GroupId
    file_id  = $existingFile.file_id
    busid    = $existingBusId
  } | Out-Null

  Send-GroupText -Text "Detected new client build. Replacing group file: $FileName"
} else {
  Write-Host "No existing root file named '$FileName' was found."
}

$uploadResponse = Invoke-NapCatApi -Action "upload_group_file" -Body @{
  group_id = [int64]$GroupId
  file     = $FileSource
  name     = $FileName
}

$uploadedFileId = $null
$uploadedBusId = 102

# NapCat may return a transient upload token rather than the real group file_id.
# Re-read the group root files and use the persisted file record for follow-up APIs.
$postUploadRootResponse = Invoke-NapCatApi -Action "get_group_root_files" -Body @{
  group_id   = [int64]$GroupId
  file_count = $RootFileCount
}

$uploadedFile = $null
if ($null -ne $postUploadRootResponse.data -and $null -ne $postUploadRootResponse.data.files) {
  $uploadedFile = @($postUploadRootResponse.data.files | Where-Object { $_.file_name -eq $FileName } | Select-Object -First 1)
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
  Send-GroupText -Text "Upload finished: $FileName (upload succeeded, but no file_id was returned)"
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

  $message = "Upload finished: $FileName"
  if (-not [string]::IsNullOrWhiteSpace($PublicPageUrl)) {
    $message += "`nPage: $PublicPageUrl"
  }
  $message += "`nGroup file URL: $downloadUrl"
  Send-GroupText -Text $message
} else {
  $message = "Upload finished: $FileName (failed to resolve group file URL)"
  if (-not [string]::IsNullOrWhiteSpace($PublicPageUrl)) {
    $message += "`nPage: $PublicPageUrl"
  }
  Send-GroupText -Text $message
}
