#!/usr/bin/env bash
# Copilot preToolUse hook: deny force-push, ask before other destructive shell commands.
# Contract: https://docs.github.com/en/copilot/reference/hooks-reference (preToolUse decision control).
# preToolUse command hooks are fail-closed on errors, so this script always exits 0 and
# prints "{}" (default permission flow) when it has no decision.
input="$(cat 2>/dev/null || true)"

if ! printf '%s' "$input" | grep -Eq '"toolName"[[:space:]]*:[[:space:]]*"(bash|powershell)"'; then
  printf '{}'
  exit 0
fi

match() { printf '%s' "$input" | grep -Eiq -- "$1"; }

decide() { # $1 decision, $2 reason (must not contain double quotes)
  printf '{"permissionDecision":"%s","permissionDecisionReason":"%s"}' "$1" "$2"
  exit 0
}

S='[[:space:]]'
if match "git${S}+push.*${S}(--force|--force-with-lease|-f)([[:space:]]|\"|$)"; then
  decide deny "Force-push is prohibited by repository policy (docs/engineering/git-collaboration.md)."
fi

ask() { decide ask "Repository policy: $1 Requires explicit human authorization."; }
match "git${S}+reset${S}.*--hard"                       && ask "git reset --hard discards changes."
match "git${S}+clean${S}+-[a-z]*f"                      && ask "git clean -f deletes untracked files."
match "git${S}+(checkout|restore)${S}+(--${S}+)?\.([[:space:]]|\"|$)" && ask "Discards all working-tree changes."
match "git${S}+branch${S}.*-D([[:space:]]|\"|$)"        && ask "Force-deletes a branch."
match "git${S}+push.*${S}(--delete|-d)([[:space:]]|\"|$)" && ask "Deletes a remote branch or tag."
match "git${S}+stash${S}+(drop|clear)"                  && ask "Discards stashed changes."
match "git${S}+(rebase|filter-branch|filter-repo)([[:space:]]|\"|$)" && ask "Rewrites history."
match "git${S}+(commit|push|merge|tag)([[:space:]]|\"|$)" && ask "Commit/push/merge/tag."
match "dotnet${S}+ef${S}+database${S}+drop"             && ask "Drops a database."
match "drop${S}+(table|database|schema)([[:space:]]|\"|$)" && ask "Destructive SQL."
match "(docker|podman)${S}+(system|volume|image|container|pod)${S}+prune" && ask "Container prune deletes data."
match "podman${S}+(system${S}+reset|machine${S}+(rm|reset))" && ask "Resets Podman storage or removes the Podman machine."
match "(docker|podman)${S}+volume${S}+rm([[:space:]]|\"|$)" && ask "Removes a container volume (data loss)."
match "(docker|podman)(${S}+|-)compose${S}+down.*${S}(-v|--volumes)([[:space:]]|\"|$)" && ask "Removes compose volumes (data loss)."
match "(^|[^a-z])rm${S}+-[a-z]*(rf|fr)"                 && ask "Recursive forced delete."
match "Remove-Item.*-Recurse"                           && ask "Recursive delete."

printf '{}'
exit 0
