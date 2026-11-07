using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Utils;
using System.Collections.Concurrent;
using System.Threading.Channels;
using SharpTimer.Bhop;

namespace SharpTimer;

public partial class SharpTimer
{
    readonly CounterStrikeSharp.API.Core.Capabilities.PluginCapability<Func<bool>> bhopBotNavSupport = new("bhop:botnav_ready");
    bool BhopReplayBotReady => ReplayAvailability.Available(() => bhopBotNavSupport.Get());
    ReplayFiles? bhopReplayFiles;
    readonly Dictionary<int,ReplayFiles.Recording> bhopRecordings=new();
    readonly Dictionary<int,Guid> bhopReplayIds=new();
    readonly HashSet<int> bhopRecordingUnavailable=new();
    readonly ReplayQueue bhopReplayQueue=new();
    readonly ConcurrentDictionary<Guid,int> bhopReplayReferences=new();
    readonly SemaphoreSlim bhopReplayGate=new(1,1);
    readonly Dictionary<string,Guid> bhopReplayRequests=new();
    readonly Dictionary<string,(string Selection,int Index)> bhopReplayNext=new();
    Channel<ReplaySample[]>? bhopPlayback;
    CancellationTokenSource? bhopPlaybackStop;
    ReplaySample[]? bhopPlaybackBlock;int bhopPlaybackIndex;
    bool bhopBotSpawning,bhopDefaultReading;
    IEnumerator<Guid>? bhopOrphanScan;
    bool BhopReplayContext=>bhopAdmission is {} a&&RulesContext.Mismatch(a with{Allowed=true},bhopLoadedRules)==null;
    void InitializeBhopReplayFiles()
    {
        var directory=Environment.GetEnvironmentVariable("BHOP_REPLAY_PATH");
        _=Task.Run(()=>{
            try {
                if(string.IsNullOrWhiteSpace(directory))return;
                var files=new ReplayFiles(directory);
                bhopMain.Enqueue(()=>bhopReplayFiles=files);
            }catch{bhopMain.Enqueue(()=>Utils.LogError("BHOP replay storage unavailable; ranked closed"));}
        });
    }
    void BhopRecordStart(CCSPlayerController p)
    {
        bhopRecordingUnavailable.Remove(p.Slot);bhopReplayIds.Remove(p.Slot);
        if(bhopRecordings.Remove(p.Slot,out var old))old.Abort();

    }
    void BhopRecordFrame(CCSPlayerController p)
    {
        if(bhopRecordingUnavailable.Contains(p.Slot))return;
        if(!bhopRecordings.TryGetValue(p.Slot,out var r)) {
            if(!playerTimers.TryGetValue(p.Slot,out var t)||t.BhopRules==null||t.inStartzone||bhopReplayFiles==null)return;
            var id=Guid.NewGuid();bhopReplayIds[p.Slot]=id;
            try {r=bhopReplayFiles.Begin(t.BhopRunId,id,t.BhopRules.Admission.CourseRevisionId,t.currentStyle);bhopRecordings[p.Slot]=r;}
            catch {bhopRecordingUnavailable.Add(p.Slot);Utils.PrintToChat(p,"BHOP: запись реплея недоступна — достигнут лимит записей");bhopReplayFiles.Fail();return;}
        }
        var pawn=p.PlayerPawn.Value!;var pos=pawn.AbsOrigin!;var ang=pawn.EyeAngles;var speed=pawn.AbsVelocity;
        r.Add(new(pos.X,pos.Y,pos.Z,ang.X,ang.Y,ang.Z,speed.X,speed.Y,speed.Z,(int)p.Buttons,(int)pawn.Flags,(int)pawn.MoveType));
        if(r.Error!=null) {
            bhopRecordingUnavailable.Add(p.Slot);bhopRecordings.Remove(p.Slot);Utils.PrintToChat(p,"BHOP: запись реплея недоступна; время продолжает измеряться");
        }
    }
    void BhopFinishReplay(int slot)
    {
        if(!bhopRecordings.Remove(slot,out var recording))return;
        var task=recording.Finish();
        _=Task.Run(async()=>{
            var manifest=await task;
            if(manifest==null)bhopMain.Enqueue(()=> {
                Utils.LogError($"BHOP replay run={recording.RunId} missing: {recording.Error}");
                if(bhopFinishPlayers.TryGetValue(recording.RunId,out var owner)&&owner.Generation==bhopGeneration&&connectedPlayers.TryGetValue(owner.Slot,out var p)&&p.IsValid&&p.SteamID==owner.Steam&&playerTimers.TryGetValue(owner.Slot,out var t)&&ReferenceEquals(t,owner.Timer))
                    Utils.PrintToChat(p,"BHOP: реплей недоступен; измеренное время сохраняется отдельно");
            });
            // Background reconciliation publishes only after the immutable journal row exists.
        });
    }
    void BhopRelease(Guid id) {
        int value=bhopReplayReferences.AddOrUpdate(id,0,(_,n)=>Math.Max(0,n-1));
        if(value==0)((ICollection<KeyValuePair<Guid,int>>)bhopReplayReferences).Remove(new(id,0));
    }
    void BhopReleaseRemoved(IEnumerable<Guid> before) {
        var after=bhopReplayQueue.References.ToList();
        foreach(var g in before.GroupBy(x=>x))for(int i=after.Count(x=>x==g.Key);i<g.Count();i++)BhopRelease(g.Key);
    }
    void BhopCancelPlayback()
    {
        bhopPlaybackStop?.Cancel();bhopPlaybackStop?.Dispose();bhopPlaybackStop=null;
        bhopPlayback=null;bhopPlaybackBlock=null;bhopPlaybackIndex=0;
        if(bhopReplayQueue.Playing is {} p)BhopRelease(p.Entry.ReplayId);
        bhopReplayQueue.Stop();
        if(playerTimers.TryGetValue(replayBotSlot,out var t))t.IsReplaying=false;
    }
    void BhopClearReplays()
    {
        foreach(var r in bhopRecordings.Values)r.Abort();bhopRecordings.Clear();bhopReplayIds.Clear();bhopRecordingUnavailable.Clear();
        BhopCancelPlayback();foreach(var id in bhopReplayQueue.References)BhopRelease(id);
        bhopReplayQueue.Clear();bhopReplayRequests.Clear();bhopReplayNext.Clear();bhopBotSpawning=false;bhopDefaultReading=false;
        bhopTeleports.Clear();
        Utils.PrintToChatAll("BHOP: карта изменилась; очередь реплеев очищена");
    }
    void BhopStopRequest(CCSPlayerController? p)
    {
        if(p==null)return;string owner=p.SteamID.ToString();bhopReplayRequests.Remove(owner);bhopReplayNext.Remove(owner);
        var before=bhopReplayQueue.References.ToList();bhopReplayQueue.Cancel(owner);
        BhopReleaseRemoved(before);
        if(bhopReplayQueue.Playing is {} playing&&(playing.Owner==owner||CounterStrikeSharp.API.Modules.Admin.AdminManager.PlayerHasPermissions(p,"@css/root")))BhopCancelPlayback();
        Utils.PrintToChat(p,"BHOP: ваша заявка отменена");
    }
    void BhopReplayCommand(CCSPlayerController? p,CommandInfo c,string fallback)
    {
        if(p==null||!playerTimers.TryGetValue(p.Slot,out var t))return;
        var selection=c.GetArg(1);
        if(string.IsNullOrEmpty(selection)&&fallback=="all") {
            var menu=new CounterStrikeSharp.API.Modules.Menu.ChatMenu("BHOP — реплеи");
            foreach(var (key,title) in new[]{("all","Лидер за всё время"),("weekly","Лидер за 7 дней"),("pb","Мой PB"),("recent","Мои финиши за 7 дней")}) {
                string selected=key;
                menu.AddMenuOption(title,(q,_)=>{
                    if(playerTimers.TryGetValue(q.Slot,out var current))BhopRequestReplay(q.SteamID.ToString(),q.Slot,current,selected,1);
                    if(selected=="recent")Utils.PrintToChat(q,"!replay recent 1..10 — последние финиши, от новых к старым");
                });
            }
            CounterStrikeSharp.API.Modules.Menu.MenuManager.OpenChatMenu(p,menu);return;
        }
        if(string.IsNullOrEmpty(selection))selection=fallback;
        if(selection is not ("all" or "weekly" or "pb" or "recent")) {
            Utils.PrintToChat(p,"!replay all|weekly|pb|recent [1..10]");return;
        }
        int index=1;if(c.ArgCount>2&&(!int.TryParse(c.GetArg(2),out index)||index<1||index>10))return;
        BhopRequestReplay(p.SteamID.ToString(),p.Slot,t,selection,index);
    }
    void BhopRequestReplay(string owner,int slot,PlayerTimerInfo? timer,string selection,int index)
    {
        if(bhopStore==null||bhopReplayFiles==null||bhopAdmission==null||!BhopReplayContext) {
            if(owner!="default"&&connectedPlayers.TryGetValue(slot,out var unavailable)&&unavailable.IsValid&&unavailable.SteamID.ToString()==owner)
                Utils.PrintToChat(unavailable,"BHOP: реплеи недоступны — хранилище или загруженная версия карты не подтверждены");
            return;
        }
        if(bhopReplayRequests.ContainsKey(owner)){bhopReplayNext[owner]=(selection,index);return;}
        int gen=bhopGeneration;long course=bhopAdmission.CourseRevisionId;int style=timer?.currentStyle??0;
        var request=Guid.NewGuid();bhopReplayRequests[owner]=request;
        var files=bhopReplayFiles;
        _=Task.Run(async()=>{
            ReplayManifest? selected=null;string state="missing";
            await bhopReplayGate.WaitAsync();
            try {
                var entries=await bhopStore.SelectReplays(course,style,selection,owner,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                selected=entries.ElementAtOrDefault(index-1);
                if(selected!=null){state=files.Validate(selected);if(state=="ready")bhopReplayReferences.AddOrUpdate(selected.ReplayId,1,(_,n)=>n+1);else if(state is "missing" or "incompatible")await bhopStore.PublishReplay(selected,state);}
            }catch{state="unavailable";}finally{bhopReplayGate.Release();}
            bhopMain.Enqueue(()=>{
                if(owner=="default")bhopDefaultReading=false;
                bool valid=gen==bhopGeneration&&BhopReplayContext&&bhopAdmission?.CourseRevisionId==course&&bhopReplayRequests.GetValueOrDefault(owner)==request&&
                    (owner=="default"||(connectedPlayers.TryGetValue(slot,out var p)&&p.IsValid&&p.SteamID.ToString()==owner&&playerTimers.TryGetValue(slot,out var t)&&ReferenceEquals(t,timer)&&t.currentStyle==style));
                if(!valid){
                    if(state=="ready"&&selected!=null)BhopRelease(selected.ReplayId);
                    if(bhopReplayRequests.GetValueOrDefault(owner)==request){bhopReplayRequests.Remove(owner);bhopReplayNext.Remove(owner);}
                    return;
                }
                bhopReplayRequests.Remove(owner);
                if(bhopReplayNext.Remove(owner,out var latest)) {
                    if(state=="ready"&&selected!=null)BhopRelease(selected.ReplayId);
                    BhopRequestReplay(owner,slot,timer,latest.Selection,latest.Index);return;
                }
                if(state!="ready"||selected==null){if(owner!="default"&&connectedPlayers.TryGetValue(slot,out var unavailablePlayer))Utils.PrintToChat(unavailablePlayer,$"BHOP: реплей — {PlayerText.Replay(state)}");return;}
                var before=bhopReplayQueue.References.ToList();
                try{bhopReplayQueue.Request(owner,selected);}catch{BhopRelease(selected.ReplayId);return;}
                // One pending request per owner; preserve playing lease even for same replay ID.
                BhopReleaseRemoved(before.Append(selected.ReplayId));
                if(owner!="default"&&bhopReplayQueue.Playing is {Owner:"default"})BhopCancelPlayback();
                if(owner!="default"&&connectedPlayers.TryGetValue(slot,out var q))Utils.PrintToChat(q,"BHOP: заявка на реплей добавлена в очередь");
            });
        });
    }
    void BhopBotPump()
    {
        if(bhopStore==null||bhopReplayFiles==null||bhopAdmission==null||!BhopReplayContext){BhopCancelPlayback();return;}
        if(bhopReplayQueue.Playing is {} playing&&playing.Entry.Course!=bhopAdmission.CourseRevisionId)BhopCancelPlayback();
        if(bhopReplayQueue.Playing==null&&!bhopReplayQueue.References.Any()) {
            if(!bhopDefaultReading){bhopDefaultReading=true;BhopRequestReplay("default",-1,null,"all",1);}
            return;
        }
        var bots=Utilities.GetPlayers().Where(x=>x.IsBot&&!x.IsHLTV).ToList();
        var bot=bots.FirstOrDefault();
        foreach(var extra in bots.Skip(1))Server.ExecuteCommand($"kickid {extra.UserId}");
        if(bot==null) {
            if(!bhopBotSpawning){bhopBotSpawning=true;Server.ExecuteCommand("bot_quota_mode normal; bot_quota 1; bot_add_ct");
                AddTimer(5f,()=>bhopBotSpawning=false,CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);}
            return;
        }
        replayBotSlot=bot.Slot;bhopBotSpawning=false;
        if(!playerTimers.ContainsKey(bot.Slot))OnPlayerConnect(bot,true);
        if(bhopReplayQueue.Playing!=null)return;
        var next=bhopReplayQueue.Next();if(next==null)return;
        if(next.Value.Entry.Course!=bhopAdmission.CourseRevisionId){BhopRelease(next.Value.Entry.ReplayId);bhopReplayQueue.Stop();return;}
        bot.RemoveWeapons();if(bot.PlayerPawn.Value?.Bot is {} ai){ai.IsStopping=true;ai.IsSleeping=true;ai.AllowActive=true;}
        ChangePlayerName(bot,replayBotName);
        var t=playerTimers[bot.Slot];t.IsTimerBlocked=true;t.IsReplaying=true;t.IsRecordingReplay=false;t.currentStyle=next.Value.Entry.Style;t.ReplayHUDString=$"BHOP run {next.Value.Entry.RunId}";
        playerReplays[bot.Slot]=new PlayerReplays();
        bhopPlayback=Channel.CreateBounded<ReplaySample[]>(new BoundedChannelOptions(ReplayFiles.BufferedBlocks){SingleReader=true,SingleWriter=true});
        bhopPlaybackStop=CancellationTokenSource.CreateLinkedTokenSource(bhopStop.Token);
        var files=bhopReplayFiles!;var channel=bhopPlayback;var token=bhopPlaybackStop.Token;var entry=next.Value.Entry;
        _=Task.Run(()=>files.Feed(entry,channel.Writer,token));
    }
    void BhopReplayTick()
    {
        if(bhopPlayback==null)return;
        if(!BhopReplayContext){BhopCancelPlayback();return;}
        var bot=Utilities.GetPlayers().FirstOrDefault(p=>p.IsBot&&p.Slot==replayBotSlot);
        if(bot==null||!bot.PawnIsAlive){BhopCancelPlayback();return;}
        if(bhopPlaybackBlock==null||bhopPlaybackIndex>=bhopPlaybackBlock.Length) {
            if(!bhopPlayback.Reader.TryRead(out bhopPlaybackBlock)) {
                if(bhopPlayback.Reader.Completion.IsCompleted) {
                    if(bhopPlayback.Reader.Completion.IsFaulted&&bhopReplayQueue.Playing is {} failed) {
                        Utils.LogError($"BHOP playback unavailable run={failed.Entry.RunId} replay={failed.Entry.ReplayId}");
                        var owner=Utilities.GetPlayers().FirstOrDefault(p=>p.IsValid&&p.SteamID.ToString()==failed.Owner);
                        if(owner!=null)Utils.PrintToChat(owner,"BHOP: реплей недоступен; воспроизведение остановлено");
                    }
                    BhopCancelPlayback();
                }
                return;
            }
            bhopPlaybackIndex=0;
        }
        var f=bhopPlaybackBlock[bhopPlaybackIndex++];
        // Reuse the stock native playback, feeding a single value-only frame per tick.
        var r=playerReplays[bot.Slot];r.replayFrames.Clear();r.replayFrames.Add(new PlayerReplays.ReplayFrames {
            Position=new ReplayVector(f.X,f.Y,f.Z),Rotation=new ReplayQAngle(f.Pitch,f.Yaw,f.Roll),Speed=new ReplayVector(f.VX,f.VY,f.VZ),
            Buttons=(PlayerButtons)f.Buttons,Flags=(uint)f.Flags,MoveType=(MoveType_t)f.MoveType});
        ReplayPlayback(bot,0);r.CurrentPlaybackFrame++;
    }
    async Task BhopCleanup(bool apply)
    {
        if(bhopStore==null||bhopReplayFiles==null)return;
        await bhopReplayGate.WaitAsync();
        try {
            var now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach(var (run,replay) in await bhopStore.CleanupCandidates(now)) {
                if(bhopReplayReferences.GetValueOrDefault(replay)>0)continue;
                // Catalog publication can precede the local ACK, including recovery after a crash.
                if(bhopOutbox!=null&&await bhopOutbox.ProtectsReplay(replay))continue;
                if(apply)await bhopStore.DeleteReplayIfUnreferenced(run,replay,now,()=>bhopReplayFiles.Delete(replay));
                else bhopMain.Enqueue(()=>Utils.LogError($"BHOP cleanup dry-run run={run} replay={replay}"));
            }
            if(bhopOutbox!=null&&bhopOutbox.PendingLocal==0&&Volatile.Read(ref bhopVerifying)==0) {
                bhopOrphanScan??=bhopReplayFiles.OldManagedIds(now).GetEnumerator();
                for(int i=0;i<256;i++) {
                    if(!bhopOrphanScan.MoveNext()){bhopOrphanScan.Dispose();bhopOrphanScan=null;break;}
                    var replay=bhopOrphanScan.Current;
                    if(bhopReplayReferences.GetValueOrDefault(replay)>0||await bhopOutbox.ProtectsReplay(replay)||await bhopStore.ProtectsReplay(replay))continue;
                    if(apply)bhopReplayFiles.DeleteOrphan(replay);
                    else bhopMain.Enqueue(()=>Utils.LogError($"BHOP cleanup dry-run orphan replay={replay}"));
                }
            }
        }finally{bhopReplayGate.Release();}
    }
}
