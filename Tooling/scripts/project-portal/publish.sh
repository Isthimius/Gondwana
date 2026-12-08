#!/usr/bin/env bash
set -euo pipefail

repo_dir=$(git rev-parse --show-toplevel)
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
temp_dir=$(mktemp -d)
pages_dir="$temp_dir/site"

cleanup() {
  git -C "$repo_dir" worktree remove --force "$pages_dir" 2>/dev/null || true
  rm -rf -- "$temp_dir"
}
trap cleanup EXIT

# The API site already exists. Never initialize or replace a missing Pages branch.
# Each retry starts from the newest remote commit and reapplies only portal files.
for attempt in 1 2 3 4 5; do
  git -C "$repo_dir" fetch origin refs/heads/gh-pages
  git -C "$repo_dir" worktree add --detach "$pages_dir" FETCH_HEAD
  python3 "$script_dir/publish.py" --site "$pages_dir" \
    --source "$repo_dir/docs/portal" --logo "$repo_dir/docs/logo/gondwana-icon.png"
  git -C "$pages_dir" add -A -- index.html portal-assets

  if git -C "$pages_dir" diff --cached --quiet; then
    exit 0
  fi

  git -C "$pages_dir" -c user.name=github-actions -c user.email=actions@github.com \
    commit -m "Publish Gondwana project portal"
  if git -C "$pages_dir" push origin HEAD:refs/heads/gh-pages; then
    exit 0
  fi
  git -C "$repo_dir" worktree remove --force "$pages_dir"
done

echo 'Unable to publish project portal after five attempts' >&2
exit 1
