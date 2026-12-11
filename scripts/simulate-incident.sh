#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
for tool in docker curl python3; do command -v "$tool" >/dev/null || { echo "Missing $tool" >&2; exit 2; }; done
[[ -f .env ]] || { echo 'Missing local .env' >&2; exit 2; }
set -a; source .env; set +a
[[ "${COMPOSE_PROJECT_NAME:-}" == spendtrack-local ]] || { echo 'Refusing non-test Compose project' >&2; exit 2; }
container="$(docker compose ps -q db)"
[[ -n "$container" ]] || { echo 'SpendTrack DB container missing' >&2; exit 2; }
[[ "$(docker inspect -f '{{ index .Config.Labels "com.docker.compose.project" }}' "$container")" == spendtrack-local ]] || { echo 'DB container project label mismatch' >&2; exit 2; }
base="http://127.0.0.1:${API_PORT:-8080}"
run_k6() {
  if command -v k6 >/dev/null; then
    BASE_URL="$base" k6 run "$@"
  else
    local root
    root="$(pwd -W 2>/dev/null || pwd)"
    MSYS_NO_PATHCONV=1 docker run --rm \
      -e "BASE_URL=http://host.docker.internal:${API_PORT:-8080}" \
      -v "$root:/work" -w /work grafana/k6:1.3.0 run "$@"
  fi
}
mkdir -p evidence/recovery
exec > >(tee evidence/recovery/incident.log) 2>&1
restore_on_exit() { docker compose start db >/dev/null || true; }
trap restore_on_exit EXIT
echo "Start UTC: $(date -u +%FT%TZ)"
curl --silent --fail "$base/readyz" >/dev/null
export INCIDENT_BASE="$base" INCIDENT_MARKER="incident-$(date -u +%Y%m%d%H%M%S)-$$"
marker_id="$(python3 - <<'PY'
import json, os, urllib.request
base, marker = os.environ['INCIDENT_BASE'], os.environ['INCIDENT_MARKER']
def post(path, value):
    request = urllib.request.Request(base + path, data=json.dumps(value).encode(), headers={'Content-Type':'application/json'})
    with urllib.request.urlopen(request, timeout=5) as response: return json.load(response)
category = post('/api/categories', {'name':marker,'monthlyLimit':None})
item = post('/api/transactions', {'categoryId':category['id'],'amount':1,'type':'Expense','date':'2026-12-11','description':marker})
print(item['id'])
PY
)"
echo "Marker ID: $marker_id"
run_k6 --summary-export evidence/recovery/baseline.json load-tests/k6-smoke.js
docker compose stop db
echo "DB stopped UTC: $(date -u +%FT%TZ)"
for _ in $(seq 1 30); do
  code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$base/readyz" || true)"
  [[ "$code" == 503 ]] && break
  sleep 1
done
[[ "$code" == 503 ]] || { echo "Expected readiness 503, got $code" >&2; exit 1; }
first_failure="$(date -u +%s)"
echo "First proven failure UTC: $(date -u +%FT%TZ)"
[[ "$(curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$base/healthz")" == 200 ]]
business_code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$base/api/transactions/$marker_id" || true)"
[[ "$business_code" == 503 ]] || { echo "Expected business 503, got $business_code" >&2; exit 1; }
echo "Business failure HTTP: $business_code"
docker compose start db
echo "Intervention UTC: $(date -u +%FT%TZ)"
for _ in $(seq 1 120); do
  if curl --silent --fail --max-time 3 "$base/readyz" >/dev/null; then break; fi
  sleep 1
done
curl --silent --fail --max-time 3 "$base/readyz" >/dev/null
export INCIDENT_MARKER_ID="$marker_id"
python3 - <<'PY'
import json, os, urllib.request
base, marker, marker_id = os.environ['INCIDENT_BASE'], os.environ['INCIDENT_MARKER'], os.environ['INCIDENT_MARKER_ID']
with urllib.request.urlopen(base+'/api/transactions/'+marker_id, timeout=5) as response:
    item=json.load(response)
assert item['description']==marker
PY
bash scripts/smoke-test.sh
stable="$(date -u +%s)"
echo "First stable business success UTC: $(date -u +%FT%TZ)"
echo "Recovery from first proven failure: $((stable-first_failure)) seconds (target <=120)"
run_k6 --summary-export evidence/recovery/recovered.json load-tests/k6-smoke.js
echo 'Controlled simulation completed.'
