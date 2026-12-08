#!/usr/bin/env bash
set -euo pipefail

snapshot=$(realpath "$1")
repo_dir=$(git rev-parse --show-toplevel)
script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
temp_dir=$(mktemp -d)
pages_dir="$temp_dir/site"

cleanup() {
  git -C "$repo_dir" worktree remove --force "$pages_dir" 2>/dev/null || true
  rm -rf -- "$temp_dir"
}
trap cleanup EXIT

published() {
  if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
    echo "published=$1" >> "$GITHUB_OUTPUT"
  fi
}

# Never initialize, force-push or replace the Pages branch.
for attempt in 1 2 3 4 5; do
  git -C "$repo_dir" fetch --depth=1 --filter=blob:none origin refs/heads/gh-pages
  git -C "$repo_dir" worktree add --detach --no-checkout "$pages_dir" FETCH_HEAD
  git -C "$pages_dir" sparse-checkout set --cone health
  git -C "$pages_dir" reset --hard HEAD
  python3 "$script_dir/publish.py" --site "$pages_dir" \
    --source "$repo_dir/docs/health" --snapshot "$snapshot"
  git -C "$pages_dir" add -A -- health
  if git -C "$pages_dir" diff --cached --quiet; then
    published false
    exit 0
  fi
  git -C "$pages_dir" -c user.name=github-actions -c user.email=actions@github.com \
    commit -m "Publish Gondwana repository health"
  if git -C "$pages_dir" push origin HEAD:refs/heads/gh-pages; then
    published true
    exit 0
  fi
  git -C "$repo_dir" worktree remove --force "$pages_dir"
done

echo 'Unable to publish repository health after five attempts' >&2
exit 1
