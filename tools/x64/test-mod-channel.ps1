param([string]$HumanModRoot = 'D:\Documents\ChatGPT\Yxmod\参考\testdify-p2p-compat')
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/mod-channel'
$taskCompiler = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
New-Item -ItemType Directory -Path $taskOut -Force | Out-Null
$taskBridge = [IO.File]::ReadAllText("$HumanModRoot/HumanMod/ModBridge.cs")
function Get-BridgeMethod([string]$Signature) {
    $taskBegin = $taskBridge.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($taskBegin -lt 0) { throw "Missing method: $Signature" }
    $taskOpen = $taskBridge.IndexOf('{', $taskBegin)
    $taskDepth = 0
    for ($taskAt = $taskOpen; $taskAt -lt $taskBridge.Length; $taskAt++) {
        if ($taskBridge[$taskAt] -eq '{') { $taskDepth++ }
        if ($taskBridge[$taskAt] -eq '}') { $taskDepth--; if ($taskDepth -eq 0) { return $taskBridge.Substring($taskBegin, $taskAt - $taskBegin + 1) } }
    }
    throw "Unclosed method: $Signature"
}
$taskGenerated = Join-Path $taskOut 'HumanBridge.production.cs'
$taskMethods = (Get-BridgeMethod 'internal static void OnYxHandshake(') + "`n" + (Get-BridgeMethod 'public static void ToggleMount(')
[IO.File]::WriteAllText($taskGenerated, "using Multiplayer; using UnityEngine; namespace Public { public static partial class ModBridge { $taskMethods } }", [Text.UTF8Encoding]::new($false))
$taskFiles = @('ChannelHost.dll','YxProtocol.dll','HumanProtocol.dll','ChannelTests.exe') | ForEach-Object { Join-Path $taskOut $_ }
try {
    & $taskCompiler /nologo /target:library /codepage:65001 "/out:$($taskFiles[0])" "$taskRoot/tests/ModChannelHost.cs"
    if ($LASTEXITCODE) { throw 'Host compilation failed' }
    & $taskCompiler /nologo /target:library /codepage:65001 "/r:$($taskFiles[0])" "/out:$($taskFiles[1])" "$taskRoot/shared/ModChannel.cs"
    if ($LASTEXITCODE) { throw 'Yx protocol compilation failed' }
    & $taskCompiler /nologo /target:library /codepage:65001 "/r:$($taskFiles[0])" "/out:$($taskFiles[2])" "$HumanModRoot/HumanMod/P2PChannel.cs" "$taskRoot/tests/HumanModMinimalHost.cs" $taskGenerated
    if ($LASTEXITCODE) { throw 'Human protocol compilation failed' }
    & $taskCompiler /nologo /codepage:65001 "/r:$($taskFiles[0])" "/r:yx=$($taskFiles[1])" "/r:hr=$($taskFiles[2])" "/out:$($taskFiles[3])" "$taskRoot/tests/ModChannelTests.cs"
    if ($LASTEXITCODE) { throw 'Protocol test compilation failed' }
    & $taskFiles[3] | Tee-Object -FilePath "$taskOut/results.txt"
    if ($LASTEXITCODE) { throw 'Protocol regression failed' }
} finally {
    foreach ($taskPath in @($taskFiles) + @($taskGenerated)) { if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath } }
}
