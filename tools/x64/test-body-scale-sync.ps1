$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskSource = Join-Path $taskOut 'BodyScaleSync.production.cs'
$taskTest = Join-Path $taskOut 'BodyScaleSyncTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
New-Item -ItemType Directory -Path $taskOut -Force | Out-Null

function Get-SourceSection([string]$Path, [string]$Start, [string]$End) {
    $taskText = [IO.File]::ReadAllText($Path)
    $taskBegin = $taskText.IndexOf($Start, [StringComparison]::Ordinal)
    if ($taskBegin -lt 0) { throw "Missing source start: $Start" }
    $taskEnd = $taskText.IndexOf($End, $taskBegin, [StringComparison]::Ordinal)
    if ($taskEnd -lt 0) { throw "Missing source end: $End" }
    return $taskText.Substring($taskBegin, $taskEnd - $taskBegin)
}

try {
    $taskScale = Get-SourceSection "$taskRoot/YxModDll/Mod/UI_WanJia.cs" 'public static void SetHumanScaleByPart(' 'public static void DebugHumanRigidbodySync('
    $taskHello = Get-SourceSection "$taskRoot/YxModDll/Mod/Chat.cs" 'if (nick == "[YxMod]" && msg.Length == 0)//客机有Mod' 'else if (nick == YxModMsgStr("mappointlist"))'
    $taskJoin = Get-SourceSection "$taskRoot/YxModDll/Patches/Patcher_NetGame.cs" 'App.instance.OnClientCountChanged();' 'public static void OnReceiveChatClient('
    $taskJoin = $taskJoin.Substring($taskJoin.IndexOf('if (client.name'))
    # 入房片段自带方法末尾的闭括号。
    $taskCode = @"
using System.Linq;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;
namespace YxModDll.Mod {
static partial class UI_WanJia { $taskScale }
static partial class Chat {
    public static void ReceiveHello(NetHost client, string nick, string msg) {
        Human human = client.players[0].human;
        $taskHello
    }
}
static class JoinEntry { public static void PlayerJoined(NetHost client) { $taskJoin }
}
"@
    [IO.File]::WriteAllText($taskSource, $taskCode, [Text.UTF8Encoding]::new($false))
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/BodyScaleSyncTests.cs" $taskSource
    if ($LASTEXITCODE -ne 0) { throw 'Body scale test compilation failed' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'Body scale sync regression failed' }
} finally {
    foreach ($taskPath in @($taskSource, $taskTest)) {
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
