#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
target="${1:?pass an output .dump path outside Git}"
[[ "$target" == *.dump ]] || { echo 'Output must end in .dump' >&2; exit 2; }
[[ ! -e "$target" ]] || { echo 'Refusing to overwrite backup' >&2; exit 2; }
umask 077
docker compose exec -T db pg_dump -U spendtrack -d spendtrack -Fc > "$target"
test -s "$target"
echo "Backup created: $target ($(wc -c < "$target") bytes)"
