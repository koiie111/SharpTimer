using SharpTimer.Bhop;
using SharpTimerAPI.Bhop;
using SharpTimer;
using MySqlConnector;
using System.Diagnostics;
using System.Threading.Channels;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
var root=Path.Combine(Path.GetTempPath(),"bhop-b2-"+Guid.NewGuid());Directory.CreateDirectory(root);
var files=new ReplayFiles(root);var sample=new ReplaySample(1,2,3,4,5,6,7,8,9,10,11,12);
async Task<ReplayManifest> Record(Guid run,Guid id,int count=1) {
    var r=files.Begin(run,id,9201,0);
    for(int i=0;i<count;i++){r.Add(sample);if(i%128==127)await Task.Delay(1);}
    return await r.Finish()??throw new Exception(r.Error);
}

if(Environment.GetEnvironmentVariable("BHOP_B2_STORAGE_ONLY")!="1") {
var idle=new IdleState();
IdleAction WaitIdle(int ticks,bool spectator=false,ulong buttons=0) {
    IdleAction last=IdleAction.None;
    for(int i=0;i<ticks;i++) last=idle.Update(1,spectator,true,false,buttons,0,0);
    return last;
}
Check(WaitIdle(48)==IdleAction.Warn,"warn at 75 percent");
Check(idle.Update(1,false,true,true,0,0,0)==IdleAction.None && WaitIdle(63)==IdleAction.None,"movement resets inactivity");
Check(WaitIdle(1)==IdleAction.Spectate,"idle player moves to spectators");
Check(WaitIdle(127,true)==IdleAction.None && WaitIdle(1,true)==IdleAction.Kick,"only continued spectator inactivity kicks");
Check(WaitIdle(256,true)==IdleAction.None,"manual spectator has no plugin kick deadline");
Check(WaitIdle(64)==IdleAction.Spectate && WaitIdle(120,true)==IdleAction.None && WaitIdle(120,true,1)==IdleAction.None,"spectator input resets kick clock");
Check(WaitIdle(1)==IdleAction.None && WaitIdle(128,true)==IdleAction.None,"rejoining a team cancels spectator kick");
var state=new AttemptState();Check(state.Start(true)&&state.Finish()&&!state.Finish(),"single finish transition");
foreach(var why in new[]{"cp","tp","noclip","external_teleport","style_changed"}) {
    state.Restart();state.Start(true);state.Practice(why);
    Check(!state.Finish()&&!state.Start(true)&&state.Reason==why,why+" latches practice until restart");
    state.Restart();Check(state.Start(true),why+" safe new start re-arms");
}
Check(!state.Start(false)&&!state.Finish(),"closed ranked never finishes valid");
state=new AttemptState();state.PrepareStart();Check(state.Start(true)&&state.Finish(),"default start records without a restart command");
foreach(var why in new[]{"external_teleport","pawn_physics_unknown","invalid_finish"}) {
    state.Practice(why);Check(!state.Finish(),why+" cannot finish cancelled attempt");
    state.PrepareStart();Check(state.Start(true)&&state.Finish(),why+" fresh start returns to records by default");
}
foreach(var why in new[]{"practice","noclip","checkpoint_save","checkpoint_load","teleport_end"}) {
    state.Restart();state.Practice(why);state.Practice("external_teleport");state.PrepareStart();
    Check(state.PracticeSelected&&!state.Start(true)&&!state.Finish(),why+" stays practice across fresh starts and observer failures");
    state.Restart();state.PrepareStart();Check(!state.PracticeSelected&&state.Start(true),why+" restart returns to records");
}
state.Practice("pawn_physics_unknown");state.PrepareStart();Check(!state.Start(false)&&!state.Finish(),"automatic new start cannot bypass closed ranked admission");
foreach(var input in new[]{"0","auto","2","sw","9","hsw"})Check(BhopProfile.TryParseStyle(input,out _),"allowed style "+input);
foreach(var input in new[]{"1","12","-1","2147483648","unknown"})Check(!BhopProfile.TryParseStyle(input,out _),"unknown style rejected "+input);
var p=new CCSPlayerController();var native=new NativeAdapter();var t=new NativeTimer();native.playerTimers[p.Slot]=t;
t.BhopAttempt.Start(true);t.BhopRules=new();native.Observe(p);p.PlayerPawn.Value!.InterpolationFrame++;
native.Observe(p);Check(t.BhopRules==null&&!t.BhopAttempt.Armed,"actual native adapter cancels external discontinuity");
Check(native.Utils.Diagnostics.Single().Contains($"run={t.BhopRunId} slot=1 practice=external_teleport tick=0 frame=0->1 permit=-2"),"first discontinuity captures ranked loss");
p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);
Check(native.Utils.Diagnostics.Count==1&&native.Utils.Messages.Single().Contains("!r"),"ranked loss is explained once");
t.BhopAttempt.Restart();t.BhopAttempt.Start(true);t.BhopRules=new();Server.TickCount=10;
native.MapTeleport(p);p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);
Check(t.BhopRules!=null&&t.BhopAttempt.Armed,"single map trigger discontinuity permitted");
p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);Check(t.BhopRules==null,"second single-step teleport cannot reuse map permit in same tick");
t.BhopAttempt.Restart();t.BhopAttempt.Start(true);t.BhopRules=new();Server.TickCount=20;
native.MapTeleport(p);Server.TickCount++;p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);
Check(t.BhopRules!=null,"map permit allows one next-tick discontinuity");
p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);Check(t.BhopRules==null,"next-tick map permit is consumed too");
// Replay the order seen on #12, including the 3 -> 0 transition.
void NewRun() { t.BhopAttempt.Restart();t.BhopAttempt.Start(true);t.BhopRules=new(); }
NewRun();
for(int fall=0;fall<12;fall++) {
    Server.TickCount+=20;
    p.PlayerPawn.Value.InterpolationFrame++;
    native.MapTeleport(p);
    native.Observe(p);
    Check(t.BhopRules!=null&&t.BhopAttempt.Armed,"native post-move trigger preserves fall "+fall);
}
p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);
Check(t.BhopRules==null,"post-move trigger cannot authorize a second teleport");
NewRun();
p.PlayerPawn.Value.InterpolationFrame+=2;native.MapTeleport(p);
Check(t.BhopRules==null,"a map trigger cannot mask a double discontinuity");
NewRun();
native.MapTeleport(p);Server.TickCount+=2;p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);
Check(t.BhopRules==null,"expired trigger cannot authorize a later teleport");
NewRun();
p.PlayerPawn.Value.InterpolationFrame++;native.Observe(p);native.MapTeleport(p);
Check(t.BhopRules==null,"late touch never revives a cancelled attempt");
// A per-pawn violation aborts the actual recording, even after the pawn is restored.
var rejectedRecording=files.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0);rejectedRecording.Add(sample);
native.bhopRecordings[p.Slot]=rejectedRecording;
t.BhopAttempt.Restart();t.BhopAttempt.Start(true);t.BhopRules=new();
p.PlayerPawn.Value.ActualGravityScale=.5f;native.Observe(p);p.PlayerPawn.Value.ActualGravityScale=1f;native.Observe(p);
Check(t.BhopRules==null&&!t.BhopAttempt.Armed&&!t.BhopAttempt.Finish()&&!native.bhopRecordings.ContainsKey(p.Slot),"pawn gravity change/restore cancels attempt and removes recorder");
Check(await rejectedRecording.Finish()==null,"pawn physics rejected replay never publishes");
var pawn=p.PlayerPawn.Value!;
foreach(bool handle in new[]{true,false}) {
    var unreadableRecording=files.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0);unreadableRecording.Add(sample);
    native.bhopRecordings[p.Slot]=unreadableRecording;
    t.BhopAttempt.Restart();t.BhopAttempt.Start(true);t.BhopRules=new();
    if(handle)p.PlayerPawn.ThrowOnRead=true;else pawn.ThrowOnInterpolationRead=true;
    native.Observe(p);p.PlayerPawn.ThrowOnRead=false;pawn.ThrowOnInterpolationRead=false;native.Observe(p);
    Check(t.BhopRules==null&&!t.BhopAttempt.Armed&&t.BhopAttempt.Reason=="pawn_physics_unknown"&&!native.bhopRecordings.ContainsKey(p.Slot),
        (handle?"pawn handle":"interpolation witness")+" read failure latches practice and aborts recorder");
    Check(await unreadableRecording.Finish()==null,"unreadable pawn replay never publishes");
}
for(int i=0;i<10;i++){Check(native.Save(p),"checkpoint accepted "+(i+1));native.playerCheckpoints.TryAdd(p.Slot,new());native.playerCheckpoints[p.Slot].Add(new());}
Check(!native.Save(p)&&!t.BhopAttempt.Armed,"checkpoint limit 10 and common practice gate");
var cp=new PlayerCheckpoint{Owner=p.SteamID,MapGeneration=1,Style=0,Course=0};
Check(native.Load(p,cp),"matching checkpoint");
cp.Owner++;Check(!native.Load(p,cp),"wrong checkpoint owner rejected");cp.Owner--;
cp.MapGeneration++;Check(!native.Load(p,cp),"wrong map generation rejected");cp.MapGeneration--;
cp.Style=2;Check(!native.Load(p,cp),"wrong checkpoint style rejected");cp.Style=0;
cp.Course=1;Check(!native.Load(p,cp),"wrong checkpoint version rejected");
foreach(int tier in new[]{1,2,8})foreach(int style in new[]{0,2,9}) {
    var baseline=new Pinned.SharpTimer{currentMapTier=tier};Pinned.Utils.Tier=tier;
    int total=640;
    foreach(int rank in new[]{1,10,11,20,21,40,41,80,81,160,161,320,321,640}) {
        double wr=await baseline.CalculateTier(total,"synthetic");
        double extra=rank<=10?baseline.CalculateTop10(wr,rank):baseline.CalculateGroups(wr,100d*rank/total);
        long expected=(long)Math.Round((baseline.CalculateCompletion()+extra)*(style==0?1:1.3));
        Check(PointsCalculator.Calculate(tier,style,rank,total)==expected,$"pinned arithmetic T{tier} style{style} place{rank}");
    }
}
var stopwatch=Stopwatch.StartNew();long before=GC.GetTotalMemory(true);
var recordings=Enumerable.Range(0,24).Select(_=>files.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0)).ToArray();
for(int i=0;i<20001;i++) {foreach(var recording in recordings)recording.Add(sample);if(i%128==127)await Task.Delay(2);}
var longRecords=await Task.WhenAll(recordings.Select(r=>r.Finish()));
Check(longRecords.All(m=>m is {Frames:20001}&&files.Validate(m)=="ready"),"24 simultaneous recordings beyond old 300s limit");
Console.WriteLine($"OFFLINE_RECORDING_MS={stopwatch.ElapsedMilliseconds}; MANAGED_DELTA_BYTES={GC.GetTotalMemory(false)-before}; BYTES={longRecords.Sum(m=>m!.Bytes)}");
var first=longRecords[0]!;
var pinned=new Pinned.SharpTimer();var frame=new Pinned.IndexedReplayFrames();
frame.Frame.Position=new(){X=1,Y=2,Z=3};frame.Frame.Rotation=new(){Pitch=4,Yaw=5,Roll=6};frame.Frame.Speed=new(){X=7,Y=8,Z=9};frame.Frame.Buttons=10;frame.Frame.Flags=11;frame.Frame.MoveType=12;
using(var memory=new MemoryStream()){using(var w=new BinaryWriter(memory,System.Text.Encoding.UTF8,true)){w.Write(1);sample.Write(w);}Check(Convert.ToBase64String(memory.ToArray())==pinned.SerializeFrameToBinaryString([frame]),"exact pinned upstream serializer bytes");}
var channel=Channel.CreateBounded<ReplaySample[]>(8);using var stop=new CancellationTokenSource();
var feed=Task.Run(()=>files.Feed(first,channel.Writer,stop.Token));int consumed=0;
await foreach(var block in channel.Reader.ReadAllAsync()){consumed+=block.Length;Check(block.Length<=128&&block.All(x=>x==sample),"bounded playback block");}
await feed;Check(consumed==20001,"stream playback preserves every frame");
Check(files.Validate(first with{Format="unknown"})=="incompatible","unknown format rejected");
Check(files.Validate(first with{Checksum=new string('0',64)})=="incompatible","bad checksum rejected");
File.Delete(files.PathFor(first.ReplayId,".dat"));Check(files.Validate(first)=="missing","missing replay visible");
var limited=files.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0);
for(int i=0;i<=ReplayFiles.MaxFrames;i++){limited.Add(sample);if(i%128==127)await Task.Delay(1);}
Check(await limited.Finish()==null&&limited.Error=="replay_limit_or_invalid","upper resource limit visibly rejects whole replay");
var cancelled=files.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0);cancelled.Add(sample);cancelled.Abort();Check(await cancelled.Finish()==null,"cancelled recording cannot publish");
var slowFiles=new ReplayFiles(Path.Combine(root,"slow"));using var release=new ManualResetEventSlim();
slowFiles.BeforeFileWrite=()=>release.Wait();var slow=slowFiles.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0);
for(int i=0;i<2000;i++)slow.Add(sample);
Check(slow.Error=="replay_slow_storage"&&!slowFiles.Healthy,"bounded stalled disk closes new ranked without unbounded RAM");release.Set();Check(await slow.Finish()==null,"stalled recorder never publishes truncated ready file");
var failedFiles=new ReplayFiles(Path.Combine(root,"failed"));failedFiles.BeforeFileWrite=()=>throw new IOException("synthetic_full");
var failed=failedFiles.Begin(Guid.NewGuid(),Guid.NewGuid(),9201,0);failed.Add(sample);
Check(await failed.Finish()==null&&!failedFiles.Healthy,"full/readonly write failure visible and fail closed");
var queue=new ReplayQueue();queue.Request("a",longRecords[1]!);queue.Request("a",longRecords[2]!);queue.Request("b",longRecords[3]!);
Check(queue.References.Count()==2,"one pending request per player replaces selection");
Check(queue.Next()?.Entry==longRecords[2]&&queue.References.Count()==2,"playing retains reference");queue.Cancel("b");Check(queue.References.Count()==1,"cancel own pending keeps playing");queue.Clear();Check(!queue.References.Any(),"map change clears queue and playing");

}
if(args.Contains("--offline-only")){Console.WriteLine($"PASS {checks} B2 offline checks; no database or live server");return;}
var connection=Environment.GetEnvironmentVariable("BHOP_TEST_CONNECTION")??throw new Exception("disposable fixture required");
async Task Exec(string sql){await using var c=new MySqlConnection(connection);await c.OpenAsync();using var cmd=new MySqlCommand(sql,c);await cmd.ExecuteNonQueryAsync();}
async Task<long> Scalar(string sql){await using var c=new MySqlConnection(connection);await c.OpenAsync();using var cmd=new MySqlCommand(sql,c);return Convert.ToInt64(await cmd.ExecuteScalarAsync());}
Check(await Scalar("SELECT COUNT(*) FROM bhop_fixture_marker WHERE label='B1 disposable fixture'")==1&&await Scalar("SELECT COUNT(*) FROM bhop_maps WHERE workshop_id NOT LIKE 'test-%'")==0,"disposable fixture guard");
await Exec("""
    INSERT IGNORE INTO bhop_maps(id,workshop_id,name,tier,enabled,active_course_revision) VALUES(9200,'test-b2-gameplay','bhop_b2_gameplay',1,1,9201);
    INSERT IGNORE INTO bhop_course_revisions(id,map_id,content_hash,physics_hash,zones_hash,tick_interval_ns,verified) VALUES
    (9201,9200,REPEAT('a',64),REPEAT('b',64),REPEAT('c',64),15625000,1),(9202,9200,REPEAT('a',64),REPEAT('b',64),REPEAT('c',64),15625000,1);
    DELETE FROM bhop_moderation_log WHERE course_revision_id IN(9201,9202);
    DELETE FROM bhop_bests WHERE course_revision_id IN(9201,9202);
    DELETE FROM bhop_replays WHERE run_id IN(SELECT run_id FROM bhop_runs WHERE course_revision_id IN(9201,9202));
    DELETE FROM bhop_runs WHERE course_revision_id IN(9201,9202);
    DELETE FROM bhop_admission WHERE course_revision_id IN(9201,9202);
    INSERT INTO bhop_admission VALUES(9201,1,1),(9202,1,1);
    UPDATE bhop_maps SET tier=1,enabled=1,active_course_revision=9201 WHERE id=9200;
    UPDATE bhop_course_revisions SET points_dirty=1 WHERE id IN(9201,9202);
    """);
var store=new RecordStore(connection);long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
string steam="76561198019999111";
foreach(int style in new[]{0,2,9}) {
    var preferences=new BhopPreferences(style,true,false,true);await store.SavePreferences(steam,preferences);
    Check(await store.LoadPreferences(steam)==preferences,"separate UI preferences round-trip style "+style);
}
await Exec("UPDATE bhop_preferences SET preferences='{\"Style\":12,\"Version\":1}' WHERE steam_id64='"+steam+"'");
try{await store.LoadPreferences(steam);throw new Exception("style preference bypass");}catch(ArgumentException){Check(true,"unknown loaded preference style rejected, never silently converted");}
await store.SavePreferences(steam,new());
BhopRunCompletedV1 Run(long ticks,long when,Guid replay,long course=9201,int style=0)=>new(Guid.NewGuid(),999,steam,"B2",9200,course,"main",style,ticks,15625000,when,new string('b',64),new string('c',64),"verified",replay,"pending");
async Task<PointsSnapshot> Snapshot(long course=9201) {
    for(int i=0;i<30;i++){var s=await store.SnapshotPoints()??throw new Exception("missing dirty");if(s.Course==course)return s;await store.ApplyPoints(s,now);}throw new Exception("dirty starvation");
}
async Task Drain(){for(int i=0;i<30;i++){var s=await store.SnapshotPoints();if(s==null)return;await store.ApplyPoints(s,now);}throw new Exception("dirty not coalescing");}
var old=Run(100,now-20*86400000L,Guid.NewGuid());var recent=Run(110,now-1000,Guid.NewGuid());var expired=Run(120,now-19*86400000L,Guid.NewGuid());
foreach(var run in new[]{old,recent,expired}) {
    Check(await store.Deliver(run)==null,"accepted journal finish");
    var m=await Record(run.RunId,run.ReplayId!.Value);
    Check(await store.PublishReplay(m,"ready"),"atomic catalog publication after journal");
}
var snap=await Snapshot();Check(await store.ApplyPoints(snap,now),"points apply current snapshot");await Drain();
var initial=await store.ReadPoints(steam,now);Check(initial.Points==275&&!initial.Pending,"single active PB contribution, ready metadata");
for(int i=0;i<100;i++)await store.Deliver(Run(130,now-500,Guid.NewGuid()));await Drain();
Check((await store.ReadPoints(steam,now)).Points==initial.Points,"100 non-PB finishes do not farm points");
await store.Deliver(Run(99,now-400,Guid.NewGuid()));snap=await Snapshot();
await store.Deliver(Run(98,now-300,Guid.NewGuid()));Check(!await store.ApplyPoints(snap,now),"concurrent PB rejects stale points snapshot");await Drain();
Check(await Scalar("SELECT COUNT(*) FROM bhop_point_contributions WHERE course_revision_id=9201 AND steam_id64='"+steam+"'")==1,"worker retries never duplicate contributions");
await Exec("UPDATE bhop_maps SET tier=2 WHERE id=9200");snap=await Snapshot();
await Exec("UPDATE bhop_maps SET tier=8 WHERE id=9200");Check(!await store.ApplyPoints(snap,now),"tier race rejects snapshot");await Drain();
Check((await store.ReadPoints(steam,now)).Points==3000,"tier trigger dirties and recalculates");
await store.Deliver(Run(90,now-200,Guid.NewGuid(),9202));await Drain();
await Exec("UPDATE bhop_maps SET active_course_revision=9202 WHERE id=9200");await Drain();
Check((await store.ReadPoints(steam,now)).Points==3000,"only active revision contributes, archived retained");
await Exec("UPDATE bhop_maps SET enabled=0 WHERE id=9200");await Drain();Check((await store.ReadPoints(steam,now)).Points==0,"disabled map removes active points");
await Exec("UPDATE bhop_maps SET enabled=1,active_course_revision=9201 WHERE id=9200");await Drain();
Check((await store.ReadPoints(steam,now+15001)).Pending,"stopped worker visibly pending");
var weekly=await store.SelectReplays(9201,0,"weekly",steam,now-600);Check(weekly.First().RunId==recent.RunId&&files.Validate(weekly.First())=="ready","ordinary non-PB replay retained as weekly leader");
Check(!(await store.SelectReplays(9202,2,"all",steam,now)).Any(),"map/style mismatch never selects another file");
// Race with restore invalidates the snapshot.
await store.Moderate(old.RunId,true,false,"76561198019999999","B2 offline moderation",now);
snap=await Snapshot();await store.Moderate(old.RunId,false,true,"76561198019999999","B2 offline restoration",now);
Check(!await store.ApplyPoints(snap,now),"moderation race rejects points snapshot");await Drain();
// Make old run PB again by invalidating faster runs, while keeping recent non-PB.
await Exec("UPDATE bhop_runs SET valid=0 WHERE course_revision_id=9201 AND timer_ticks<100");
await store.Moderate(old.RunId,true,false,"76561198019999999","rebuild test PB",now);await store.Moderate(old.RunId,false,true,"76561198019999999","rebuild test PB",now);
var candidates=await store.CleanupCandidates(now);
Check(!candidates.Any(x=>x.Run==old.RunId),"PB 20 days old survives cleanup");
Check(!candidates.Any(x=>x.Run==recent.RunId)&&candidates.Any(x=>x.Run==expired.RunId),"weekly retained, obsolete old non-PB selected");
// Hold delivery exactly after MySQL commit and before SQLite ACK; catalog can already be ready.
var preAck=Run(500,now-18*86400000L,Guid.NewGuid());var preAckManifest=await Record(preAck.RunId,preAck.ReplayId!.Value);
var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var acked=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
using(var releaseAck=new ManualResetEventSlim())
await using(var preAckOutbox=new DurableOutbox(Path.Combine(root,"pre-ack.db"),store,
    (id,status)=>{if(id==preAck.RunId&&status=="committed")acked.TrySetResult();},
    (run,receipt)=>{if(run.RunId==preAck.RunId){entered.TrySetResult();releaseAck.Wait();}})) {
    try {
        for(int i=0;i<100&&!preAckOutbox.CanStart;i++)await Task.Delay(20);
        Check(preAckOutbox.TryEnqueue(preAck),"pre-ACK replay queued");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await store.PublishReplay(preAckManifest,"ready");
        Check(await preAckOutbox.ProtectsReplay(preAck.ReplayId.Value),"committed catalog still has delivering SQLite reference");
        var preAckCleanup=new CleanupAdapter{bhopStore=store,bhopReplayFiles=files,bhopOutbox=preAckOutbox};
        preAckCleanup.bhopReplayReferences[expired.ReplayId!.Value]=1;
        await preAckCleanup.Cleanup(true);
        Check(File.Exists(files.PathFor(preAck.ReplayId.Value,".dat")),"catalog cleanup retains replay until local ACK");
    }finally{releaseAck.Set();}
    await acked.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Check(!await preAckOutbox.ProtectsReplay(preAck.ReplayId.Value),"local ACK releases replay reference");
    var releasedCleanup=new CleanupAdapter{bhopStore=store,bhopReplayFiles=files,bhopOutbox=preAckOutbox};
    releasedCleanup.bhopReplayReferences[expired.ReplayId!.Value]=1;
    await releasedCleanup.Cleanup(true);
    Check(!File.Exists(files.PathFor(preAck.ReplayId.Value,".dat")),"catalog cleanup can retire replay after ACK");
}
var cleanup=new CleanupAdapter{bhopStore=store,bhopReplayFiles=files};
await cleanup.Cleanup(false);while(cleanup.bhopMain.TryDequeue(out var message))message();
Check(cleanup.Utils.Messages.Any(s=>s.Contains(expired.RunId.ToString()))&&!cleanup.Utils.Messages.Any(s=>s.Contains(root)),"actual cleanup dry-run outputs IDs only");
cleanup.bhopReplayReferences[expired.ReplayId!.Value]=1;await cleanup.Cleanup(true);
Check(File.Exists(files.PathFor(expired.ReplayId.Value,".dat")),"actual cleanup protects queued/playing reference");
cleanup.bhopReplayReferences.Clear();await cleanup.Cleanup(true);
Check(!File.Exists(files.PathFor(expired.ReplayId.Value,".dat")),"actual cleanup deletes released old non-PB");
Check(!await store.DeleteReplayIfUnreferenced(expired.RunId,expired.ReplayId.Value,now,()=>throw new Exception("second unlink")),"cleanup retry idempotent");
var orphanId=Guid.NewGuid();var orphan=await Record(Guid.NewGuid(),orphanId);
foreach(var suffix in new[]{".dat",".json"})File.SetLastWriteTimeUtc(files.PathFor(orphanId,suffix),DateTime.UtcNow.AddDays(-9));
var pendingId=Guid.NewGuid();var pendingRun=Run(1000,now-9*86400000L,pendingId) with{CourseRevisionId=999999};
var pending=await Record(pendingRun.RunId,pendingId);
foreach(var suffix in new[]{".dat",".json"})File.SetLastWriteTimeUtc(files.PathFor(pendingId,suffix),DateTime.UtcNow.AddDays(-9));
await using(var outbox=new DurableOutbox(Path.Combine(root,"test-outbox.db"),store,(_,_)=>{})) {
    for(int i=0;i<100&&!outbox.CanStart;i++)await Task.Delay(20);
    Check(outbox.TryEnqueue(pendingRun),"durable pending replay queued");
    Check(await outbox.ProtectsReplay(pendingId),"SQLite pending/error delivery retains replay reference");
    cleanup.bhopOutbox=outbox;await cleanup.Cleanup(true);
    Check(File.Exists(files.PathFor(pendingId,".dat"))&&!File.Exists(files.PathFor(orphanId,".dat")),"actual orphan cleanup protects outbox, deletes only unreferenced managed file");
    cleanup.bhopOutbox=null;
}
Check(await store.Deliver(recent)==null,"catalog state never changes immutable payload/idempotency");
await Drain();
if(Environment.GetEnvironmentVariable("BHOP_TEST_GRANTS")=="1") {
    var limited=new RecordStore(new MySqlConnectionStringBuilder(connection){UserID="bhop_plugin"}.ConnectionString);
    await Exec("UPDATE bhop_course_revisions SET points_dirty=1 WHERE id=9201");
    var limitedSnapshot=await limited.SnapshotPoints();
    Check(limitedSnapshot!=null&&await limited.ApplyPoints(limitedSnapshot,now),"minimal B2 plugin grants apply points projection");
    await limited.PointsHeartbeat();
    Check((await limited.ReadPoints(steam,now)).Points>0,"minimal B2 plugin grants read points/heartbeat");
    await limited.SavePreferences(steam,new(2));Check((await limited.LoadPreferences(steam))?.Style==2,"minimal B2 grants persist UI preferences");
    var entries=await limited.SelectReplays(9201,0,"weekly",steam,now-600);
    Check(entries.First().RunId==recent.RunId,"minimal B2 plugin grants read replay catalog");
    await limited.PublishReplay(entries.First(),"ready");await limited.CleanupCandidates(now);
    Check(!await limited.DeleteReplayIfUnreferenced(expired.RunId,expired.ReplayId!.Value,now,()=>throw new Exception("retired")),"minimal B2 replay write/cleanup grants");
}
var evidence=Environment.GetEnvironmentVariable("BHOP_B2_EVIDENCE");if(evidence!=null)await File.WriteAllTextAsync(evidence,System.Text.Json.JsonSerializer.Serialize(await store.ReadPoints(steam,now)));
var recordsEvidence=Environment.GetEnvironmentVariable("BHOP_B1_REFRESH_EVIDENCE");
if(recordsEvidence!=null)await File.WriteAllTextAsync(recordsEvidence,System.Text.Json.JsonSerializer.Serialize(
    await store.Read(new(9001,0,"7d",1800000000000,Limit:10,SelfSteamId64:"76561198010000001")),new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"PASS {checks} B2 checks; managed native stubs / disposable MySQL / local files, no live acceptance");
