# Architektúra

```mermaid
flowchart LR
  C[REST kliens] --> API[ASP.NET Core API]
  API --> APP[Validáció, CSV és riport]
  APP --> DB[(PostgreSQL)]
  API --> MET[/metrics és JSON stdout/]
  PROM[Prometheus] --> MET
  GRAF[Grafana] --> PROM
```

A moduláris monolit egy .NET 10 image. `Domain` tartalmazza a Category, Transaction, ImportBatch entitásokat; `Application` a pénz/CSV szabályokat; `Infrastructure` az EF Core PostgreSQL mappinget és migrációt; `Api` a HTTP határt, DB-tranzakciókat, hibakezelést és metrikát. A `Source, ExternalId` páron egyedi DB-index védi az importot, az importálás advisory transaction lockot használ, és csak teljes validáció után ment. A `Category` törlése kapcsolódó tranzakcióval 409; a FK `Restrict`. A `ImportBatchId` FK opcionális.

Helyben az API csak `127.0.0.1:8080` címen érhető el. A Compose `backend` hálózatban `db`, `migrate` és `api` service névvel beszél; a DB nem publikál portot. A `migrate` egyszeri konténer a sémafrissítést végzi, utána indul az API. A `readyz` a DB-kapcsolatot és a migrációk hiányát ellenőrzi. Az API több példánya nem migrál magától.

Kubernetesben a DEV és PROD külön namespace, DB StatefulSet, PVC és runtime Secret; az IaC a namespace-et és kvótát, a Helm az alkalmazás erőforrásait, az Argo CD a Gitben tárolt állapotot kezeli. A namespace önmagában nem hálózati izoláció. Nincs több gépre kiterjedő HA, automatikus DB failover vagy internetes hitelesítés.
