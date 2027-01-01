#!/usr/bin/env bash
# Usage: check-commits.sh <base> <head> [branch]
# Checks each non-merge commit in base..head, and the branch name when given.
set -uo pipefail
root=$(git rev-parse --show-toplevel)
msg=$(mktemp)
trap 'rm -f "$msg"' EXIT
status=0

commits=$(git rev-list --no-merges "$1..$2") || exit 1
for c in $commits; do
  git log -1 --format=%B "$c" > "$msg"
  bash "$root/.githooks/commit-msg" "$msg" || { echo "  in commit $c" >&2; status=1; }
  if git log -1 --format='%an%n%cn' "$c" | grep -qiE '^(claude|copilot)'; then
    echo "commit $c has an AI tool as author or committer" >&2
    status=1
  fi
done

case "${3:-}" in
  ''|feature/?*|bugfix/?*) ;;
  *) echo "branch '$3' must start with feature/ or bugfix/" >&2; status=1 ;;
esac
exit $status
