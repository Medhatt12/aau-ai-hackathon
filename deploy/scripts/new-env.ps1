#requires -Version 7.0
<#
.SYNOPSIS
  Create .env from .env.example, filling every empty *_PASSWORD variable with a
  random strong password. Passwords are never printed.
.PARAMETER Force
  Overwrite an existing .env (all passwords are regenerated).
.PARAMETER Template
  Template path (default: <repo>/.env.example).
.PARAMETER OutFile
  Output path (default: <repo>/.env).
.EXAMPLE
  pwsh deploy/scripts/new-env.ps1
#>
[CmdletBinding()]
param(
    [switch]$Force,
    [string]$Template,
    [string]$OutFile
)
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$example = if ($Template) { $Template } else { Join-Path $repoRoot '.env.example' }
$target = if ($OutFile) { $OutFile } else { Join-Path $repoRoot '.env' }

if (-not (Test-Path $example)) { throw "Missing $example" }
if ((Test-Path $target) -and -not $Force) {
    Write-Host ".env already exists at $target - leaving it unchanged (use -Force to regenerate)."
    exit 0
}

# 32 chars from an unambiguous alphanumeric set (~190 bits); safe in shells, URLs and .env.
$alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'.ToCharArray()
function New-Password([int]$Length = 32) {
    $chars = for ($i = 0; $i -lt $Length; $i++) {
        $alphabet[[System.Security.Cryptography.RandomNumberGenerator]::GetInt32($alphabet.Length)]
    }
    -join $chars
}

$generated = 0
$lines = foreach ($line in Get-Content -LiteralPath $example) {
    if ($line -match '^\s*([A-Z0-9_]+_PASSWORD(_[A-Z0-9_]+)?)\s*=\s*$') {
        $generated++
        "$($Matches[1])=$(New-Password)"
    } else {
        $line
    }
}

# LF line endings, UTF-8 without BOM (read by podman-compose and POSIX shells).
[System.IO.File]::WriteAllText($target, (($lines -join "`n") + "`n"), [System.Text.UTF8Encoding]::new($false))
Write-Host "Created $target with $generated generated password(s) (values not shown)."
