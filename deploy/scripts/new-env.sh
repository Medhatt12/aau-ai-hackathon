#!/bin/sh
# Create .env from .env.example, filling every empty *_PASSWORD* variable with a
# random strong password. Passwords are never printed.
# Usage: sh deploy/scripts/new-env.sh [--force]
# Env overrides: ENV_TEMPLATE (default <repo>/.env.example), ENV_OUT (default <repo>/.env)
set -eu

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
repo_root=$(CDPATH= cd -- "$script_dir/../.." && pwd)
example="${ENV_TEMPLATE:-$repo_root/.env.example}"
target="${ENV_OUT:-$repo_root/.env}"

[ -f "$example" ] || { echo "Missing $example" >&2; exit 1; }
if [ -f "$target" ] && [ "${1:-}" != "--force" ]; then
  echo ".env already exists at $target - leaving it unchanged (use --force to regenerate)."
  exit 0
fi

# 32 chars from an unambiguous alphanumeric set, from the kernel CSPRNG.
new_password() {
  LC_ALL=C tr -dc 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789' < /dev/urandom | head -c 32
}

umask 077
tmp="$target.tmp.$$"
trap 'rm -f "$tmp"' EXIT
count=0
while IFS= read -r line || [ -n "$line" ]; do
  line=$(printf '%s' "$line" | tr -d '\r')
  name=$(printf '%s\n' "$line" | sed -n 's/^[[:space:]]*\([A-Z0-9_]*_PASSWORD[A-Z0-9_]*\)[[:space:]]*=[[:space:]]*$/\1/p')
  if [ -n "$name" ]; then
    printf '%s=%s\n' "$name" "$(new_password)" >> "$tmp"
    count=$((count + 1))
  else
    printf '%s\n' "$line" >> "$tmp"
  fi
done < "$example"
mv "$tmp" "$target"
trap - EXIT
echo "Created $target with $count generated password(s) (values not shown)."
