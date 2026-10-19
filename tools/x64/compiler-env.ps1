function Set-YxCompilerEnvironment([string]$VcVars, [string]$Architecture) {
    # Pass cmd's raw command line through ProcessStartInfo. PowerShell's native
    # argument modes otherwise double-escape quotes on hosted VS paths with spaces.
    $taskStart = [Diagnostics.ProcessStartInfo]::new()
    $taskStart.FileName = $env:ComSpec
    $taskStart.Arguments = '/d /s /c ""' + $VcVars + '" ' + $Architecture + ' >nul && set"'
    $taskStart.UseShellExecute = $false
    $taskStart.CreateNoWindow = $true
    $taskStart.RedirectStandardOutput = $true
    $taskProcess = [Diagnostics.Process]::Start($taskStart)
    $taskEnvironment = $taskProcess.StandardOutput.ReadToEnd()
    $taskProcess.WaitForExit()
    if ($taskProcess.ExitCode -ne 0) { throw "vcvarsall failed for $Architecture" }
    $taskProcess.Dispose()
    foreach ($taskLine in $taskEnvironment -split "`r?`n") {
        if ($taskLine -match '^([^=]+)=(.*)$') { [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process') }
    }
}
