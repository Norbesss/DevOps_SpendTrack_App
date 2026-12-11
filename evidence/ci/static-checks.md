# E-005: statikus ellenőrzések

2026-12-11 00:23 UTC, Windows. `dotnet format SpendTrack.slnx --verify-no-changes --no-restore --verbosity quiet`: exit 0. `C:\Program Files\Git\bin\bash.exe -n scripts/*.sh`: exit 0. `docker compose config --quiet`: exit 0, a Docker felhasználói configjának hozzáférésére warning szerepel a nyers logban. A Grafana dashboard `python -c "import json; json.load(open('monitoring/grafana/dashboards/spendtrack.json'))"` parancsa: érvényes JSON, exit 0. Nincs commit/digest. Ezek nem igazolják a Helm chart renderelését, az OpenTofu provisioninget vagy a CI-futást.
