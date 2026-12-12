# Üzemeltetési runbook

## Helyi indítás és ellenőrzés

A [gyorsindítás](../README.md) Docker Compose környezetében a `scripts/init-local.sh` készíti a Gitből kizárt `.env` fájlt. Az API loopbacken érhető el; a DB nem kap host portot. A `migrate` konténer egyszeri EF migrációja után lesz kész az API. Ellenőrzés:

```bash
docker info
bash scripts/init-local.sh
docker compose config --quiet
docker compose up -d --build
docker compose ps
curl -i http://127.0.0.1:8080/healthz
curl -i http://127.0.0.1:8080/readyz
bash scripts/smoke-test.sh
```

A `/healthz` a folyamatot, a `/readyz` a DB-kapcsolatot és a migrációk állapotát jelzi. Az UC-01–04 smoke szintetikus adatokat ír; meglévő éles adatokkal nem futtatandó. Hiba esetén `docker compose logs --tail=100 api migrate db`; DB-kiesésnél a readiness és az üzleti GET 503-at adhat. A korábbi kontrollált DB-incidens és 8 s helyi helyreállítás az [E-010 bizonyítékban](../evidence/README.md) és a [postmortemben](POSTMORTEM.md) található. Ez nem GitOps RTO.

## Monitoring és incidens

`docker compose --profile monitoring up -d` után a Prometheus `127.0.0.1:9090`, a Grafana `127.0.0.1:3000` címen érhető el. Az admin jelszó csak a helyi `.env`-ben van. A [mérési evidence](../evidence/README.md) szerint a readiness, HTTP hibaarány, p95 és `SpendTrackDependencyNotReady` riasztás helyi kontrollált forgalom mellett működött; nem történt 24 órás SLO-mérés. Incidensnél előbb a readiness, Pod/konténer állapot, DB elérés, logok és metrikák vizsgálandók. Az [architektúra](ARCHITECTURE.md) és a [biztonsági korlátok](SECURITY.md) segítik a hatókör megítélését.

## Adatmentés és helyreállítás

A [backup script](../scripts/backup.sh) új, Git-en kívüli `.dump` fájlt készít; nem ír felül meglévőt. A [restore script](../scripts/restore.sh) kizárólag új `spendtrack_restore_*` adatbázisba tölt vissza, és egy megadott szintetikus markert keres. Példa izolált laborban, ténylegesen ellenőrzött mentési fájllal:

```bash
bash scripts/backup.sh /tmp/spendtrack-test.dump
bash scripts/restore.sh /tmp/spendtrack-test.dump spendtrack_restore_check SYNTHETIC_MARKER
```

A helyreállítás után külön API-val ellenőrizendő a `/readyz`, a rekordszám és a marker teljes tartalma. A [korábbi próba E-011](../evidence/README.md) 18 tranzakciót és egy markert igazolt. A mentés utáni írásokat a korábbi dump nem tartalmazza. A `docker compose down -v`, PVC/DB törlés adatvesztést okoz; ez nem normál incidenskezelési lépés.

## GitOps hibakeresés

Kubernetesben először `kubectl config current-context` (elvárt `kind-spendtrack`), majd `kubectl -n argocd get applications`, `kubectl -n spendtrack-prod get deployment,pods,job,pvc` és az application státusz vizsgálandó. A kívánt digest, a Pod imageID, a `/version`, `/readyz` és a smoke eredmény együtt ad érdemi ellenőrzést. `OutOfSync / requiresPruning` esetén az elavult migrációs Jobot és naplóját azonosítani kell; az [E-032 történeti esetben](../evidence/README.md) célzott takarítás történt, mivel `prune: false`. A [GitOps dokumentum](GITOPS.md) tartalmazza a már végrehajtott rollback/recovery commitokat. Kézi Pod image-csere vagy Helm upgrade megkerüli a Gitben rögzített kívánt állapotot.
