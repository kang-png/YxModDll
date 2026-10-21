param([string]$Runtime = '', [string[]]$RuntimeArguments = @())
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskReactor = [xml](Get-Content -LiteralPath "$taskRoot/YxModDll/YxMod.nrproj" -Raw)
foreach ($taskSetting in @('DeclarativeProtection', 'Hide_Method_Calls', 'Anti_Tampering', 'Control_Flow_Obfuscation', 'Obfuscation', 'Resource_Encryption_And_Compression', 'String_Encryption')) {
    if ($taskReactor.SelectSingleNode("//$taskSetting").InnerText -ne 'true') { throw "Required Reactor setting is disabled: $taskSetting" }
}
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskTest = Join-Path $taskRoot 'artifacts/x64/EmojiUnicodeTests.exe'
$taskData = Join-Path $taskRoot 'YxModDll/Mod/Emoji/UnicodeAssets'
try {
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/EmojiUnicodeTests.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiUnicode.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiLayout.cs" "/resource:$taskData/sequences.tsv,YxModDll.EmojiAssets.sequences.tsv" "/resource:$taskData/properties.tsv,YxModDll.EmojiAssets.properties.tsv"
    if ($LASTEXITCODE -ne 0) { throw 'Emoji test compilation failed' }
    $taskArguments = @($taskRoot, "$taskRoot/YxModDll/obj/Release/YxModDll-x64.dll", "$taskRoot/YxModDll/bin/Release/YxModDll-x64.dll")
    if ($Runtime) { & $Runtime @RuntimeArguments $taskTest @taskArguments } else { & $taskTest @taskArguments }
    if ($LASTEXITCODE -ne 0) { throw 'Emoji checks failed' }
} finally {
    if (Test-Path -LiteralPath $taskTest) { Remove-Item -LiteralPath $taskTest }
}
