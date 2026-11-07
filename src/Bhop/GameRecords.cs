using System.Collections.Concurrent;
using System.Threading.Channels;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Timers;
using SharpTimer.Bhop;
using SharpTimerAPI.Bhop;
using SharpTimerAPI.Events;
using SharpTimerAPI;

namespace SharpTimer;

public partial class SharpTimer
{
    public bool BhopRecordsEnabled => true;
    RecordStore? bhopStore;
    RecordReader? bhopReader;
    DurableOutbox? bhopOutbox;
    Admission? bhopAdmission;
    Admission? bhopLastAdmission;
    long bhopAdmissionFetched;
    int bhopGeneration;
    bool bhopPolling;
    string? bhopLastHealth;
    readonly ConcurrentQueue<Action> bhopMain=new();
    readonly ConcurrentQueue<(Guid,string)> bhopStatuses=new();
    readonly Dictionary<Guid,(int Slot,ulong Steam,PlayerTimerInfo Timer,int Generation,int Tier)> bhopFinishPlayers=new();
    readonly Dictionary<int,Guid> bhopReading=new();
    readonly CancellationTokenSource bhopStop=new();
    readonly Channel<(BhopRunCompletedV1 Run,ContentSeal? Seal,string Content)> bhopVerifications =
        Channel.CreateBounded<(BhopRunCompletedV1,ContentSeal?,string)>(new BoundedChannelOptions(256)
        {SingleReader=true,FullMode=BoundedChannelFullMode.Wait});
    int bhopVerifying;
    string BhopStorageHealth=>bhopReplayFiles==null?"replay_storage_unconfigured":!bhopReplayFiles.Healthy?"replay_storage_error":!bhopGameplayReady?"gameplay_store_unavailable":!BhopReplayBotReady?"replay_bot_unavailable":bhopOutbox?.Health??"storage_unconfigured";
    bool BhopCanStart => BhopReplayBotReady && bhopGameplayReady && bhopReplayFiles?.Healthy==true && bhopOutbox?.CanStart==true && Volatile.Read(ref bhopVerifying)+(bhopOutbox?.PendingLocal??0)<224;
    bool BhopRankedAccepted => Environment.GetEnvironmentVariable("BHOP_RANKED_ACCEPTED")=="true";
    void InitializeBhop()
    {
        InitializeBhopReplayFiles();
        InitializeBhopGameplay();
        InitializeBhopContext();
        _=Task.Run(async()=>
        {
            try
            {
                await foreach(var item in bhopVerifications.Reader.ReadAllAsync(bhopStop.Token))
                {
                    try
                    {
                        if(item.Seal?.Recheck(item.Content)!=true)bhopStatuses.Enqueue((item.Run.RunId,"rejected:content_changed_or_unknown"));
                        else if(bhopOutbox?.TryEnqueue(item.Run)==true)
                            bhopMain.Enqueue(()=> { try{BhopRunCompleted?.Invoke(item.Run);}catch{Utils.LogError("BHOP finish subscriber failed");} });
                        else bhopStatuses.Enqueue((item.Run.RunId,"storage_error:enqueue"));
                    }
                    catch { bhopStatuses.Enqueue((item.Run.RunId,"invalid_payload")); }
                    finally { Interlocked.Decrement(ref bhopVerifying); }
                }
            }
            catch(OperationCanceledException){}
        });
        var connection=Environment.GetEnvironmentVariable("BHOP_DB_CONNECTION_STRING");
        var path=Environment.GetEnvironmentVariable("BHOP_OUTBOX_PATH");
        if(!string.IsNullOrWhiteSpace(connection)&&!string.IsNullOrWhiteSpace(path)&&Path.IsPathFullyQualified(path))
        {
            bhopStore=new RecordStore(connection,bhopStop.Token);bhopReader=new RecordReader(bhopStore);
            bhopOutbox=new DurableOutbox(path,bhopStore,(id,s)=>bhopStatuses.Enqueue((id,s)),(run,receipt)=>bhopMain.Enqueue(()=>
            {
                if(bhopFinishPlayers.TryGetValue(run.RunId,out var owner)&&owner.Generation==bhopGeneration&&connectedPlayers.TryGetValue(owner.Slot,out var p)&&
                    p.IsValid&&p.SteamID==owner.Steam&&playerTimers.TryGetValue(owner.Slot,out var t)&&ReferenceEquals(t,owner.Timer))
                {
                    BhopHudCommitted(p,run);
                    try{StEventSenderCapability.Get()?.TriggerEvent(new FinishMapEvent(p,receipt.IsSr,receipt.IsPb,owner.Tier));}
                    catch{Utils.LogError("BHOP legacy finish subscriber failed");}
                }
            }));
        }
        else Utils.LogError("BHOP storage unconfigured: ranked closed, practice available");
        CounterStrikeSharp.API.Core.Capabilities.Capabilities.RegisterPluginCapability(ISharpTimerBhop.Capability,()=>new BhopCapability(this));
        AddCommand("css_weekly","BHOP last 168 hours",(p,c)=>BhopShowRecords(p,"7d"));
        AddTimer(0.2f,BhopPump,TimerFlags.REPEAT);
        AddTimer(5f,PollBhop,TimerFlags.REPEAT);
        PollBhop();
    }
    void PollBhop()
    {
        if(bhopPolling||bhopStore==null||bhopStop.IsCancellationRequested)return;
        bhopPolling=true;var generation=bhopGeneration;var map=Server.MapName;
        _=Task.Run(async()=>
        {
            Admission? admission=null;
            try{admission=await bhopStore.GetAdmission(map,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());}catch{}
            bhopMain.Enqueue(()=>
            {
                bhopPolling=false;
                if(generation!=bhopGeneration)return;
                bhopAdmission=admission;bhopAdmissionFetched=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if(admission!=null)bhopLastAdmission=admission;
            });
        });
    }
    void BhopMapChanged(bool starting = false)
    {
        BhopHudReset();
        BhopClearReplays();
        bhopGeneration++;bhopAdmission=null;bhopAdmissionFetched=0;bhopReading.Clear();
        bhopLoadedRules=null;bhopLoadedContent=null;bhopLoadedWorkshop="";bhopSpawnMap="";
        bhopIdentitySource="unknown";bhopNativeAddonAtLoad=null;
        if (!starting) bhopMapIdentity.EndMap();
        foreach(var timer in playerTimers.Values)timer.BhopRules=null;
        PollBhop();
    }
    void BhopPump()
    {
        var health=BhopStorageHealth;
        if(health!=bhopLastHealth)
        {bhopLastHealth=health;Utils.LogError($"BHOP storage={health}; queued={bhopOutbox?.QueueLength??0}; oldest_ms={bhopOutbox?.OldestAgeMs??0}");}
        for(int i=0;i<32&&bhopMain.TryDequeue(out var action);i++)action();
        for(int i=0;i<32&&bhopStatuses.TryDequeue(out var item);i++)
        {
            if(item.Item2.StartsWith("storage_error")||item.Item2.Contains("conflict")||item.Item2.StartsWith("rejected")||item.Item2 is "invalid_payload" or "unknown_course_revision" or "ruleset_mismatch_or_unverified")
                Utils.LogError($"BHOP run={item.Item1} state={item.Item2}");
            else Utils.LogDebug($"BHOP run={item.Item1} state={item.Item2}");
            foreach(var view in bhopViews.Values)view.State.UpdateFinish(item.Item1,item.Item2);
            if(bhopFinishPlayers.TryGetValue(item.Item1,out var owner))
            {
                if(owner.Generation==bhopGeneration&&connectedPlayers.TryGetValue(owner.Slot,out var p)&&p.IsValid&&p.SteamID==owner.Steam&&
                    playerTimers.TryGetValue(owner.Slot,out var t)&&ReferenceEquals(t,owner.Timer))
                    Utils.PrintToChat(p,$"BHOP: {PlayerText.Delivery(item.Item2)}");
                if(item.Item2 is not ("queued" or "delivery_pending"))
                {
                    // A commit callback may still be behind this pump's 32-action budget.
                    // Keep its owner until earlier game actions have had a chance to run.
                    var finishedId=item.Item1;
                    bhopMain.Enqueue(()=>bhopFinishPlayers.Remove(finishedId));
                }
            }
        }
    }
    void BhopStart(CCSPlayerController player,PlayerTimerInfo timer,int bonus)
    {
        bool pawnValid=BhopObservePlayer(player);
        BhopCheckContext();
        if(pawnValid)timer.BhopAttempt.PrepareStart();
        if(bhopViews.TryGetValue(player.Slot,out var hud))hud.State.Start();
        timer.BhopRunId=Guid.NewGuid();timer.BhopRules=null;timer.BhopStyle=timer.currentStyle;
        var a=bhopAdmission;var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if(pawnValid&&timer.BhopAttempt.Armed&&BhopProfile.IsStyleAllowed(timer.currentStyle)&&bonus==0&&!timer.IsTimerBlocked&&!timer.IsNoclip&&BhopRankedAccepted&&a is {Allowed:true}&&a.MapName==Server.MapName&&
            now-bhopAdmissionFetched<=15000&&BhopCanStart&&
            bhopRulesReason=="verified"&&bhopLoadedRules!=null)timer.BhopRules=new(a,bhopLoadedRules);
        else Utils.PrintToChat(player,timer.BhopAttempt.PracticeSelected
            ? "BHOP: тренировка — без рекорда; !r — вернуться к рекордам"
            : "BHOP: попытка вне зачёта. Условия для записи рекорда не подтверждены");
        timer.BhopAttempt.Start(timer.BhopRules!=null);
        BhopRecordStart(player);
    }
    void BhopFinish(CCSPlayerController player,PlayerTimerInfo timer,int ticks)
    {
        bool pawnValid=BhopObservePlayer(player);
        BhopCheckContext();
        var rules=timer.BhopRules;
        var a=rules?.Admission;
        if(!pawnValid||!timer.BhopAttempt.Finish()||a==null||timer.IsTimerBlocked||timer.IsNoclip||a.MapName!=Server.MapName||timer.currentStyle!=timer.BhopStyle)
        {
            if(timer.BhopAttempt.Armed)BhopPractice(player,"invalid_finish");
            timer.BhopRules=null;timer.IsTimerRunning=false;timer.IsRecordingReplay=false;
            Utils.PrintToChat(player,"BHOP: тренировочный финиш — без записи рекорда");return;
        }
        if(!int.TryParse(Environment.GetEnvironmentVariable("BHOP_SERVER_ID"),out var server)||server<=0)
        {
            BhopPractice(player,"invalid_finish");
            timer.BhopRules=null;timer.IsTimerRunning=false;timer.IsRecordingReplay=false;
            Utils.PrintToChat(player,"BHOP: запись результата недоступна — сервер ещё настраивается");return;
        }
        BhopFinishReplay(player.Slot);
        var replayId=bhopReplayIds.GetValueOrDefault(player.Slot);
        var replayState=replayId==Guid.Empty?"missing":"pending";
        if(replayId==Guid.Empty)replayId=Guid.NewGuid();
        var run=new BhopRunCompletedV1(timer.BhopRunId,server,player.SteamID.ToString(),BhopRunCompletedV1.CleanName(player.PlayerName),
            a.MapId,a.CourseRevisionId,"main",timer.currentStyle,ticks,rules!.Loaded.TickIntervalNs,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            rules.Loaded.PhysicsHash,rules.Loaded.ZonesHash,$"stage={timer.CurrentMapStage};checkpoint={timer.CurrentMapCheckpoint}",replayId,replayState);
        timer.BhopRules=null;timer.IsTimerRunning=false;timer.IsRecordingReplay=false;
        // Snapshot is complete before enqueue and before any await/disconnect. No native data escapes.
        BhopHudFinished(player,run);
        var seal=bhopLoadedContent;
        if(bhopFinishPlayers.Count<256)bhopFinishPlayers[run.RunId]=(player.Slot,player.SteamID,timer,bhopGeneration,currentMapTier??1);
        Utils.PrintToChat(player,"BHOP: проверяем результат…");
        // One bounded, single-reader file worker; value-only finish survives
        // disconnect/map change. No native reads or player access in the worker.
        Interlocked.Increment(ref bhopVerifying);
        if(!bhopVerifications.Writer.TryWrite((run,seal,rules.Loaded.ContentHash)))
        {
            Interlocked.Decrement(ref bhopVerifying);
            bhopStatuses.Enqueue((run.RunId,"storage_error:content_queue_full"));
        }
    }
    public event Action<BhopRunCompletedV1>? BhopRunCompleted;
    public BhopStorageState BhopStorage => new(BhopStorageHealth,Volatile.Read(ref bhopVerifying)+(bhopOutbox?.PendingLocal??0),
        bhopOutbox?.QueueLength??0,bhopOutbox?.OldestAgeMs??0,bhopOutbox?.FreeBytes??0,bhopOutbox?.LastSuccessMs,
        BhopRankedAccepted&&bhopRulesReason=="verified"&&bhopAdmission is {Allowed:true}&&DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-bhopAdmissionFetched<=15000&&BhopCanStart);
    public async Task<LeaderboardPage> ReadBhop(LeaderboardRequest request)
        => bhopReader==null?throw new StorageException("storage_unconfigured"):await bhopReader.Read(request);
    public async Task<SharpTimerAPI.Bhop.PlayerPoints> ReadBhopPoints(string steam,long now)
        => bhopStore==null?throw new StorageException("storage_unconfigured"):await bhopStore.ReadPoints(steam,now);
    async Task<LeaderboardPage> BhopPage(string map,int style,string period="all",string? self=null,int offset=0,int limit=100)
    {
        if(bhopStore==null)throw new StorageException("storage_unconfigured");
        var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Admission? a;
        try{a=await bhopStore.GetAdmission(map,now);}
        catch{a=bhopLastAdmission?.MapName==map?bhopLastAdmission:null;}
        if(a==null)throw new StorageException("no_registered_course");
        return await ReadBhop(new(a.CourseRevisionId,style,period,now,offset,limit,self));
    }
    void BhopShowRecords(CCSPlayerController? player,string period)
    {
        if(!IsPlayerOrSpectator(player)||!playerTimers.TryGetValue(player!.Slot,out var timer))return;
        int slot=player.Slot;ulong steam=player.SteamID;int gen=bhopGeneration;
        if(bhopReading.ContainsKey(slot))return;
        var requestId=Guid.NewGuid();bhopReading[slot]=requestId;string map=Server.MapName;int style=timer.currentStyle;
        _=Task.Run(async()=>
        {
            LeaderboardPage? page=null;SharpTimerAPI.Bhop.PlayerPoints? points=null;
            try{page=await BhopPage(map,style,period,steam.ToString(),limit:10);points=await ReadBhopPoints(steam.ToString(),DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());}catch{}
            bhopMain.Enqueue(()=>
            {
                if(bhopReading.TryGetValue(slot,out var pendingRequest)&&pendingRequest==requestId)bhopReading.Remove(slot);
                if(gen!=bhopGeneration||!connectedPlayers.TryGetValue(slot,out var p)||!p.IsValid||p.SteamID!=steam||
                    !playerTimers.TryGetValue(slot,out var current)||!ReferenceEquals(current,timer)||current.currentStyle!=style)return;
                if(page==null){Utils.PrintToChat(p,"BHOP: рекорды временно недоступны — повторите запрос позже");return;}
                Utils.PrintToChat(p,$"BHOP: {(period=="all"?"за всё время":"за 7 дней")} · {map} · {PlayerText.Style(style)}{(page.Stale?" — данные устарели":"")}");
                foreach(var r in page.Rows)Utils.PrintToChat(p,$"#{r.Place} {r.PlayerName} — {r.FormattedTime}");
                Utils.PrintToChat(p,$"Игроков: {page.Total}; ваше место: {page.Self?.Place.ToString()??"—"}; личный рекорд: {page.Self?.FormattedTime??"—"}");
                if(points!=null)Utils.PrintToChat(p,$"BHOP-очки: {points.Points}; {(points.Pending?"ожидают пересчёта":"актуальны")}");
            });
        });
    }
    public async Task<Dictionary<int,PlayerRecord>> BhopLegacyRecords(string map,int style,int limit,int bonus=0)
    {
        if(bonus!=0)throw new StorageException("unsupported_bonus");
        var page=await BhopPage(map,style,limit:Math.Clamp(limit==0?100:limit,1,100));
        if(page.Stale)throw new StorageException("leaderboard_stale");
        return page.Rows.ToDictionary(r=>checked((int)r.Place),r=>new PlayerRecord{SteamID=r.SteamId64,PlayerName=r.PlayerName,MapName=map,TimerTicks=checked((int)r.TimerTicks),Replay=r.ReplayState=="ready"});
    }
    async Task<int> BhopPrevious(string steam,string map,int style,int bonus)
    {
        if(bonus!=0)throw new StorageException("unsupported_bonus");
        var page=await BhopPage(map,style,self:steam,limit:1);
        if(page.Stale)throw new StorageException("leaderboard_stale");
        return checked((int)(page.Self?.TimerTicks??0));
    }
    async Task<(string,string,int)> BhopMapRecord(int bonus,int place,int style)
    {
        if(bonus!=0)throw new StorageException("unsupported_bonus");
        // Explicit page for topN; never re-sort rounded times.
        var page=await BhopPage(currentMapName!,style,offset:Math.Max(0,place-1),limit:1);
        if(page.Stale)throw new StorageException("leaderboard_stale");
        var r=page.Rows.FirstOrDefault();return r==null?("null","null",0):(r.SteamId64,r.PlayerName,checked((int)r.TimerTicks));
    }
}

public sealed class BhopCapability(SharpTimer plugin):ISharpTimerBhop
{
    public event Action<BhopRunCompletedV1>? RunCompleted
    {add=>plugin.BhopRunCompleted+=value;remove=>plugin.BhopRunCompleted-=value;}
    public Task<LeaderboardPage> Read(LeaderboardRequest request)=>plugin.ReadBhop(request);
    public BhopStorageState Storage=>plugin.BhopStorage;
    public Task<SharpTimerAPI.Bhop.PlayerPoints> ReadPoints(string steamId64,long asOfUtcMs)=>plugin.ReadBhopPoints(steamId64,asOfUtcMs);
}
