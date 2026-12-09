#!/usr/bin/env bash
# Sends this working copy to the server and rebuilds what changed. Needs no git remote.
#   ./deploy/push.sh user@host              (host can be the machine's Tailscale name)
#   ./deploy/push.sh user@host --sync-only  (first time only: copies the files, before Docker is installed on the server)
# Never copied or deleted on the server: .env, otp/data (the timetable graph), backups.
set -euo pipefail

main() {
  local root target dir
  local sync_only=no
  root="$(cd "$(dirname "$0")/.." && pwd)"
  target="${1:-}"
  dir="${LATENOT_DIR:-latenot}"
  [ "${2:-}" = "--sync-only" ] && sync_only=yes
  [ -n "$target" ] || { echo "usage: $0 user@host [--sync-only]" >&2; return 2; }

  rsync -az --delete \
    --exclude='.git/' --exclude='.idea/' --exclude='.claude/' --exclude='CLAUDE.md' \
    --exclude='**/node_modules/' --exclude='**/bin/' --exclude='**/obj/' --exclude='frontend/dist/' \
    --exclude='.env' --exclude='otp/data/' --exclude='backups/' --exclude='tests/' \
    "$root/" "$target:$dir/"
  if [ "$sync_only" = yes ]; then echo "Files copied to $target:$dir (nothing rebuilt)."; return 0; fi
  ssh "$target" "cd $dir && docker compose up -d --build && docker image prune -f > /dev/null"
  echo "Deployed to $target."
}

main "$@"
exit $?
