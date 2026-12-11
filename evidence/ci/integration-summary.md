# E-002: PostgreSQL/HTTP integrációs tesztek

2026-12-11 UTC, Windows, .NET SDK 10.0.300, Docker Desktop és Testcontainers PostgreSQL. Nincs Git commit vagy távoli digest, így a forrás csak a helyi munkakönyvtárhoz köthető.

Parancs: dotnet test tests/SpendTrack.IntegrationTests --no-restore --logger 'trx;LogFileName=integration.trx' --results-directory evidence/ci -v:q

Elvárás: mind a 14 teszt sikeres, a valódi PostgreSQL-t igénylő UC és DB-kiesési teszt is. Tényleges: **14 sikeres, 0 sikertelen, 0 kihagyott**, időtartam 26 s, exit 0. Nyers eredmény: integration.trx; konzolkimenet: integration.log. A tesztcsomag HTTP/OpenAPI/metrika ellenőrzéseket és valódi PostgreSQL-alapú UC-01–04, párhuzamos import, konfliktus és DB-kiesési 503 eseteket tartalmaz. Ez a helyi alkalmazás/DB-viselkedést bizonyítja, a távoli GitHub CI-t nem.

Korábbi, elkülönített első próbálkozás: a Docker daemon hiánya miatt 7 DB nélküli teszt sikeres volt, 4 akkori DB-teszt DockerUnavailableException hibával állt le, exit 1. Ennek konzolkimenete az integration-attempt.log fájlban maradt. Az integration.trx jelenleg a későbbi, sikeres 14 tesztes futás nyers eredménye; a korábbi TRX nem lett megőrizve, ezért azt nem állítjuk mellékeltnek.
