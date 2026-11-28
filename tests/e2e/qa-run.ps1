#requires -Version 7.0
<#
.SYNOPSIS
  QA runner (ITER-01-T05): runs E2E/API checks with throw-away demo passwords, without ever reading .env.
.DESCRIPTION
  In THIS process only:
    1. generates three random 28-char passwords (letters + digits, suffix 'aA1!') and sets
       SPACEPULSE_DEMO_PASSWORD_EMMA / _BEN / _FELIX as process environment variables
       (never printed, logged or written to disk);
    2. restarts the stack from existing images (deploy/scripts/stop.ps1; start.ps1 -NoBuild) — process env
       overrides .env, the backend re-hashes the demo users at start;
    3. runs -Run (PowerShell code, e.g. "npx playwright test") from tests/e2e with those variables.
  Afterwards the stack keeps the random passwords. Restore the operator's passwords from a NEW process
  without these variables:  pwsh deploy/scripts/stop.ps1; pwsh deploy/scripts/start.ps1 -NoBuild
.EXAMPLE
  pwsh tests/e2e/qa-run.ps1 -Run 'npx playwright test specs/booking-api.spec.ts'
#>
param(
  [Parameter(Mandatory)][string]$Run,
  [int]$TimeoutSeconds = 300
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$node = Join-Path $env:LOCALAPPDATA 'node-lts\node-v24.22.3-win-x64'
if (Test-Path $node) { $env:PATH = "$node;$env:PATH" }

function New-DemoPassword {
  $chars = [char[]](@(48..57) + @(65..90) + @(97..122))
  (-join (1..28 | ForEach-Object { $chars[[System.Security.Cryptography.RandomNumberGenerator]::GetInt32($chars.Length)] })) + 'aA1!'
}
$env:SPACEPULSE_DEMO_PASSWORD_EMMA = New-DemoPassword
$env:SPACEPULSE_DEMO_PASSWORD_BEN = New-DemoPassword
$env:SPACEPULSE_DEMO_PASSWORD_FELIX = New-DemoPassword

Write-Host "[qa-run] restarting stack with QA demo passwords ($(Get-Date -Format o))"
& pwsh (Join-Path $repo 'deploy/scripts/stop.ps1') | Out-Null
& pwsh (Join-Path $repo 'deploy/scripts/start.ps1') -NoBuild -TimeoutSeconds $TimeoutSeconds
if ($LASTEXITCODE -ne 0) { throw "start.ps1 failed with exit code $LASTEXITCODE" }

Push-Location $PSScriptRoot
try {
  Write-Host "[qa-run] running: $Run ($(Get-Date -Format o))"
  Invoke-Expression $Run
  $code = $LASTEXITCODE
  Write-Host "[qa-run] done ($(Get-Date -Format o)), last exit code $code"
  exit $code
}
finally {
  Pop-Location
}
