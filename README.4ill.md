# 4ill BHOP — B0/B1 foundation + B2 gameplay

Local isolated fork of SharpTimer v0.4.2, upstream commit
`deaf86087389e76178730607e3a26c7ac82bdeef`, branch `codex/bhop`.
Upstream LICENSE and capability/assembly names are preserved. Owner fork:
`https://github.com/koiie111/SharpTimer`, published branch `codex/bhop`.

Build: `dotnet restore src/SharpTimer.csproj --locked-mode`, then
`dotnet build src/SharpTimer.csproj -c Release --no-restore` (.NET SDK 10.0.400).
Policy check: `dotnet run --project tests/foundation/Foundation.csproj -c Release`.

B0 limits selection to styles 0/2/9 and Standard mode. Standard uses the pinned
rcnoob BHOP physics (1000 airaccelerate, 5 accelerate, 30 wishspeed, 4 friction).
Upstream's Standard was 150/10/30/5.2 and rewrote server cvars on each movement
command; an external cfg alone could not preserve the requested physics.
This fork must not submit to upstream global leaderboards.

Versioned config, runtime artifact hashes, seams and live checklist are owned by
`koiie111/4ill.ru`, `plans/bhop/foundation/` and `plans/bhop/source-lock.json`.
No production installation or client compatibility is claimed. B0 runtime pins,
nativeexit1 overlay, compile API 375, managed API 379 and .NET runtime 10.0.3
are unchanged. The ranked map remains closed pending client acceptance.

B1 adds `SharpTimerAPI/BhopRecords.cs`, additive capability
`sharptimer:bhop_records_v1`, and `src/Bhop/` journal, SQLite outbox and reader.
`!top`, `!rank`, `!sr` use the BHOP reader; `!weekly` uses the last 168 hours.
Legacy PlayerRecords/JSON reads and writes are bypassed or disabled; upstream
tables are retained. Legacy FinishMapEvent keeps its signature and is emitted
after commit with transactional PB/SR flags for the same connected player.
The new value-only event describes a measured finish, not a commit receipt.

Storage configuration is external: `BHOP_DB_CONNECTION_STRING` (database must
be `4ill_bhop`, plugin account only, private/TLS transport), absolute
`BHOP_OUTBOX_PATH` outside Git/addon, and positive `BHOP_SERVER_ID`.
`BHOP_RANKED_ACCEPTED` defaults closed; **do not enable it or seed a real active
revision before the outstanding B0/client/ruleset acceptance**. A verified DB
revision and open admission timeline must match a verified loaded rules context
(Workshop/content, effective zones/physics, tick interval); healthy local
storage is also required. See `tests/ruleset/README.md` for the targeted gate
contract and offline checks. Practice remains available when storage is closed.

Offline harness (isolated MySQL 8 fixture required):
`dotnet restore tests/records/Records.csproj --locked-mode`, then set
`BHOP_TEST_CONNECTION` and run
`dotnet run --project tests/records/Records.csproj -c Release --no-restore`.
SQL, shared PHP query, minimal grants, exact repeat commands and evidence:
`E:/OSPanel/home/bhop-site/plans/bhop/records/README.md` in the site repository.
B2 adds the explicit practice gate, safe restart, 10 bound/owned checkpoints,
PB-only points worker, separate preferences, bounded upstream-format replay files,
catalog/retention and one bot queue. Build version: 0.4.2+4ill.b2. Commands remain
usable through chat menus; !help is no longer captured (use !helpbhop).

Additional absolute BHOP_REPLAY_PATH is required for ranked storage health.
Install cfg/SharpTimer/bhop-b2.cfg after frozen B0 overlay; the fork executes it
after config/custom_exec. It never enables ranked acceptance. Recorder: 24 sessions,
128-frame blocks / 8 queued blocks, hard 460800-frame (2h @64) ceiling and 256 MiB
free-space floor. Overrun is visibly missing, never a truncated ready replay.
Slow/full storage closes new ranked, time delivery remains independent.

Read the site repo plans/bhop/gameplay/README.md for the exact catalog protocol,
standalone SQL/grants, retention/backup contract, command list and pending live.
Offline tests: tests/gameplay/README.md. B0/B1 retain their accepted_offline /
awaiting_live status. B2-PHYSICS-01 passed targeted offline review (site
plans/bhop/reviews/B2.md); B2 is accepted_offline / awaiting_live. Fixed per-pawn multipliers and WALK/LADDER admission
are checked at start/tick/finish. Restart cancels first, restores the fixed
pawn contract and verifies it after teleport before arming a fresh attempt.
Restore alone never revives an attempt. Pawn-handle/interpolation read failures
also latch practice and abort recording. See tests/ruleset/README.md.
Reviewer fixed one-use teleport permits, pre-ACK catalog replay protection and
key-display preference persistence/defaults. B3 website was accepted offline in the site repo.
B4 Panorama passed independent offline review; see README.panorama.md.
B5 release packaging is prepared in the website repo plans/bhop/release, awaiting
separate B5 review. No engine/physics/store/HUD source changes for B5.
Current binary version remains 0.4.2+4ill.b4; source/package identity is the exact
commit and SHA-256 in the release manifest, not a new version label.
Native replay bot, interpolation/trigger witnesses, physical playthroughs and
resource SLO are still unverified on the real runtime/client.


## Replay bot dependency (2026-11-07)

BHOP replay bots require `tools/BotNavSupport` on the audited Linux server build.
The module skips only the pinned CS2Fixes navigation guard; it adds no physics
hooks. Its `bhop:botnav_ready` capability must be ready before a ranked attempt
can start; a missing, failed or stopped provider closes admission and invalidates
an already running attempt through the existing context latch. A changed engine
library requires a new binary/signature audit, never an automatic offset fallback.

`dotnet run --project tests/botnav/BotNavChecks.csproj -c Release` checks the actual
mapping/range/readiness code without native writes. A private native smoke after
the repair streamed 600 binary1 frames through the loaded recorder/Feed and stock
ReplayPlayback to a test bot: 400 WALK, 200 OBSERVER, 200 duck samples, exact poses.
This verifies native playback binding; it does not claim a genuine finish, PB,
weekly/non-PB selection or the 24-player acceptance matrix. Synthetic smoke files
never enter the public run journal or replay catalog.


Launch maintenance 07.11.2026: normal style initialization uses the validated
PlayerPawn handle instead of the generic Pawn alias during connect/spawn.
Absent optional Discord config is skipped; existing invalid config still reports
its parse/load failure. Owner authorized ranked and VIP/month opening and waived
24-real-player load acceptance. No synthetic runs are public launch records.

Actual startup trace located the remaining connect warning in PrintAllEnabledCommands:
currentMapName can be null before map data initialization. Help now treats unknown
map as the BHOP checkpoint-command branch; SURF still gets its location commands.
`python tests/welcome/run.py --out <new external directory>` compiles the actual
method with console stubs. Before/after reproduction: original NullReferenceException,
fixed3cases pass (initializing, BHOP, SURF); this is not native gameplay proof.
Connection errors retain their phase and stack for diagnosis.
