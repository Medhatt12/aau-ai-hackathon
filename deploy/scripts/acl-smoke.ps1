#requires -Version 7.0
<#
.SYNOPSIS
  Automated broker ACL smoke test against the running compose broker (SEC-REQ-13).
.DESCRIPTION
  1. Runs deploy/scripts/acl-smoke-inner.sh inside the broker container
     (podman exec; credentials are read from the container env, never on the host):
     (a) anonymous / wrong password refused, (b) device -> own status delivered to
     backend, (c) device -> other device's telemetry/status NOT delivered,
     (d) device cannot receive other device's cmd (owner does), (e) backend reads +/status, +/telemetry,
     command/ack path (US-021, SEC-I4-01): (f) device -> own ack delivered to backend, -> other
     device's ack NOT delivered, (g) device cannot publish any cmd (other's or own; observer-based
     plus MQTT v5 "Not authorized" PUBACK reason code, with accepted-publish controls), (h) device cannot read other device's ack (direct or +/ack); backend reads +/ack.
     The broker forces client id = username (SEC-03), so the running backend and
     simulator containers are stopped during the test and started again afterwards.
  2. Network path: a throwaway eclipse-mosquitto client container on the compose
     network connects anonymously to `broker:1883` and must be refused.
  Exit code 0 only if every check passes.
.EXAMPLE
  pwsh deploy/scripts/acl-smoke.ps1
#>
[CmdletBinding()]
param(
    [string]$Project = 'spacepulse',
    [switch]$SkipNetworkClient,
    [switch]$NoQuiesce
)
$ErrorActionPreference = 'Stop'

$ctr = @(podman ps --filter "label=com.docker.compose.project=$Project" --filter 'label=com.docker.compose.service=broker' `
        --filter 'status=running' --format '{{.Names}}' | Where-Object { $_ }) | Select-Object -First 1
if (-not $ctr) { Write-Host "FAIL broker container of project '$Project' is not running" -ForegroundColor Red; exit 1 }
Write-Host "Broker container: $ctr"

# use_username_as_clientid (SEC-03): smoke clients log in as spacepulse-backend,
# sim-orion-01 and sim-vega-01. Live backend/simulator connections with the same
# usernames would kick (and be kicked by) the smoke clients, so stop them for the
# duration of the test and start them again afterwards (they reconnect and
# re-subscribe on start). -NoQuiesce skips this (only safe without those services).
$quiesced = @()
if (-not $NoQuiesce) {
    foreach ($svc in 'simulator', 'backend') {
        $quiesced += @(podman ps --filter "label=com.docker.compose.project=$Project" --filter "label=com.docker.compose.service=$svc" `
                --filter 'status=running' --format '{{.Names}}' | Where-Object { $_ })
    }
    if ($quiesced) {
        Write-Host "Stopping for the smoke (same MQTT usernames): $($quiesced -join ', ')"
        podman stop -t 10 @quiesced | Out-Null
    }
}

try {
# Ship the inner script as base64 (avoids CRLF / quoting issues across Windows -> WSL -> container).
$inner = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'acl-smoke-inner.sh')) -replace "`r", ''
$b64 = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($inner))
podman exec $ctr sh -c "echo $b64 | base64 -d > /tmp/acl-smoke.sh && sh /tmp/acl-smoke.sh; rc=`$?; rm -f /tmp/acl-smoke.sh; exit `$rc"
$rc = $LASTEXITCODE

if (-not $SkipNetworkClient) {
    $image = podman inspect --format '{{.ImageName}}' $ctr
    $net = (podman inspect --format '{{range $k, $v := .NetworkSettings.Networks}}{{$k}} {{end}}' $ctr).Trim().Split(' ')[0]
    $out = podman run --rm --network $net $image mosquitto_pub -h broker -p 1883 -t 'spacepulse/v1/aau/devices/sim-orion-01/status' -m anon -q 1 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host "PASS (a) anonymous connect from client container on network '$net' to broker:1883 refused ($(@($out)[0]))"
    } else {
        Write-Host "FAIL (a) anonymous connect from client container on network '$net' ACCEPTED" -ForegroundColor Red
        $rc = 1
    }
}
} finally {
    if ($quiesced) {
        # Start order: backend first (re-subscribes), then simulator.
        [array]::Reverse($quiesced)
        Write-Host "Restarting: $($quiesced -join ', ')"
        podman start @quiesced | Out-Null
    }
}

if ($rc -eq 0) { Write-Host 'ACL SMOKE: ALL PASS' -ForegroundColor Green } else { Write-Host 'ACL SMOKE: FAILED' -ForegroundColor Red }
exit $rc
