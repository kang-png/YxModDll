$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskTest = Join-Path $taskRoot 'artifacts/x64/EmojiMediaProtocolTests.exe'
$taskGifTest = Join-Path $taskRoot 'artifacts/x64/GifDecoderTests.exe'
$taskFixtures = Join-Path $taskRoot 'artifacts/emoji-media/gif-fixtures'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/EmojiMediaProtocolTests.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiMediaProtocol.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Media test compilation failed' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'Media checks failed' }
    python -B "$taskRoot/tests/create_emoji_media_fixtures.py" $taskFixtures
    if ($LASTEXITCODE -ne 0) { throw 'GIF fixture generation failed' }
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskGifTest" "$taskRoot/tests/GifDecoderTests.cs" "$taskRoot/YxModDll/Mod/Emoji/GifDecoder.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiMediaProtocol.cs"
    if ($LASTEXITCODE -ne 0) { throw 'GIF test compilation failed' }
    & $taskGifTest $taskFixtures
    if ($LASTEXITCODE -ne 0) { throw 'GIF checks failed' }
} finally {
    foreach ($taskFile in @($taskTest, $taskGifTest)) { if (Test-Path -LiteralPath $taskFile) { Remove-Item -LiteralPath $taskFile } }
    if ([IO.Path]::GetFullPath($taskFixtures) -ne [IO.Path]::GetFullPath((Join-Path $taskRoot 'artifacts/emoji-media/gif-fixtures'))) { throw 'Unexpected fixture cleanup target' }
    if (Test-Path -LiteralPath $taskFixtures) { Remove-Item -LiteralPath $taskFixtures -Recurse -Force }
}
