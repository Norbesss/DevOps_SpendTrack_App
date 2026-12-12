# SpendTrack - Egyéni projektmunka a "Felhő és DevOps alapok gyakorlat" kurzusra 

Egyfelhasználós, kizárólag szintetikus HUF adatokra szánt REST API. Kategóriákat és tranzakciókat kezel, atomi CSV importot végez stabil külső azonosító szerinti duplikációszűréssel, és havi riportot készít. Nem internetre szánt pénzügyi szolgáltatás: nincs bejelentkezés. Az API csak helyi `127.0.0.1:8080` címen érhető el Compose alatt.

## Gyorsindítás

Előfeltétel: Git, működő Docker Engine/Desktop és Compose, Bash (Windows alatt Git Bash vagy WSL2), `curl`, `python3`, valamint hálózati elérés a konténerimage-ekhez és NuGethez. A helyi .NET buildhez .NET SDK 10.0.300 kell. A Compose indítás, az UC-01–04 smoke és a PostgreSQL integrációs tesztek helyben sikeresen futottak; a részletes, dátumozott eredmények az [evidence indexben](evidence/README.md) vannak.

```bash
bash scripts/init-local.sh
docker compose config --quiet
docker compose up -d --build
bash scripts/smoke-test.sh
docker compose down
```

Windows PowerShellből a Bash szkriptek Git Bash alatt futtathatók: `& 'C:\Program Files\Git\bin\bash.exe' scripts/init-local.sh`. WSL2/Linux alatt `bash scripts/init-local.sh`. A `.env` egyszer készül véletlen lokális jelszavakkal, `.gitignore` védi. Portütközésnél az `API_PORT` értéke átírható `.env`-ben. A PostgreSQL nem kap host portot; a `docker compose down` megőrzi a named volume-ot. `down -v` adatvesztést okoz.

Monitoring: `docker compose --profile monitoring up -d`; Prometheus `127.0.0.1:9090`, Grafana `127.0.0.1:3000`, admin jelszó a helyi `.env`-ben. Grafana datasource és dashboard automatikus. A `/metrics` útvonal csak loopbackről érhető el Compose alatt; internetre az API sem telepíthető hitelesítés nélkül.

## API és CSV

A pénzösszeg pozitív HUF összeg, legfeljebb két tizedesjeggyel. A JSON `type` értéke `Income` vagy `Expense`. Hiba: 400, konfliktus: 409, hiányzó erőforrás: 404, túlméretes feltöltés: 413, DB-kiesés: 503. A `/healthz` nem függ a DB-től; a `/readyz` a kapcsolatot és a migrációt ellenőrzi.

```bash
curl -sS -X POST http://127.0.0.1:8080/api/categories -H 'Content-Type: application/json' -d '{"name":"Food","monthlyLimit":20000}'
# A válasz id mezőjét használd CATEGORY_ID-ként:
curl -sS -X POST http://127.0.0.1:8080/api/transactions -H 'Content-Type: application/json' -d '{"categoryId":"CATEGORY_ID","amount":15000,"type":"Expense","date":"2026-12-11","description":"Synthetic lunch"}'
curl -sS 'http://127.0.0.1:8080/api/reports/monthly?month=2026-12'
curl -sS -X POST http://127.0.0.1:8080/api/categories -H 'Content-Type: application/json' -d '{"name":"Salary","monthlyLimit":null}'
curl -sS -F 'file=@samples/transactions-valid.csv' http://127.0.0.1:8080/api/imports
```

A publikált [`v1.1.0`](https://github.com/Norbesss/DevOps_SpendTrack_App/releases/tag/v1.1.0) additív `GET /api/reports/budget?month=2026-12` végpontot ad. A limitekkel rendelkező kategóriákat akkor is megjeleníti, ha nincs havi kiadásuk; `spent`, `remaining` és `overLimit` mezőt ad. A korábbi `/api/reports/monthly` válasz változatlan. A funkciót 15/15 helyi PostgreSQL integrációs teszt, majd DEV és PROD runtime ellenőrzés igazolta ([E-022, E-030 és E-031](evidence/README.md)).

A CSV UTF-8, max. 1 MiB és 1000 adatsor; fejléc: `external_id,date,type,amount,category,description`. ISO dátum, pont tizedesjel és szabványos idézőjelek. Előbb hozd létre a minták `Salary` és `Food` kategóriáit. `transactions-valid.csv`: 3 import, 0 duplikált; ismételve 0 import, 3 duplikált. `transactions-invalid.csv`: 2. sor után a 3. adatsor `amount` hibája miatt minden sor elutasítva. `transactions-duplicate.csv` az érvényes minta után 0 import, 1 duplikált. Egy korábban látott `external_id` eltérő tartalommal 409.

## Tesztek és üzemeltetés

```bash
dotnet restore SpendTrack.slnx --locked-mode
dotnet build SpendTrack.slnx --no-restore
dotnet test tests/SpendTrack.UnitTests --no-build
dotnet test tests/SpendTrack.IntegrationTests --no-build
dotnet format SpendTrack.slnx --verify-no-changes --no-restore
```

Az üzleti integrációs tesztek Testcontainersszel valódi PostgreSQL-t indítanak, működő Docker daemon kell. A korábbi helyi mérés 18 unit és 14 integrációs tesztet igazolt; a v1.1.0 jelölt későbbi helyi mérése 18/18 unit és 15/15 integrációs teszt ([E-022](evidence/README.md)). A [régi CI-futás](https://github.com/Norbesss/DevOps_SpendTrack_App/actions/runs/48769989148) `verify` jobja sikeres, a teljes futás Gitleaks modulútvonalhiba miatt sikertelen volt. A javítás utáni [CI a jelenlegi HEAD-en](https://github.com/Norbesss/DevOps_SpendTrack_App/actions/runs/48984097152) `verify` és `security` jobja 2026-12-12-én sikeresen lezárult ([E-027](evidence/README.md)). Az első Compose indítás külön `migrate` konténerrel futtat EF migrációt; az API readiness csak ezután lesz sikeres. OpenAPI: `/openapi/v1.json`.

A Docker Desktopot Windows alatt külön el kell indítani; ellenőrzés: `docker info`. A `docker compose ps`, `docker compose logs api migrate db`, `curl -i http://127.0.0.1:8080/readyz` parancsok segítenek hibánál. A konténeres perzisztencia és helyreállítás a [runbookban](docs/RUNBOOK.md), a kind/Helm telepítés a [deployment leírásban](docs/DEPLOYMENT.md), a GitOps folyamat a [GitOps leírásban](docs/GITOPS.md) szerepel.

## Bizonyíték és korlátok

A két publikált release: [`v1.0.0`](https://github.com/Norbesss/DevOps_SpendTrack_App/releases/tag/v1.0.0) és [`v1.1.0`](https://github.com/Norbesss/DevOps_SpendTrack_App/releases/tag/v1.1.0); forráscommitjuk és GHCR digestjük az [E-028 sorban](evidence/README.md) szerepel. A megvalósult út: sikeres CI és release → GHCR digest → DEV promotion PR → Argo CD szinkron és runtime verification → legfeljebb 48 órás DEV proofot ellenőrző PROD gate és promotion PR → PROD verification → Git revert rollback és recovery. A részleteket a [GitOps leírás](docs/GITOPS.md) rögzíti.

A legutóbb helyben bizonyított állapotban a `kind-spendtrack` DEV v1.1.0 1/1 API replikával, a PROD v1.1.0 2/2 replikával `Synced/Healthy` volt. A PROD váltás, rollback és recovery során egy szintetikus, 125 HUF-os marker tranzakció teljes JSON-ja egyezett; az UC-01–04 smoke futások exit 0-val zártak, a budget példa 100 HUF limit mellett 125 HUF kiadást és −25 HUF fennmaradó keretet adott. Részletek: [DEV E-030](evidence/README.md), [PROD E-031](evidence/README.md), [rollback E-033 és recovery E-034](evidence/README.md). Ezek rögzített futási bizonyítékok, nem új élő klaszterlekérdezések.

A PROD helyi kind szimuláció, nem felhős magas rendelkezésre állású szolgáltatás. Az API-n nincs autentikáció, ezért nem való nyilvános internetre vagy valódi pénzügyi adatokra. Az Argo CD `prune: false` mellett elavult migrációs Jobokat célzottan, kézzel távolítottak el ([E-032](evidence/README.md)); a rollback sem automatikus. Egy marker egyezése nem bizonyít teljes adatvesztésmentességet, sémadowngrade-et vagy megszakításmentességet. A [korábbi DB-incidens 8 s helyi recovery mérése](docs/POSTMORTEM.md) külön kísérlet; GitOps RTO és 24 órás SLO nem lett mérve. [Biztonság](docs/SECURITY.md), [architektúra](docs/ARCHITECTURE.md), [átadás](docs/HANDOFF.md), [AI-használat](docs/AI_USAGE.md).
