#!/bin/sh
# Nightly database backup, kept for 14 days. Add to crontab:  0 3 * * * /opt/pantry/backup.sh
set -eu
cd "$(dirname "$0")"
mkdir -p backups
docker compose exec -T db pg_dump -U pantry pantry | gzip > "backups/pantry-$(date +%F).sql.gz"
find backups -name 'pantry-*.sql.gz' -mtime +14 -delete
