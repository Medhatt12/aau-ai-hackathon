#requires -Version 7.0
<#
.SYNOPSIS
  Stop and remove the SpacePulse stack containers (named volumes with SQLite and
  broker data are kept). Use -Volumes to also delete the project's volumes.
.EXAMPLE
  pwsh deploy/scripts/stop.ps1
#>
[CmdletBinding()]
param(
    [switch]$Volumes,
    [string]$Compose = $env:SPACEPULSE_COMPOSE
)
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$composeFile = Join-Path $repoRoot 'deploy' 'compose.yaml'
if (-not $Compose) {
    . (Join-Path $PSScriptRoot 'resolve-compose.ps1')
    $Compose = Resolve-PodmanCompose
    if (-not $Compose) { throw 'podman-compose not found on PATH or in the Python Scripts folders (pip install podman-compose) — or set SPACEPULSE_COMPOSE.' }
}

# `down` needs no secrets; interpolation of empty variables is harmless here.
$downArgs = @('-f', $composeFile, 'down') + $(if ($Volumes) { @('-v') } else { @() })
& $Compose @downArgs
exit $LASTEXITCODE
