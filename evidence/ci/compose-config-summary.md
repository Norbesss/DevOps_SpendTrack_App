# E-003: Compose konfiguráció

2026-12-11 UTC, Windows, Docker Compose CLI. A helyi .env véletlen tesztértékeket tartalmaz, Git által kizárt. Parancs: docker compose config --quiet. Elvárás: érvényes konfiguráció. Tényleges: exit 0; a legutóbbi nyers kimenet a compose-config.log fájlban van.

A konfigurációellenőrzés önmagában nem indít konténert. E-006 alatt a korábban elvégzett docker compose up -d --build, migráció és UC-01–04 smoke fő és külön spendtrack-cleanroom projekten is sikeres volt. A jelen dokumentációfrissítés alatt a Docker daemon nem érhető el; ez nem érvényteleníti a korábbi nyers Compose futásokat, de új konténeres próba csak a daemon újraindítása után végezhető.
