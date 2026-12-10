[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$CompatPath,
    [string]$RhinoSystemDir = 'C:\Program Files\Rhino 8\System',
    [string]$AssemblyPath = 'src/Desktop/JJ.JewelCad.RhinoInside.Windows/bin/Release/net8.0-windows/JJ.JewelCad.RhinoInside.Windows.dll'
)
# Metadata API check using an explicitly supplied trusted McNeel Compat build.
# No tool/SDK download, license activation, arbitrary script or runtime fallback.
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Use PowerShell 7 on Windows.' }
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
Push-Location $root
try {
    $tool = (Resolve-Path -LiteralPath $CompatPath).Path
    $assembly = (Resolve-Path -LiteralPath $AssemblyPath).Path
    if ([IO.Path]::GetExtension($tool) -notin @('.exe', '.dll')) { throw 'CompatPath must name the explicitly approved Compat EXE or DLL.' }
    if ([IO.Path]::GetExtension($assembly) -notin @('.dll', '.rhp')) { throw 'Target must be a compiled managed DLL/RHP.' }
    # GetAssemblyName reads the assembly identity without loading it into Rhino.
    $targetIdentity = [Reflection.AssemblyName]::GetAssemblyName($assembly).FullName
    $toolIdentity = [Reflection.AssemblyName]::GetAssemblyName($tool)
    if ($toolIdentity.Name -ne 'Compat') { throw 'Expected the managed McNeel Compat assembly; other tools are not accepted.' }
    $references = foreach ($name in @('RhinoCommon.dll', 'RhinoWindows.dll', 'Eto.dll')) {
        $path = Join-Path $RhinoSystemDir $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required installed managed reference missing: $name" }
        $identity = [Reflection.AssemblyName]::GetAssemblyName($path)
        if ($name -eq 'RhinoCommon.dll' -and $identity.Version.Major -ne 8) { throw 'This check targets Rhino 8.' }
        (Resolve-Path -LiteralPath $path).Path
    }
    function Get-Record([string]$Path) {
        [ordered]@{ file = [IO.Path]::GetFileName($Path); sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
    }
    $inputPaths = @($tool, $assembly) + @($references)
    $before = @($inputPaths | ForEach-Object { Get-Record $_ })
    $directory = Join-Path $root 'out/rhino-compat'
    New-Item -ItemType Directory -Force $directory | Out-Null
    $reportPath = Join-Path $directory 'compatibility.json'
    if (Test-Path -LiteralPath $reportPath) { Remove-Item -LiteralPath $reportPath -Force }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    if ([IO.Path]::GetExtension($tool) -eq '.dll') {
        $start.FileName = (Get-Command dotnet -CommandType Application).Source
        $start.ArgumentList.Add($tool)
    } else {
        $start.FileName = $tool
    }
    # Upstream parses flags in this exact order. Do not enable system-assembly
    # checking against a mismatched .NET runtime or silently accept warning exits.
    $start.ArgumentList.Add('--quiet')
    $start.ArgumentList.Add('--check-access')
    $start.ArgumentList.Add($assembly)
    foreach ($reference in $references) { $start.ArgumentList.Add($reference) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $exitCode = $null
    $started = $false
    try {
        if (!$process.Start()) { throw 'Compat process did not start.' }
        $started = $true
        # Drain both streams asynchronously to avoid a full-buffer process deadlock.
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit(120000)) {
            $process.Kill($true)
            $process.WaitForExit(10000) | Out-Null
            throw 'Compat exceeded the two-minute process deadline; no pass recorded.'
        }
        $stdout.GetAwaiter().GetResult() | Set-Content (Join-Path $directory 'compat-stdout.log')
        $stderr.GetAwaiter().GetResult() | Set-Content (Join-Path $directory 'compat-stderr.log')
        $exitCode = $process.ExitCode
    }
    finally {
        if ($started -and !$process.HasExited) { $process.Kill($true) }
        $process.Dispose()
    }
    $after = @($inputPaths | ForEach-Object { Get-Record $_ })
    if (($before | ConvertTo-Json -Depth 4 -Compress) -ne ($after | ConvertTo-Json -Depth 4 -Compress)) {
        throw 'Tool/target/reference changed during the check; result rejected.'
    }
    [ordered]@{
        schemaVersion = 1
        targetIdentity = $targetIdentity
        toolIdentity = $toolIdentity.FullName
        reviewedSource = 'https://github.com/mcneel/compat/tree/21d97b006a7e66b44597ed6b360d42c95062660d'
        # A locally supplied tool is hashed, NOT claimed to be built from that source revision.
        inputs = $before
        exitCode = $exitCode
        selectedManagedApiCheckPassed = ($exitCode -eq 0)
        checkAccess = $true
        scope = 'Direct managed references against RhinoCommon, RhinoWindows and Eto only.'
        limitations = 'Unspecified dependency scopes may be skipped by upstream. No transitive, PInvoke, native ABI, WPF interaction, licensing or Customer .NET 10 runtime validation.'
    } | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $reportPath
    if ($exitCode -ne 0) { throw "Compat returned $exitCode (including warnings is a failure); inspect out/rhino-compat. No compatibility pass recorded." }
    Write-Host 'Selected direct managed API/access check passed. This is NOT complete runtime or plugin compatibility validation.'
}
finally {
    Pop-Location
}
