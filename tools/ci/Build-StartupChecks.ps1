# Run the native compiler outside a PowerShell output pipeline. Keep both streams
# on disk and enforce a process deadline independently of the Actions step timeout.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force out | Out-Null
$stdout = Join-Path $PWD 'out/startup-check-build.log'
$stderr = Join-Path $PWD 'out/startup-check-build-stderr.log'
$process = Start-Process -FilePath (Get-Command dotnet -CommandType Application).Source `
    -ArgumentList @('build', 'tools/JJ.JewelCad.StartupChecks/JJ.JewelCad.StartupChecks.csproj',
        '-c', 'Release', '--disable-build-servers', '-p:UseSharedCompilation=false',
        '-v:minimal', '-bl:out/startup-check-build.binlog') `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru -NoNewWindow
$clock = [System.Diagnostics.Stopwatch]::StartNew()
try {
    while (!$process.WaitForExit(10000)) {
        Write-Host "Template-check compiler PID $($process.Id): $([int]$clock.Elapsed.TotalSeconds)s elapsed (180s process deadline)."
        if ($clock.Elapsed.TotalSeconds -ge 180) {
            $process.Kill($true)
            $process.WaitForExit(10000) | Out-Null
            throw 'Template-check compiler exceeded 180 seconds; process tree stopped. Inspect startup-check-build logs/binlog.'
        }
    }
    if ($process.ExitCode -ne 0) { throw "Template-check compiler exited with code $($process.ExitCode)." }
}
finally {
    $clock.Stop()
    if (!$process.HasExited) { $process.Kill($true) }
    $process.Dispose()
    foreach ($log in @($stdout, $stderr)) {
        if (Test-Path $log) {
            Write-Host "--- $log (last 60 lines) ---"
            Get-Content $log -Tail 60
        }
    }
}
