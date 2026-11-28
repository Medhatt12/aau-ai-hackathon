<#
.SYNOPSIS
  Returns the full path of the podman-compose executable, or $null.
.DESCRIPTION
  Lookup order: PATH, then the Scripts folders (system and per-user) of every installed
  Python interpreter found as `py`, `python` or `python3`, where `pip install podman-compose`
  places it on Windows. Robust by design (CR-T07-04) so callers can show their friendly
  "podman-compose not found" message instead of an exception:
    - every candidate interpreter is tried, not just the first one;
    - Microsoft Store alias stubs under ...\WindowsApps\ are skipped (they open the Store);
    - an interpreter that fails (non-zero $LASTEXITCODE, or throws) is skipped;
    - empty / non-existent Scripts directories are ignored.
#>
function Resolve-PodmanCompose {
    $cmd = Get-Command podman-compose -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }

    # Print the scripts dir of the default scheme and of the user scheme (if the scheme exists).
    $probe = "import sysconfig, os; n = sysconfig.get_scheme_names(); u = os.name + '_user'; print(sysconfig.get_path('scripts')); print(sysconfig.get_path('scripts', u) if u in n else '')"
    $seen = @{}
    foreach ($name in 'py', 'python', 'python3') {
        foreach ($py in @(Get-Command $name -CommandType Application -All -ErrorAction SilentlyContinue)) {
            $exe = $py.Source
            if (-not $exe -or $seen.ContainsKey($exe)) { continue }
            $seen[$exe] = $true
            if ($exe -match '[\\/]WindowsApps[\\/]') { continue }
            try {
                $global:LASTEXITCODE = 0
                $dirs = @(& $exe -c $probe 2>$null)
                if ($LASTEXITCODE -ne 0) { continue }
            } catch {
                Write-Verbose "Resolve-PodmanCompose: $exe failed: $_"
                continue
            }
            foreach ($dir in $dirs) {
                $dir = "$dir".Trim()
                if (-not $dir -or -not (Test-Path -LiteralPath $dir -PathType Container)) { continue }
                foreach ($exeName in 'podman-compose.exe', 'podman-compose') {
                    $candidate = Join-Path $dir $exeName
                    if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
                }
            }
        }
    }
    return $null
}
