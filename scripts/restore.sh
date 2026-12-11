#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
source_file="${1:?pass backup .dump}"
target="${2:?pass a fresh spendtrack_restore_* database name}"
marker="${3:?pass expected synthetic marker description}"
[[ -s "$source_file" && "$source_file" == *.dump ]] || { echo 'Invalid backup file' >&2; exit 2; }
[[ "$target" =~ ^spendtrack_restore_[a-z0-9_]+$ ]] || { echo 'Unsafe target database name' >&2; exit 2; }
[[ "$marker" =~ ^[A-Za-z0-9_-]+$ ]] || { echo 'Marker must be alphanumeric, dash or underscore' >&2; exit 2; }
docker compose exec -T db createdb -U spendtrack "$target"
docker compose exec -T db pg_restore --exit-on-error -U spendtrack -d "$target" < "$source_file"
count="$(docker compose exec -T db psql -U spendtrack -d "$target" -Atc 'SELECT count(*) FROM "Transactions"')"
matches="$(docker compose exec -T db psql -U spendtrack -d "$target" -Atc "SELECT count(*) FROM \"Transactions\" WHERE \"Description\" = '$marker'")"
[[ "$matches" -ge 1 ]] || { echo 'Marker missing in restored database' >&2; exit 1; }
echo "Restored database=$target transactions=$count marker_matches=$matches"
