[CmdletBinding(DefaultParameterSetName = 'Runtime')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Runtime')]
    [switch]$AcknowledgeLicensedRuntime,
    [Parameter(Mandatory = $true, ParameterSetName = 'Compile')]
    [switch]$CompileOnly,
    [string]$RhinoSystemDir = 'C:\Program Files\Rhino 8\System'
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Use PowerShell 7 on a licensed Windows x64 machine.' }
if (!$CompileOnly -and !$AcknowledgeLicensedRuntime) { throw 'Explicit licensed-runtime acknowledgement is required.' }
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
    $trx = Join-Path $result 'rhino-checks.trx'
    $assemblies = foreach ($file in @('RhinoCommon.dll', 'RhinoWindows.dll', 'RhinoLibrary.dll')) {
        $path = Join-Path $RhinoSystemDir $file
        [ordered]@{ file = $file; version = [Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion; sha256 = (Get-FileHash $path -Algorithm SHA256).Hash }
    }
    $sourceSha = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Cannot bind native evidence to source revision.' }
    [ordered]@{
        schema = 1; sourceSha = $sourceSha; sourceModified = [bool](& git status --porcelain)
        requestedAtUtc = [DateTimeOffset]::UtcNow.ToString('O'); compileOnly = [bool]$CompileOnly
        runtimeRequested = [bool]$AcknowledgeLicensedRuntime; outcome = 'requested-not-yet-verified'
        os = [Runtime.InteropServices.RuntimeInformation]::OSDescription
        architecture = [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString()
        processors = [Environment]::ProcessorCount; dotnet = @(& dotnet --list-sdks); assemblies = @($assemblies)
        scope = 'Synthetic native fixtures; not same-EXE UI/IPC or manufacturing acceptance. No host name, username, credentials or model paths.'
    } | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $result 'run-environment.json')

    # Invalidate previous runtime evidence before compilation, including compile-only requests.
    if (Test-Path $trx) { Remove-Item -LiteralPath $trx -Force }
    # Build/discovery prerequisites are checked before any native test process is launched.
    & dotnet build tools/JJ.JewelCad.RhinoChecks/JJ.JewelCad.RhinoChecks.csproj -c Release `
        "-p:RhinoSystemDir=$RhinoSystemDir" --disable-build-servers -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Native adapter/test compilation failed; no tests started.' }
    # Default desktop publishing excludes these projects. Compile the real plugin and
    # same-EXE composition explicitly; do not mistake a portable build for this gate.
    & dotnet build src/Rhino/JJ.JewelCad.RhinoPlugin/JJ.JewelCad.RhinoPlugin.csproj -c Release `
        "-p:RhinoSystemDir=$RhinoSystemDir" --disable-build-servers -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Native plugin compilation failed; no tests started.' }
    & dotnet build src/Desktop/JJ.JewelCad.Customer/JJ.JewelCad.Customer.csproj -c Release `
        "-p:RhinoSystemDir=$RhinoSystemDir" -p:EnableExperimentalRhinoInside=true `
        --disable-build-servers -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Same-EXE Customer composition compilation failed; no tests started.' }
    if ($CompileOnly) {
        Write-Host 'Compile-only passed. Rhino runtime/license and native tests were NOT started by this script.'
        return
    }
    # Licensing remains the operator's responsibility. Do not retain stale results as evidence.
    & dotnet test tools/JJ.JewelCad.RhinoChecks/JJ.JewelCad.RhinoChecks.csproj -c Release `
        "-p:RhinoSystemDir=$RhinoSystemDir" --no-build --no-restore --logger 'trx;LogFileName=rhino-checks.trx' `
        --results-directory $result --blame-hang --blame-hang-timeout 3m
    if ($LASTEXITCODE -ne 0) { throw 'Native Rhino compilation/tests failed. Do not report the adapter as validated.' }
    if (!(Test-Path $trx -PathType Leaf)) { throw 'Native test result file missing.' }
    . (Join-Path $PSScriptRoot 'NativeResultPolicy.ps1')
    Assert-JJNativeTestResults -Path $trx
    Write-Host 'Native checks passed. This is NOT interactive WPF, Customer .NET 10 runtime, bridge or manufacturing certification.'
}
finally {
    Pop-Location
}
