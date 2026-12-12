# Helyi Kubernetes telepítés

A jelen projekt helyi `kind-spendtrack` klasztert használ; DEV `spendtrack-dev`, PROD `spendtrack-prod`, Argo CD `argocd` namespace. A PROD oktatási szimuláció. A parancsok üzemeltetési referencia, itt nem futottak újra.

## Bootstrap és előfeltételek

Docker, kind, kubectl, OpenTofu, Helm, Bash és hálózati hozzáférés szükséges. A [bootstrap script](../scripts/bootstrap-k8s.sh) ellenőrzi a Docker daemont, szükség esetén a pinelt kind node image-dzsel létrehozza a klasztert, megköveteli a `kind-spendtrack` kontextust, majd OpenTofu init/fmt/validate/plan/apply lépéseket futtat. A [Tofu konfiguráció](../infra/tofu/main.tf) két namespace-et és külön kvótát készít (DEV: 500m/768Mi/10 Pod; PROD: 1500m/2Gi/15 Pod). A state helyi, Gitből kizárt. A bootstrap minden namespace-ben csak hiányzó `spendtrack-db` Secretet hoz létre véletlen jelszóval; értéket nem szabad dokumentációba vagy Gitbe írni. Az [Argo CD install script](../scripts/install-argocd.sh) a pinelt v3.2.0 manifestet telepíti.

```bash
kubectl config current-context # elvárt: kind-spendtrack
bash scripts/bootstrap-k8s.sh
bash scripts/install-argocd.sh
kubectl -n argocd apply -f deploy/gitops/applications/dev.yaml
kubectl -n argocd apply -f deploy/gitops/applications/prod.yaml
```

A [Helm chart](../deploy/helm/spendtrack/Chart.yaml) az API Deploymentet, DB StatefulSetet/PVC-t, Service-eket, ConfigMapet és migrációs Jobot írja le. Az Argo CD multi-source `main`-ből tölti a chartot és a környezeti digestet; [DEV](../deploy/gitops/applications/dev.yaml) és [PROD](../deploy/gitops/applications/prod.yaml) külön application. A `values-dev.yaml` 1, a `values-prod.yaml` 2 API replikát állít be. A kezdeti Helm validáció és kézi telepítési próba történeti evidence: [E-014–E-017](../evidence/README.md). Argo CD által kezelt release-nél a normál változtatási út a [promotion PR](GITOPS.md), nem kézi `helm upgrade`.

## Olvasási ellenőrzés és helyi hozzáférés

```bash
kubectl config current-context
kubectl get namespaces
kubectl -n argocd get applications
kubectl -n spendtrack-dev get deployment,pods,job,pvc
kubectl -n spendtrack-prod get deployment,pods,job,pvc
kubectl -n spendtrack-dev port-forward svc/spendtrack-api 18081:8080
# külön terminálban: curl -i http://127.0.0.1:18081/readyz
```

PROD ellenőrzéshez a port-forward lokális portja `18082`. A `/version`, `/readyz`, Pod imageID és Argo CD sync/health együtt ellenőrzendő; a tárolt [nyers bizonyítékok](../evidence/README.md) a 2026-12-12-i állapotot írják le, nem folyamatos elérhetőséget. A [biztonsági korlátok](SECURITY.md) miatt az API nem publikálandó nyilvánosan.
