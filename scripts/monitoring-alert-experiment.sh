#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
for tool in docker curl python3; do command -v "$tool" >/dev/null || exit 2; done
[[ -f .env ]] || { echo 'Missing local .env' >&2; exit 2; }
set -a; source .env; set +a
[[ "${COMPOSE_PROJECT_NAME:-}" == spendtrack-local ]] || { echo 'Refusing non-test Compose project' >&2; exit 2; }
container="$(docker compose ps -q db)"
[[ -n "$container" ]] || { echo 'SpendTrack DB container missing' >&2; exit 2; }
[[ "$(docker inspect -f '{{ index .Config.Labels "com.docker.compose.project" }}' "$container")" == spendtrack-local ]] || { echo 'DB container project label mismatch' >&2; exit 2; }
base="http://127.0.0.1:${API_PORT:-8080}"
curl --silent --fail --max-time 3 "$base/readyz" >/dev/null
mkdir -p evidence/monitoring
label="${1:-initial}"
[[ "$label" =~ ^[a-z0-9-]+$ ]] || exit 2
log="evidence/monitoring/alert-experiment-${label}-$(date -u +%Y%m%d).log"
[[ ! -e "$log" ]] || { echo "Refusing to overwrite $log" >&2; exit 2; }
exec > >(tee "$log") 2>&1
restore_on_exit() { docker compose start db >/dev/null || true; }
trap restore_on_exit EXIT
echo "Start UTC: $(date -u +%FT%TZ)"
docker compose stop db
echo "DB stopped UTC: $(date -u +%FT%TZ)"
for _ in $(seq 1 30); do
  code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 12 "$base/readyz" || true)"
  [[ "$code" == 503 ]] && break
  sleep 1
done
[[ "$code" == 503 ]] || { echo "Expected readyz 503, got $code" >&2; exit 1; }
[[ "$(curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$base/healthz")" == 200 ]]
echo "readyz 503 and healthz 200 UTC: $(date -u +%FT%TZ)"
alert_file="evidence/monitoring/alerts-incident-${label}-$(date -u +%Y%m%d).json"
[[ ! -e "$alert_file" ]] || { echo "Refusing to overwrite $alert_file" >&2; exit 2; }
firing=false
for _ in $(seq 1 20); do
  business_code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 12 "$base/api/reports/monthly?month=2026-12" || true)"
  [[ "$business_code" == 503 ]] || { echo "Expected business 503, got $business_code" >&2; exit 1; }
  echo "Business request 503 UTC: $(date -u +%FT%TZ)"
  curl --silent --show-error --fail --max-time 5 'http://127.0.0.1:9090/api/v1/alerts' > "$alert_file"
  if python3 - "$alert_file" <<'PY'
import json, sys
alerts = json.load(open(sys.argv[1], encoding='utf-8'))['data']['alerts']
sys.exit(0 if any(a['labels'].get('alertname') == 'SpendTrackDependencyNotReady' and a['state'] == 'firing' for a in alerts) else 1)
PY
  then firing=true; break; fi
  sleep 10
done
[[ "$firing" == true ]] || { echo 'Dependency alert did not fire within 200 seconds' >&2; exit 1; }
echo "Dependency alert firing UTC: $(date -u +%FT%TZ)"
python3 scripts/capture-grafana.py incident-final
docker compose start db
for _ in $(seq 1 90); do
  if curl --silent --fail --max-time 3 "$base/readyz" >/dev/null; then break; fi
  sleep 2
done
curl --silent --fail --max-time 3 "$base/readyz" >/dev/null
echo "Readiness recovered UTC: $(date -u +%FT%TZ)"
bash scripts/smoke-test.sh
sleep 20
python3 scripts/capture-grafana.py recovered-final
echo "Experiment completed UTC: $(date -u +%FT%TZ)"
