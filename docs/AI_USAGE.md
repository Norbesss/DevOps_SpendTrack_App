# AI-használati nyilatkozat

## Hatókör

Ez a dokumentum a SpendTrack repository AI-használatot rögzíti. A közreműködő eszköz az OpenAI GPT-6 alapú Codex asszisztens volt.

## Projektbeli hibajavítások és fejlesztés

Az alábbi esetek **műszaki eredménye** a repositoryból ellenőrizhető.

| Dokumentálható eset | Ellenőrzési bizonyíték |
|---|---|
| Adatbázis-kiesés hibakezelése | Az [első kísérlet](../evidence/recovery/incident-attempt-500.log) üzleti GET-je 500-at adott. A [postmortem](POSTMORTEM.md) leírja a beágyazott Npgsql/timeout kivétel 503-as kezelését és a PostgreSQL-leállításos regressziós tesztet; a [sikeres ismétlés](../evidence/recovery/incident.log) és az [integrációs tesztek](../evidence/ci/integration.log) a javított viselkedést igazolják ([E-002 és E-010](../evidence/README.md)). |
| Gitleaks telepítési hiba | A [korábbi CI-futás](https://github.com/Norbesss/DevOps_SpendTrack_App/actions/runs/48769989148) `security` jobja a hibás Go modulútvonalnál megállt. A [javított workflow](../.github/workflows/ci.yml) a `github.com/zricethezav/gitleaks/v8@v8.30.1` útvonalat használja; a [helyi telepítési log](../evidence/ci/gitleaks-go-install-20261211.log) exit 0, a [későbbi CI](https://github.com/Norbesss/DevOps_SpendTrack_App/actions/runs/48984097152) `verify` és `security` jobja sikeres ([E-019, E-025 és E-027](../evidence/README.md)). |
| Kubernetes migrációs Job javítása | A [korábbi újraindítások](../evidence/kubernetes/migration-precheck.log) után a chart migrációs init containerben DB-készenlétre vár. A [Helm lint](../evidence/kubernetes/helm-lint-final.log), az [új Jobok állapota](../evidence/kubernetes/migration-after-fix.log) és a [DEV](../evidence/kubernetes/dev-smoke-after-fix.log), illetve [PROD smoke](../evidence/kubernetes/prod-smoke-after-fix.log) ellenőrzés sikeres ([E-017](../evidence/README.md)). Ez a korai chartjavítás különbözik a későbbi GitOps alatt elavult Jobok kézi takarításától. |
| GitOps DEV proof hash kezelése | A `870d178` commit a smoke log hash kezelését, a `4546173` commit az LF sorvéggel újragenerált bizonyítékot rögzíti. A [v1.0.0 DEV proof](../evidence/gitops/v1.0.0/dev-verification.json) és [smoke log](../evidence/gitops/v1.0.0/dev-smoke.log), továbbá az [aktív v1.1.0 proof](../evidence/gitops/dev-verification.json) és [log](../evidence/gitops/dev-smoke.log) `smoke_log_sha256` értéke a megfelelő nyers bájtokból számolt SHA-256-tal egyezik ([E-029 és E-030](../evidence/README.md)). A [korábbi archív proof](../evidence/gitops/archive/v1.0.0-before-lf-fix/dev-verification.json) történeti forrás; nem az aktív promotion proof. |
| Budget riport implementációja | A `GET /api/reports/budget` v1.1.0 funkció [helyi integrációs tesztje](../evidence/ci/v11-integration-20261211.log) 15/15 sikeres, a [TRX](../evidence/ci/integration-v11.trx) megőrzött. A [DEV](../evidence/gitops/v1.1.0/dev-budget.json) és [PROD](../evidence/gitops/v1.1.0/prod-budget.json) runtime példa 100 HUF limit, 125 HUF kiadás, −25 HUF fennmaradó keret és `overLimit: true` ([E-022, E-030 és E-031](../evidence/README.md)). |
| Biztonsági sérülékenységek kezelése | A helyi [kezdeti Trivy JSON](../evidence/security/trivy-initial.json) 30 HIGH/CRITICAL leletet (28 HIGH, 2 CRITICAL), a [köztes JSON](../evidence/security/trivy-patched-runtime.json) 3 HIGH leletet rögzít. A [végső helyi vizsgálat](../evidence/security/trivy-image.json) a beállított, javítható HIGH/CRITICAL gate szerint 0 lelettel zárt ([E-008](../evidence/README.md)). Ez nem jelenti azt, hogy az image minden sérülékenységtől mentes, és nem azonos a később publikált GHCR artifact külön vizsgálatával. |

## Adatkezelés

Az AI-nak nem adtam feladatot titkok, `.env`, jelszavak, tokenek, kubeconfig, Secret-tartalom, DB dump vagy valódi személyes és pénzügyi adatok dokumentációba emelésére. A repository dokumentációja kizárólag szintetikus példákat és redaktált, megosztható evidence-hivatkozásokat használ.
