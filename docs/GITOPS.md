# GitOps életciklus

## Publikált release és kívánt állapot

| Release | Forráscommit | GHCR manifest digest |
|---|---|---|
| [v1.0.0](https://github.com/Norbesss/DevOps_SpendTrack_App/releases/tag/v1.0.0) | `381bf4bdee69324df1939100e2ac50d257a77da7` | `sha256:72e9bacacd407aac8817c8b971f372d09df8d87c2fa74fbd2905071d7dadb2bd` |
| [v1.1.0](https://github.com/Norbesss/DevOps_SpendTrack_App/releases/tag/v1.1.0) | `00adcf22e73b8ecbf094086de228fe698ebad1a3` | `sha256:dac40ef81192a1a7b1abb53745a3408b517ee247312fff3d70f9fc3cdab98492` |

A helyi Docker image ID, a GHCR manifest digest, a release forráscommitja és a promotion konfigurációs commitja külön azonosító. A [Helm image helper](../deploy/helm/spendtrack/templates/_helpers.tpl) a digestet használja, ha be van állítva; a [DEV](../deploy/gitops/dev/values.yaml) és [PROD](../deploy/gitops/prod/values.yaml) fájlban maradt `tag: v1.0.0` emiatt megjelenítési maradvány, a tényleges image-et a v1.1.0 digest határozza meg.

Az [Argo CD DEV application](../deploy/gitops/applications/dev.yaml) és [PROD application](../deploy/gitops/applications/prod.yaml) a `main` két forrását használja: Helm chart és `$values` környezeti értékfájl. Az automatizált sync és self-heal be van kapcsolva, `prune: false`; az alkalmazás namespace-eit az OpenTofu hozza létre. A release workflow CI és security ellenőrzés után image-et publikál, majd manifestet, Trivy JSON-t és CycloneDX SBOM-ot csatol. A [promotion workflow](../.github/workflows/promote.yml) a publikált digesthez PR-t nyit; PROD esetén ellenőrzi a DEV kívánt digestjét és proofját: legfeljebb 48 óra, SHA-256 smoke log, egyező Git source revisionök, `Synced/Healthy`, 1/1 kész replika, runtime digest és sikeres smoke. A DEV proof létrehozását a [verification script](../scripts/verify-gitops-dev.py) végzi.

## Igazolt történeti események

- v1.0.0: [DEV PR #1](https://github.com/Norbesss/DevOps_SpendTrack_App/pull/1), [PROD PR #2](https://github.com/Norbesss/DevOps_SpendTrack_App/pull/2), [E-029](../evidence/README.md).
- v1.1.0: [DEV PR #3](https://github.com/Norbesss/DevOps_SpendTrack_App/pull/3), [PROD PR #4](https://github.com/Norbesss/DevOps_SpendTrack_App/pull/4), [E-030](../evidence/README.md) és [E-031](../evidence/README.md). A PROD promotion workflow [sikeres](https://github.com/Norbesss/DevOps_SpendTrack_App/actions/runs/48980253342).
- A PROD promotion merge commit `55fe8922650e232c28667cebc2068cf6de108575` célzott visszavonása (`git revert -m 1 --no-edit 55fe8922650e232c28667cebc2068cf6de108575`) a `f0e8c4527db427836b12ffb9eaa60375b11b88f2` rollback commitot adta. A rollback commit visszavonása `a87437d226b898565d79a671af13cbd7783488dc` recovery commitot eredményezett. Ezek **már végrehajtott történeti műveletek**, parancsuk nem futtatandó újra. Csak a PROD kívánt digestje változott; DEV v1.1.0 maradt. [E-033 és E-034](../evidence/README.md).

A rögzített végállapot DEV 1/1 és PROD 2/2 API, v1.1.0, `Synced/Healthy`. Az UC-01–04 smoke és budget ellenőrzés sikeres. A három PROD állapotban egy szintetikus marker JSON egyezett; ez egy tranzakció megőrzését bizonyítja, nem általános adatvesztésmentességet vagy sémadowngrade-et. GitOps RTO és megszakításmentesség nem lett mérve.

## Diagnosztika és későbbi üzemeltetés

Olvasási parancsok, kizárólag a `kind-spendtrack` kontextus ellenőrzése után:

```bash
kubectl config current-context
kubectl -n argocd get applications spendtrack-dev spendtrack-prod
kubectl -n spendtrack-prod get deployment,job,pod,pvc
kubectl -n argocd get application spendtrack-prod -o json
```

A konfigurációból képzett nevű migrációs Joboknál a korábbi befejezett objektum `OutOfSync / requiresPruning: true` állapotot okozott. A DEV `spendtrack-migrate-cad0d47b` és PROD `spendtrack-migrate-48147b85` Job naplóját és befejezett állapotát rögzítették, majd kizárólag ezeket a régi Jobokat távolították el; DB/PVC nem lett törölve. Részletek: [E-032](../evidence/README.md). Jövőbeli esetben előbb az application resource-listát, a Job állapotát és naplóját kell vizsgálni; célzott takarítás csak az objektum egyértelmű azonosítása és a megőrzendő állapot ellenőrzése után indokolt. Az Argo CD nem végez automatikus pruningot.
