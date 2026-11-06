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
var content = Path.Combine(root, "bin/linuxsteamrt64/steamapps/workshop/content/730/3070665979");
Directory.CreateDirectory(content);
var vpk = Path.Combine(content, "3070665979.vpk");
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
    Console.WriteLine("SYNTHETIC_CONTENT_ROOT="+content);
    Console.WriteLine("OBSERVED_CONTENT_HASH="+loaded.ContentHash);
    var canonical = new Admission(9001,9001,Server.MapName,loaded.PhysicsHash,loaded.ZonesHash,loaded.TickIntervalNs,1,true,"3070665979",loaded.ContentHash);
    // Only synthetic 9001 in this disposable container is temporarily certified.
    // B0 registry and real course revision remain untouched/closed.
    await Exec($"UPDATE bhop_maps SET workshop_id='3070665979',enabled=1 WHERE id=9001; UPDATE bhop_course_revisions SET content_hash='{loaded.ContentHash}',physics_hash='{loaded.PhysicsHash}',zones_hash='{loaded.ZonesHash}',verified=1 WHERE id=9001; DELETE FROM bhop_admission WHERE course_revision_id=9001; INSERT INTO bhop_admission VALUES(9001,1,1); UPDATE bhop_state SET ranked_pause=0 WHERE id=1;");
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
    plugin.EmitSpawn(""); Denied("unknown loaded Workshop"); plugin.EmitSpawn("3070665979");
    ConVar.Values.Remove("sv_gravity"); Denied("unknown effective cvar"); plugin.SeedCvars();
    plugin.currentMapStartC1 = new(); Denied("unknown zones"); plugin.currentMapStartC1 = new(1,2,3);
    Check(await Count("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id=9001") == count, "all denied starts/finishes create no journal run");

    // Mutate actual native-stub sources, observe, restore BEFORE finish. The
    // cancellation must latch; checking only finish-vs-start would miss these.
    var originalMap = Server.MapName;
    foreach (var (name,change,restore) in new (string,Action,Action)[] {
        ("map",()=>Server.MapName="other",()=>Server.MapName=originalMap),
        ("workshop",()=>plugin.EmitSpawn("other"),()=>plugin.EmitSpawn("3070665979")),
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
        Check(timer.BhopRules == null, name + " mid-run cancellation survives restore");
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
    Check(plugin.Utils.Messages.Any(s=>s.Contains("rules=")) && plugin.Utils.Messages.Any(s=>s.Contains("rules changed")), "closure reasons observable in log/chat");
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
