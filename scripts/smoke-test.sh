#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f .env ]]; then set -a; source .env; set +a; fi
base="${SMOKE_BASE_URL:-http://127.0.0.1:${API_PORT:-8080}}"
for _ in $(seq 1 60); do
  if curl --silent --fail --max-time 2 "$base/readyz" >/dev/null; then break; fi
  sleep 2
done
curl --silent --fail --max-time 3 "$base/readyz" >/dev/null
curl --silent --fail --max-time 3 "$base/version" | python3 -c 'import json,os,sys; v=json.load(sys.stdin); assert "version" in v; expected=os.getenv("SMOKE_EXPECTED_VERSION"); commit=os.getenv("SMOKE_EXPECTED_COMMIT"); assert not expected or v["version"]==expected, (v,expected); assert not commit or v["commit"]==commit, (v,commit)'
id="smoke-$(date +%s)-$$"
export SMOKE_BASE="$base" SMOKE_ID="$id"
python3 - <<'PY'
import json, os, urllib.request, urllib.error
base, marker = os.environ['SMOKE_BASE'], os.environ['SMOKE_ID']
def req(path, data=None, method=None):
    body = None if data is None else json.dumps(data).encode()
    r = urllib.request.Request(base + path, data=body, method=method, headers={'Content-Type':'application/json'})
    try:
        with urllib.request.urlopen(r, timeout=5) as response:
            return response.status, json.load(response)
    except urllib.error.HTTPError as error:
        return error.code, json.load(error)
def upload(csv):
    boundary = 'spendtrack-smoke-boundary'
    body = ('--'+boundary+'\r\nContent-Disposition: form-data; name="file"; filename="data.csv"\r\nContent-Type: text/csv\r\n\r\n'+csv+'\r\n--'+boundary+'--\r\n').encode()
    request = urllib.request.Request(base+'/api/imports', data=body, headers={'Content-Type':'multipart/form-data; boundary='+boundary})
    try:
        with urllib.request.urlopen(request, timeout=10) as response: return response.status, json.load(response)
    except urllib.error.HTTPError as error: return error.code, json.load(error)
status, category = req('/api/categories', {'name':marker,'monthlyLimit':100})
assert status == 201
status, tx = req('/api/transactions', {'categoryId':category['id'],'amount':125,'type':'Expense','date':'2026-12-11','description':marker})
assert status == 201 and tx['amount'] == 125
_, saved = req('/api/transactions/' + tx['id'])
assert saved['description'] == marker
_, report = req('/api/reports/monthly?month=2026-12')
assert any(c['categoryId'] == category['id'] and c['total'] == 125 and c['overLimit'] for c in report['categories'])
print('UC-01 smoke passed; id=' + tx['id'])
_, before = req('/api/reports/monthly?month=2026-11')
_, food = req('/api/categories', {'name':marker+'-food','monthlyLimit':25000})
_, salary = req('/api/categories', {'name':marker+'-salary','monthlyLimit':None})
header = 'external_id,date,type,amount,category,description\n'
valid = header + f'{marker}-1,2026-11-01,Income,100000,{salary["name"]},Salary\n{marker}-2,2026-11-02,Expense,15000,{food["name"]},"Lunch, tea"\n{marker}-3,2026-11-03,Expense,5000,{food["name"]},Dinner'
status, first = upload(valid)
assert status == 200 and first['importedCount'] == 3 and first['duplicateCount'] == 0
status, repeat = upload(valid)
assert status == 200 and repeat['importedCount'] == 0 and repeat['duplicateCount'] == 3
_, after = req('/api/reports/monthly?month=2026-11')
assert after['income']-before['income'] == 100000
assert after['expense']-before['expense'] == 20000
assert after['balance']-before['balance'] == 80000
assert any(c['categoryId'] == food['id'] and c['total'] == 20000 for c in after['categories'])
print('UC-02 and UC-03 smoke passed; batch=' + first['id'])
bad = header + f'{marker}-4,2026-11-04,Expense,10,{food["name"]},Correctable\n{marker}-5,2026-11-05,Expense,-1,{food["name"]},Invalid'
status, rejected = upload(bad)
assert status == 400 and rejected['errors'][0]['line'] == 3 and rejected['errors'][0]['code'] == 'amount'
_, unchanged = req('/api/transactions?categoryId=' + food['id'])
assert unchanged['total'] == 2
status, corrected = upload(header + f'{marker}-4,2026-11-04,Expense,10,{food["name"]},Correctable')
assert status == 200 and corrected['importedCount'] == 1
status, conflict = upload(header + f'{marker}-4,2026-11-04,Expense,11,{food["name"]},Changed')
assert status == 409 and conflict['code'] == 'external_id_conflict'
print('UC-04 smoke passed; invalid row atomic and corrected import accepted')
PY
