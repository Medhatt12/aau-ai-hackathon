#requires -Version 7.0
<#
.SYNOPSIS
  Single start command for the SpacePulse stack: build, start and wait until healthy.
.DESCRIPTION
  - First runs deploy/scripts/check-image-pins.ps1 and aborts (exit 1) if any external
    image is not pinned by @sha256 digest (SEC-REQ-24, SEC-T07-01).
  - Uses `--env-file <repo>/.env` when that file exists (create it once with
    deploy/scripts/new-env.ps1). The file is never read by this script; only its
    existence is checked. Otherwise the variables must be set in the process env.
  - Without .env, fails fast if a required secret variable is missing/empty.
  - Builds the three images with `podman build` (layer cache makes rebuilds quick),
    runs `podman-compose up -d` and polls deploy/scripts/wait-healthy.ps1
    (do NOT use `up --wait`, ADR-0002). Process env values override .env values.
.PARAMETER TimeoutSeconds
  Health wait limit (default 90 s, US-001-AC1). Also bounds `podman-compose up -d`
  separately (image builds are not bounded); on expiry the current container
  status is printed and the script exits 1. A yellow warning is printed when the
  start phase (`up` -> all healthy) exceeds the 90 s budget.
.PARAMETER NoBuild
  Start from existing images: skip the image builds and do not force-recreate
  running containers (without -NoBuild, `up -d --force-recreate` is used so a
  running stack picks up the rebuilt images, DEF-002).
.EXAMPLE
  pwsh deploy/scripts/start.ps1
#>
[CmdletBinding()]
param(
    [int]$TimeoutSeconds = 90,
    [switch]$NoBuild,
    [string]$Compose = $env:SPACEPULSE_COMPOSE
)
$ErrorActionPreference = 'Stop'

# SEC-T07-01: fail fast if any external image is not digest-pinned (SEC-REQ-24).
# Output is captured (6>&1 = Write-Host stream) and shown only on failure.
$pinOutput = & (Join-Path $PSScriptRoot 'check-image-pins.ps1') 6>&1
if ($LASTEXITCODE -ne 0) {
    $pinOutput | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    Write-Host 'Aborting start: base image(s) not pinned by @sha256 digest (see deploy/README.md, Base images).' -ForegroundColor Red
    exit 1
}
Write-Host ($pinOutput | Select-Object -Last 1)

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$composeFile = Join-Path $repoRoot 'deploy' 'compose.yaml'
$envFile = Join-Path $repoRoot '.env'

$required = @(
    'MQTT_BACKEND_PASSWORD', 'MQTT_HEALTH_PASSWORD',
    'MQTT_DEVICE_PASSWORD_SIM_ORION_01', 'MQTT_DEVICE_PASSWORD_SIM_VEGA_01', 'MQTT_DEVICE_PASSWORD_SIM_LYRA_01',
    'MQTT_DEVICE_PASSWORD_SIM_NOVA_01', 'MQTT_DEVICE_PASSWORD_SIM_POLARIS_01', 'MQTT_DEVICE_PASSWORD_SIM_CYGNUS_01',
    'SPACEPULSE_DEMO_PASSWORD_EMMA', 'SPACEPULSE_DEMO_PASSWORD_BEN', 'SPACEPULSE_DEMO_PASSWORD_FELIX'
)

if (-not $Compose) {
    . (Join-Path $PSScriptRoot 'resolve-compose.ps1')
    $Compose = Resolve-PodmanCompose
    if (-not $Compose) { throw 'podman-compose not found on PATH or in the Python Scripts folders (pip install podman-compose) — or set SPACEPULSE_COMPOSE.' }
}

$composeArgs = @('-f', $composeFile)
if (Test-Path -LiteralPath $envFile -PathType Leaf) {
    Write-Host "Using env file: $envFile"
    $composeArgs += @('--env-file', $envFile)
} else {
    Write-Host 'No .env found - using the process environment.'
    $missing = @($required | Where-Object { [string]::IsNullOrEmpty([Environment]::GetEnvironmentVariable($_)) })
    if ($missing) {
        Write-Host "Missing required variable(s): $($missing -join ', ')" -ForegroundColor Red
        Write-Host 'Create .env once with: pwsh deploy/scripts/new-env.ps1'
        exit 2
    }
    $short = @($required | Where-Object { $_ -like 'SPACEPULSE_DEMO_PASSWORD_*' -and [Environment]::GetEnvironmentVariable($_).Length -lt 12 })
    if ($short) { Write-Host "Demo password(s) shorter than 12 chars: $($short -join ', ')" -ForegroundColor Red; exit 2 }
}

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$buildSeconds = 0.0
if (-not $NoBuild) {
    # Build with podman directly instead of `up --build`: podman-compose 1.6.0 on
    # Windows treats an absolute "C:\..." build context as a git URL and silently
    # drops `dockerfile:` (=> "no Containerfile found"). Same images/tags as compose.
    Push-Location $repoRoot
    try {
        foreach ($svc in 'backend', 'simulator', 'frontend') {
            $bsw = [System.Diagnostics.Stopwatch]::StartNew()
            podman build -q -f "deploy/$svc.Containerfile" -t "localhost/spacepulse-${svc}:dev" . | Out-Null
            if ($LASTEXITCODE -ne 0) { Write-Host "Image build failed: $svc (exit $LASTEXITCODE)" -ForegroundColor Red; exit 1 }
            Write-Host ("Built localhost/spacepulse-{0}:dev in {1:N1} s" -f $svc, $bsw.Elapsed.TotalSeconds)
        }
    } finally { Pop-Location }
    $buildSeconds = $sw.Elapsed.TotalSeconds
    Write-Host ("Image builds took {0:N1} s (not part of the 90 s start budget, DEF-001)" -f $buildSeconds)
}
# DEF-001: the start budget (US-001-AC1) is measured from here (`up` -> all healthy).
$startSw = [System.Diagnostics.Stopwatch]::StartNew()
# `up -d` is bounded by -TimeoutSeconds (CR-11): it waits for each
# `depends_on: service_healthy` in order and could otherwise hang forever.
# ProcessStartInfo.ArgumentList quotes paths with spaces correctly; no output
# redirection, so podman-compose writes straight to this console.
$psi = [System.Diagnostics.ProcessStartInfo]::new($Compose)
$psi.UseShellExecute = $false
# DEF-002: after a build, `up -d` would keep already-running containers on the
# old image; --force-recreate makes them use the freshly built images.
$upArgs = @('up', '-d')
if (-not $NoBuild) { $upArgs += '--force-recreate' }
foreach ($a in @($composeArgs + $upArgs)) { $psi.ArgumentList.Add([string]$a) }
$upProc = [System.Diagnostics.Process]::Start($psi)
if (-not $upProc.WaitForExit([int]([Math]::Max(1, $TimeoutSeconds) * 1000))) {
    try { $upProc.Kill($true) } catch { Write-Verbose "kill: $_" }
    Write-Host "podman-compose up did not finish within $TimeoutSeconds s - aborted. Current status:" -ForegroundColor Red
    & (Join-Path $PSScriptRoot 'wait-healthy.ps1') -Project spacepulse -TimeoutSeconds 0 | Out-Host
    Write-Host 'Inspect: podman ps -a; podman logs --tail 100 <name>  (stop with: pwsh deploy/scripts/stop.ps1)' -ForegroundColor Red
    exit 1
}
$upProc.WaitForExit()   # flush async handlers; ExitCode is reliable afterwards
if ($upProc.ExitCode -ne 0) { Write-Host "podman-compose up failed (exit $($upProc.ExitCode))" -ForegroundColor Red; exit 1 }

& (Join-Path $PSScriptRoot 'wait-healthy.ps1') -Project spacepulse -TimeoutSeconds $TimeoutSeconds
$rc = $LASTEXITCODE
$elapsed = [math]::Round($sw.Elapsed.TotalSeconds, 1)
$startElapsed = [math]::Round($startSw.Elapsed.TotalSeconds, 1)
$timing = "start $startElapsed s, builds $([math]::Round($buildSeconds, 1)) s, total $elapsed s"
if ($rc -eq 0) {
    Write-Host "SpacePulse is up ($timing): http://localhost:8080" -ForegroundColor Green
    # FEAT-014: panel runs in manual mode (default; not started when SIM_SCENARIO is set).
    # The camera bridge is never started here (US-035-AC8, BR-030a) - host-side, manual only.
    # REV-FEAT-014-c1-F07: .env is deliberately not read here (secrets), so the line is a note, not a probe.
    Write-Host 'Control panel (SIMULATED, loopback only): http://localhost:8090 (manual mode only - not started when SIM_SCENARIO is set)' -ForegroundColor Green
} else {
    Write-Host "SpacePulse did not become healthy ($timing). Inspect: podman ps -a; podman logs --tail 100 <name>" -ForegroundColor Red
}
# CR-T07-06: the 90 s start budget (US-001-AC1) covers `up` -> all healthy only.
if ($startSw.Elapsed.TotalSeconds -gt 90) {
    Write-Host "WARNING: start phase took $startElapsed s - exceeds the 90 s start budget (US-001-AC1)." -ForegroundColor Yellow
}
exit $rc
