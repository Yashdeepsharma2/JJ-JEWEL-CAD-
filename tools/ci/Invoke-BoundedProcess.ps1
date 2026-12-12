# Native build tools must not write directly into the Actions PowerShell host.
# Redirect both streams, emit bounded heartbeat/tail output, and enforce a process-tree deadline.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$FilePath,
    [Parameter(Mandatory)][string[]]$Arguments,
    [Parameter(Mandatory)][string]$LogPrefix,
    [ValidateRange(1, 1800)][int]$TimeoutSeconds = 300
)
$ErrorActionPreference = 'Stop'
$prefix = [IO.Path]::GetFullPath($LogPrefix)
New-Item -ItemType Directory -Force (Split-Path $prefix -Parent) | Out-Null
$stdout = "$prefix.log"; $stderr = "$prefix-stderr.log"
# ProcessStartInfo.ArgumentList preserves paths/arguments without shell interpolation.
$info = [Diagnostics.ProcessStartInfo]::new()
$info.FileName = $FilePath
$info.UseShellExecute = $false
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
$process = [Diagnostics.Process]::new(); $process.StartInfo = $info
$output = $null; $errorOutput = $null
$clock = [Diagnostics.Stopwatch]::StartNew()
try {
    $output = [IO.File]::Create($stdout); $errorOutput = [IO.File]::Create($stderr)
    if (!$process.Start()) { throw 'Native tool did not start.' }
    # Concurrent byte copies prevent stdout/stderr pipe-buffer deadlocks.
    $outputCopy = $process.StandardOutput.BaseStream.CopyToAsync($output)
    $errorCopy = $process.StandardError.BaseStream.CopyToAsync($errorOutput)
    while (!$process.WaitForExit(1000)) {
        if ($clock.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
            $process.Kill($true)
            $process.WaitForExit(10000) | Out-Null
            throw "Native tool exceeded ${TimeoutSeconds}s; process tree stopped. See $LogPrefix logs."
        }
        if ([int]$clock.Elapsed.TotalSeconds % 15 -eq 0) {
            Write-Host "Native tool PID $($process.Id): $([int]$clock.Elapsed.TotalSeconds)s elapsed; deadline ${TimeoutSeconds}s."
        }
    }
    if (![Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($outputCopy, $errorCopy), 10000)) {
        throw 'Native tool exited but output streams did not close within 10 seconds.'
    }
    if ($process.ExitCode -ne 0) { throw "Native tool exited with code $($process.ExitCode). See $LogPrefix logs." }
}
finally {
    $clock.Stop()
    try { if ($process.Id -and !$process.HasExited) { $process.Kill($true); $process.WaitForExit(10000) | Out-Null } } catch { Write-Warning 'Could not confirm native process cleanup.' }
    # On timeout, close readers before disposing destinations. No build success is inferred.
    $process.Dispose()
    if ($output) { $output.Dispose() }; if ($errorOutput) { $errorOutput.Dispose() }
    foreach ($log in @($stdout, $stderr)) {
        if (Test-Path $log) {
            Write-Host "--- $log (last 40 lines; full stream retained as artifact) ---"
            Get-Content $log -Tail 40
        }
    }
}
