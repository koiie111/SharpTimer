using MySqlConnector;
using Microsoft.Data.Sqlite;
using SharpTimer.Bhop;
using SharpTimerAPI.Bhop;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

var connection=Environment.GetEnvironmentVariable("BHOP_TEST_CONNECTION")??throw new Exception("BHOP_TEST_CONNECTION required: isolated fixture database only");
var store=new RecordStore(connection);
const long now=1800000000000;
int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
async Task Exec(string sql){await using var c=new MySqlConnection(connection);await c.OpenAsync();using var cmd=new MySqlCommand(sql,c);await cmd.ExecuteNonQueryAsync();}
async Task<long> Scalar(string sql){await using var c=new MySqlConnection(connection);await c.OpenAsync();using var cmd=new MySqlCommand(sql,c);return Convert.ToInt64(await cmd.ExecuteScalarAsync());}
async Task Throws(Func<Task> action,string name){try{await action();}catch(Exception e) when(e is StorageException or PermanentRunException or ArgumentException){Check(true,name);return;}throw new Exception("expected error: "+name);}
string Steam(int n)=>(76561198010000000L+n).ToString();
BhopRunCompletedV1 Run(int user,long ticks,long finished,int style=0,string? name=null)=>new(Guid.NewGuid(),999,Steam(user),name??"test",9001,9001,"main",style,ticks,15625000,finished,new string('b',64),new string('c',64),"verified");
Task<LeaderboardPage> Page(string period="all",int style=0,long asof=now,string? self=null,int offset=0,int limit=100)=>store.Read(new(9001,style,period,asof,offset,limit,self));
Check(await Scalar("SELECT COUNT(*) FROM bhop_fixture_marker WHERE id=1 AND label='B1 disposable fixture'")==1&&
      await Scalar("SELECT COUNT(*) FROM bhop_maps WHERE workshop_id NOT LIKE 'test-%'")==0,"destructive harness restricted to disposable synthetic fixture");
await Exec("DELETE FROM bhop_moderation_log WHERE course_revision_id IN (9001,9002); DELETE FROM bhop_bests WHERE course_revision_id IN (9001,9002); DELETE FROM bhop_replays WHERE run_id IN(SELECT run_id FROM bhop_runs WHERE course_revision_id IN (9001,9002)); DELETE FROM bhop_runs WHERE course_revision_id IN (9001,9002); DELETE FROM bhop_admission WHERE course_revision_id=9001; INSERT INTO bhop_admission VALUES(9001,1,1); UPDATE bhop_state SET ranked_pause=0 WHERE id=1;");
var pb=Run(1,9600,now-20*86400000L,name:"old name");var weekly=Run(1,11200,now-1000,name:"new name");
await store.Deliver(pb);await store.Deliver(weekly);await store.Deliver(Run(1,11520,now-2000));
Check((await Page()).Rows.Single().RunId==pb.RunId,"old 150s PB retained");
Check((await Page("7d")).Rows.Single().RunId==weekly.RunId,"weekly non-PB 175s; nickname does not split identity");
await store.Deliver(weekly);
Check(await Scalar("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id=9001")==3,"identical retry does not duplicate journal");
await Throws(()=>store.Deliver(weekly with {TimerTicks=weekly.TimerTicks+1}),"conflicting UUID rejected");
var edge=Run(2,1000,now-604800000);var inside=Run(3,2000,now-604799999);var future=Run(4,500,now+1);var exact=Run(5,3000,now);
foreach(var r in new[]{edge,inside,future,exact})await store.Deliver(r);
var w=await Page("7d");
Check(!w.Rows.Any(r=>r.RunId==edge.RunId)&&w.Rows.Any(r=>r.RunId==inside.RunId)&&!w.Rows.Any(r=>r.RunId==future.RunId)&&w.Rows.Any(r=>r.RunId==exact.RunId),"strict cutoff, inclusive as_of, future excluded");
var slower=Run(3,4000,now-100);await store.Deliver(slower);
var expired=await Page("7d",asof:now+2);
Check(expired.Rows.Single(r=>r.SteamId64==Steam(3)).RunId==slower.RunId,"weekly switches to slower remaining run without new finish/revision");
var tie1=Run(6,5000,now-500,name:"same");var tie2=Run(7,5000,now-400,name:"same");
await store.Deliver(tie2);await store.Deliver(tie1);
var all=await Page();Check(all.Rows.Single(r=>r.RunId==tie1.RunId).Place<all.Rows.Single(r=>r.RunId==tie2.RunId).Place,"ties by established time; same nick different players");
var tie3=Run(8,5000,now-500) with {RunId=Guid.Parse("00000000-0000-0000-0000-000000000001")};await store.Deliver(tie3);
Check((await Page()).Rows.Single(r=>r.RunId==tie3.RunId).Place<(await Page()).Rows.Single(r=>r.RunId==tie1.RunId).Place,"equal duration/time tie by run_id");
var tick1=Run(9,6400,now-200);var tick2=Run(10,6401,now-300);await store.Deliver(tick2);await store.Deliver(tick1);
Check((await Page()).Rows.Single(r=>r.RunId==tick1.RunId).Place<(await Page()).Rows.Single(r=>r.RunId==tick2.RunId).Place,"original ticks determine order");
await store.Deliver(Run(1,10,now,2));await store.Deliver(Run(1,20,now,9));
Check((await Page(style:2)).Total==1&&(await Page(style:9)).Total==1,"SW and HSW dimensions isolated");
var archive=Run(1,1,now) with{CourseRevisionId=9002};await store.Deliver(archive);
Check((await Page()).Rows.All(r=>r.RunId!=archive.RunId)&&(await store.Read(new(9002,0,"all",now))).Rows.Single().RunId==archive.RunId,"distinct course revisions never mix");
var self=await Page(self:Steam(1),offset:1000,limit:10);Check(self.Total>0&&self.Rows.Count==0&&self.Self?.RunId==pb.RunId,"self-place outside page; total independent of offset");
await store.Moderate(pb.RunId,true,false,Steam(999),"invalid test",now);
Check((await Page()).Rows.Single(r=>r.SteamId64==Steam(1)).RunId==weekly.RunId,"invalidation rebuilds PB from journal");
var revision=await Scalar("SELECT revision FROM bhop_state WHERE id=1");
await store.Moderate(pb.RunId,true,false,Steam(999),"repeat",now);
Check(await Scalar("SELECT revision FROM bhop_state WHERE id=1")==revision,"repeated moderation is idempotent");
await store.Moderate(pb.RunId,false,true,Steam(999),"restore test",now);
Check((await Page()).Rows.Single(r=>r.SteamId64==Steam(1)).RunId==pb.RunId,"restore uses identical ordering");
Check(await Scalar("SELECT points_dirty FROM bhop_course_revisions WHERE id=9001")==1,"points dirty survives mutations");
var rollbackRun=Run(15,50,now);
var beforeRollback=await Scalar("SELECT revision FROM bhop_state WHERE id=1");
await Exec("CREATE TRIGGER b1_fail_bests BEFORE INSERT ON bhop_bests FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='offline rollback injection'");
try{await Throws(()=>store.Deliver(rollbackRun),"injected PB failure aborts transaction");}
finally{await Exec("DROP TRIGGER b1_fail_bests");}
Check(await Scalar($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{rollbackRun.RunId}'")==0&&await Scalar("SELECT revision FROM bhop_state WHERE id=1")==beforeRollback,"journal/PB/revision roll back together");
await Throws(()=>store.Moderate(pb.RunId,false,false,Steam(999),"wrong expected",now),"moderation expected-state guard");
await Throws(()=>store.Moderate(pb.RunId,true,false,Steam(999),"",now),"moderation reason validation");
// Actual independent MySQL connections: two stores, not a fake mutex.
var other=new RecordStore(connection);
for(int n=20;n<30;n++)
{
    var best=Run(n,100,now-100);var worst=Run(n,500,now-200);
    await Task.WhenAll(n%2==0?store.Deliver(best):other.Deliver(worst),n%2==0?other.Deliver(worst):store.Deliver(best));
    Check((await Page(self:Steam(n),limit:1)).Self?.RunId==best.RunId,"two-connection finish race "+n);
}
var race=Run(30,50,now-10);await store.Deliver(race);var fallback=Run(30,60,now-5);
await Task.WhenAll(store.Moderate(race.RunId,true,false,Steam(999),"race",now),other.Deliver(fallback));
Check((await Page(self:Steam(30),limit:1)).Self?.RunId==fallback.RunId,"finish concurrent with invalidate");
await Task.WhenAll(store.Moderate(race.RunId,false,true,Steam(999),"race restore",now),other.Deliver(Run(30,70,now-1)));
Check((await Page(self:Steam(30),limit:1)).Self?.RunId==race.RunId,"finish concurrent with restore");
var same=Run(31,80,now);await Task.WhenAll(store.Deliver(same),other.Deliver(same));
Check(await Scalar($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{same.RunId}'")==1,"two-connection duplicate event");
await store.SetAdmission(9001,false,now-100,Steam(999),"pause");
var delayed=Run(40,90,now-101);var denied=Run(41,80,now-99);
Check(await store.Deliver(delayed)==null,"late pre-pause delivery admitted");
Check(await store.Deliver(denied)=="ranked_not_admitted_at_finish","post-pause delivery journalled with reason");
await Throws(()=>store.Moderate(denied.RunId,false,true,Steam(999),"cannot bypass admission",now),"restore cannot bypass rejection");
Check((await store.GetAdmission("bhop_b1_test",now))?.Allowed==false,"ranked pause marker polled");
await store.SetAdmission(9001,true,now+1,Steam(999),"resume");
await Throws(()=>store.Deliver(Run(42,40,now) with{CourseRevisionId=999999}),"unknown revision quarantinable");
await Throws(()=>store.Deliver(Run(42,40,now) with{PhysicsHash=new string('e',64)}),"ruleset mismatch rejected");
await Throws(()=>store.Deliver(Run(42,0,now)),"zero ticks rejected");
await Throws(()=>store.Deliver(Run(42,1,now) with {SteamId64=null!}),"null payload field quarantinable");
await Exec("UPDATE bhop_schema SET version=2");
try{await Throws(()=>Page(),"incompatible schema fails closed");}
finally{await Exec("UPDATE bhop_schema SET version=1");}
await Task.WhenAll(store.Deliver(Run(70,800,now-400)),other.Deliver(Run(71,900,now-400)));
Check((await Page(self:Steam(70),limit:1)).Self!=null&&(await Page(self:Steam(71),limit:1)).Self!=null,"two-connection different-player delivery");
Check(await Scalar($"SELECT COUNT(*) FROM bhop_replays WHERE run_id='{pb.RunId}' AND state='missing'")==1,"missing replay bytes do not prevent time commit");
var eventRun=Run(72,2,now-400);
var receipt=await store.DeliverWithReceipt(eventRun);
Check(receipt.NewRun&&receipt.IsPb&&receipt.IsSr,"legacy PB/SR receipt produced transactionally after commit");
Check(!(await store.DeliverWithReceipt(eventRun)).NewRun,"retry does not repeat legacy finish effect");
// A cache outage preserves last successful snapshot with its original as_of.
var cached=new RecordReader(store);var q=new LeaderboardRequest(9001,0,"7d",now,Limit:10);
var fresh=await cached.Read(q);await Exec("RENAME TABLE bhop_schema TO bhop_schema_test_hidden");
try{var stale=await cached.Read(q with{AsOfUtcMs=now+5000});Check(stale.Stale&&stale.Query.AsOfUtcMs==now&&stale.Rows.Count==fresh.Rows.Count,"DB failure returns explicitly stale snapshot");}
finally{await Exec("RENAME TABLE bhop_schema_test_hidden TO bhop_schema");}
// Local durable crash windows: real SQLite disk, actor and retry delivery.
string dir=Path.Combine(Path.GetTempPath(),"bhop-b1-"+Guid.NewGuid());Directory.CreateDirectory(dir);
string path=Path.Combine(dir,"outbox.db");var states=new ConcurrentQueue<(Guid,string)>();
async Task Until(Func<bool> ok,string label){var sw=Stopwatch.StartNew();while(!ok()&&sw.ElapsedMilliseconds<15000)await Task.Delay(25);Check(ok(),label);}
var offline=new RecordStore(connection.Replace("Port=33381","Port=33382")+";Connection Timeout=1");
var queued=Run(50,70,now-200);
await using(var outbox=new DurableOutbox(path,offline,(id,s)=>states.Enqueue((id,s))))
{
 await Until(()=>outbox.CanStart,"outbox ready");Check(outbox.TryEnqueue(queued),"enqueue immutable finish");
 await Until(()=>states.Any(x=>x==(queued.RunId,"queued")),"local FULL commit acknowledged before MySQL");
}
await using(var outbox=new DurableOutbox(path,store,(id,s)=>states.Enqueue((id,s))))
{await Until(()=>states.Any(x=>x==(queued.RunId,"committed")),"restart reconnect delivers queued finish at original timestamp");}
Check(await Scalar($"SELECT finished_at_utc_ms FROM bhop_runs WHERE run_id='{queued.RunId}'")==queued.FinishedAtUtcMs,"delivery timestamp never replaces finish timestamp");
// Simulate crash after MySQL commit but before local ACK, and crash with delivering claim.
using(var c=new SqliteConnection($"Data Source={path};Pooling=False")){c.Open();using var cmd=c.CreateCommand();cmd.CommandText="UPDATE outbox SET state='delivering',next_ms=0";cmd.ExecuteNonQuery();}
states.Clear();await using(var outbox=new DurableOutbox(path,store,(id,s)=>states.Enqueue((id,s))))
{await Until(()=>states.Any(x=>x==(queued.RunId,"committed")),"commit-before-ACK redelivery idempotent");}
Check(await Scalar($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{queued.RunId}'")==1,"ACK crash does not duplicate journal");
var poison=queued with{TimerTicks=71};var good=Run(51,72,now-300);
using(var c=new SqliteConnection($"Data Source={path};Pooling=False"))
{
 c.Open();using var cmd=c.CreateCommand();cmd.CommandText="UPDATE outbox SET payload=@p,hash=@h,state='queued',next_ms=0";cmd.Parameters.AddWithValue("@p",poison.Payload);cmd.Parameters.AddWithValue("@h",poison.Hash);cmd.ExecuteNonQuery();
}
states.Clear();await using(var outbox=new DurableOutbox(path,store,(id,s)=>states.Enqueue((id,s))))
{
 await Until(()=>outbox.CanStart,"outbox ready after restart");
 Check(outbox.TryEnqueue(good),"next payload admitted after poison");
 await Until(()=>states.Any(x=>x==(good.RunId,"committed")),"delivery continues");
 await Until(()=>states.Any(x=>x==(queued.RunId,"run_id_payload_conflict")),"poison UUID isolated in error state");
}
var corrupt=Run(59,74,now-400);
states.Clear();await using(var outbox=new DurableOutbox(path,offline,(id,s)=>states.Enqueue((id,s))))
{
 await Until(()=>outbox.CanStart,"corrupt manifest harness ready");Check(outbox.TryEnqueue(corrupt),"manifest initially durable");
 await Until(()=>states.Any(x=>x==(corrupt.RunId,"queued")),"manifest queued before simulated corruption");
}
using(var c=new SqliteConnection($"Data Source={path};Pooling=False"))
{c.Open();using var cmd=c.CreateCommand();cmd.CommandText="UPDATE outbox SET payload='{',state='queued',next_ms=0 WHERE id=@id";cmd.Parameters.AddWithValue("@id",corrupt.RunId.ToString());cmd.ExecuteNonQuery();}
states.Clear();await using(var outbox=new DurableOutbox(path,store,(id,s)=>states.Enqueue((id,s))))
{
 await Until(()=>states.Any(x=>x==(corrupt.RunId,"invalid_payload")),"corrupted manifest quarantined without crashing delivery");
 Check(outbox.CanStart,"corrupted item does not close healthy practice/ranked storage");
}
// Unwritable target: directory used as database file. No false local success.
states.Clear();await using(var broken=new DurableOutbox(dir,store,(id,s)=>states.Enqueue((id,s))))
{await Until(()=>broken.Health=="storage_error","readonly/unwritable storage closes ranked");Check(!broken.TryEnqueue(Run(52,1,now)),"uncommitted result never reports queued");}
foreach(var fault in new[]{8,13})
{
 states.Clear();await using var broken=new DurableOutbox(Path.Combine(dir,$"fault-{fault}.db"),store,(id,s)=>states.Enqueue((id,s)));
 await Until(()=>broken.CanStart,"fault harness ready "+fault);
 broken.BeforeLocalCommit=()=>throw new SqliteException("offline injected I/O failure",fault);
 var failed=Run(53,1,now);Check(broken.TryEnqueue(failed),"pending_local allowed before injected fault "+fault);
 await Until(()=>broken.Health=="storage_error","SQLITE_READONLY/FULL closes ranked "+fault);
 Check(!states.Any(x=>x==(failed.RunId,"queued"))&&await Scalar($"SELECT COUNT(*) FROM bhop_runs WHERE run_id='{failed.RunId}'")==0,"no false durable success "+fault);
}
// Fill exactly the in-memory start threshold while SQLite writer is paused by a fake disk.
states.Clear();string pressurePath=Path.Combine(dir,"pressure.db");using var release=new ManualResetEventSlim();
await using(var pressure=new DurableOutbox(pressurePath,offline,(id,s)=>states.Enqueue((id,s))))
{
 await Until(()=>pressure.CanStart,"pressure harness ready");pressure.BeforeLocalCommit=()=>release.Wait();
 var burst=Stopwatch.StartNew();for(int n=0;n<224;n++)if(!pressure.TryEnqueue(Run(54,100+n,now-400)))throw new Exception("premature full");
 Check(!pressure.CanStart&&pressure.PendingLocal==224,"224 closes new ranked starts");
 for(int n=0;n<24;n++)if(!pressure.TryEnqueue(Run(54,400+n,now-400)))throw new Exception("lost in-flight reserve");
 burst.Stop();Check(pressure.PendingLocal==248&&burst.ElapsedMilliseconds<1000,"24 in-flight finishes retain reserve; burst producer nonblocking");
 release.Set();await Until(()=>pressure.PendingLocal==0,"burst drained to local durable store");
}
using(var c=new SqliteConnection($"Data Source={pressurePath};Pooling=False"))
{c.Open();using var cmd=c.CreateCommand();cmd.CommandText="SELECT COUNT(*) FROM outbox";Check(Convert.ToInt64(cmd.ExecuteScalar())==248,"all 248 burst snapshots durably preserved");}
Check(DurableOutbox.RetryDelayMs(1,1)==2000&&DurableOutbox.RetryDelayMs(2,1)==4000&&DurableOutbox.RetryDelayMs(10,1)==30000,"bounded exponential retry");
// PB projection is exactly reproducible from valid journal, including race outcomes.
Check(await Scalar("""
 SELECT COUNT(*) FROM (
 SELECT run_id FROM (SELECT run_id,ROW_NUMBER() OVER(PARTITION BY course_revision_id,route,style,steam_id64 ORDER BY duration_ns,finished_at_utc_ms,run_id) n
 FROM bhop_runs WHERE course_revision_id=9001 AND valid=1) j WHERE n=1
 ) expected LEFT JOIN bhop_bests b ON b.run_id=expected.run_id WHERE b.run_id IS NULL
 """)==0,"PB projection matches journal after races and moderation");
// Exact production SQL and EXPLAIN on the committed 100k fixture.
await using(var c=new MySqlConnection(connection))
{
 await c.OpenAsync();using var cmd=new MySqlCommand("EXPLAIN ANALYZE "+RecordStore.LeaderboardSql,c);
 foreach(var(k,v)in new Dictionary<string,object>{{"@course",9101},{"@route","main"},{"@style",0},{"@asof",now},{"@weekly",1},{"@cutoff",now-604800000},{"@offset",0},{"@end",10},{"@self",Steam(1)}})cmd.Parameters.AddWithValue(k,v);
 Console.WriteLine("EXPLAIN_BEGIN");Console.WriteLine(await cmd.ExecuteScalarAsync());Console.WriteLine("EXPLAIN_END");
 cmd.CommandText="EXPLAIN FORMAT=JSON "+RecordStore.LeaderboardSql;
 Console.WriteLine("EXPLAIN_JSON_BEGIN");Console.WriteLine(await cmd.ExecuteScalarAsync());Console.WriteLine("EXPLAIN_JSON_END");
}
Check(await Scalar("SELECT COUNT(*) FROM bhop_runs WHERE course_revision_id BETWEEN 9101 AND 9103")==100000,"realistic fixture contains 100000 finishes");
var watch=Stopwatch.StartNew();var measured=await store.Read(new(9101,0,"7d",now));watch.Stop();Console.WriteLine($"QUERY_MS={watch.Elapsed.TotalMilliseconds:F2}; TOTAL={measured.Total}");
var sqlFile=Environment.GetEnvironmentVariable("BHOP_CONTRACT_SQL_PATH");
if(sqlFile!=null)Check((await File.ReadAllTextAsync(sqlFile)).Replace("\r\n","\n").Trim()==RecordStore.LeaderboardSql.Replace("\r\n","\n").Trim(),"PHP/.NET use identical SQL contract");
var evidence=Environment.GetEnvironmentVariable("BHOP_TEST_EVIDENCE_DIR");
if(evidence!=null)
{
 Directory.CreateDirectory(evidence);
 await File.WriteAllTextAsync(Path.Combine(evidence,"leaderboard-example.json"),JsonSerializer.Serialize(await store.Read(new(9001,0,"7d",now,Limit:10,SelfSteamId64:Steam(1))),new JsonSerializerOptions{WriteIndented=true}));
}
if(Environment.GetEnvironmentVariable("BHOP_TEST_GRANTS")=="1")
{
 var pluginSettings=new MySqlConnectionStringBuilder(connection){UserID="bhop_plugin"};
 var readerSettings=new MySqlConnectionStringBuilder(connection){UserID="bhop_read"};
 var pluginStore=new RecordStore(pluginSettings.ConnectionString);
 var limitedRun=Run(80,123,now-500);
 Check(await pluginStore.Deliver(limitedRun)==null,"minimal plugin grants deliver journal + PB + revision");
 Check((await new RecordStore(readerSettings.ConnectionString).Read(new(9001,0,"all",now))).Total>0,"SELECT-only reader grants query successfully");
 await Throws(()=>pluginStore.Moderate(limitedRun.RunId,true,false,Steam(999),"not authorized",now),"plugin cannot moderate");
 foreach(var(settings,sql)in new[]{(pluginSettings,"SELECT * FROM mysql.user"),(pluginSettings,"CREATE TABLE bhop_forbidden(x INT)"),
   (pluginSettings,"UPDATE bhop_runs SET timer_ticks=1 WHERE 1=0"),(readerSettings,"DELETE FROM bhop_bests WHERE 1=0")})
 {
  await using var c=new MySqlConnection(settings.ConnectionString);await c.OpenAsync();
  try{using var cmd=new MySqlCommand(sql,c);await cmd.ExecuteNonQueryAsync();throw new Exception("missing grant denial");}
  catch(MySqlException e)when(e.Number is 1142 or 1143){Check(true,"least grants reject forbidden operation");}
 }
 // Regenerate example after the grant-probe finish so PHP sees the same revision.
 if(evidence!=null)await File.WriteAllTextAsync(Path.Combine(evidence,"leaderboard-example.json"),JsonSerializer.Serialize(await store.Read(new(9001,0,"7d",now,Limit:10,SelfSteamId64:Steam(1))),new JsonSerializerOptions{WriteIndented=true}));
}
Console.WriteLine($"PASS {checks} checks; MySQL two connections + real SQLite; no game/live acceptance claimed");
