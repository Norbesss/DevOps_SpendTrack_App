# Kontrollált PostgreSQL-kiesés: helyi szimuláció

**Időpont:** 2026-12-11 UTC. **Cél:** a dedikált spendtrack-local Compose projekt. **Jelleg:** szándékos labor-kísérlet szintetikus adatokkal, tényleges felhasználói incidens nélkül. **Előre rögzített RTO-cél:** legfeljebb 120 másodperc az első bizonyított hibától az első stabil üzleti sikerig. Nyers adatok: evidence/recovery/incident.log, baseline.json és recovered.json; értékelési index: E-010.

## Idővonal

| Időpont | Tényleges esemény |
|---|---|
| 00:43:55 | A sikeres ismételt kísérlet kezdete; új szintetikus marker létrejött. |
| 00:43:55–00:44:56 körül | k6 baseline: 10 VU, 60 s, havi riport GET és tartalmi ellenőrzés, VU-nként 1 s sleep; 600/600 kérés sikeres, 0% HTTP hiba, p95 8,88 ms. |
| 00:44:58 | A kizárólagos SpendTrack teszt PostgreSQL konténer leállt. |
| 00:44:59 | Első bizonyított readiness hiba, HTTP 503; liveness 200 maradt, az üzleti marker GET 503-at adott. |
| 00:45:03 | Beavatkozás: ugyanazon DB konténer újraindítása. |
| 00:45:07 | Első bizonyított stabil üzleti siker: az eredeti marker GET és a teljes UC-01–04 smoke sikeres. |
| 00:45:07 után | k6 ismétlés: 600/600 sikeres, 0% HTTP hiba, p95 6,80 ms; a szkript exit 0-val zárt. |

**Mért helyreállítás:** 8 s az első bizonyított hibától az első stabil üzleti sikerig, a 120 s célon belül. Az időbélyegek másodperc pontosságúak. A szintetikus kliensoldali hatás a kiesés alatti DB-függő kérés 503-as válasza volt; nincs bizonyíték valódi felhasználói forgalomra. Az eredeti marker megmaradt, új írás és visszaolvasás a smoke során sikerült. A rövid k6 ablak nem bizonyít 24 órás SLO-t.

## Kiváltó ok, észlelés és javítás

A kiesést a tesztszkript szándékos docker compose stop db lépése váltotta ki. A readiness a DB elérhetetlenségét 503-mal jelezte; a liveness a folyamattól függő 200 maradt. Az első kísérlet 00:40:57-kor indult, a DB 00:42:00-kor állt le, és a DB-függő GET a várt 503 helyett 500-at adott. A szkript hibával leállt és a kilépési trap újraindította a DB-t; ebből a futásból nem számolunk sikeres recovery időt. A hibás futás eredeti logja: evidence/recovery/incident-attempt-500.log.

A feltárt alkalmazáshiba oka az volt, hogy az EF Core a tranziens Npgsql kapcsolati hibát InvalidOperationException belső kivételként továbbította, miközben az API middleware csak a közvetlen NpgsqlException, TimeoutException és DbUpdateException típusokat kezelte 503-mal. A src/SpendTrack.Api/Program.cs kivételszűrője immár a beágyazott Npgsql/timeout hibát is kezeli. A tests/SpendTrack.IntegrationTests/ApiFlowsTests.cs valódi PostgreSQL leállításos regressziós tesztje a liveness 200, readiness 503 és üzleti GET 503 állapotot ellenőrzi; a javítás utáni integrációs csomag 14/14 sikeres (E-002). A kontrollált incidens második futása E-010 szerint sikeres.

## Hatókör és tanulság

A teszt lokális, egy DB konténeres környezetben történt, nem production rendelkezésre állási bizonyíték. A k6 két szakasza ugyanazt a profilt és endpointot használta, de a helyreállítás előtti UC smoke további szintetikus rekordokat írt, így az adatbázis állapota nem teljesen azonos; a p95 értékeket emiatt nem teljesítményjavulásként értelmezzük. A gép erőforrásait és a távoli registry digestet nem rögzítettük; a helyi vizsgált image ID az evidence/security/artifact-summary.json fájlban van. A kiesés közbeni Prometheus riasztás tényleges firing állapota nem lett rögzítve.

Megelőző intézkedésként a DB-kiesési HTTP regressziós teszt a tesztcsomag része. Következő próbánál a kiesés előtti, közbeni és utáni metrikákat és logkivonatot is külön mentsük, valamint a k6 baseline/recovery előtt azonos, izolált seedet használjunk. A backup/restore ettől külön ellenőrzés: 18 tranzakció és egy marker külön adatbázisba került vissza, majd ideiglenes API-val azonos tartalmú GET igazolta (E-011).
