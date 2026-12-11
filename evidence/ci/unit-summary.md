# E-001: egységteszt

2026-12-11 UTC, Windows, .NET SDK 10.0.300, commit/digest: nincs.

Parancs: `dotnet test tests/SpendTrack.UnitTests --no-build --logger 'trx;LogFileName=unit.trx' --collect:'XPlat Code Coverage' --results-directory evidence/ci -v:q`

Elvárás: minden unit teszt sikeres. Tényleges eredmény az utolsó futásban: 18 sikeres, 0 sikertelen, 0 kihagyott, 177 ms; exit 0. A Cobertura XML összesített line-rate 0,7903 és branch-rate 0,84; csomagszinten `SpendTrack.Application` line-rate 0,9512, `SpendTrack.Domain` 0,4761. Az API és DB nincs benne ebben a coverage scope-ban.
