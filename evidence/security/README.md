# E-008: helyi security és artifact bizonyíték

2026-12-11 UTC, Windows + Docker Desktop, Trivy 0.70.0 és Gitleaks v8.30.1 konténerből, NuGet audit .NET SDK 10.0.300-zal. Nincs Git commit/remote vagy GHCR digest. A pontos helyi image ID, a tar SHA-256 és a futó API-val való egyezés az artifact-summary.json fájlban van.

| Fájl | Tényleges tartalom |
|---|---|
| trivy-initial.json, trivy-initial.log | Első runtime image-en 30 javítható HIGH/CRITICAL lelet; a javítási előzmény, nem végső scan. |
| trivy-patched-runtime.json, trivy-patched-runtime.log | Frissített runtime után 3 BusyBox lelet; az Alpine csomagfrissítés előtti eredmény. |
| trivy-image.json, trivy-run.log | Exportált végső image archívumon HIGH/CRITICAL és --ignore-unfixed szűréssel 0 lelet, exit 0. Ez csak a javítható leletek kapuját igazolja. |
| sbom.cdx.json, sbom-run.log | Ugyanabból az image archívumból CycloneDX 1.6 SBOM, 32 komponens, exit 0. |
| gitleaks.json, gitleaks-run.log | Az akkori 152 Gitbe kerülő fájl redaktált directory scan-je: 0 lelet, exit 0. Azóta dokumentáció változott; Git history még nincs. |
| nuget-audit.log | Mind a hat projektben 0 ismert sérülékeny csomag, exit 0. |
| artifact-summary.json | Az exportált image és a futó API helyi image ID-ja egyezett: sha256:9b90c64aa1189a1d9f667292bf1c14a4c9b7e3da073958c2418e17b5502ce88f. Ez nem registry digest. |
| trivy-all-run.log | Későbbi, --ignore-unfixed nélküli scan-kísérlet: Docker daemon nem elérhető, exit 1. Nincs hozzá sérülékenységi eredmény. |

A scanner Docker socket csatolási kísérletét az automatikus jóváhagyási ellenőrzés túl széles hozzáférés miatt elutasította. A sikeres végső Trivy vizsgálat Docker socket nélkül, a Git által kizárt spendtrack-image.tar archívumból történt. Az archívumot, dumpokat és scanner cache-t ne add Githez. A távoli release és a Git-történet ellenőrzése még hátravan; lásd docs/SECURITY.md.
