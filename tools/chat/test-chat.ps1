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
} finally {
    $taskResolvedDir = [IO.Path]::GetFullPath($taskTestDir)
    if (-not $taskResolvedDir.StartsWith([IO.Path]::GetFullPath($taskTempRoot) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected test directory.' }
    Remove-Item -LiteralPath $taskResolvedDir -Recurse -Force
    if ((Get-ChildItem -LiteralPath $taskTempRoot -Force | Measure-Object).Count -eq 0) { Remove-Item -LiteralPath $taskTempRoot }
}
