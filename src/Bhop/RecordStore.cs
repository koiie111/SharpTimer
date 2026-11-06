using MySqlConnector;
using SharpTimerAPI.Bhop;
using System.Data;

namespace SharpTimer.Bhop;

public sealed class StorageException(string code) : Exception(code);
public sealed class PermanentRunException(string code) : Exception(code);
public sealed record DeliveryReceipt(string? Rejection, bool NewRun, bool IsPb, bool IsSr);

// A connection per operation; all writers take state -> course locks, including moderation.
public sealed partial class RecordStore(string connectionString, CancellationToken cancellation=default)
{
    internal RecordStore WithCancellation(CancellationToken token)=>new(connectionString,token);
    async Task<MySqlConnection> Open()
    {
        MySqlConnection c;
        try
        {
            var settings=new MySqlConnectionStringBuilder(connectionString);
            if(settings.Database!="4ill_bhop")throw new StorageException("dedicated_database_required");
            c=new MySqlConnection(settings.ConnectionString);
        }
        catch{throw new StorageException("invalid_dedicated_database_configuration");}
        try
        {
            await c.OpenAsync(cancellation);
            await Execute(c, null, "SET time_zone='+00:00'");
            using var cmd = new MySqlCommand("SELECT COUNT(*),MIN(version) FROM bhop_schema", c);
            using var r = await cmd.ExecuteReaderAsync(cancellation);
            if (!await r.ReadAsync(cancellation) || r.GetInt64(0) != 1 || r.GetInt32(1) != 1)
                throw new StorageException("schema_version");
            return c;
        }
        catch { await c.DisposeAsync(); throw new StorageException("storage_unavailable_or_schema"); }
    }
    static MySqlCommand Command(MySqlConnection c, MySqlTransaction? tx, string sql, params (string, object?)[] args)
    {
        var cmd = new MySqlCommand(sql, c, tx) { CommandTimeout = 10 };
        foreach (var (k,v) in args) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        return cmd;
    }
    async Task<int> Execute(MySqlConnection c, MySqlTransaction? tx, string sql, params (string, object?)[] args)
    {
        using var cmd = Command(c,tx,sql,args); return await cmd.ExecuteNonQueryAsync(cancellation);
    }
    async Task Lock(MySqlConnection c, MySqlTransaction tx, long course)
    {
        using var state = Command(c,tx,"SELECT id FROM bhop_state WHERE id=1 FOR UPDATE");
        if (await state.ExecuteScalarAsync(cancellation) == null) throw new StorageException("state_missing");
        using var cmd = Command(c,tx,"SELECT id FROM bhop_course_revisions WHERE id=@c FOR UPDATE",("@c",course));
        if (await cmd.ExecuteScalarAsync(cancellation) == null) throw new PermanentRunException("unknown_course_revision");
    }
    async Task Rebuild(MySqlConnection c, MySqlTransaction tx, long course, int style, string steam)
    {
        var args = new (string,object?)[] {("@c",course),("@s",style),("@u",steam)};
        await Execute(c,tx,"DELETE FROM bhop_bests WHERE course_revision_id=@c AND route='main' AND style=@s AND steam_id64=@u",args);
        await Execute(c,tx,"""
            INSERT INTO bhop_bests(course_revision_id,route,style,steam_id64,run_id)
            SELECT course_revision_id,route,style,steam_id64,run_id FROM bhop_runs
            WHERE course_revision_id=@c AND route='main' AND style=@s AND steam_id64=@u AND valid=1
            ORDER BY duration_ns,finished_at_utc_ms,run_id LIMIT 1
            """,args);
        await Execute(c,tx,"UPDATE bhop_course_revisions SET revision=revision+1,points_dirty=1 WHERE id=@c",("@c",course));
        await Execute(c,tx,"UPDATE bhop_state SET revision=revision+1 WHERE id=1");
    }
    public async Task<string?> Deliver(BhopRunCompletedV1 run)
        => (await DeliverWithReceipt(run)).Rejection;
    public async Task<DeliveryReceipt> DeliverWithReceipt(BhopRunCompletedV1 run)
    {
        run.Validate();
        try { return await DeliverCore(run); }
        catch (MySqlException) { throw new StorageException("delivery_database_error"); }
    }
    async Task<DeliveryReceipt> DeliverCore(BhopRunCompletedV1 run)
    {
        await using var c = await Open(); await using var tx = await c.BeginTransactionAsync(cancellation);
        await Lock(c,tx,run.CourseRevisionId);
        using (var existing = Command(c,tx,"SELECT payload_hash,rejection FROM bhop_runs WHERE run_id=@id",("@id",run.RunId.ToString())))
        using (var r = await existing.ExecuteReaderAsync(cancellation))
        {
            if (await r.ReadAsync(cancellation))
            {
                if (r.GetString(0) != run.Hash) throw new PermanentRunException("run_id_payload_conflict");
                return new(r.IsDBNull(1) ? null : r.GetString(1),false,false,false);
            }
        }
        using (var rules = Command(c,tx,"SELECT map_id,physics_hash,zones_hash,tick_interval_ns,verified FROM bhop_course_revisions WHERE id=@c",("@c",run.CourseRevisionId)))
        using (var r = await rules.ExecuteReaderAsync(cancellation))
        {
            await r.ReadAsync(cancellation);
            if (r.GetInt64(0) != run.MapId || r.GetString(1) != run.PhysicsHash || r.GetString(2) != run.ZonesHash || r.GetInt64(3) != run.TickIntervalNs || !r.GetBoolean(4))
                throw new PermanentRunException("ruleset_mismatch_or_unverified");
        }
        string? rejection = null;
        using (var admission = Command(c,tx,"SELECT allowed FROM bhop_admission WHERE course_revision_id=@c AND effective_ms<=@t ORDER BY effective_ms DESC LIMIT 1",("@c",run.CourseRevisionId),("@t",run.FinishedAtUtcMs)))
            if (Convert.ToInt32(await admission.ExecuteScalarAsync(cancellation) ?? 0) != 1) rejection = "ranked_not_admitted_at_finish";
        await Execute(c,tx,"""
            INSERT INTO bhop_runs(run_id,payload_hash,payload,server_id,steam_id64,player_name,map_id,course_revision_id,
            route,style,timer_ticks,tick_interval_ns,duration_ns,finished_at_utc_ms,valid,rejection)
            VALUES(@id,@hash,@payload,@server,@steam,@name,@map,@course,'main',@style,@ticks,@interval,@duration,@finished,@valid,@rejection)
            """,("@id",run.RunId.ToString()),("@hash",run.Hash),("@payload",run.Payload),("@server",run.ServerId),
            ("@steam",run.SteamId64),("@name",run.PlayerName),("@map",run.MapId),("@course",run.CourseRevisionId),
            ("@style",run.Style),("@ticks",run.TimerTicks),("@interval",run.TickIntervalNs),("@duration",run.DurationNs),
            ("@finished",run.FinishedAtUtcMs),("@valid",rejection == null),("@rejection",rejection));
        await Execute(c,tx,"INSERT INTO bhop_replays(run_id,replay_id,state) VALUES(@id,@replay,@state)",
            ("@id",run.RunId.ToString()),("@replay",run.ReplayId?.ToString()),("@state",run.ReplayState));
        await Rebuild(c,tx,run.CourseRevisionId,run.Style,run.SteamId64);
        bool pb=false,sr=false;
        if(rejection==null)
        {
            using var best=Command(c,tx,"SELECT run_id FROM bhop_bests WHERE course_revision_id=@c AND route='main' AND style=@s AND steam_id64=@u",("@c",run.CourseRevisionId),("@s",run.Style),("@u",run.SteamId64));
            pb=Convert.ToString(await best.ExecuteScalarAsync(cancellation))==run.RunId.ToString();
            using var leader=Command(c,tx,"SELECT run_id FROM bhop_runs WHERE course_revision_id=@c AND route='main' AND style=@s AND valid=1 ORDER BY duration_ns,finished_at_utc_ms,run_id LIMIT 1",("@c",run.CourseRevisionId),("@s",run.Style));
            sr=Convert.ToString(await leader.ExecuteScalarAsync(cancellation))==run.RunId.ToString();
        }
        await tx.CommitAsync(cancellation); return new(rejection,true,pb,sr);
    }
    public async Task Moderate(Guid runId, bool expectedValid, bool restore, string actor, string reason, long now)
    {
        if (runId == Guid.Empty || actor.Length != 17 || !actor.All(char.IsAsciiDigit) ||
            string.IsNullOrWhiteSpace(reason) || reason.Length > 512 || reason.Any(char.IsControl))
            throw new ArgumentException("invalid_moderation");
        try
        {
            await using var c = await Open(); await using var tx = await c.BeginTransactionAsync(cancellation);
            // State lock precedes run lookup: no competing moderator can change it first.
            using (var state = Command(c,tx,"SELECT id FROM bhop_state WHERE id=1 FOR UPDATE")) await state.ExecuteScalarAsync(cancellation);
            long course; int style; string steam; bool valid; string? rejection;
            using (var cmd = Command(c,tx,"SELECT course_revision_id,style,steam_id64,valid,rejection FROM bhop_runs WHERE run_id=@id",("@id",runId.ToString())))
            using (var r = await cmd.ExecuteReaderAsync(cancellation))
            {
                if (!await r.ReadAsync(cancellation)) throw new PermanentRunException("run_not_found");
                course=r.GetInt64(0); style=r.GetInt32(1); steam=r.GetString(2); valid=r.GetBoolean(3); rejection=r.IsDBNull(4)?null:r.GetString(4);
            }
            await Lock(c,tx,course);
            if (valid == restore) { await tx.CommitAsync(cancellation); return; } // repeated action has no effect
            if (valid != expectedValid || (restore && rejection != null)) throw new PermanentRunException("moderation_state_conflict");
            await Execute(c,tx,"UPDATE bhop_runs SET valid=@v WHERE run_id=@id",("@v",restore),("@id",runId.ToString()));
            await Execute(c,tx,"INSERT INTO bhop_moderation_log(run_id,course_revision_id,actor,action,reason,at_ms) VALUES(@id,@c,@a,@action,@r,@t)",
                ("@id",runId.ToString()),("@c",course),("@a",actor),("@action",restore?"restore":"invalidate"),("@r",reason.Trim()),("@t",now));
            await Rebuild(c,tx,course,style,steam); await tx.CommitAsync(cancellation);
        }
        catch (MySqlException) { throw new StorageException("moderation_database_error"); }
    }

    // Configuration writer seam for B3, no public command/HTTP endpoint in B1.
    public async Task SetAdmission(long course, bool allowed, long effectiveMs, string actor, string reason)
    {
        try { await SetAdmissionCore(course,allowed,effectiveMs,actor,reason); }
        catch(MySqlException) { throw new StorageException("admission_database_error"); }
    }
    async Task SetAdmissionCore(long course, bool allowed, long effectiveMs, string actor, string reason)
    {
        if (effectiveMs <= 0 || actor.Length != 17 || !actor.All(char.IsAsciiDigit) || string.IsNullOrWhiteSpace(reason) || reason.Length>512 || reason.Any(char.IsControl))
            throw new ArgumentException("invalid_admission");
        await using var c=await Open(); await using var tx=await c.BeginTransactionAsync(cancellation); await Lock(c,tx,course);
        await Execute(c,tx,"INSERT INTO bhop_admission VALUES(@c,@t,@a)",("@c",course),("@t",effectiveMs),("@a",allowed));
        await Execute(c,tx,"UPDATE bhop_state SET ranked_pause=@p,revision=revision+1 WHERE id=1",("@p",!allowed));
        await Execute(c,tx,"UPDATE bhop_course_revisions SET revision=revision+1 WHERE id=@c",("@c",course));
        await Execute(c,tx,"INSERT INTO bhop_moderation_log(course_revision_id,actor,action,reason,at_ms) VALUES(@c,@a,'admission',@r,@t)",("@c",course),("@a",actor),("@r",reason),("@t",effectiveMs));
        await tx.CommitAsync(cancellation);
    }
    public async Task<Admission?> GetAdmission(string map, long now)
    {
        try { return await GetAdmissionCore(map,now); }
        catch(MySqlException) { throw new StorageException("admission_read_database_error"); }
    }
    async Task<Admission?> GetAdmissionCore(string map, long now)
    {
        await using var c=await Open();
        using var cmd=Command(c,null,"""
            SELECT v.id,m.id,m.name,v.physics_hash,v.zones_hash,v.tick_interval_ns,s.revision,
              (m.enabled AND v.verified AND NOT s.ranked_pause AND COALESCE(
              (SELECT allowed FROM bhop_admission WHERE course_revision_id=v.id AND effective_ms<=@t ORDER BY effective_ms DESC LIMIT 1),0)),m.workshop_id,v.content_hash
            FROM bhop_maps m JOIN bhop_course_revisions v ON v.id=m.active_course_revision
            JOIN bhop_state s ON s.id=1 WHERE m.name=@m
            """,("@t",now),("@m",map));
        using var r=await cmd.ExecuteReaderAsync(cancellation);
        return !await r.ReadAsync(cancellation)?null:new Admission(r.GetInt64(0),r.GetInt64(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetInt64(5),r.GetInt64(6),r.GetBoolean(7),r.GetString(8),r.GetString(9));
    }

    // This same SQL is the read contract for PHP/HUD. All-time deliberately reads
    // the journal too: future-dated events must not displace the best at as_of.
    public const string LeaderboardSql = """
        WITH candidates AS (
          SELECT r.*, ROW_NUMBER() OVER(PARTITION BY steam_id64 ORDER BY duration_ns,finished_at_utc_ms,run_id) pick
          FROM bhop_runs r WHERE course_revision_id=@course AND route=@route AND style=@style AND valid=1
            AND finished_at_utc_ms<=@asof AND (@weekly=0 OR finished_at_utc_ms>@cutoff)
        ), ranked AS (
          SELECT *,ROW_NUMBER() OVER(ORDER BY duration_ns,finished_at_utc_ms,run_id) place FROM candidates WHERE pick=1
        )
        SELECT p.run_id,p.steam_id64,p.player_name,p.timer_ticks,p.tick_interval_ns,p.finished_at_utc_ms,
          COALESCE(re.state,'missing'),p.place,n.total
        FROM (SELECT COUNT(*) total FROM ranked) n
        LEFT JOIN ranked p ON (p.place>@offset AND p.place<=@end) OR p.steam_id64=@self
        LEFT JOIN bhop_replays re ON re.run_id=p.run_id ORDER BY p.place
        """;
    public async Task<LeaderboardPage> Read(LeaderboardRequest q)
    {
        q.Validate();
        try
        {
            await using var c=await Open(); await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,cancellation);
            long revision;
            using(var cmd=Command(c,tx,"SELECT revision FROM bhop_state WHERE id=1"))
            {
                var value=await cmd.ExecuteScalarAsync(cancellation);
                if(value==null)throw new StorageException("state_missing");
                revision=Convert.ToInt64(value);
            }
            using var query=Command(c,tx,LeaderboardSql,("@course",q.CourseRevisionId),("@route",q.Route),("@style",q.Style),
                ("@asof",q.AsOfUtcMs),("@weekly",q.Period=="7d"),("@cutoff",q.AsOfUtcMs-604800000),
                ("@offset",q.Offset),("@end",(long)q.Offset+q.Limit),("@self",q.SelfSteamId64));
            var rows=new List<LeaderboardRow>(); LeaderboardRow? self=null; long total=0;
            using(var r=await query.ExecuteReaderAsync(cancellation))
                while(await r.ReadAsync(cancellation))
                {
                    total=r.GetInt64(8); if(r.IsDBNull(0)) continue;
                    var row=new LeaderboardRow(r.GetInt64(7),r.GetGuid(0),r.GetString(1),r.GetString(2),r.GetInt64(3),r.GetInt64(4),r.GetInt64(5),r.GetString(6));
                    if(row.SteamId64==q.SelfSteamId64) self=row;
                    if(row.Place>q.Offset && row.Place<=(long)q.Offset+q.Limit) rows.Add(row);
                }
            await tx.CommitAsync(cancellation); return new(q,rows,total,self,revision,false,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }
        catch(MySqlException) { throw new StorageException("read_database_error"); }
    }
}
