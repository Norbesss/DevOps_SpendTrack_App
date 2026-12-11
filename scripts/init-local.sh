#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -e .env ]]; then
  echo '.env already exists; keeping it.'
  exit 0
fi
umask 077
password="$(od -An -N24 -tx1 /dev/urandom | tr -d ' \n')"
grafana_password="$(od -An -N24 -tx1 /dev/urandom | tr -d ' \n')"
cat > .env <<EOF
COMPOSE_PROJECT_NAME=spendtrack-local
DB_PASSWORD=$password
GRAFANA_PASSWORD=$grafana_password
API_PORT=8080
EOF
echo 'Created local .env with a random password.'
