#!/usr/bin/env bash
# Dumps the database to backups/latenot-<time>.sql.gz and keeps the newest BACKUP_KEEP (default 14).
# The dump is checked before it counts: a failed or empty dump never replaces anything and never reaches the folder.
# Optional: BACKUP_COPY_TO=user@host:dir copies each new dump off this machine with rsync (a backup on the server dies with it).
set -euo pipefail

main() {
  local root backups keep file
  root="$(cd "$(dirname "$0")/.." && pwd)"
  backups="${BACKUP_DIR:-$root/backups}"
  keep="${BACKUP_KEEP:-14}"
  mkdir -p "$backups"
  file="$backups/latenot-$(date -u +%Y%m%dT%H%M%SZ).sql.gz"

  # No --clean: a restore goes into a fresh, empty database (see restore.sh), which is the only reliable way with PostGIS.
  (cd "$root" && docker compose exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --no-owner') | gzip > "$file.part"
  if ! gzip -t "$file.part" || [ "$(gzip -dc "$file.part" | grep -c 'PostgreSQL database dump complete')" -ne 1 ]; then
    rm -f "$file.part"
    echo "Backup failed: the dump is incomplete." >&2
    return 1
  fi
  mv "$file.part" "$file"
  echo "Backup written: $file ($(wc -c < "$file" | tr -d ' ') bytes)"

  # Keep the newest $keep.
  ls -1t "$backups"/latenot-*.sql.gz | tail -n +"$((keep + 1))" | while read -r old; do rm -f "$old"; done

  if [ -n "${BACKUP_COPY_TO:-}" ]; then
    rsync -a "$file" "$BACKUP_COPY_TO" && echo "Copied to $BACKUP_COPY_TO"
  fi
}

main "$@"
exit $?
