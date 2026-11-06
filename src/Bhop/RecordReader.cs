using SharpTimerAPI.Bhop;

namespace SharpTimer.Bhop;

// Cache key includes exact as_of for historical reads. Live callers choose as_of once;
// no cache may stretch past weekly expiry, even with an unchanged DB revision.
public sealed class RecordReader(RecordStore store)
{
    readonly Dictionary<(long,int,string,int,int,string?),LeaderboardPage> cache=new();
    readonly SemaphoreSlim gate=new(1,1);
    public async Task<LeaderboardPage> Read(LeaderboardRequest q)
    {
        q.Validate();
        var key=(q.CourseRevisionId,q.Style,q.Period,q.Offset,q.Limit,q.SelfSteamId64);
        await gate.WaitAsync();
        try
        {
            try
            {
                // Direct reads keep moderation/expiry fresh; last snapshots exist for outages only.
                var page=await store.Read(q);
                if(cache.Count>=128&&!cache.ContainsKey(key))cache.Remove(cache.Keys.First());
                cache[key]=page;return page;
            }
            catch
            {
                if(cache.TryGetValue(key,out var old))return old with {Stale=true};
                throw new StorageException("leaderboard_unavailable_no_snapshot");
            }
        }
        finally {gate.Release();}
    }
}
