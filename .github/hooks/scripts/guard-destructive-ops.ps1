# Copilot preToolUse hook: deny force-push, ask before other destructive shell commands.
# Contract: https://docs.github.com/en/copilot/reference/hooks-reference (preToolUse decision control).
# preToolUse command hooks are fail-closed on errors, so this script must never throw:
# any unexpected input results in "{}" (default permission flow).
$ErrorActionPreference = 'Stop'
try {
    $raw = [Console]::In.ReadToEnd()
    $evt = $raw | ConvertFrom-Json
    if ($evt.toolName -notin @('bash', 'powershell')) { Write-Output '{}'; exit 0 }

    $args_ = $evt.toolArgs
    if ($args_ -is [string]) { try { $args_ = $args_ | ConvertFrom-Json } catch { } }
    $cmd = if ($args_ -and $args_.PSObject.Properties['command']) { [string]$args_.command } else { [string]$raw }

    $deny = @(
        @{ p = 'git\s+push\b.*(\s--force\b|\s--force-with-lease\b|\s-f\b|\s\+\S)'; r = 'Force-push is prohibited by repository policy (docs/engineering/git-collaboration.md).' }
    )
    $ask = @(
        @{ p = 'git\s+reset\s+.*--hard'; r = 'git reset --hard discards changes.' },
        @{ p = 'git\s+clean\s+-\w*f'; r = 'git clean -f deletes untracked files.' },
        @{ p = 'git\s+(checkout|restore)\s+(--\s+)?\.(\s|$)'; r = 'Discards all working-tree changes.' },
        @{ p = 'git\s+branch\s+.*-D\b'; r = 'Force-deletes a branch.' },
        @{ p = 'git\s+push\b.*\s(--delete|-d)\b'; r = 'Deletes a remote branch or tag.' },
        @{ p = 'git\s+stash\s+(drop|clear)'; r = 'Discards stashed changes.' },
        @{ p = 'git\s+(rebase|filter-branch|filter-repo)\b'; r = 'Rewrites history.' },
        @{ p = 'git\s+(commit|push|merge|tag)\b'; r = 'Commit/push/merge/tag.' },
        @{ p = 'dotnet\s+ef\s+database\s+drop'; r = 'Drops a database.' },
        @{ p = '\bdrop\s+(table|database|schema)\b'; r = 'Destructive SQL.' },
        @{ p = '(docker|podman)\s+(system|volume|image|container|pod)\s+prune'; r = 'Container prune deletes data.' },
        @{ p = 'podman\s+(system\s+reset|machine\s+(rm|reset))'; r = 'Resets Podman storage or removes the Podman machine.' },
        @{ p = '(docker|podman)\s+volume\s+rm\b'; r = 'Removes a container volume (data loss).' },
        @{ p = '(docker|podman)[\s-]+compose\s+down\b.*(\s-v\b|--volumes)'; r = 'Removes compose volumes (data loss).' },
        @{ p = '\brm\s+-\w*(rf|fr)\w*\b'; r = 'Recursive forced delete.' },
        @{ p = 'Remove-Item\b.*-Recurse'; r = 'Recursive delete.' }
    )
    foreach ($rule in $deny) {
        if ($cmd -match $rule.p) {
            @{ permissionDecision = 'deny'; permissionDecisionReason = $rule.r } | ConvertTo-Json -Compress
            exit 0
        }
    }
    foreach ($rule in $ask) {
        if ($cmd -match $rule.p) {
            @{ permissionDecision = 'ask'; permissionDecisionReason = "Repository policy: $($rule.r) Requires explicit human authorization." } | ConvertTo-Json -Compress
            exit 0
        }
    }
    Write-Output '{}'
    exit 0
}
catch {
    Write-Output '{}'
    exit 0
}
