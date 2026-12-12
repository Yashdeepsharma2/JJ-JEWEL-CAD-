[CmdletBinding()]
param(
    [string]$PublishRoot = 'out',
    [string]$OutputDirectory = 'artifacts'
)
$ErrorActionPreference = 'Stop'
[xml]$buildProperties = Get-Content (Join-Path $PSScriptRoot '../../Directory.Build.props') -Raw
$productVersion = [string]$buildProperties.Project.PropertyGroup.Version
if ($productVersion -notmatch '^\d{1,4}\.\d{1,4}\.\d{1,4}$') { throw 'Version must be a three-part numeric installer version.' }
$compilers = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe"
)
$compiler = $compilers | Where-Object { Test-Path $_ -PathType Leaf } | Select-Object -First 1
if (!$compiler) {
    Write-Output '::error title=Missing installer compiler::Install Inno Setup 6 or 7 (ISCC.exe) on the Windows runner.'
    throw 'Inno Setup compiler unavailable.'
}
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$output = (Resolve-Path $OutputDirectory).Path
$script = Join-Path $PSScriptRoot 'AppInstaller.iss'
foreach ($app in @(
    @{ Key = 'Customer'; Exe = 'JJ-JEWEL-CAD' },
    @{ Key = 'Owner'; Exe = 'JJ-JEWEL-OWNER' }
)) {
    $source = (Resolve-Path (Join-Path $PublishRoot $app.Key)).Path
    foreach ($file in @("$($app.Exe).exe", 'appsettings.json', 'deployment-defaults.json', 'LICENSE', 'LICENSES-AND-THIRD-PARTY-NOTICES.md')) {
        if (!(Test-Path (Join-Path $source $file) -PathType Leaf)) { throw "Missing installer input: $source\$file" }
    }
    $publishedVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $source "$($app.Exe).exe")).FileVersion
    $parsedVersion = $null
    if (![Version]::TryParse($publishedVersion, [ref]$parsedVersion) -or $parsedVersion.ToString(3) -cne $productVersion) {
        throw "Published EXE version does not match installer product version for $($app.Key). Re-publish with the central version before packaging."
    }
    $lines = @(& $compiler '/Qp' "/DAppKey=$($app.Key)" "/DProductVersion=$productVersion" "/DPublishDir=$source" "/O$output" $script 2>&1)
    $exitCode = $LASTEXITCODE
    $lines | ForEach-Object { Write-Output $_ }
    if ($exitCode -ne 0) {
        $message = (($lines | Select-Object -Last 15) -join "`n").Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A')
        Write-Output "::error title=Installer compilation failed::$message"
        throw "Installer compilation failed: $($app.Key)"
    }
    $setup = Join-Path $output "$($app.Exe)-Setup.exe"
    if (!(Test-Path $setup) -or (Get-Item $setup).Length -lt 1MB) { throw "Missing/invalid setup EXE: $setup" }
    Write-Output "::notice title=Compiled $($app.Key) installer::$setup ($((Get-Item $setup).Length) bytes). Installation verification follows separately."
}
