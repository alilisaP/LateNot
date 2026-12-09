#!/usr/bin/env bash
# Replaces the database with a dump made by backup.sh. Used to recover, and to move to another server.
#   ./deploy/restore.sh backups/latenot-20261208T033000Z.sql.gz [--yes]
# Stops the API, drops the database, loads the dump into a fresh one and starts the API again (which migrates if the dump is older).
set -euo pipefail

main() {
  local root dump yes=no
  root="$(cd "$(dirname "$0")/.." && pwd)"
  dump="${1:-}"
  [ "${2:-}" = "--yes" ] && yes=yes
  [ -n "$dump" ] && [ -f "$dump" ] || { echo "usage: $0 <dump.sql.gz> [--yes]" >&2; return 2; }
  gzip -t "$dump" || { echo "$dump is not a valid gzip file." >&2; return 1; }

  if [ "$yes" != yes ]; then
    printf 'This REPLACES the current database with %s. Type "replace" to continue: ' "$dump"
    read -r answer
    [ "$answer" = "replace" ] || { echo "Cancelled."; return 1; }
  fi

  cd "$root"
  docker compose up -d postgres
  docker compose stop api web 2> /dev/null || true
  docker compose exec -T postgres sh -c 'psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d postgres -c "DROP DATABASE IF EXISTS \"$POSTGRES_DB\" WITH (FORCE)" -c "CREATE DATABASE \"$POSTGRES_DB\""'
  gzip -dc "$dump" | docker compose exec -T postgres sh -c 'psql -v ON_ERROR_STOP=1 -q -U "$POSTGRES_USER" -d "$POSTGRES_DB"' > /dev/null
  echo "Database restored from $dump."
  docker compose up -d api web 2> /dev/null || docker compose up -d api
}

main "$@"
exit $?
