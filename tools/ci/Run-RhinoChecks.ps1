[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [switch]$AcknowledgeLicensedRuntime,
    [string]$RhinoSystemDir = 'C:\Program Files\Rhino 8\System'
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Use PowerShell 7 on a licensed Windows x64 machine.' }
if (!$AcknowledgeLicensedRuntime) { throw 'Explicit licensed-runtime acknowledgement is required.' }
foreach ($name in @('RhinoCommon.dll', 'RhinoWindows.dll', 'RhinoLibrary.dll')) {
    if (!(Test-Path (Join-Path $RhinoSystemDir $name) -PathType Leaf)) { throw "Installed Rhino SDK/runtime file missing: $name" }
}
$version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $RhinoSystemDir 'RhinoCommon.dll'))
if ($version.FileMajorPart -ne 8) { throw 'These native checks target Rhino 8 only.' }
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
Push-Location $root
try {
    $result = Join-Path $root 'out/rhino-checks'
    New-Item -ItemType Directory -Force $result | Out-Null
    # The test host, runtime and license are managed by the operator, not downloaded/copied into Git.
    & dotnet test tools/JJ.JewelCad.RhinoChecks/JJ.JewelCad.RhinoChecks.csproj -c Release `
        "-p:RhinoSystemDir=$RhinoSystemDir" --logger 'trx;LogFileName=rhino-checks.trx' `
        --results-directory $result --blame-hang --blame-hang-timeout 3m
    if ($LASTEXITCODE -ne 0) { throw 'Native Rhino compilation/tests failed. Do not report the adapter as validated.' }
    Write-Host 'Native checks passed. This is NOT interactive WPF, Customer .NET 10 runtime, bridge or manufacturing certification.'
}
finally {
    Pop-Location
}
