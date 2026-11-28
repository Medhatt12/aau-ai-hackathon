<#
.SYNOPSIS
  Returns the full path of the podman-compose executable, or $null.
.DESCRIPTION
  Lookup order: PATH, then the Scripts folders of the installed Python
  (system and per-user), where `pip install podman-compose` places it on Windows.
#>
function Resolve-PodmanCompose {
    $cmd = Get-Command podman-compose -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $pythons = @('py', 'python', 'python3') | ForEach-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
    if (-not $pythons) { return $null }

    $probe = "import sysconfig, os; print(sysconfig.get_path('scripts')); print(sysconfig.get_path('scripts', os.name + '_user'))"
    $dirs = & $pythons.Source -c $probe 2>$null
    foreach ($dir in $dirs) {
        foreach ($name in 'podman-compose.exe', 'podman-compose') {
            $candidate = Join-Path $dir $name
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        }
    }
    return $null
}
