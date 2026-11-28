#requires -Version 7.0
<#
.SYNOPSIS
  Poll until every container of the compose project is healthy (ADR-0002: do not
  use `up --wait`). Optionally also wait for HTTP URLs to return 2xx.
.PARAMETER Project
  Compose project name (default: spacepulse).
.PARAMETER TimeoutSeconds
  Overall timeout (default: 90, US-001-AC1).
.PARAMETER Url
  Optional URL(s) that must answer 2xx, e.g. http://localhost:8080/health/ready
.EXAMPLE
  pwsh deploy/scripts/wait-healthy.ps1
  pwsh deploy/scripts/wait-healthy.ps1 -Url http://localhost:8080/health/ready
#>
[CmdletBinding()]
param(
    [string]$Project = 'spacepulse',
    [int]$TimeoutSeconds = 90,
    [string[]]$Url = @(),
    [int]$IntervalSeconds = 2
)
$ErrorActionPreference = 'Stop'

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$last = ''

function Get-ProjectStatus {
    $names = @(podman ps -a --filter "label=com.docker.compose.project=$Project" --format '{{.Names}}' 2>$null |
        Where-Object { $_ })
    foreach ($n in $names) {
        $fmt = '{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}'
        $s = (podman inspect --format $fmt $n 2>$null) -split '\|'
        $state = $s[0]; $health = if ($s.Count -gt 1) { $s[1] } else { '' }
        # Containers without a healthcheck count as ready when running.
        $ok = if ($health) { $health -eq 'healthy' } else { $state -eq 'running' }
        [pscustomobject]@{ Name = $n; State = $state; Health = $(if ($health) { $health } else { 'none' }); Ready = $ok }
    }
}

function Test-Url([string]$u) {
    try {
        $r = Invoke-WebRequest -Uri $u -TimeoutSec 3 -SkipHttpErrorCheck -UseBasicParsing
        return ($r.StatusCode -ge 200 -and $r.StatusCode -lt 300), "$($r.StatusCode)"
    } catch { return $false, 'unreachable' }
}

while ($true) {
    $status = @(Get-ProjectStatus)
    $urlStatus = foreach ($u in $Url) { $ok, $code = Test-Url $u; [pscustomobject]@{ Url = $u; Ready = $ok; Code = $code } }

    $summary = (@($status | ForEach-Object { "$($_.Name)=$($_.State)/$($_.Health)" }) +
        @($urlStatus | ForEach-Object { "$($_.Url)=$($_.Code)" })) -join ' '
    if (-not $summary) { $summary = "no containers for project '$Project'" }
    $elapsed = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    if ($summary -ne $last) { Write-Host ("[{0,5}s] {1}" -f $elapsed, $summary); $last = $summary }

    $allReady = $status.Count -gt 0 -and -not ($status | Where-Object { -not $_.Ready }) -and
        -not ($urlStatus | Where-Object { -not $_.Ready })
    if ($allReady) {
        Write-Host "All $($status.Count) container(s)$(if ($Url) { " and $($Url.Count) URL(s)" }) healthy after $elapsed s."
        exit 0
    }
    if ($sw.Elapsed.TotalSeconds -ge $TimeoutSeconds) {
        Write-Host "TIMEOUT after $elapsed s (limit $TimeoutSeconds s). Not ready:" -ForegroundColor Red
        if ($status.Count -eq 0) { Write-Host "  no containers found for project '$Project'" }
        $status | Where-Object { -not $_.Ready } | ForEach-Object { Write-Host "  $($_.Name): state=$($_.State) health=$($_.Health)  -> podman logs $($_.Name)" }
        $urlStatus | Where-Object { -not $_.Ready } | ForEach-Object { Write-Host "  $($_.Url): $($_.Code)" }
        exit 1
    }
    Start-Sleep -Seconds $IntervalSeconds
}
