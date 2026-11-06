param([string]$Runtime = '', [string[]]$RuntimeArguments = @())
$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
$taskOut = Join-Path ([IO.Path]::GetTempPath()) ('yxmod-funbox-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $taskOut | Out-Null
try {
    $taskTest = Join-Path $taskOut 'FunBoxProtocolTests.exe'
    & $taskCompiler /nologo /optimize+ /codepage:65001 /r:System.Numerics.dll "/out:$taskTest" "$taskRoot/tests/FunBoxProtocolTests.cs" "$taskRoot/YxModDll/Mod/Emoji/FunBoxProtocol.cs" "$taskRoot/YxModDll/Mod/Emoji/WebpDecoder.cs" "$taskRoot/YxModDll/Mod/Emoji/EmojiMediaProtocol.cs"
    if ($LASTEXITCODE -ne 0) { throw 'FunBox test compilation failed' }
    Copy-Item -LiteralPath "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Numerics.dll" -Destination $taskOut
    if ($Runtime) { & $Runtime @RuntimeArguments $taskTest } else { & $taskTest }
    if ($LASTEXITCODE -ne 0) { throw 'FunBox checks failed' }
} finally {
    if ([IO.Path]::GetDirectoryName($taskOut) -ne [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')) { throw 'Unexpected FunBox test cleanup target' }
    Remove-Item -LiteralPath $taskOut -Recurse -Force
}
