namespace SharpTimer.Bhop;

public sealed partial class RecordStore
{
    public async Task<bool> PublishReplay(ReplayManifest m,string state)
    {
        if(state is not ("ready" or "missing" or "incompatible"))throw new ArgumentException("replay_state");
        await using var c=await Open();await using var tx=await c.BeginTransactionAsync(cancellation);
        using(var cmd=Command(c,tx,"SELECT id FROM bhop_state WHERE id=1 FOR UPDATE"))await cmd.ExecuteScalarAsync(cancellation);
        int updated=await Execute(c,tx,"""
            UPDATE bhop_replays re JOIN bhop_runs r ON r.run_id=re.run_id
            SET re.state=@s,re.storage_key=@k,re.bytes=@b,re.checksum=@h,re.format_version=@v
            WHERE re.run_id=@r AND re.replay_id=@id AND r.course_revision_id=@c AND r.style=@style
            AND (re.state<>@s OR re.checksum IS NULL OR re.checksum<>@h)
            """,("@s",state),("@k",m.ReplayId.ToString("N")+".dat"),("@b",m.Bytes),("@h",m.Checksum),("@v",m.Format),
            ("@r",m.RunId.ToString()),("@id",m.ReplayId.ToString()),("@c",m.Course),("@style",m.Style));
        if(updated>0)await Execute(c,tx,"UPDATE bhop_state SET revision=revision+1 WHERE id=1");
        await tx.CommitAsync(cancellation);return updated>0;
    }
    // Selection always binds course/style. 'recent' returns all finishes, including non-PB.
    public async Task<IReadOnlyList<ReplayManifest>> SelectReplays(long course,int style,string selection,string steam,long now)
    {
        if(style is not (0 or 2 or 9)||selection is not ("all" or "weekly" or "pb" or "recent"))throw new ArgumentException("replay_selection");
        await using var c=await Open();
        using var cmd=Command(c,null,"""
            SELECT r.run_id,re.replay_id,r.course_revision_id,r.style,(re.bytes-4)/48,re.bytes,re.checksum,re.format_version,re.state
            FROM bhop_runs r JOIN bhop_replays re ON re.run_id=r.run_id
            WHERE r.course_revision_id=@c AND r.style=@s AND r.route='main' AND r.valid=1
            AND r.finished_at_utc_ms<=@now
            AND (@own=0 OR r.steam_id64=@u) AND (@week=0 OR r.finished_at_utc_ms>@cut)
            ORDER BY CASE WHEN @recent=1 THEN -r.finished_at_utc_ms ELSE r.duration_ns END,r.finished_at_utc_ms,r.run_id LIMIT 10
            """,("@c",course),("@s",style),("@now",now),("@own",selection is "pb" or "recent"),("@u",steam),
            ("@week",selection is "weekly" or "recent"),("@cut",now-604800000),("@recent",selection=="recent"));
        var list=new List<ReplayManifest>();using var r=await cmd.ExecuteReaderAsync(cancellation);
        while(await r.ReadAsync(cancellation))list.Add(new(r.GetGuid(0),r.IsDBNull(1)?Guid.Empty:r.GetGuid(1),r.GetInt64(2),r.GetInt32(3),r.IsDBNull(4)?0:r.GetInt64(4),r.IsDBNull(5)?0:r.GetInt64(5),r.IsDBNull(6)?"":r.GetString(6),r.IsDBNull(7)?r.GetString(8):r.GetString(7)));
        return list;
    }
    // Caller holds the replay reference gate through selection AND deletion. Pending catalog
    // rows (including delivery yet to arrive in MySQL) are never cleanup candidates.
    public async Task<IReadOnlyList<(Guid Run,Guid Replay)>> CleanupCandidates(long now)
    {
        await using var c=await Open();using var cmd=Command(c,null,"""
            SELECT r.run_id,re.replay_id FROM bhop_runs r JOIN bhop_replays re ON re.run_id=r.run_id
            WHERE r.finished_at_utc_ms<=@cut AND re.state<>'pending' AND re.replay_id IS NOT NULL
            AND re.storage_key IS NOT NULL AND NOT EXISTS(SELECT 1 FROM bhop_bests b WHERE b.run_id=r.run_id)
            ORDER BY r.finished_at_utc_ms LIMIT 256
            """,("@cut",now-604800000));
        var list=new List<(Guid,Guid)>();using var r=await cmd.ExecuteReaderAsync(cancellation);
        while(await r.ReadAsync(cancellation))list.Add((r.GetGuid(0),r.GetGuid(1)));return list;
    }
    public async Task<bool> DeleteReplayIfUnreferenced(Guid run,Guid replay,long now,Action delete)
    {
        await using var c=await Open();await using var tx=await c.BeginTransactionAsync(cancellation);
        using(var cmd=Command(c,tx,"SELECT id FROM bhop_state WHERE id=1 FOR UPDATE"))await cmd.ExecuteScalarAsync(cancellation);
        using(var cmd=Command(c,tx,"""
            SELECT COUNT(*) FROM bhop_runs r JOIN bhop_replays re ON re.run_id=r.run_id
            WHERE r.run_id=@r AND re.replay_id=@id AND re.state<>'pending' AND re.storage_key IS NOT NULL
            AND r.finished_at_utc_ms<=@cut AND NOT EXISTS(SELECT 1 FROM bhop_bests b WHERE b.run_id=r.run_id)
            """,("@r",run.ToString()),("@id",replay.ToString()),("@cut",now-604800000)))
            if(Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellation))!=1)return false;
        // Retire the catalog reference at this transaction's linearization point.
        // A later moderation restore can restore time, but cannot recreate a retired replay.
        await Execute(c,tx,"UPDATE bhop_replays SET state='missing',storage_key=NULL WHERE run_id=@r",("@r",run.ToString()));
        await Execute(c,tx,"UPDATE bhop_state SET revision=revision+1 WHERE id=1");
        await tx.CommitAsync(cancellation);delete();return true;
    }
    public async Task<bool> ProtectsReplay(Guid replay)
    {
        await using var c=await Open();using var cmd=Command(c,null,"""
            SELECT COUNT(*) FROM bhop_replays re JOIN bhop_runs r ON r.run_id=re.run_id
            WHERE re.replay_id=@id AND (re.state='pending' OR re.storage_key IS NOT NULL
            OR EXISTS(SELECT 1 FROM bhop_bests b WHERE b.run_id=r.run_id))
            """,("@id",replay.ToString()));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(cancellation))>0;
    }
    public async Task<IReadOnlyList<(Guid Run,Guid Replay,long Finished)>> PendingReplays()
    {
        await using var c=await Open();using var cmd=Command(c,null,"SELECT re.run_id,re.replay_id,r.finished_at_utc_ms FROM bhop_replays re JOIN bhop_runs r ON r.run_id=re.run_id WHERE re.state='pending' AND re.replay_id IS NOT NULL ORDER BY r.finished_at_utc_ms LIMIT 32");
        var list=new List<(Guid,Guid,long)>();using var r=await cmd.ExecuteReaderAsync(cancellation);
        while(await r.ReadAsync(cancellation))list.Add((r.GetGuid(0),r.GetGuid(1),r.GetInt64(2)));return list;
    }
    public async Task MarkReplayMissing(Guid run,Guid replay)
    {
        await using var c=await Open();await using var tx=await c.BeginTransactionAsync(cancellation);
        using(var cmd=Command(c,tx,"SELECT id FROM bhop_state WHERE id=1 FOR UPDATE"))await cmd.ExecuteScalarAsync(cancellation);
        if(await Execute(c,tx,"UPDATE bhop_replays SET state='missing' WHERE run_id=@r AND replay_id=@id AND state='pending'",("@r",run.ToString()),("@id",replay.ToString()))>0)
            await Execute(c,tx,"UPDATE bhop_state SET revision=revision+1 WHERE id=1");
        await tx.CommitAsync(cancellation);
    }
}
