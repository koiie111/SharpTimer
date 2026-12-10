# B1-RULESET-01 targeted offline harness

Run only against a disposable MySQL 8 fixture from the site repository's
`plans/bhop/records/README.md`. Native API calls are stubs; actual
`GameRecords.cs`, `GameRulesContext.cs`, store/outbox and the SR advertisement
method are compiled from current source. Python extracts the SR advertisement
and actual B2 observer/pawn contract/restart methods at build.
No game server, live SQL, deployment or client acceptance is involved.

```powershell
$env:BHOP_TEST_CONNECTION='Server=127.0.0.1;Port=33382;User ID=root;Database=4ill_bhop;SslMode=None'
dotnet restore tests/ruleset/Ruleset.csproj --locked-mode
dotnet run --project tests/ruleset/Ruleset.csproj -c Release --no-restore
```

The harness checks the disposable marker before writes. It briefly changes
synthetic course 9001's pins to match the fake native sources, restoring its
`test-9001` identity and hashes in finally. It never changes the real B0 registry.
All temporary files/outbox are under the OS temp directory. Expected: 3670 checks (B1 plus linked B2 physics/restore regressions, including separate diagnostic-log and Russian player-notification assertions).
Run `tests/records` first for the 90 storage regressions (including grants).

## Gate contract

* `Admission` now reads Workshop ID and content hash as expected pins, never as
  evidence of what the engine loaded. `VerifiedRules` binds this admission to a
  value-only `LoadedRules` snapshot. Finish uses the observed hashes/interval.
* For the pinned B0 Linux engine, the content source is
  `Server.GameDirectory/bin/linuxsteamrt64/steamapps/workshop/content/730/3738112784`.
  It is not configurable to an arbitrary substitute directory. A single worker
  fingerprints all VPKs using the B0 sorted JSON fingerprint format, with a
  watcher armed before hashing. Reparse points, missing files or watcher errors
  close ranked. The seal must already exist at the map-load boundary. Engine
  loaded map/addon identity must also match. On the pinned Linux runtime the
  actual GetAddon result is read at OnMapStart through GameNativeIdentity;
  server_spawn is an event fallback. This harness stubs the native binding and
  does not certify its ABI or engine callback order. Unknown/non-numeric addon
  identity closes ranked rather than falling back to requested map or web lookup.
* Hot reload onto an already loaded map cannot certify its content. A subsequent
  map load is required. A content mutation/overflow poisons the seal for its whole
  lifetime; re-arm requires plugin reload, completed prehash, then map load.
  Unknown event ordering or an unsupported cache/mount layout stays closed.
* The game thread captures the 20 effective B0 cvars and movement settings,
  effective zone corners/options, native trigger geometry and stage/checkpoint
  bindings. It compares them every tick, at start and at finish. Unknown/mismatch
  logs a reason and clears active admission permanently, even if values return.
  Map generation, revision and tick changes also cancel the active attempt.
* `physics_hash` / `zones_hash` in an approved course must pin the schema-1
  **effective canonical snapshots** built by `BhopCaptureLoaded`, not cfg/JSON
  byte hashes. B0 file hashes/registry remain provenance, unchanged. Do not
  automatically copy observed values into an approved DB revision. Registration
  requires the outstanding actual map/rules/client acceptance.
* A bounded 256-item single-reader worker repeats the content hash check before
  outbox enqueue. Pending content checks participate in the 224-start threshold.
  No native state crosses this boundary. Disconnect/map change after the frozen
  finish cannot discard delivery; native legacy notification still requires the
  original live owner. `pending_content_check` is not a durability receipt.

Coverage: unknown context, each expected/observed mismatch, actual native sources
changed/restored during a run (map, Workshop, zone corners, trigger bounds,
checkpoint binding, cvars/plugin physics, tick, revision), poisoned content,
final file recheck, invalid payload isolation, matching commit after disconnect,
duplicate finish, 32-callback FIFO cleanup, old-map SR advertisement suppression.

Pending live: actual engine event/cache witness and lifecycle, native snapshot
cost, effective physics while moving/spawning in all styles, finish/file-check
latency and SLO/load. The real map remains ranked=false, revision=null.

## B2-PHYSICS-01 targeted regression

Actual BhopStart/BhopFinish and extracted BhopObservePlayer/BhopRestart are linked
in one plugin instance; only native pawn properties/calls are stubs. For 0/2/9
and two player identities, mutate each move-type field (including unknown enum),
each fixed multiplier (zero, .5, 1.5, NaN, positive/negative Infinity), both disabled-gravity flags,
missing/invalid pawn and throwing native physics, pawn-handle and interpolation reads. Check start, tick,
finish without a tick, restore before finish, raw new start without restart,
restart normalization and a writer changing physics during restart teleport.
All rejected IDs must have zero journal rows. Both restart teleports must zero impulse. Clean restart + fresh start and
all WALK/LADDER field pairs commit exactly once. Rejection reasons survive
restore/finish. No role API participates; actual role equality remains live.
The fake process enables acceptance solely for synthetic fixture pins; the real
registry/environment stays ranked=false/revision=null. Existing B1 observer,
disconnect, FIFO32 and old-map SR checks run in the same pass.
