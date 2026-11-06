using MySqlConnector;
using System.Data;
using SharpTimerAPI.Bhop;

namespace SharpTimer.Bhop;

public sealed record PointsBest(string Steam,int Style,long Duration,long Finished,string Run);
public sealed record PointsSnapshot(long Course,long Revision,int Tier,bool Active,IReadOnlyList<PointsBest> Bests);

public sealed partial class RecordStore
{
    public async Task<PointsSnapshot?> SnapshotPoints()
    {
        await using var c=await Open();await using var tx=await c.BeginTransactionAsync(IsolationLevel.RepeatableRead,cancellation);
        long course,revision;int tier;bool active;
        using(var cmd=Command(c,tx,"""
            SELECT v.id,v.revision,m.tier,(m.enabled AND m.active_course_revision=v.id)
            FROM bhop_course_revisions v JOIN bhop_maps m ON m.id=v.map_id JOIN bhop_gameplay_schema gs ON gs.version=1
            WHERE v.points_dirty=1 ORDER BY v.id LIMIT 1
            """))
        using(var r=await cmd.ExecuteReaderAsync(cancellation)) {
            if(!await r.ReadAsync(cancellation))return null;
            course=r.GetInt64(0);revision=r.GetInt64(1);tier=r.GetInt32(2);active=r.GetBoolean(3);
        }
        var rows=new List<PointsBest>();
        using(var cmd=Command(c,tx,"""
            SELECT r.steam_id64,r.style,r.duration_ns,r.finished_at_utc_ms,r.run_id
            FROM bhop_bests b JOIN bhop_runs r ON r.run_id=b.run_id
            WHERE b.course_revision_id=@c AND r.valid=1 AND b.route='main'
            ORDER BY r.style,r.duration_ns,r.finished_at_utc_ms,r.run_id
            """,("@c",course)))
        using(var r=await cmd.ExecuteReaderAsync(cancellation))
            while(await r.ReadAsync(cancellation))rows.Add(new(r.GetString(0),r.GetInt32(1),r.GetInt64(2),r.GetInt64(3),r.GetGuid(4).ToString()));
        await tx.CommitAsync(cancellation);return new(course,revision,tier,active,rows);
    }
    public async Task<bool> ApplyPoints(PointsSnapshot s,long now)
    {
        // Compute outside transaction. Coalesced course dirty bit survives stale work.
        var values=(s.Active?s.Bests:Array.Empty<PointsBest>()).GroupBy(x=>x.Style).SelectMany(g=>g.Select((b,i)=>(b,points:PointsCalculator.Calculate(s.Tier,b.Style,i+1,g.Count())))).ToArray();
        await using var c=await Open();await using var tx=await c.BeginTransactionAsync(cancellation);await Lock(c,tx,s.Course);
        using(var cmd=Command(c,tx,"""
            SELECT v.revision,m.tier,(m.enabled AND m.active_course_revision=v.id)
            FROM bhop_course_revisions v JOIN bhop_maps m ON m.id=v.map_id WHERE v.id=@c
            """,("@c",s.Course)))
        using(var r=await cmd.ExecuteReaderAsync(cancellation)) {
            await r.ReadAsync(cancellation);
            if(r.GetInt64(0)!=s.Revision||r.GetInt32(1)!=s.Tier||r.GetBoolean(2)!=s.Active)return false;
        }
        if(s.Active)await Execute(c,tx,"DELETE FROM bhop_point_contributions WHERE course_revision_id=@c",("@c",s.Course));
        foreach(var (b,points) in values)
            await Execute(c,tx,"INSERT INTO bhop_point_contributions VALUES(@c,@s,@u,@p,@r,@v)",("@c",s.Course),("@s",b.Style),("@u",b.Steam),("@p",points),("@r",s.Revision),("@v",PointsCalculator.Version));
        await Execute(c,tx,"UPDATE bhop_course_revisions SET points_dirty=0 WHERE id=@c",("@c",s.Course));
        // Include prior holders with zero, retain archival contributions, sum only active versions.
        await Execute(c,tx,"UPDATE bhop_player_points SET points=0,updated_ms=@now",("@now",now));
        await Execute(c,tx,"""
            INSERT INTO bhop_player_points(steam_id64,points,updated_ms)
            SELECT p.steam_id64,SUM(p.points),@now FROM bhop_point_contributions p
            JOIN bhop_course_revisions v ON v.id=p.course_revision_id
            JOIN bhop_maps m ON m.active_course_revision=v.id AND m.enabled=1
            GROUP BY p.steam_id64 ON DUPLICATE KEY UPDATE points=VALUES(points),updated_ms=VALUES(updated_ms)
            """,("@now",now));
        await Execute(c,tx,"UPDATE bhop_state SET heartbeat_ms=@now,revision=revision+1 WHERE id=1",("@now",now));
        await tx.CommitAsync(cancellation);return true;
    }
    public async Task<SharpTimerAPI.Bhop.PlayerPoints> ReadPoints(string steam,long now)
    {
        if(now<=0||steam.Length!=17||!steam.All(char.IsAsciiDigit))throw new ArgumentException("steam");
        await using var c=await Open();
        using var cmd=Command(c,null,"""
            SELECT COALESCE(p.points,0),p.updated_ms,
            (EXISTS(SELECT 1 FROM bhop_course_revisions WHERE points_dirty=1) OR s.heartbeat_ms IS NULL OR s.heartbeat_ms<@cut)
            FROM bhop_state s LEFT JOIN bhop_player_points p ON p.steam_id64=@u WHERE s.id=1
            """,("@u",steam),("@cut",now-15000));
        using var r=await cmd.ExecuteReaderAsync(cancellation);await r.ReadAsync(cancellation);
        return new(steam,r.GetInt64(0),r.IsDBNull(1)?null:r.GetInt64(1),r.GetBoolean(2));
    }
    public async Task PointsHeartbeat()
    { await using var c=await Open();await Execute(c,null,"UPDATE bhop_state SET heartbeat_ms=@t WHERE id=1",("@t",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())); }
}
