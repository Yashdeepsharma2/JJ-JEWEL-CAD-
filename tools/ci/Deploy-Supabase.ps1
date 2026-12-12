[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('bowmmzebrshmqzqopjgb')]
    [string]$ProjectRef,
    [switch]$Apply
)

# Run in a trusted deployment environment with the official Supabase CLI installed.
# SUPABASE_ACCESS_TOKEN and SUPABASE_DB_PASSWORD belong in secret storage, never Git.
# This intentionally does not rotate signing keys, reset Owner passwords, or seed customers.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
Push-Location $root
try {
    if (-not (Get-Command supabase -ErrorAction SilentlyContinue)) {
        throw 'Install the official Supabase CLI before deployment.'
    }
    if (-not $env:SUPABASE_ACCESS_TOKEN -or -not $env:SUPABASE_DB_PASSWORD) {
        throw 'Deployment requires SUPABASE_ACCESS_TOKEN and SUPABASE_DB_PASSWORD from secure secret storage.'
    }
    & supabase link --project-ref $ProjectRef
    if ($LASTEXITCODE -ne 0) { throw 'Supabase link failed; nothing else will be attempted.' }
    # Default mode is preview only. Do not mark migrations applied without executing them.
    & supabase db push --linked --dry-run
    if ($LASTEXITCODE -ne 0) { throw 'Migration preview failed.' }
    if (-not $Apply) {
        Write-Host 'Preview complete. No migrations or functions deployed. Use -Apply after review.'
        return
    }
    & supabase db push --linked
    if ($LASTEXITCODE -ne 0) { throw 'Migration deployment failed; function deployment stopped.' }
    & supabase functions deploy license-api --project-ref $ProjectRef
    if ($LASTEXITCODE -ne 0) { throw 'license-api deployment failed.' }
    & supabase functions deploy publish-component --project-ref $ProjectRef
    if ($LASTEXITCODE -ne 0) { throw 'publish-component deployment failed.' }
    & supabase functions deploy project-api --project-ref $ProjectRef
    if ($LASTEXITCODE -ne 0) { throw 'project-api deployment failed.' }
    Write-Host 'Schema and function deployment commands completed. Signing secret, public client config, RLS and end-to-end license verification still require separate validation.'
}
finally {
    Pop-Location
}
