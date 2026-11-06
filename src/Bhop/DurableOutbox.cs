using Microsoft.Data.Sqlite;
using SharpTimerAPI.Bhop;
using System.Text.Json;
using System.Threading.Channels;

namespace SharpTimer.Bhop;

// One SQLite actor owns the connection and every write. MySQL never runs in it.
public sealed class DurableOutbox : IAsyncDisposable
{
    static readonly Lazy<bool> sqliteReady=new(()=>{SQLitePCL.Batteries_V2.Init();return true;});
    readonly Channel<Func<SqliteConnection,Task>> work = Channel.CreateBounded<Func<SqliteConnection,Task>>(260);
    readonly CancellationTokenSource stop = new();
    readonly Task writer, delivery;
    readonly RecordStore store;
    readonly Action<Guid,string> status;
    readonly Action<BhopRunCompletedV1,DeliveryReceipt>? committed;
    internal Action? BeforeLocalCommit { get; set; } // deterministic I/O fault injection in the offline harness
    int pending;
    volatile bool ready, diskError;
    public bool CanStart => ready && !diskError && Volatile.Read(ref pending)<224;
    public string Health => diskError?"storage_error":!ready?"starting":Volatile.Read(ref pending)>=224?"queue_pressure":OldestAgeMs>60000?"delivery_delayed":"ready";
    public int PendingLocal => Volatile.Read(ref pending);
    public long QueueLength { get; private set; }
    public long OldestAgeMs { get; private set; }
    public long? LastSuccessMs { get; private set; }
    public long FreeBytes { get; private set; }
    public DurableOutbox(string path, RecordStore store, Action<Guid,string> status,
        Action<BhopRunCompletedV1,DeliveryReceipt>? committed=null)
    {
        this.store=store.WithCancellation(stop.Token); this.status=status;this.committed=committed;
        writer=Task.Run(()=>Writer(Path.GetFullPath(path)));
        delivery=Task.Run(Deliver);
    }
    static SqliteCommand Cmd(SqliteConnection c,string sql,params (string,object?)[] args)
    {
        var cmd=c.CreateCommand();cmd.CommandText=sql;
        foreach(var(k,v)in args)cmd.Parameters.AddWithValue(k,v??DBNull.Value);
        return cmd;
    }
    public bool TryEnqueue(BhopRunCompletedV1 run)
    {
        run.Validate();
        if(!ready || diskError)
        {
            status(run.RunId,"storage_error:not_queued");return false;
        }
        if(Interlocked.Increment(ref pending)>256)
        {Interlocked.Decrement(ref pending);diskError=true;status(run.RunId,"storage_error:memory_full");return false;}
        if(work.Writer.TryWrite(async c=>
        {
            try
            {
                using var tx=c.BeginTransaction();
                BeforeLocalCommit?.Invoke();
                using(var existing=Cmd(c,"SELECT hash,state FROM outbox WHERE id=@id",("@id",run.RunId.ToString())))
                using(var r=await existing.ExecuteReaderAsync())
                {
                    if(await r.ReadAsync())
                    {
                        if(r.GetString(0)!=run.Hash){status(run.RunId,"run_id_payload_conflict");return;}
                        status(run.RunId,r.GetString(1)=="committed"?"committed":"queued");return;
                    }
                }
                using var cmd=Cmd(c,"INSERT INTO outbox(id,payload,hash,state,next_ms,attempts,finished_ms) VALUES(@id,@p,@h,'queued',0,0,@f)",
                    ("@id",run.RunId.ToString()),("@p",run.Payload),("@h",run.Hash),("@f",run.FinishedAtUtcMs));
                cmd.Transaction=tx;await cmd.ExecuteNonQueryAsync();tx.Commit();
                status(run.RunId,"queued");
            }
            catch { diskError=true; status(run.RunId,"storage_error:local_commit"); }
            finally { Interlocked.Decrement(ref pending); }
        })) return true;
        Interlocked.Decrement(ref pending);status(run.RunId,"storage_error:memory_full");diskError=true;return false;
    }
    async Task Writer(string path)
    {
        try
        {
            _=sqliteReady.Value;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var c=new SqliteConnection(new SqliteConnectionStringBuilder {DataSource=path,Pooling=false}.ToString());
            await c.OpenAsync();
            using(var cmd=Cmd(c,"""
                PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA busy_timeout=5000;
                CREATE TABLE IF NOT EXISTS outbox(id TEXT PRIMARY KEY,payload TEXT NOT NULL,hash TEXT NOT NULL,
                  state TEXT NOT NULL,next_ms INTEGER NOT NULL,attempts INTEGER NOT NULL,error TEXT,finished_ms INTEGER NOT NULL);
                CREATE INDEX IF NOT EXISTS ready ON outbox(state,next_ms);
                UPDATE outbox SET state='queued' WHERE state='delivering';
                """)) await cmd.ExecuteNonQueryAsync();
            FreeBytes=new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;
            if(FreeBytes<16*1024*1024)diskError=true;
            ready=true;
            await foreach(var action in work.Reader.ReadAllAsync())
            {
                await action(c);
                try { FreeBytes=new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace; if(FreeBytes<16*1024*1024)diskError=true; }
                catch { diskError=true; }
            }
        }
        catch { diskError=true;status(Guid.Empty,"storage_error:outbox_open_or_actor");work.Writer.TryComplete(); }
        finally { ready=false; }
    }
    async Task<T> Invoke<T>(Func<SqliteConnection,Task<T>> action)
    {
        var done=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        await work.Writer.WriteAsync(async c=> {try {done.SetResult(await action(c));}catch(Exception e){done.SetException(e);}},stop.Token);
        return await done.Task.WaitAsync(stop.Token);
    }
    public Task<bool> ProtectsReplay(Guid replay)=>Invoke(async c=> {
        using var cmd=Cmd(c,"SELECT COUNT(*) FROM outbox WHERE state<>'committed' AND json_extract(payload,'$.ReplayId')=@id",("@id",replay.ToString()));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync())>0;
    });
    async Task Deliver()
    {
        try
        {
            while(!stop.IsCancellationRequested)
            {
                if(!ready) {await Task.Delay(100,stop.Token);continue;}
                var item=await Invoke(async c=>
                {
                    using(var stats=Cmd(c,"SELECT COUNT(*),MIN(finished_ms) FROM outbox WHERE state IN ('queued','delivering')"))
                    using(var r=await stats.ExecuteReaderAsync())
                    {await r.ReadAsync();QueueLength=r.GetInt64(0);OldestAgeMs=r.IsDBNull(1)?0:Math.Max(0,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-r.GetInt64(1));}
                    string? id=null,payload=null,hash=null;int attempts=0;
                    using(var cmd=Cmd(c,"SELECT id,payload,attempts,hash FROM outbox WHERE state='queued' AND next_ms<=@n ORDER BY next_ms,id LIMIT 1",("@n",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())))
                    using(var r=await cmd.ExecuteReaderAsync())if(await r.ReadAsync()){id=r.GetString(0);payload=r.GetString(1);attempts=r.GetInt32(2);hash=r.GetString(3);}
                    if(id!=null){using var claim=Cmd(c,"UPDATE outbox SET state='delivering' WHERE id=@id",("@id",id));await claim.ExecuteNonQueryAsync();}
                    return (id,payload,attempts,hash);
                });
                if(item.id==null){await Task.Delay(200,stop.Token);continue;}
                string state="committed",message="committed";long next=0;int attempts=item.attempts+1;
                try
                {
                    var run=JsonSerializer.Deserialize<BhopRunCompletedV1>(item.payload!)??throw new ArgumentException("null_payload");
                    if(run.RunId.ToString()!=item.id||run.Hash!=item.hash)throw new PermanentRunException("invalid_manifest");
                    var receipt=await store.DeliverWithReceipt(run); message=receipt.Rejection==null?"committed":"rejected:"+receipt.Rejection;
                    LastSuccessMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if(receipt.NewRun&&receipt.Rejection==null)committed?.Invoke(run,receipt);
                }
                catch(Exception e) when(e is PermanentRunException or ArgumentException or JsonException or OverflowException)
                {state="error";message=e is PermanentRunException?e.Message:"invalid_payload";}
                catch {state="queued";message="delivery_pending";next=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+RetryDelayMs(attempts,Random.Shared.NextDouble());}
                await Invoke(async c=>
                {
                    using var ack=Cmd(c,"UPDATE outbox SET state=@s,next_ms=@n,attempts=@a,error=@e WHERE id=@id",
                        ("@s",state),("@n",next),("@a",attempts),("@e",message),("@id",item.id));
                    return await ack.ExecuteNonQueryAsync();
                });
                // Bounded diagnostic events; never announces official success before MySQL commit.
                if(state!="queued" || attempts==1)status(Guid.TryParse(item.id,out var id)?id:Guid.Empty,message);
            }
        }
        catch(OperationCanceledException){}
        catch {diskError=true;status(Guid.Empty,"storage_error:delivery_actor");}
    }
    public static int RetryDelayMs(int attempt,double jitter) => (int)Math.Min(30000, Math.Min(30000,2000L << Math.Clamp(attempt-1,0,4))*(0.9+0.1*Math.Clamp(jitter,0,1)));
    public async ValueTask DisposeAsync()
    {
        stop.Cancel();await delivery;work.Writer.TryComplete();await writer;stop.Dispose();
    }
}
