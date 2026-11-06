# 4ill BHOP — B0 foundation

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
No production installation or client compatibility is claimed. This is a baseline,
not the B1 journal/outbox or B2 practice/replay implementation.
