$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskSource = Join-Path $taskOut 'HumanModChat.production.cs'
$taskTest = Join-Path $taskOut 'HumanModChatTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
New-Item -ItemType Directory -Path $taskOut -Force | Out-Null
$taskChat = [IO.File]::ReadAllText("$taskRoot/YxModDll/Mod/Chat.cs")

function Get-ChatSection([string]$Start, [string]$End) {
    $taskBegin = $taskChat.IndexOf($Start, [StringComparison]::Ordinal)
    if ($taskBegin -lt 0) { throw "Missing source start: $Start" }
    $taskEnd = $taskChat.IndexOf($End, $taskBegin, [StringComparison]::Ordinal)
    if ($taskEnd -lt 0) { throw "Missing source end: $End" }
    return $taskChat.Substring($taskBegin, $taskEnd - $taskBegin)
}

try {
    $taskClient = Get-ChatSection 'public static void OnReceiveChatClient(' 'if (nick == YxModMsgStr("mappointcaps"))'
    $taskServer = Get-ChatSection 'public static void OnReceiveChatServer(' '// 服务端网络层发送者'
    $taskProtocol = Get-ChatSection 'private static bool IsHumanModProtocolNick(' 'private static bool IsGListDebugNick('
    $taskCode = @"
using System;
using Multiplayer;
namespace YxModDll.Mod {
static partial class Chat {
    $taskClient normalClients++; }
    $taskServer normalServers++; }
    $taskProtocol
}
}
"@
    [IO.File]::WriteAllText($taskSource, $taskCode, [Text.UTF8Encoding]::new($false))
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/HumanModChatTests.cs" $taskSource
    if ($LASTEXITCODE -ne 0) { throw 'HumanMod chat test compilation failed' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'HumanMod chat regression failed' }
} finally {
    foreach ($taskPath in @($taskSource, $taskTest)) {
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
