# B4 Panorama harness

`dotnet restore tests/panorama/Panorama.csproj --locked-mode`
`dotnet run --project tests/panorama/Panorama.csproj -c Release --no-restore`

Links the actual GamePanorama, GamePanoramaFinish, Presentation, Dispatcher and
generated HudContract. Replaces engine/native surface, timer/player wrappers,
B1 async reader and B2 action endpoints with controlled fakes. Tests late awaits
across identity/map/layout/target/style/close, personal state, capture coexistence,
release, bounded transport and measured finish→commit→new-attempt leases. No DB,
engine, client delivery or actual click transport is exercised.

Ruleset harness only adds no-op HUD seams and excludes new native presenter;
its B1/B2 assertions, pins, old probes and DB data are unchanged. B4 does not
require starting the disposable MySQL fixture. Preferences add JSON fields with
normal/true/true defaults through the existing B2 persistence path.

Reviewer: 49 lifecycle checks include spectator slot reuse with changed SteamID
and same-Steam timer replacement. Optional export adds 22 assertions and writes
menu fixtures from actual presenter/native-stub writes, rather than hand-written
labels or active states:
`dotnet run --project tests/panorama/Panorama.csproj -c Release --no-restore -- --preview-states addon/preview-states/menu.json`
This export uses synthetic long names/pages, not a DB or real client snapshot.
