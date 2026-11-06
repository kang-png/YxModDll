$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $taskCompiler /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Web.Extensions.dll "/r:$taskOut\YxMod-x64-Setup.exe" "/out:$taskOut\X64BootstrapTests.exe" "$taskRoot\tests\X64BootstrapTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Bootstrap test compilation failed' }
& "$taskOut\X64BootstrapTests.exe" $taskRoot
if ($LASTEXITCODE -ne 0) { throw 'Bootstrap checks failed' }
python "$PSScriptRoot/test-components.py"
if ($LASTEXITCODE -ne 0) { throw 'Companion component version checks failed' }
& "$PSScriptRoot/test-component-payloads.ps1"
& $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut\WorkshopPreviewTests.exe" "$taskRoot\tests\WorkshopPreviewTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Preview test compilation failed' }
& "$taskOut\WorkshopPreviewTests.exe" "$taskRoot\YxModDll\obj\Release\YxModDll-x64.dll" "$taskRoot\YxModDll\libs"
if ($LASTEXITCODE -ne 0) { throw 'Preview and emoji regression checks failed' }
& $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskOut\MiniMapTests.exe" "$taskRoot\tests\MiniMapTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Map test compilation failed' }
& "$taskOut\MiniMapTests.exe" "$taskRoot\YxModDll\obj\Release\YxModDll-x64.dll" "$taskRoot\YxModDll\libs"
if ($LASTEXITCODE -ne 0) { throw 'Map regression checks failed' }
& "$PSScriptRoot/test-chat-player-interactions.ps1"
& "$PSScriptRoot/test-humanmod-chat.ps1"
& "$PSScriptRoot/test-skin-sync.ps1"
& "$PSScriptRoot/test-skin-list.ps1"
& "$PSScriptRoot/test-chat-translation.ps1"
& "$PSScriptRoot/test-fullscreen.ps1"
& "$PSScriptRoot/test-folder-replay.ps1"
& "$PSScriptRoot/test-object-control.ps1"
& "$PSScriptRoot/test-object-camera-follow.ps1"
& "$PSScriptRoot/test-hotkeys.ps1"
& "$PSScriptRoot/test-rounded-ui.ps1"
& "$PSScriptRoot/test-emoji.ps1"
& "$PSScriptRoot/test-update-ui.ps1"
& "$PSScriptRoot/test-updater-bridge.ps1"
