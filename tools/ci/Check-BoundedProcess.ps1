# Real child processes; no Rhino, network, credentials or production mutation.
$ErrorActionPreference = 'Stop'
$runner = Join-Path $PSScriptRoot 'Invoke-BoundedProcess.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('jj-process-check-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$pwsh = (Get-Command pwsh -CommandType Application).Source
try {
    $fixture = Join-Path $root 'fixture with spaces.ps1'
    @'
param([string]$Mode, [string]$Value)
if ($Mode -eq 'success') {
    [Console]::Out.WriteLine($Value)
    [Console]::Error.WriteLine('stderr fixture')
    exit 0
}
if ($Mode -eq 'volume') {
    for ($i = 0; $i -lt 5000; $i++) {
        [Console]::Out.WriteLine(('o' * 256))
        [Console]::Error.WriteLine(('e' * 256))
    }
    exit 0
}
if ($Mode -eq 'fail') { exit 23 }
if ($Mode -eq 'timeout') { Start-Sleep -Seconds 30; exit 0 }
'@ | Set-Content $fixture
    $prefix = Join-Path $root 'success'
    & $runner -FilePath $pwsh -Arguments @('-NoProfile', '-File', $fixture, 'success', 'argument with spaces') -LogPrefix $prefix -TimeoutSeconds 15
    if ((Get-Content "$prefix.log" -Raw).Trim() -cne 'argument with spaces' -or
        (Get-Content "$prefix-stderr.log" -Raw).Trim() -cne 'stderr fixture') { throw 'Argument/stream preservation failed.' }
    & $runner -FilePath $pwsh -Arguments @('-NoProfile', '-File', $fixture, 'volume') -LogPrefix (Join-Path $root 'volume') -TimeoutSeconds 30
    if ((Get-Item (Join-Path $root 'volume.log')).Length -lt 1MB -or
        (Get-Item (Join-Path $root 'volume-stderr.log')).Length -lt 1MB) { throw 'Concurrent stream capture truncated.' }
    $refused = $false
    try { & $runner -FilePath $pwsh -Arguments @('-NoProfile', '-File', $fixture, 'fail') -LogPrefix (Join-Path $root 'fail') -TimeoutSeconds 15 }
    catch { if ($_.Exception.Message -notmatch 'exited with code 23') { throw }; $refused = $true }
    if (!$refused) { throw 'Failed child was accepted.' }
    $refused = $false; $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $runner -FilePath $pwsh -Arguments @('-NoProfile', '-File', $fixture, 'timeout') -LogPrefix (Join-Path $root 'timeout') -TimeoutSeconds 3 }
    catch { if ($_.Exception.Message -notmatch 'exceeded 3s') { throw }; $refused = $true }
    if (!$refused -or $clock.Elapsed.TotalSeconds -gt 20) { throw 'Child deadline not enforced.' }
    Write-Host 'PASS: bounded process success, argument boundaries, concurrent large streams, exit-code failure and deadline refusal.'
}
finally { Remove-Item $root -Recurse -Force }
