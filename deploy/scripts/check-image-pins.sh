#!/bin/sh
# Fails (exit 1) if any external container image is not pinned by digest
# (SEC-REQ-24 / SEC-09, SEC-T07-01). POSIX twin of check-image-pins.ps1.
# Scans (default) deploy/*.Containerfile + deploy/compose.yaml:
#   ARG <NAME>_IMAGE=<default>, FROM <image>, COPY --from=<image>, compose `image:`.
# Pinned = `@sha256:` + 64 hex chars. Ignored: localhost/spacepulse-*, `scratch`,
# earlier build stages, `${X_IMAGE}` of a checked *_IMAGE ARG with a default.
# Usage: sh deploy/scripts/check-image-pins.sh [file ...]
# Exit: 0 all pinned, 1 violation(s), 2 no input files.
set -eu

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
deploy_dir=$(CDPATH= cd -- "$script_dir/.." && pwd)
if [ "$#" -eq 0 ]; then set -- "$deploy_dir"/*.Containerfile "$deploy_dir/compose.yaml"; fi

# Keep only existing files (the for list is fixed before the loop rewrites "$@").
for f in "$@"; do
  shift
  if [ -f "$f" ]; then set -- "$@" "$f"; fi
done
if [ "$#" -eq 0 ]; then echo "check-image-pins: no input files found." >&2; exit 2; fi

awk '
function ok(r,   i, h) {
  if (r ~ /^localhost\/spacepulse-[^\/ ]+$/) return 1
  i = index(r, "@sha256:"); if (i == 0) return 0
  h = substr(r, i + 8)
  return (h ~ /^[0-9a-fA-F]+$/ && length(h) == 64)
}
function report(kind, ref, st,   b) {
  b = FILENAME; sub(/.*\//, "", b)
  checked++; if (st != "OK") bad++
  printf "%-10s %s:%d %s %s\n", st, b, FNR, kind, ref
}
function check(kind, r,   name) {
  if (r ~ /^\$\{?[A-Za-z0-9_]+\}?$/) {
    name = r; gsub(/[${}]/, "", name)
    report(kind, r, ((name in args) && args[name] != "") ? "OK" : "UNRESOLVED"); return
  }
  if (index(r, "$")) { report(kind, r, "UNRESOLVED"); return }
  if (tolower(r) == "scratch" || (r in stages) || (kind == "COPY --from" && r ~ /^[0-9]+$/)) { report(kind, r, "OK"); return }
  report(kind, r, ok(r) ? "OK" : "UNPINNED")
}
BEGIN { q = "[\"\047]" }
FNR == 1 { split("", args); split("", stages) }
{ sub(/\r$/, "") }
FILENAME ~ /\.ya?ml$/ {
  if ($0 ~ /^[ \t]*-?[ \t]*image:/) {
    r = $0; sub(/^[ \t]*-?[ \t]*image:[ \t]*/, "", r); gsub(q, "", r); sub(/[ \t#].*$/, "", r)
    report("image:", r, index(r, "$") ? "UNRESOLVED" : (ok(r) ? "OK" : "UNPINNED"))
  }
  next
}
toupper($1) == "ARG" && $2 ~ /^[A-Za-z0-9_]*_IMAGE=/ {
  name = $2; sub(/=.*/, "", name); v = $2; sub(/^[^=]*=/, "", v); gsub(q, "", v)
  args[name] = v
  report("ARG " name, v, ok(v) ? "OK" : "UNPINNED"); next
}
toupper($1) == "FROM" {
  i = 2; while (i <= NF && $i ~ /^--/) i++
  check("FROM", $i)
  if (toupper($(i + 1)) == "AS" && $(i + 2) != "") stages[$(i + 2)] = 1
  next
}
toupper($1) == "COPY" {
  for (i = 2; i <= NF; i++) if ($i ~ /^--from=/) { r = $i; sub(/^--from=/, "", r); check("COPY --from", r) }
}
END {
  if (bad) {
    printf "check-image-pins: %d of %d image reference(s) not pinned by @sha256 digest (SEC-REQ-24). See deploy/README.md.\n", bad, checked
    exit 1
  }
  printf "check-image-pins: all %d image reference(s) pinned (or local spacepulse-*).\n", checked
}' "$@"
