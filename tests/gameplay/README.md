# B2 offline self-check

`dotnet run --project tests/gameplay/Gameplay.csproj -c Release -- --offline-only`
runs the state, native observer and local replay checks without a database.
Fresh start-zone departures default to ranked attempts; explicit practice/tools
remain latched until restart. Restoring physics in flight cannot revive a run.

Requires only the verified disposable MySQL fixture described in the site repo's
`plans/bhop/records/README.md`, plus B2 standalone SQL and additional B2 grants.
Never use a live database. Guards require the B1 marker and exclusively test-*
Workshop IDs. Test-owned map/course IDs: 9200 / 9201 / 9202 (not the 9101 fixture).

```powershell
$env:BHOP_TEST_CONNECTION='Server=127.0.0.1;Port=33382;User ID=root;Database=4ill_bhop;SslMode=None'
$env:BHOP_B2_EVIDENCE='E:/OSPanel/home/bhop-artifacts/b2/points-example.json'
dotnet restore tests/gameplay/Gameplay.csproj --locked-mode
dotnet run --project tests/gameplay/Gameplay.csproj -c Release --no-restore
```

Run once in full. `BHOP_B2_STORAGE_ONLY=1` selects targeted storage regressions;
unset it for the complete suite. Extracted.cs is generated/ignored: pinned
arithmetic + serializer come directly from upstream git object deaf860, native
practice/checkpoint/teleport observer and cleanup come from current actual code.
Only native calls are stubbed. Byte equality, 24 simultaneous >300s recordings,
bounded two-hour limit, disk failure/stall, queue references, actual cleanup,
pending SQLite protection, physics/handle/interpolation read failure and restore recorder abort, dirty revision/tier/moderation races, preferences,
anti-farm and real projection DTOs are exercised. Local files are under OS temp.
Reviewer regressions consume a map teleport permit after one discontinuity in
the same/next tick and hold catalog cleanup across MySQL commit → local ACK.
The timing/RAM print is a managed/local-storage observation, not a server SLO.

Run B1 records (with BHOP_TEST_GRANTS=1), then ruleset harness after B2. Preserve
their accepted coverage: 90 storage and 3668 ruleset/dispatch/pawn checks. The ruleset
harness's Start wrapper now runs the extracted actual safe restart for each fresh
B1 attempt; B2 practice transitions are separately tested using actual gate code.

Game engine/client, interpolation marker/trigger ordering, genuine replay bot,
physics of Auto/SW/HSW and privileged players, 24-client tick costs, full-disk
OS failure, slow native storage, crash/power-loss/SIGKILL windows and network
transport remain pending live. No native gameplay acceptance is claimed.
