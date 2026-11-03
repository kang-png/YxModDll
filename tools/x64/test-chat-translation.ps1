$ErrorActionPreference = 'Stop'
$taskRoot = (Resolve-Path "$PSScriptRoot/../..").Path
$taskOut = Join-Path $taskRoot 'artifacts/x64'
$taskSource = Join-Path $taskOut 'ChatTranslation.production.cs'
$taskTest = Join-Path $taskOut 'ChatTranslationTests.exe'
$taskVsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$taskCompiler = & $taskVsWhere -latest -products '*' -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $taskCompiler) { throw 'Roslyn compiler is required.' }
New-Item -ItemType Directory -Path $taskOut -Force | Out-Null
$taskCode = [IO.File]::ReadAllText("$taskRoot/YxModDll/Mod/ChatRecordsUI.cs")
$taskBegin = $taskCode.IndexOf('    internal static class ChatTranslationService', [StringComparison]::Ordinal)
$taskEnd = $taskCode.IndexOf('    public class ChatRecordsUI', $taskBegin, [StringComparison]::Ordinal)
if ($taskBegin -lt 0 -or $taskEnd -lt 0) { throw 'Translation service source was not found.' }
$taskService = $taskCode.Substring($taskBegin, $taskEnd - $taskBegin)
try {
    [IO.File]::WriteAllText($taskSource, @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using Multiplayer;
namespace YxModDll.Mod {
$taskService
}
"@, [Text.UTF8Encoding]::new($false))
    & $taskCompiler /nologo /optimize+ /codepage:65001 "/out:$taskTest" "$taskRoot/tests/ChatTranslationTests.cs" $taskSource
    if ($LASTEXITCODE -ne 0) { throw 'Translation test compilation failed.' }
    & $taskTest
    if ($LASTEXITCODE -ne 0) { throw 'Translation regression checks failed.' }
} finally {
    foreach ($taskPath in @($taskSource, $taskTest)) {
        if (Test-Path -LiteralPath $taskPath) { Remove-Item -LiteralPath $taskPath }
    }
}
