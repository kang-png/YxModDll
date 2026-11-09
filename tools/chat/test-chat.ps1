$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn C# compiler is required.' }
$taskTempRoot = Join-Path $env:TEMP 'YxMod-chat-tests'
$taskTestDir = Join-Path $taskTempRoot ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $taskTestDir -Force | Out-Null
try {
    $taskTestExe = Join-Path $taskTestDir 'ChatTests.exe'
    & $taskCompiler /nologo /target:exe /optimize+ "/out:$taskTestExe" `
        "$taskRoot/YxModDll/Mod/ChatInputHistory.cs" `
        "$taskRoot/YxModDll/Mod/RichChatMessage.cs" `
        "$taskRoot/YxModDll/Mod/RichChatService.cs" `
        "$taskRoot/YxModDll/Mod/Pets/PetJson.cs" `
        "$taskRoot/YxModDll/Mod/Emoji/EmojiUnicode.cs" `
        "$taskRoot/YxModDll/Mod/Emoji/EmojiLayout.cs" `
        "/resource:$taskRoot/YxModDll/Mod/Emoji/UnicodeAssets/sequences.tsv,YxModDll.EmojiAssets.sequences.tsv" `
        "/resource:$taskRoot/YxModDll/Mod/Emoji/UnicodeAssets/properties.tsv,YxModDll.EmojiAssets.properties.tsv" `
        "$PSScriptRoot/ChatTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Chat regression tests did not compile.' }
    & $taskTestExe
    if ($LASTEXITCODE -ne 0) { throw 'Chat regression tests failed.' }

    # Compile the real legacy sender/relay methods too: the routing suite above
    # stubs Chat and cannot detect a nick/msg field-layout regression in FaYan.
    $taskChatSource = Get-Content -LiteralPath "$taskRoot/YxModDll/Mod/Chat.cs" -Raw
    $taskLegacyMethods = foreach ($taskMethodName in @('FaYan','SendChatMessage','SendPlainChatMessage','HandleNormalServerChat','MarkChatNameBoundary','TryExtractMarkedChatText','StripChatNameMarkers','GetServerChatCommandText','IsSilentActionChat','IsSilentActionCommand','StripPlayerChatRichTextForDisplay','QuDiaoDaiMa')) {
        $taskPattern = '(?ms)^        (?:public|private|internal) static [^\r\n]*\b' + $taskMethodName + '\([^\r\n]*\)\r?\n        \{.*?^        \}'
        $taskMatches = [regex]::Matches($taskChatSource, $taskPattern)
        if ($taskMatches.Count -ne 1) { throw "Expected one production method: $taskMethodName" }
        $taskMatches[0].Value
    }
    $taskLegacyFields = [regex]::Matches($taskChatSource, '(?m)^        private (?:static readonly Regex _regex(?:Italic|Bold|Size|ColorTag)|const string ChatNameMarker(?:Start|End)) = [^\r\n]+')
    if ($taskLegacyFields.Count -ne 6) { throw 'Legacy chat field extraction failed.' }
    $taskLegacySource = Join-Path $taskTestDir 'LegacyChatProduction.cs'
    $taskLegacyHeader = 'using System; using System.Linq; using System.Text.RegularExpressions; using Multiplayer; using Steamworks; namespace YxModDll.Mod { public partial class Chat {'
    Set-Content -LiteralPath $taskLegacySource -Value ($taskLegacyHeader + "`n" + (($taskLegacyFields | ForEach-Object { $_.Value }) -join "`n") + "`n" + ($taskLegacyMethods -join "`n") + "`n} }") -Encoding utf8
    $taskLegacyExe = Join-Path $taskTestDir 'LegacyChatTests.exe'
    & $taskCompiler /nologo /target:exe /optimize+ "/out:$taskLegacyExe" $taskLegacySource "$PSScriptRoot/LegacyChatTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Legacy chat regression tests did not compile.' }
    & $taskLegacyExe
    if ($LASTEXITCODE -ne 0) { throw 'Legacy chat regression tests failed.' }

    # Exercise the same host lookup, Steam identity and labels used by records/hover.
    $taskRecordSource = Get-Content -LiteralPath "$taskRoot/YxModDll/Mod/ChatRecordsUI.cs" -Raw
    $taskIdentityMethods = foreach ($taskMethodName in @('BuildChatLine','Sanitize','ResolvePlayerInfo','ResolvePlayerName','ResolvePlayerSteamId','NormalizePlayerName','FindHostByClientId','FindFirstPlayer')) {
        $taskPattern = '(?ms)^        (?:public|private|internal) static [^\r\n]*\b' + $taskMethodName + '\([^\r\n]*\)\r?\n        \{.*?^        \}'
        $taskMatches = [regex]::Matches($taskRecordSource, $taskPattern)
        if ($taskMatches.Count -ne 1) { throw "Expected one record method: $taskMethodName" }
        $taskMatches[0].Value
    }
    $taskIdentityStruct = [regex]::Match($taskRecordSource, '(?ms)^        private readonly struct ChatRecordPlayerInfo\r?\n        \{.*?^        \}').Value
    $taskIdentityRegex = [regex]::Match($taskRecordSource, '(?m)^        private static readonly Regex RichTextRegex = [^\r\n]+').Value
    $taskHoverSource = Get-Content -LiteralPath "$taskRoot/YxModDll/Mod/ChatMessageView.cs" -Raw
    $taskHoverMethod = [regex]::Match($taskHoverSource, '(?ms)^        internal static string PlayerHover\([^\r\n]*\)\r?\n        \{.*?^        \}').Value
    if (-not $taskIdentityStruct -or -not $taskIdentityRegex -or -not $taskHoverMethod) { throw 'Sender identity extraction failed.' }
    $taskIdentitySource = Join-Path $taskTestDir 'ChatIdentityProduction.cs'
    $taskIdentityHeader = 'using System; using System.Text; using System.Text.RegularExpressions; using System.Linq; using Multiplayer; using Steamworks; namespace YxModDll.Mod { public static class ChatRecordManager {'
    $taskIdentityAccess = 'internal static string Describe(uint id, string nick, string msg) { return BuildChatLine(nick, msg, ResolvePlayerInfo(id)); }'
    Set-Content -LiteralPath $taskIdentitySource -Value ($taskIdentityHeader + "`n" + $taskIdentityRegex + "`n" + ($taskIdentityMethods -join "`n") + "`n" + $taskIdentityStruct + "`n" + $taskIdentityAccess + "`n} internal static class ChatMessageView {`n" + $taskHoverMethod + "`n} }") -Encoding utf8
    $taskIdentityExe = Join-Path $taskTestDir 'ChatIdentityTests.exe'
    & $taskCompiler /nologo /target:exe /optimize+ "/out:$taskIdentityExe" $taskIdentitySource "$PSScriptRoot/ChatIdentityTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Sender identity regression tests did not compile.' }
    & $taskIdentityExe
    if ($LASTEXITCODE -ne 0) { throw 'Sender identity regression tests failed.' }
} finally {
    $taskResolvedDir = [IO.Path]::GetFullPath($taskTestDir)
    if (-not $taskResolvedDir.StartsWith([IO.Path]::GetFullPath($taskTempRoot) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected test directory.' }
    Remove-Item -LiteralPath $taskResolvedDir -Recurse -Force
    if ((Get-ChildItem -LiteralPath $taskTempRoot -Force | Measure-Object).Count -eq 0) { Remove-Item -LiteralPath $taskTempRoot }
}
