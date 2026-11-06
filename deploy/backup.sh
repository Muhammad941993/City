#!/usr/bin/env bash
# Daily backup of the City Guide database (and the photo folder, if set).
# Installed as /usr/local/bin/cityguide-backup and run by cityguide-backup.timer as the "postgres" user
# (local PostgreSQL login without a password). See docs/SECURITY.md, "Monitoring and backups".
#
# Settings (optional, from /etc/default/cityguide-backup or the environment):
#   CITYGUIDE_DB   database name                         (default: cityguide)
#   BACKUP_DIR     where dated files are written         (default: /var/backups/cityguide)
#   KEEP_DAYS      delete backups older than this        (default: 14)
#   UPLOADS_DIR    also archive this photo folder        (default: none; set it when photos are on)
#   COPY_TO        also copy the new files elsewhere     (default: none; an rsync target such as user@host:/backups/cityguide/)
set -euo pipefail

DB="${CITYGUIDE_DB:-cityguide}"
DIR="${BACKUP_DIR:-/var/backups/cityguide}"
KEEP_DAYS="${KEEP_DAYS:-14}"
STAMP="$(date +%F-%H%M)"

umask 077
mkdir -p "$DIR"

# Write to a .partial file and rename at the end, so a half-written backup is never mistaken for a good one.
DUMP="$DIR/cityguide-$STAMP.sql.gz"
PHOTOS="$DIR/uploads-$STAMP.tar.gz"
trap 'rm -f "$DUMP.partial" "$PHOTOS.partial"' EXIT   # a failed run leaves nothing behind
pg_dump --no-owner "$DB" | gzip -9 > "$DUMP.partial"
gzip -t "$DUMP.partial"                      # the archive is readable
[ "$(stat -c %s "$DUMP.partial")" -gt 1000 ] # and not suspiciously tiny
mv "$DUMP.partial" "$DUMP"
FILES=("$DUMP")

if [ -n "${UPLOADS_DIR:-}" ] && [ -d "$UPLOADS_DIR" ]; then
  tar -czf "$PHOTOS.partial" -C "$(dirname "$UPLOADS_DIR")" "$(basename "$UPLOADS_DIR")"
  mv "$PHOTOS.partial" "$PHOTOS"
  FILES+=("$PHOTOS")
fi

if [ -n "${COPY_TO:-}" ]; then
  rsync -a "${FILES[@]}" "$COPY_TO"
fi

# Keep the last KEEP_DAYS days (and clean up any .partial left by a crashed run).
find "$DIR" -maxdepth 1 -type f \( -name 'cityguide-*.sql.gz' -o -name 'uploads-*.tar.gz' -o -name '*.partial' \) -mtime +"$KEEP_DAYS" -delete

echo "Backup written: ${FILES[*]}"
