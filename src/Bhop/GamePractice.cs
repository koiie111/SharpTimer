using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using SharpTimer.Bhop;
using FixVectorLeak;

namespace SharpTimer;

public partial class SharpTimer
{
    volatile bool bhopGameplayReady;
    // InterpolationFrame observes native interpolation discontinuities, including those performed by other plugins.
    readonly Dictionary<int,(int Tick,int MapPermit)> bhopTeleports=new();
    void BhopPractice(CCSPlayerController p,string reason,int frame=-1)
    {
        if(!playerTimers.TryGetValue(p.Slot,out var t)||p.IsBot)return;
        bool lostRanked=t.BhopRules!=null;
        t.BhopAttempt.Practice(reason);t.BhopRules=null;
        if(bhopRecordings.Remove(p.Slot,out var recording))recording.Abort();
        if(lostRanked && reason!="restart") {
            var last=bhopTeleports.GetValueOrDefault(p.Slot);
            Utils.ConPrint($"BHOP run={t.BhopRunId} slot={p.Slot} practice={reason} tick={Server.TickCount} frame={last.Tick}->{frame} permit={last.MapPermit}");
            if(reason=="external_teleport" && p.IsValid)
                Utils.PrintToChat(p,"BHOP: перемещение вне маршрута — попытка без рекорда. !r — новый старт");
        }
    }
    // Fixed per-pawn multipliers, independent of role/style. Engine-owned velocity,
    // stamina, weapon maxspeed and surface friction are intentionally not constants.
    bool BhopCheckPawn(CCSPlayerController p)
    {
        string? reason=null;
        try {
            var pawn=p.PlayerPawn.Value;
            if(!p.IsValid||p.IsBot||pawn is not {IsValid:true})reason="pawn_physics_unknown";
            else if(pawn.MoveType==MoveType_t.MOVETYPE_NOCLIP||pawn.ActualMoveType==MoveType_t.MOVETYPE_NOCLIP)reason="pawn_noclip";
            else if((pawn.MoveType!=MoveType_t.MOVETYPE_WALK&&pawn.MoveType!=MoveType_t.MOVETYPE_LADDER)||
                    (pawn.ActualMoveType!=MoveType_t.MOVETYPE_WALK&&pawn.ActualMoveType!=MoveType_t.MOVETYPE_LADDER))reason="pawn_move_type";
            else if(pawn.GravityScale!=1f||pawn.ActualGravityScale!=1f||pawn.GravityDisabled||pawn.GravityActuallyDisabled)reason="pawn_gravity";
            else if(pawn.TimeScale!=1f)reason="pawn_time_scale";
            else if(pawn.VelocityModifier!=1f)reason="pawn_velocity_modifier";
            else if(pawn.Friction!=1f)reason="pawn_friction";
        }catch {reason="pawn_physics_unknown";}
        if(reason==null)return true;
        bool notify=playerTimers.TryGetValue(p.Slot,out var t)&&t.BhopAttempt.Reason!=reason;
        BhopPractice(p,reason);
        if(notify&&p.IsValid)
            Utils.PrintToChat(p,"BHOP: тренировка — без рекорда; !r — новый старт");
        return false;
    }
    bool BhopObservePlayer(CCSPlayerController p,bool mapTouch=false)
    {
        if(!BhopCheckPawn(p))return false;
        try {
            if(!playerTimers.ContainsKey(p.Slot))return false;
            if(p.PlayerPawn.Value is not {IsValid:true} pawn){BhopPractice(p,"pawn_physics_unknown");return false;}
            int frame=pawn.InterpolationFrame;
            int now=Server.TickCount;
            bool known=bhopTeleports.TryGetValue(p.Slot,out var old);
            int permit=mapTouch ? now : known ? old.MapPermit : -2;
            if(known && old.Tick!=frame) {
                // CS2 14201 can move the pawn BEFORE trigger_teleport.OnStartTouch.
                // The two-bit interpolation counter wraps 3 -> 0. Consume this
                // touch here or on the next sample, never on both.
                bool oneStep=frame==((old.Tick+1)&3);
                bool allowed=mapTouch || old.MapPermit==now || old.MapPermit==now-1;
                if(!oneStep || !allowed)BhopPractice(p,"external_teleport",frame);
                permit=-2;
            }
            bhopTeleports[p.Slot]=(frame,permit);
            // Collision isolation is role-independent, reapplied after spawn.
            if(pawn.Collision.CollisionGroup!=(byte)CollisionGroup.COLLISION_GROUP_DISSOLVING || pawn.Collision.CollisionAttribute.CollisionGroup!=(byte)CollisionGroup.COLLISION_GROUP_DISSOLVING)RemovePlayerCollision(p);
            return true;
        }catch {
            // An unreadable discontinuity witness cannot leave the old attempt admitted.
            BhopPractice(p,"pawn_physics_unknown");return false;
        }
    }
    void BhopMapTeleport(CCSPlayerController p)
    {
        BhopObservePlayer(p,mapTouch:true);
    }
    bool BhopPlayable(CCSPlayerController? p) {return p is {IsValid:true,PawnIsAlive:true} && playerTimers.ContainsKey(p.Slot) && (p.TeamCT()||p.TeamT());}
    void BhopRestart(CCSPlayerController p)
    {
        if(!BhopPlayable(p)||!playerTimers.TryGetValue(p.Slot,out var t))return;
        BhopPractice(p,"restart");t.IsNoclip=false;t.IsTimerBlocked=false;t.IsTimerRunning=false;t.IsBonusTimerRunning=false;
        t.TimerTicks=0;t.BonusTimerTicks=0;t.StageTicks=0;t.CurrentMapStage=0;t.CurrentMapCheckpoint=0;t.StartZoneJumps=0;
        t.SetRespawnPos=null;t.SetRespawnAng=null;playerCheckpoints.Remove(p.Slot);
        // Cancel first, then normalize only the fixed pawn contract. Failure stays practice.
        try {
            var pawn=p.PlayerPawn.Value!;
            SetMoveType(p,MoveType_t.MOVETYPE_WALK);
            pawn.GravityScale=1f;pawn.ActualGravityScale=1f;
            pawn.GravityDisabled=false;pawn.GravityActuallyDisabled=false;
            pawn.TimeScale=1f;pawn.VelocityModifier=1f;pawn.Friction=1f;
            pawn.Teleport(null,null,new Vector(0,0,0));
            if(currentRespawnPos==null){Utils.PrintToChat(p,"BHOP: старт ещё не определён; зачёт закрыт");return;}
            TeleportPlayerWithViewAngles(p,currentRespawnPos,currentRespawnAng??p.PlayerPawn.Value!.EyeAngles.ToQAngle_t(),new FixVectorLeak.Vector_t(0,0,0));
            bhopTeleports[p.Slot]=(p.PlayerPawn.Value!.InterpolationFrame,-2);
        }catch {BhopPractice(p,"pawn_physics_unknown");return;}
        if(!BhopCheckPawn(p))return;
        t.BhopAttempt.Restart();Utils.PrintToChat(p,"BHOP: новый старт; выйдите из стартовой зоны");
    }
    void BhopNoclip(CCSPlayerController? p)
    {
        if(!BhopPlayable(p))return;
        var t=playerTimers[p!.Slot];BhopPractice(p,"noclip");
        t.IsNoclip=!t.IsNoclip;SetMoveType(p,t.IsNoclip?MoveType_t.MOVETYPE_NOCLIP:MoveType_t.MOVETYPE_WALK);
        Utils.PrintToChat(p,"BHOP: тренировка без рекордов; !r — новый старт");
    }
    bool BhopCheckpointGate(CCSPlayerController p,bool save)
    {
        if(!IsAllowedPlayer(p)||!playerTimers.ContainsKey(p.Slot))return false;
        BhopPractice(p,save?"checkpoint_save":"checkpoint_load");
        if(save&&playerCheckpoints.TryGetValue(p.Slot,out var list)&&list.Count>=10) {
            Utils.PrintToChat(p,"BHOP: максимум 10 сохранений; !r очищает их");return false;
        }
        return true;
    }
    bool BhopCheckpointValid(CCSPlayerController p,PlayerCheckpoint cp)
    {
        bool valid=cp.Owner==p.SteamID&&cp.MapGeneration==bhopGeneration&&cp.Style==playerTimers[p.Slot].currentStyle&&cp.Course==(bhopAdmission?.CourseRevisionId??0);
        if(!valid)Utils.PrintToChat(p,"BHOP: сохранение другого владельца, карты, версии или стиля");return valid;
    }
    void InitializeBhopGameplay()
    {
        AddCommand("css_bhopstatus","BHOP ranked/practice status; console only",(p,c)=>{
            if(p!=null)return;
            c.ReplyToCommand($"BHOP default=ranked rules={bhopRulesReason} storage={BhopStorage.State} ranked={BhopStorage.RankedStartAllowed}");
            if (bhopLoadedRules is { } loaded)
                c.ReplyToCommand($"BHOP map={loaded.MapName} workshop={loaded.WorkshopId} content={loaded.ContentHash} zones={loaded.ZonesHash} physics={loaded.PhysicsHash} tick_ns={loaded.TickIntervalNs}");
            foreach(var entry in playerTimers) {
                var attempt=entry.Value.BhopAttempt;
                c.ReplyToCommand($"BHOP slot={entry.Key} mode={attempt.Mode} practiceSelected={attempt.PracticeSelected} armed={attempt.Armed} reason={attempt.Reason}");
            }
        });
        AddCommand("css_practice","BHOP тренировка",(p,c)=>{if(IsAllowedPlayer(p)){BhopPractice(p!,"practice");Utils.PrintToChat(p!,"BHOP: тренировка; !cp / !tp / !noclip, !r — новый старт");}});
        AddCommand("css_helpbhop","BHOP помощь",(p,c)=>{
            if(p==null)return;
            Utils.PrintToChat(p,"BHOP: !r / !restart — старт; !style auto|sw|hsw; SW: W/S; HSW: W/S вместе с A/D");
            Utils.PrintToChat(p,"BHOP: по умолчанию — на рекорд; !practice — тренировка, !r — вернуться к рекордам");
            Utils.PrintToChat(p,"!top / !weekly / !rank / !pb; !practice / !cp / !tp / !noclip (без рекордов, до !r)");
            Utils.PrintToChat(p,"!replay all|weekly|pb|recent [1..10]; !stopreplay; !hud / !hide; !bhop — меню");
        });
        AddCommand("css_bhop","BHOP Panorama",(p,c)=>{if(p!=null)BhopHudToggle(p);});
        AddCommand("css_bhopchat","BHOP резервное меню",(p,c)=>{
            if(p==null)return;
            var menu=new CounterStrikeSharp.API.Modules.Menu.ChatMenu("BHOP");
            menu.AddMenuOption("Играть / Перезапуск",(q,_)=>BhopRestart(q));
            foreach(int style in new[]{0,2,9}) {int selected=style;menu.AddMenuOption(GetNamedStyle(style),(q,_)=>setStyle(q,selected));}
            menu.AddMenuOption("Рекорды / 7 дней",(q,_)=>BhopShowRecords(q,"7d"));
            menu.AddMenuOption("Мой прогресс / PB / Очки",(q,_)=>BhopShowRecords(q,"all"));
            menu.AddMenuOption("Тренировка",(q,_)=>BhopPractice(q,"practice"));
            menu.AddMenuOption("Реплеи: !replay all|weekly|pb|recent",(q,_)=>Utils.PrintToChat(q,"!replay all|weekly|pb|recent [1..10]; !stopreplay"));
            menu.AddMenuOption("Настройки / Помощь",(q,_)=>Utils.PrintToChat(q,"!hud / !hide / !helpbhop; !pb — прогресс"));
            CounterStrikeSharp.API.Modules.Menu.MenuManager.OpenChatMenu(p,menu);
        });
        AddCommand("css_pb","BHOP личный рекорд",(p,c)=>BhopShowRecords(p,"all"));
        AddCommand("css_replaycleanup","BHOP cleanup dry-run; console only",(p,c)=>{
            if(p!=null)return;bool apply=c.GetArg(1)=="apply";_=Task.Run(()=>BhopCleanup(apply));
        });
        AddTimer(1f,BhopBotPump,CounterStrikeSharp.API.Modules.Timers.TimerFlags.REPEAT);
        _=Task.Run(BhopBackground);
    }
    async Task BhopBackground()
    {
        long lastCleanup=0;
        while(!bhopStop.IsCancellationRequested) {
            try {
                if(bhopStore!=null) {
                    for(int i=0;i<8;i++){var snapshot=await bhopStore.SnapshotPoints();if(snapshot==null)break;await bhopStore.ApplyPoints(snapshot,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());}
                    await bhopStore.PointsHeartbeat();
                    await BhopFlushPreferences();
                    var files=bhopReplayFiles;
                    if(files!=null) {
                        files.CheckSpace();
                        foreach(var item in await bhopStore.PendingReplays()) {
                            var manifest=files.ReadManifest(item.Replay);
                            if(manifest!=null&&manifest.RunId==item.Run&&manifest.ReplayId==item.Replay)
                                await bhopStore.PublishReplay(manifest,files.Validate(manifest));
                            else if(item.Finished<DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-300000)
                                await bhopStore.MarkReplayMissing(item.Run,item.Replay);
                        }
                    }
                    long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if(now-lastCleanup>=60000){await BhopCleanup(true);lastCleanup=now;}
                    bhopGameplayReady=true;
                }
            }catch(OperationCanceledException){break;}catch {bhopGameplayReady=false;bhopMain.Enqueue(()=>Utils.LogError("BHOP points/replay worker unavailable; points pending, ranked closed"));}
            try{await Task.Delay(5000,bhopStop.Token);}catch(OperationCanceledException){break;}
        }
    }
}
