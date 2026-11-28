#requires -Version 7.0
<#
.SYNOPSIS
  Fails (exit 1) if any external container image is not pinned by digest (SEC-REQ-24 / SEC-09, SEC-T07-01).
.DESCRIPTION
  Scans, by default, deploy/*.Containerfile and deploy/compose.yaml for image references:
    - Containerfile `ARG <NAME>_IMAGE=<default>`  -> the default must be pinned
    - Containerfile `FROM <image>`                -> pinned, unless it is `scratch`, an earlier
                                                     build stage, or `${ARG}`/`$ARG` of a checked
                                                     *_IMAGE ARG with a default
    - Containerfile `COPY --from=<image>`         -> same rule as FROM (stage names/indexes are fine)
    - compose `image: <image>`                    -> pinned
  "Pinned" means the reference contains `@sha256:` followed by 64 hex characters.
  Locally built images `localhost/spacepulse-*` are ignored (never pulled).
  Prints one line per reference (OK / UNPINNED / UNRESOLVED) and a summary.
  Exit codes: 0 all pinned, 1 at least one violation, 2 no input files found.
.PARAMETER Path
  Files to scan (default: deploy/*.Containerfile + deploy/compose.yaml). Files whose name
  does not end in .yaml/.yml are treated as Containerfiles.
.EXAMPLE
  pwsh deploy/scripts/check-image-pins.ps1
#>
[CmdletBinding()]
param([string[]]$Path)
$ErrorActionPreference = 'Stop'

$deployDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Path) {
    $Path = @(Get-ChildItem -LiteralPath $deployDir -Filter '*.Containerfile' -File | ForEach-Object FullName) +
            @(Join-Path $deployDir 'compose.yaml')
}
$files = @($Path | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
if (-not $files) { Write-Host 'check-image-pins: no input files found.' -ForegroundColor Red; exit 2 }

$pinned = '@sha256:[0-9a-fA-F]{64}(\s|$)'
$local = '^localhost/spacepulse-[^/\s]+$'
$violations = 0
$checked = 0

function Report([string]$file, [int]$line, [string]$kind, [string]$ref, [string]$status) {
    $script:checked++
    if ($status -ne 'OK') { $script:violations++ }
    $color = if ($status -eq 'OK') { 'Gray' } else { 'Red' }
    Write-Host ('{0,-10} {1}:{2} {3} {4}' -f $status, (Split-Path $file -Leaf), $line, $kind, $ref) -ForegroundColor $color
}
function Test-Ref([string]$ref) {
    if ($ref -match $local) { return 'OK' }
    if ("$ref " -match $pinned) { return 'OK' }
    return 'UNPINNED'
}

foreach ($file in $files) {
    $lines = Get-Content -LiteralPath $file
    if ($file -match '\.ya?ml$') {
        for ($i = 0; $i -lt $lines.Count; $i++) {
            $m = [regex]::Match($lines[$i], '^\s*-?\s*image:\s*["'']?([^"''#\s]+)')
            if (-not $m.Success) { continue }
            $ref = $m.Groups[1].Value
            # An image chosen by a variable cannot be verified statically.
            $status = if ($ref -match '\$') { 'UNRESOLVED' } else { Test-Ref $ref }
            Report $file ($i + 1) 'image:' $ref $status
        }
        continue
    }
    # Containerfile
    $imageArgs = @{}   # ARG name -> default (only *_IMAGE ARGs with a default)
    $stages = New-Object System.Collections.Generic.HashSet[string] ([StringComparer]::OrdinalIgnoreCase)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $text = $lines[$i]
        $m = [regex]::Match($text, '^\s*ARG\s+([A-Za-z0-9_]*_IMAGE)\s*=\s*["'']?([^"''\s]*)', 'IgnoreCase')
        if ($m.Success) {
            $imageArgs[$m.Groups[1].Value] = $m.Groups[2].Value
            Report $file ($i + 1) "ARG $($m.Groups[1].Value)" $m.Groups[2].Value (Test-Ref $m.Groups[2].Value)
            continue
        }
        $ref = $null; $kind = $null
        $m = [regex]::Match($text, '^\s*FROM\s+(?:--\S+\s+)*(\S+)(?:\s+AS\s+(\S+))?', 'IgnoreCase')
        if ($m.Success) { $ref = $m.Groups[1].Value; $kind = 'FROM'; $stage = $m.Groups[2].Value }
        else {
            $m = [regex]::Match($text, '^\s*COPY\s+.*--from=(\S+)', 'IgnoreCase')
            if ($m.Success) { $ref = $m.Groups[1].Value; $kind = 'COPY --from'; $stage = '' }
        }
        if (-not $ref) { continue }
        $status = 'OK'
        $vm = [regex]::Match($ref, '^\$\{?([A-Za-z0-9_]+)\}?$')
        if ($vm.Success) {
            # Must be a checked *_IMAGE ARG with a (non-empty) default; its pin was reported above.
            if (-not $imageArgs.ContainsKey($vm.Groups[1].Value) -or -not $imageArgs[$vm.Groups[1].Value]) { $status = 'UNRESOLVED' }
        } elseif ($ref -match '\$') {
            $status = 'UNRESOLVED'
        } elseif ($ref -ieq 'scratch' -or $stages.Contains($ref) -or ($kind -eq 'COPY --from' -and $ref -match '^\d+$')) {
            $status = 'OK'
        } else {
            $status = Test-Ref $ref
        }
        Report $file ($i + 1) $kind $ref $status
        if ($stage) { [void]$stages.Add($stage) }
    }
}

if ($violations) {
    Write-Host "check-image-pins: $violations of $checked image reference(s) not pinned by @sha256 digest (SEC-REQ-24). See deploy/README.md 'Base images'." -ForegroundColor Red
    exit 1
}
Write-Host "check-image-pins: all $checked image reference(s) pinned (or local spacepulse-*)." -ForegroundColor Green
exit 0
