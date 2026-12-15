using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using MySqlConnector;
using SharpTimer;
using SharpTimer.Bhop;
using SharpTimerAPI.Bhop;

var connection = Environment.GetEnvironmentVariable("BHOP_TEST_CONNECTION") ?? throw new Exception("isolated fixture connection required");
async Task Exec(string sql) { await using var c = new MySqlConnection(connection); await c.OpenAsync(); using var cmd = new MySqlCommand(sql,c); await cmd.ExecuteNonQueryAsync(); }
async Task<long> Count(string sql) { await using var c = new MySqlConnection(connection); await c.OpenAsync(); using var cmd = new MySqlCommand(sql,c); return Convert.ToInt64(await cmd.ExecuteScalarAsync()); }
int checks = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
Check(await Count("SELECT COUNT(*) FROM bhop_fixture_marker WHERE id=1 AND label='B1 disposable fixture'") == 1 &&
    await Count("SELECT COUNT(*) FROM bhop_maps WHERE workshop_id NOT LIKE 'test-%'") == 0, "fixture guard; no real course enabled");
Environment.SetEnvironmentVariable("BHOP_DB_CONNECTION_STRING", connection);
Environment.SetEnvironmentVariable("BHOP_SERVER_ID", "999");
Environment.SetEnvironmentVariable("BHOP_RANKED_ACCEPTED", "true"); // this fake process only
var root = Path.Combine(Path.GetTempPath(), "bhop-ruleset-" + Guid.NewGuid());
Server.GameDirectory = root;
var content = Path.Combine(root, "bin/linuxsteamrt64/steamapps/workshop/content/730/3738112784");
Directory.CreateDirectory(content);
var vpk = Path.Combine(content, "3738112784.vpk");
await File.WriteAllTextAsync(vpk, "synthetic bytes; never a playable map");
Environment.SetEnvironmentVariable("BHOP_OUTBOX_PATH", Path.Combine(root, "outbox.db"));
var plugin = new SharpTimer.SharpTimer();
plugin.SeedCvars();
Utilities.Triggers.Add(new CBaseTrigger());
var player = new CCSPlayerController(); var timer = new PlayerTimerInfo();
plugin.connectedPlayers[player.Slot] = player; plugin.playerTimers[player.Slot] = timer;
async Task Until(Func<bool> condition, string message, bool pump = true, bool refresh = false)
{
    for (int i=0;i<500;i++) { if (pump) plugin.Pump(); if (condition()) return; if(refresh)plugin.Refresh(); await Task.Delay(20); }
    throw new Exception("timeout: " + message);
}
try
{
    plugin.Init();
    // A seal prepared after map load cannot bless the already loaded bytes.
    plugin.LoadMap();
    await Until(() => plugin.ContentReady, "preload seal");
    Check(plugin.Capture() == null, "late file hash cannot certify loaded map / hot reload");
    plugin.LoadMap();
    var loaded = plugin.Capture() ?? throw new Exception("native adapter capture");
    plugin.LoadMap(spawnBefore:true);
    var earlySpawn = plugin.Capture();
    Check(earlySpawn != null && earlySpawn.ContentHash == loaded.ContentHash &&
        earlySpawn.PhysicsHash == loaded.PhysicsHash && earlySpawn.ZonesHash == loaded.ZonesHash,
        "server_spawn before OnMapStart preserves actual adapter context");
    plugin.LoadMap();
    loaded = plugin.Capture() ?? throw new Exception("post-start adapter capture");
    Console.WriteLine("SYNTHETIC_CONTENT_ROOT="+content);
    Console.WriteLine("OBSERVED_CONTENT_HASH="+loaded.ContentHash);
    var canonical = new Admission(9001,9001,Server.MapName,loaded.PhysicsHash,loaded.ZonesHash,loaded.TickIntervalNs,1,true,"3738112784",loaded.ContentHash);
    // Only synthetic 9001 in this disposable container is temporarily certified.
    // B0 registry and real course revision remain untouched/closed.
    await Exec($"UPDATE bhop_maps SET workshop_id='3738112784',enabled=1 WHERE id=9001; UPDATE bhop_course_revisions SET content_hash='{loaded.ContentHash}',physics_hash='{loaded.PhysicsHash}',zones_hash='{loaded.ZonesHash}',verified=1 WHERE id=9001; DELETE FROM bhop_admission WHERE course_revision_id=9001; INSERT INTO bhop_admission VALUES(9001,1,1); UPDATE bhop_state SET ranked_pause=0 WHERE id=1;");
    // Native timer callbacks are stubs: explicitly poll after the fixture update,
    // rather than racing the one startup GetAdmission query against that update.
    await Until(() => plugin.AdmissionReady, "storage ready",refresh:true);
    var dbRules=await new RecordStore(connection).GetAdmission(Server.MapName,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    Check(dbRules?.WorkshopId==canonical.WorkshopId && dbRules.ContentHash==canonical.ContentHash, "admission reads Workshop/content pins from DB");
    plugin.SetAdmission(dbRules);
    Check(RulesContext.Mismatch(canonical,loaded) == null, "matching immutable observed context");

    long count = await Count("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id=9001");
    void Denied(string name)
    {
        plugin.Start(player,timer);
        Check(timer.BhopRules == null && !plugin.BhopStorage.RankedStartAllowed, name + " closes ranked");
        plugin.Finish(player,timer,101);
    }
    foreach (var (label, bad) in new (string,Admission?)[] {
        ("unknown",null), ("map",canonical with {MapName="other"}),
        ("workshop",canonical with {WorkshopId="different"}), ("content",canonical with {ContentHash=new string('e',64)}),
        ("zones",canonical with {ZonesHash=new string('e',64)}), ("physics",canonical with {PhysicsHash=new string('e',64)}),
        ("tick",canonical with {TickIntervalNs=1}) })
    { plugin.SetAdmission(bad); Denied(label + " DB/observed mismatch"); }
    plugin.SetAdmission(canonical);
    plugin.EmitSpawn(""); Denied("unknown loaded Workshop");
    plugin.EmitSpawn("3070665979"); Denied("legacy Workshop loaded with candidate rules");
    plugin.EmitSpawn("3070509095"); Denied("CYBERSHOKE Workshop loaded with candidate rules");
    plugin.EmitSpawn("3738112784");
    ConVar.Values.Remove("sv_gravity"); Denied("unknown effective cvar"); plugin.SeedCvars();
    plugin.currentMapStartC1 = new(); Denied("unknown zones"); plugin.currentMapStartC1 = new(1,2,3);
    Check(await Count("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id=9001") == count, "all denied starts/finishes create no journal run");

    // B2-PHYSICS-01: actual observer + start/finish + restart, native reads/writes only stubbed.
    var pawn=player.PlayerPawn.Value!;
    var negatives=new List<(string Name,Action Change,Action Restore)>();
    foreach(var field in new[]{"MoveType","ActualMoveType"})
        foreach(int move in new[]{0,1,3,4,5,6,7,8,10,11,255}) {
            var bad=(MoveType_t)move;
            negatives.Add(($"{field}={move}",()=>{if(field=="MoveType")pawn.MoveType=bad;else pawn.ActualMoveType=bad;},
                ()=>{pawn.MoveType=MoveType_t.MOVETYPE_WALK;pawn.ActualMoveType=MoveType_t.MOVETYPE_WALK;}));
        }
    foreach(var field in new[]{"GravityScale","ActualGravityScale","TimeScale","VelocityModifier","Friction"}) {
        void Set(float value) {switch(field) {
            case "GravityScale":pawn.GravityScale=value;break;case "ActualGravityScale":pawn.ActualGravityScale=value;break;
            case "TimeScale":pawn.TimeScale=value;break;case "VelocityModifier":pawn.VelocityModifier=value;break;case "Friction":pawn.Friction=value;break;
        }}
        foreach(float bad in new[]{0f,.5f,1.5f,float.NaN,float.PositiveInfinity,float.NegativeInfinity})
            negatives.Add(($"{field}={bad}",()=>Set(bad),()=>Set(1f)));
    }
    negatives.Add(("GravityDisabled",()=>pawn.GravityDisabled=true,()=>pawn.GravityDisabled=false));
    negatives.Add(("GravityActuallyDisabled",()=>pawn.GravityActuallyDisabled=true,()=>pawn.GravityActuallyDisabled=false));
    negatives.Add(("missing pawn",()=>player.PlayerPawn.Value=null,()=>player.PlayerPawn.Value=pawn));
    negatives.Add(("invalid pawn",()=>pawn.IsValid=false,()=>pawn.IsValid=true));
    negatives.Add(("unknown native physics",()=>pawn.ThrowOnPhysicsRead=true,()=>pawn.ThrowOnPhysicsRead=false));
    negatives.Add(("unreadable pawn handle",()=>player.PlayerPawn.ThrowOnRead=true,()=>player.PlayerPawn.ThrowOnRead=false));
    negatives.Add(("unreadable interpolation witness",()=>pawn.ThrowOnInterpolationRead=true,()=>pawn.ThrowOnInterpolationRead=false));
    var deniedIds=new HashSet<Guid>();
    foreach(int style in new[]{0,2,9})foreach(ulong steam in new[]{76561198010000999UL,76561198010000998UL}) {
        // Distinct ordinary/privileged identities use identical gates: no permissions are queried.
        player.SteamID=steam;timer.currentStyle=style;
        pawn.Velocity=new(800,-400,1600);int teleports=pawn.VelocityTeleports;
        plugin.Restart(player);
        Check(pawn.Velocity==new CounterStrikeSharp.API.Modules.Utils.Vector(0,0,0)&&pawn.VelocityTeleports==teleports+2,
            $"{style}/{steam} actual restart zeroes impulse at both native teleports");
        foreach(var (name,change,restore) in negatives) {
            plugin.Restart(player);change();plugin.RawStart(player,timer);var id=timer.BhopRunId;deniedIds.Add(id);
            Check(timer.BhopRules==null&&!timer.BhopAttempt.Armed&&timer.BhopAttempt.Reason!="new_start_required",$"{style}/{steam} {name} start rejects with reason");
            restore();plugin.ObservePawn(player);plugin.Finish(player,timer,110);
            Check(!timer.BhopAttempt.Armed&&timer.BhopRules==null,name+" restore without a fresh start cannot rearm rejected start");

            plugin.Start(player,timer);Check(timer.BhopRules!=null,name+" tick begins admitted");deniedIds.Add(timer.BhopRunId);
            change();plugin.ObservePawn(player);string reason=timer.BhopAttempt.Reason;restore();plugin.ObservePawn(player);
            Check(timer.BhopRules==null&&!timer.BhopAttempt.Armed&&timer.BhopAttempt.Reason==reason,name+" tick cancellation survives restore");
            plugin.Finish(player,timer,111);Check(timer.BhopAttempt.Reason==reason,name+" finish preserves observed rejection reason");

            plugin.Start(player,timer);deniedIds.Add(timer.BhopRunId);change();plugin.Finish(player,timer,112);restore();
            Check(timer.BhopRules==null&&!timer.BhopAttempt.Armed,name+" finish independently rejects without tick");
            plugin.ObservePawn(player);plugin.Finish(player,timer,113);
            Check(timer.BhopRules==null&&!timer.BhopAttempt.Armed,name+" finish restore cannot revive old attempt");

            plugin.Start(player,timer);deniedIds.Add(timer.BhopRunId);change();plugin.Restart(player);
            bool readable=!player.PlayerPawn.ThrowOnRead&&player.PlayerPawn.Value is {IsValid:true}&&!pawn.ThrowOnPhysicsRead&&!pawn.ThrowOnInterpolationRead;
            Check(readable?timer.BhopAttempt.Armed:!timer.BhopAttempt.Armed,name+" restart normalizes fixed fields or fails closed");
            restore();plugin.Finish(player,timer,114);Check(timer.BhopRules==null,name+" restart never finishes former attempt");

            // Another writer/map output still changing the pawn at restart cannot be blessed.
            plugin.DuringRestartTeleport=change;plugin.Restart(player);plugin.DuringRestartTeleport=null;
            Check(!timer.BhopAttempt.Armed,name+" post-teleport restart rechecks physics");
            restore();plugin.ObservePawn(player);plugin.Finish(player,timer,115);
            plugin.RawStart(player,timer);
            Check(timer.BhopRules!=null&&timer.BhopAttempt.Armed,name+" fresh start zone departure re-arms records automatically");
        }
        foreach(var move in new[]{MoveType_t.MOVETYPE_WALK,MoveType_t.MOVETYPE_LADDER})
            foreach(var actual in new[]{MoveType_t.MOVETYPE_WALK,MoveType_t.MOVETYPE_LADDER}) {
                plugin.Restart(player);pawn.MoveType=move;pawn.ActualMoveType=actual;plugin.RawStart(player,timer);
                Check(timer.BhopRules!=null,$"style {style} legal WALK/LADDER pair {move}/{actual} starts");
                plugin.ObservePawn(player);Check(timer.BhopRules!=null,"legal ladder transition remains admitted");
                var valid=timer.BhopRunId;plugin.Finish(player,timer,120+style);
                await Until(()=>plugin.HasCommitStatus,"legal pawn commit",pump:false);
                plugin.Pump();plugin.Pump();plugin.Pump();
                Check(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{valid}' AND valid=1")==1,"legal pawn finish journals once");
            }
    }
    Check(await Count("SELECT COUNT(*) FROM bhop_runs WHERE run_id IN ("+string.Join(",",deniedIds.Select(id=>"'"+id+"'"))+")")==0,
        "all linked pawn start/tick/finish/restart/restore negatives create no journal rows");
    timer.currentStyle=0;
    // Distinct runner, same production start/observer/finish, SQLite and MySQL path.
    // Ruleset may run repeatedly against the same disposable journal.
    do { player.SteamID=76561198020000000UL+(ulong)Random.Shared.Next(10000000); }
    while(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE steam_id64='{player.SteamID}'")!=0);
    plugin.Start(player,timer);
    var cancelledRun=timer.BhopRunId;
    pawn.InterpolationFrame++;
    plugin.ObservePawn(player);
    plugin.Finish(player,timer,1200);
    Check(timer.BhopRules==null&&timer.BhopAttempt.Reason=="external_teleport","unmatched teleport cannot finish");
    Guid best=Guid.Empty;
    foreach(int ticks in new[]{12200,10900,12400}) {
        plugin.Start(player,timer);
        Check(timer.BhopRules!=null,"restart and fresh departure restore ranked");
        for(int i=0;i<3;i++) {
            Server.TickCount+=10;
            // Native trace: the destination frame is already visible at OnStartTouch.
            pawn.InterpolationFrame++;
            plugin.MapTeleport(player);
            Server.TickCount+=i%2;
            plugin.ObservePawn(player);
        }
        Check(timer.BhopRules!=null,"repeated map falls keep the run admitted");
        var id=timer.BhopRunId;
        plugin.Finish(player,timer,ticks);
        await Until(()=>plugin.HasCommitStatus,"map fall finish",pump:false);
        plugin.Pump();plugin.Pump();plugin.Pump();
        if(ticks!=12400)best=id;
        Check(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{id}' AND valid=1 AND timer_ticks={ticks}")==1,"finish reaches journal exactly once");
        Check(await Count($"SELECT COUNT(*) FROM bhop_bests WHERE run_id='{best}' AND steam_id64='{player.SteamID}'")==1,"first PB, improvement and slower run retain correct best");
    }
    Check(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{cancelledRun}'")==0,"unmatched teleport leaves no record");
    player.SteamID=76561198010000999;
    count=await Count("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id=9001");
    StEventSenderCapability.Sender.Events=0;

    // Mutate actual native-stub sources, observe, restore BEFORE finish. The
    // cancellation must latch; checking only finish-vs-start would miss these.
    var originalMap = Server.MapName;
    foreach (var (name,change,restore) in new (string,Action,Action)[] {
        ("map",()=>Server.MapName="other",()=>Server.MapName=originalMap),
        ("workshop",()=>plugin.EmitSpawn("other"),()=>plugin.EmitSpawn("3738112784")),
        ("zones",()=>plugin.currentMapEndC2=new(9,9,9),()=>plugin.currentMapEndC2=new(4,5,6)),
        ("physics",()=>ConVar.Values["sv_gravity"].StringValue="700",()=>plugin.SeedCvars()),
        ("native zone bounds",()=>Utilities.Triggers[0].Collision.Mins.X=99,()=>Utilities.Triggers[0].Collision.Mins.X=1),
        ("checkpoint binding",()=>plugin.cpTriggers[1]=2,()=>plugin.cpTriggers.Clear()),
        ("plugin physics",()=>plugin.maxStartingSpeed=500,()=>plugin.maxStartingSpeed=320),
        ("tick",()=>Server.TickInterval=0.01f,()=>Server.TickInterval=0.015625f),
        ("revision",()=>plugin.SetAdmission(canonical with {CourseRevisionId=9002}),()=>plugin.SetAdmission(canonical)),
        ("unknown context",()=>ConVar.Values.Remove("sv_gravity"),()=>plugin.SeedCvars()) })
    {
        plugin.Start(player,timer); Check(timer.BhopRules != null, name + " begins admitted");
        change(); plugin.Observe(); restore(); plugin.Observe();
        Check(timer.BhopRules == null && timer.BhopAttempt.Mode==AttemptMode.Practice, name + " mid-run cancellation survives restore in the HUD");
        plugin.Finish(player,timer,102);
    }
    // Finish independently checks native values even without an intervening tick.
    plugin.Start(player,timer); Server.TickInterval=0.01f; plugin.Finish(player,timer,103); Server.TickInterval=0.015625f;
    Check(await Count("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id=9001") == count, "all mid-run negatives create no valid run (no journal rows)");

    // Keep the reviewer's FIFO cleanup regression: commit callback behind 32
    // actions must retain the connected owner until it has fired.
    plugin.Start(player,timer);var invalid=timer.BhopRunId;plugin.Finish(player,timer,0);
    await Until(()=>plugin.Utils.Messages.Any(m=>m.Contains("invalid_payload")),"invalid payload isolated");
    Check(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{invalid}'")==0,"invalid finish isolated, verifier remains available");
    plugin.Start(player,timer); Check(timer.BhopRules != null, "matching native context admits");
    var attached = timer.BhopRunId;
    plugin.Backlog(32); plugin.Finish(player,timer,123);
    await Until(() => plugin.HasCommitStatus, "attached commit", pump:false);
    plugin.Pump(); plugin.Pump(); plugin.Pump();
    Check(StEventSenderCapability.Sender.Events == 1, "legacy committed finish survives 32-action backlog");
    plugin.Finish(player,timer,123); // second touch
    Check(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{attached}' AND valid=1") == 1, "matching finish committed exactly once");

    plugin.Start(player,timer); var disconnected = timer.BhopRunId;
    plugin.Finish(player,timer,122);
    plugin.connectedPlayers.Clear(); plugin.playerTimers.Clear();
    await Until(() => plugin.HasCommitStatus, "disconnect commit", pump:false);
    Check(await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{disconnected}' AND valid=1 AND JSON_UNQUOTE(JSON_EXTRACT(payload,'$.PhysicsHash'))='{loaded.PhysicsHash}' AND JSON_UNQUOTE(JSON_EXTRACT(payload,'$.ZonesHash'))='{loaded.ZonesHash}'") == 1,
        "verified finish delivered after disconnect with observed hashes");
    plugin.Pump();plugin.Pump();plugin.Pump();
    Check(StEventSenderCapability.Sender.Events == 1, "disconnect suppresses native legacy event, not delivery");

    plugin.RunAd(); await plugin.AdEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
    plugin.ChangeMap();
    plugin.AdRelease.SetResult(new() {{1,new PlayerRecord {PlayerName="old_map_record",TimerTicks=123}}});
    await Task.Delay(100);plugin.Pump();
    Check(!plugin.Utils.Messages.Any(s=>s.Contains("current_sr")), "SR advertisement from prior map suppressed");
    Server.MapName=originalMap; plugin.currentMapName=originalMap; plugin.LoadMap(); plugin.SetAdmission(canonical);
    plugin.connectedPlayers[player.Slot]=player;plugin.playerTimers[player.Slot]=timer;
    plugin.Start(player,timer);Check(timer.BhopRules!=null,"content mutation scenario starts admitted");
    var rejected = timer.BhopRunId;
    await File.WriteAllTextAsync(vpk,"changed content, same map name and tick");
    await Until(()=>!plugin.ContentReady,"content watcher poison");
    plugin.Observe(); await File.WriteAllTextAsync(vpk,"synthetic bytes; never a playable map");
    plugin.Observe();plugin.Finish(player,timer,1);
    Check(timer.BhopRules==null && await Count($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{rejected}'")==0,
        "content change-then-restore cancels active attempt, no valid run");
    Denied("poisoned loaded content");
    Check(plugin.Utils.Messages.Any(s=>s.Contains("rules=")), "closure reason observable in diagnostic log");
    Check(plugin.Utils.Messages.Any(s=>s.Contains("BHOP: условия карты изменились — попытка переведена в тренировку")),
        "rules change explains practice fallback in Russian player chat");
    Check(!plugin.BhopStorage.RankedStartAllowed,"unknown content remains ranked closed");
    // Recheck is an independent final disk gate, even if watcher delivery lags.
    using var fresh = ContentSeal.Prepare(content) ?? throw new Exception("fresh seal");
    var hash = fresh.Hash!;
    await File.WriteAllTextAsync(vpk,"different again");
    Check(!fresh.Recheck(hash),"final worker recheck rejects changed bytes");
    Console.WriteLine($"PASS {checks} targeted ruleset/dispatch checks; native calls are stubs, no live acceptance");
}
finally
{
    await plugin.Close();
    // Restore fixture identity for safe repeat / storage guard.
    await Exec("UPDATE bhop_maps SET workshop_id='test-9001' WHERE id=9001; UPDATE bhop_course_revisions SET content_hash=REPEAT('a',64),physics_hash=REPEAT('b',64),zones_hash=REPEAT('c',64) WHERE id=9001;");
}
