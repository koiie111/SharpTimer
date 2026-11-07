using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;
using CounterStrikeSharp.API.Modules.Timers;
using SharpTimer.Bhop;
using SharpTimer.Bhop.Panorama;
using SharpTimerAPI.Bhop;

namespace SharpTimer;

public partial class SharpTimer
{
    readonly NativeSurface bhopSurface=new();
    readonly Dispatcher bhopDispatch=new();
    readonly Dictionary<int,(Presentation State,PlayerTimerInfo Timer)> bhopViews=new();
    readonly Dictionary<int,PlayerTimerInfo> bhopHudSubjects=new();
    long bhopConnection;
    readonly HashSet<Viewer> bhopHudReads=new();
    double bhopWarmAt;
    bool bhopHudStopping,bhopHudRecover;
    Func<double>? bhopHudClock=null;
    double HudNow=>bhopHudClock?.Invoke()??Environment.TickCount64/1000.0;
    // Explicit opt-in until retail delivery/click acceptance. Does not open ranked.
    bool BhopProbe=>Environment.GetEnvironmentVariable("BHOP_PANORAMA_PROBE")=="true";
    bool BhopPanorama=>Environment.GetEnvironmentVariable("BHOP_PANORAMA_ENABLED")=="true";
    static string BhopHudKeys(ulong buttons)
    {
        string Key(PlayerButtons flag,string label)=>(buttons&(ulong)flag)!=0?"["+label+"]":label;
        return $"{Key(PlayerButtons.Forward,"W")} {Key(PlayerButtons.Moveleft,"A")} {Key(PlayerButtons.Back,"S")} {Key(PlayerButtons.Moveright,"D")} · {Key(PlayerButtons.Jump,"Пробел")} · {Key(PlayerButtons.Duck,"Ctrl")}";
    }
    void InitializeBhopPanorama()
    {
        AddCommand("css_bhopmenu","BHOP menu action ID (command alternative)",(p,c)=>{
            if(p!=null)BhopHudAction(p,c.GetArg(1));
        });
        RegisterListener<Listeners.OnTick>(BhopHudTick);
        RegisterListener<Listeners.OnCustomHudClicked>(BhopHudClick);
        RegisterEventHandler<EventPlayerDeath>((e,_)=>{BhopHudCloseSlot(e.Userid?.Slot??-1);return HookResult.Continue;});
        RegisterEventHandler<EventPlayerTeam>((e,_)=>{BhopHudCloseSlot(e.Userid?.Slot??-1);return HookResult.Continue;});
        RegisterEventHandler<EventRoundStart>((_,_)=>{BhopHudReset();return HookResult.Continue;});
        AddCommand("css_bhopprefs","BHOP HUD: size small|normal|large; speed|records",(p,c)=>{
            if(p==null||!playerTimers.TryGetValue(p.Slot,out var t))return;
            switch(c.GetArg(1)) {
                case "size":if(c.GetArg(2) is not ("small" or "normal" or "large"))return;t.BhopHudSize=c.GetArg(2);break;
                case "speed":t.BhopHudSpeed=!t.BhopHudSpeed;break;
                case "records":t.BhopHudRecords=!t.BhopHudRecords;break;
                default:Utils.PrintToChat(p,"!bhopprefs size small|normal|large; !bhopprefs speed|records; !hud / !keys / !hide");return;
            }
            BhopSavePreferences(p);
        });
    }
    bool BhopHudValid(Viewer v)=>bhopSurface.Ready&&!bhopHudStopping&&v.Generation==bhopGeneration&&bhopViews.TryGetValue(v.Slot,out var x)&&x.State.Viewer==v&&
        connectedPlayers.TryGetValue(v.Slot,out var p)&&p.IsValid&&p.SteamID==v.Steam&&playerTimers.TryGetValue(v.Slot,out var t)&&ReferenceEquals(t,x.Timer);
    bool BhopOtherCapture(CCSPlayerController p)
    {
        try{return Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout").Any(l=>l.IsValid&&!bhopSurface.Owns("bhop_menu",l)&&p.Slot<l.PlayerLayoutStates.Count&&l.IsInputCaptureEnabled(p));}
        catch{return true;}
    }
    void HudPut(Presentation s,string layout,string target,string name,string kind,string value,bool cleanup=false)
        =>bhopDispatch.Put(s.Viewer,new(new(layout,target,name,kind),value,cleanup),HudNow);
    void HudVar(Presentation s,string layout,string name,string value)=>HudPut(s,layout,"Root",name,"var",Presentation.Text(value));
    void HudClass(Presentation s,string layout,string target,string name,bool value,bool cleanup=false)=>HudPut(s,layout,target,name,"class",value?"1":"0",cleanup);
    void BhopHudPump()=>bhopDispatch.Pump(HudNow,BhopHudValid,_=>40,bhopSurface.Send,_=>bhopHudRecover=true,Server.TickCount,3);
    void BhopHudClose(Presentation s)
    {
        s.Close();bhopDispatch.Cancel(s.Viewer,"bhop_menu");
        HudPut(s,"bhop_menu","Root","","capture","0",true);
        HudClass(s,"bhop_menu","Root","show",false,true);
    }
    void BhopHudCloseSlot(int slot){if(bhopViews.TryGetValue(slot,out var x)){BhopHudClose(x.State);BhopHudPump();}}
    void BhopHudRemove(int slot)
    {
        if(!bhopViews.TryGetValue(slot,out var x))return;
        BhopHudClose(x.State);HudClass(x.State,"bhop_hud","Root","show",false,true);HudClass(x.State,"bhop_toast","Root","show",false,true);
        BhopHudPump();bhopDispatch.Forget(x.State.Viewer);bhopViews.Remove(slot);bhopHudSubjects.Remove(slot);
    }
    void BhopHudReset()
    {
        foreach(var slot in bhopViews.Keys.ToArray())BhopHudRemove(slot);
        // Only owned entities; destroying also releases any capture that could not be ACKed.
        bhopSurface.Destroy();bhopWarmAt=0;
    }
    void BhopHudUnload(){BhopHudReset();bhopHudStopping=true;RemoveListener<Listeners.OnTick>(BhopHudTick);RemoveListener<Listeners.OnCustomHudClicked>(BhopHudClick);}
    Presentation? BhopHudSession(CCSPlayerController p)
    {
        if(!BhopPanorama||!p.IsValid||p.IsBot||!playerTimers.TryGetValue(p.Slot,out var t))return null;
        if(bhopViews.TryGetValue(p.Slot,out var x)&&BhopHudValid(x.State.Viewer))return x.State;
        BhopHudRemove(p.Slot);
        var s=new Presentation(new(p.Slot,p.SteamID,++bhopConnection,bhopGeneration));
        bhopViews[p.Slot]=(s,t);
        HudPut(s,"bhop_menu","Root","","capture","0",true);
        HudClass(s,"bhop_menu","Root","show",false,true);
        HudClass(s,"bhop_toast","Root","show",false,true);
        return s;
    }
    void BhopHudToggle(CCSPlayerController p)
    {
        var s=BhopHudSession(p);
        if(s==null||!bhopSurface.Ready){Utils.PrintToChat(p,"BHOP Panorama недоступна; !helpbhop — команды; !bhopchat — резервное меню");return;}
        if(s.Menu){BhopHudClose(s);return;}
        if(BhopOtherCapture(p)){Utils.PrintToChat(p,"BHOP: сначала закройте другое меню");return;}
        s.Invalidate();s.Menu=true;s.Tab="home";s.Offset=0;s.ClickAfter=HudNow+0.5;
        CounterStrikeSharp.API.Modules.Menu.MenuManager.CloseActiveMenu(p);
        BhopHudRenderMenu(s);
    }
    void BhopHudRead(Presentation s,CCSPlayerController p,PlayerTimerInfo t)
    {
        if(bhopHudReads.Count>=64||!bhopHudReads.Add(s.Viewer))return;
        int epoch=s.BeginRead();var v=s.Viewer;var ownerTimer=bhopViews[v.Slot].Timer;long course=s.Course;int style=s.Style,offset=s.Offset;
        long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();string? steam=p.IsBot?null:p.SteamID.ToString();
        s.NextRead=HudNow+5;
        if(s.Menu)BhopHudRenderMenu(s);
        // One in-flight bounded pair per viewer; no native access in task.
        _=Task.Run(async()=>{
            LeaderboardPage? all=null,week=null,leaders=null,weekLeader=null;SharpTimerAPI.Bhop.PlayerPoints? points=null;
            try {
                all=await ReadBhop(new(course,style,"all",now,offset,10,steam));
                week=await ReadBhop(new(course,style,"7d",now,offset,10,steam));
                leaders=offset==0?all:await ReadBhop(new(course,style,"all",now,0,1,steam));
                weekLeader=offset==0?week:await ReadBhop(new(course,style,"7d",now,0,1,steam));
                if(steam!=null)points=await ReadBhopPoints(steam,now);
            }catch{}
            bhopMain.Enqueue(()=>{
                bhopHudReads.Remove(v);
                if(!BhopHudValid(v)||s.Course!=course||s.Style!=style||!ReferenceEquals(bhopViews[v.Slot].Timer,ownerTimer))return;
                if(s.Apply(epoch,all,week,points==null?"Очки недоступны":$"Очки: {points.Points} · {(points.Pending?"пересчитываем":points.UpdatedAtUtcMs is long updated?"обновлено "+DateTimeOffset.FromUnixTimeMilliseconds(updated).ToString("dd.MM HH:mm 'UTC'"):"дата обновления недоступна")}")){
                    s.Leader=leaders?.Rows.FirstOrDefault()?.FormattedTime??"—";s.WeekLeader=weekLeader?.Rows.FirstOrDefault()?.FormattedTime??"—";
                    if(s.Menu)BhopHudRenderMenu(s);
                }
            });
        });
    }
    void BhopHudTick()
    {
        if(!BhopPanorama||bhopHudStopping)return;
        if(bhopHudRecover){bhopHudRecover=false;BhopHudReset();}
        double now=HudNow;
        if(!bhopSurface.Ready){
            if(now<bhopWarmAt)return;BhopHudReset();bhopWarmAt=now+5;
            if(!bhopSurface.Warm())return;bhopWarmAt=0;
        }
        foreach(var slot in bhopViews.Keys.Where(slot=>!BhopHudValid(bhopViews[slot].State.Viewer)).ToArray())BhopHudRemove(slot);
        foreach(var p in connectedPlayers.Values.ToArray()){
            var s=BhopHudSession(p);if(s==null)continue;
            if(s.Menu&&BhopOtherCapture(p))BhopHudClose(s);
            if(BhopProbe){if(s.Menu&&now>=s.Resend){s.Resend=now+5;bhopDispatch.Cancel(s.Viewer,"bhop_menu");BhopHudRenderMenu(s);}continue;}
            if(now<s.Redraw)continue;s.Redraw=now+0.1;
            var t=playerTimers[p.Slot];var subject=p;
            if(!p.PawnIsAlive&&!s.Menu){
                try{subject=specTargets.GetValueOrDefault(p.Pawn.Value!.ObserverServices!.ObserverTarget.Index);}
                catch{subject=null;}
            }
            if(subject is not {IsValid:true})subject=null;
            int target=subject?.Slot??-1;
            var shown=subject!=null&&playerTimers.TryGetValue(subject.Slot,out var other)?other:null;
            if(s.Target!=target||s.TargetSteam!=(subject?.SteamID??0)||!ReferenceEquals(bhopHudSubjects.GetValueOrDefault(p.Slot),shown)){
                s.Invalidate();s.Start();s.Target=target;s.TargetSteam=subject?.SteamID??0;
                if(shown==null)bhopHudSubjects.Remove(p.Slot);else bhopHudSubjects[p.Slot]=shown;
                bhopDispatch.Cancel(s.Viewer,"bhop_hud");if(s.Menu)BhopHudRenderMenu(s);
            }
            int style=shown?.currentStyle??t.currentStyle;long course=bhopAdmission?.CourseRevisionId??0;
            if(s.Style!=style||s.Course!=course){s.Invalidate();s.Start();s.Style=style;s.Course=course;s.Offset=0;if(s.Menu)BhopHudRenderMenu(s);}
            if(course==0&&s.Status!="Карта/версия не подтверждены · таблицы недоступны"){
                s.Status="Карта/версия не подтверждены · таблицы недоступны";
                if(s.Menu)BhopHudRenderMenu(s);
            }
            if(!s.Loading&&now>=s.NextRead&&course>0&&subject!=null)BhopHudRead(s,subject,shown!);
            HudClass(s,"bhop_hud","Root","show",!t.HideTimerHud);
            foreach(var size in new[]{"small","normal","large"})HudClass(s,"bhop_hud","Root","size-"+size,t.BhopHudSize==size);
            HudClass(s,"bhop_hud","Speed","hidden",!t.BhopHudSpeed);
            HudClass(s,"bhop_hud","Records","hidden",!t.BhopHudRecords);
            HudClass(s,"bhop_hud","Keys","hidden",t.HideKeys);
            HudClass(s,"bhop_hud","Root","training",shown?.BhopAttempt.Mode==AttemptMode.Practice);
            HudVar(s,"bhop_hud","context",$"{Server.MapName} · {PlayerText.Style(style)} · {(subject==p?"Вы":subject==null?"Свободное наблюдение":"Наблюдение: "+subject.PlayerName)}");
            long ticks=shown?.IsReplaying==true?playerReplays.GetValueOrDefault(target)?.CurrentPlaybackFrame??0:shown?.TimerTicks??0;
            HudVar(s,"bhop_hud","timer",subject==null?"—":BhopRunCompletedV1.Format((long)(ticks*Server.TickInterval*1000000000)));
            var pawn=subject?.PlayerPawn.Value;
            var velocity=pawn is {IsValid:true}?pawn.AbsVelocity:null;
            HudVar(s,"bhop_hud","speed",$"{(velocity==null?0:Math.Sqrt(velocity.X*velocity.X+velocity.Y*velocity.Y)):0} ед/с");
            string attempt=shown?.BhopAttempt.Mode switch {AttemptMode.Running=>"Попытка",AttemptMode.Finished=>"Финиш",AttemptMode.Stopped=>"Остановлено",_=>"На старте"};
            string storage=BhopStorageHealth switch {"ready"=>"","starting"=>" · подключение хранилища","queue_pressure"=>" · очередь заполнена","delivery_delayed"=>" · сохранение задержано",_=>" · хранилище недоступно"};
            HudVar(s,"bhop_hud","state",subject==null?"Наблюдение":shown?.BhopAttempt.Mode==AttemptMode.Practice?"Тренировка — без рекорда":shown?.IsReplaying==true?"Реплей":$"{attempt} · {(BhopStorage.RankedStartAllowed?"зачёт":"вне зачёта")}{storage}");
            HudVar(s,"bhop_hud","records",$"{(s.All==null||s.Week==null?"Нет данных · ":s.All.Stale||s.Week.Stale?"Архив · ":"")}PB: {s.All?.Self?.FormattedTime??"—"} · SR: {s.Leader} · 7д: {s.WeekLeader}");
            HudVar(s,"bhop_hud","keys",subject==null?"—":BhopHudKeys((ulong)subject.Buttons));
            HudClass(s,"bhop_toast","Root","show",s.Finish!=Guid.Empty&&now<s.FinishUntil);
            HudVar(s,"bhop_toast","finish",s.FinishTime+" · Δ PB "+s.FinishDelta);
            HudVar(s,"bhop_toast","places",s.FinishPlaces);
            HudVar(s,"bhop_toast","storage",s.FinishStorage switch {"committed"=>"Сохранено","queued"=>"В очереди сохранения","pending_local"=>"Сохраняем результат…","pending_content_check"=>"Проверяем прохождение…",_=>"Сохранение не подтверждено · подробности в чате"});
            // Text setters have no native ACK: periodically resend a complete snapshot.
            if(now>=s.Resend){s.Resend=now+5;bhopDispatch.Cancel(s.Viewer,"bhop_hud");if(s.Menu)BhopHudRenderMenu(s);bhopDispatch.Cancel(s.Viewer,"bhop_toast");}
        }
        BhopHudPump();
    }
    void BhopHudRenderMenu(Presentation s)
    {
        bhopDispatch.Cancel(s.Viewer,"bhop_menu",true);
        if(BhopProbe){
            HudVar(s,"bhop_menu","title","BHOP delivery probe · закрыть кнопкой / !bhop");
            HudClass(s,"bhop_menu","Root","show",true);HudPut(s,"bhop_menu","Root","","capture","1");return;
        }
        string tabTitle=s.Tab switch {"home"=>"Играть","style"=>"Стиль","records"=>"Рекорды","progress"=>"Мой прогресс","practice"=>"Тренировка","replay"=>"Реплеи","prefs"=>"Настройки",_=>"Помощь"};
        var prefs=bhopViews[s.Viewer.Slot].Timer;
        HudVar(s,"bhop_menu","title","BHOP · "+tabTitle+" · "+PlayerText.Style(s.Style));
        HudVar(s,"bhop_menu","status",s.Loading?"Загрузка…":s.Status);
        string detail=s.Tab switch {
            "help"=>"Команды: !r · !style auto|sw|hsw · !top · !weekly · !pb · !helpbhop. Закрыть: !bhop. SW/HSW: ограничены направления.",
            "practice"=>"Сохраните позицию и возвращайтесь к ней. Тренировка и полёт не дают рекордов; перезапуск начинает новую попытку.",
            "prefs"=>$"HUD: {(prefs.HideTimerHud?"скрыт":"виден")} · Скорость: {(prefs.BhopHudSpeed?"вкл":"выкл")} · Рекорды: {(prefs.BhopHudRecords?"вкл":"выкл")} · Клавиши: {(prefs.HideKeys?"выкл":"вкл")} · Скрыть игроков: {(prefs.HidePlayers?"вкл":"выкл")}",
            "replay"=>"Один бот на сервер. Выберите запись; повторный запрос заменит вашу заявку. Состояние заявки появится в чате.",
            "progress"=>$"Личный рекорд: {s.All?.Self?.FormattedTime??"—"} · Общее #{s.All?.Self?.Place.ToString()??"—"} · 7 дней #{s.Week?.Self?.Place.ToString()??"—"} · {s.Summary}",
            "records"=>"По одному лучшему результату игрока за выбранный период. Для просмотра записи откройте «Реплеи».",
            "style"=>"Выберите стиль для новой попытки. Auto — свободное движение; SW и HSW ограничивают направления.",
            _=>"Перезапуск возвращает на старт. Выберите стиль, откройте рекорды или потренируйте сложный участок."
        };
        HudVar(s,"bhop_menu","detail",detail);
        int badge=RankBadge.Index(s.All?.Self?.Place,s.All?.Total??0);
        HudClass(s,"bhop_menu","RankCard","hidden",s.All==null);
        HudVar(s,"bhop_menu","rank_title",$"{RankBadge.Titles[badge]} · звание карты{(s.All?.Stale==true?" (архив)":"")}");
        for(int i=0;i<RankBadge.Keys.Length;i++)HudClass(s,"bhop_menu","RankIcon","rank-"+RankBadge.Keys[i],i==badge);
        foreach(var tab in HudContract.Tabs){HudClass(s,"bhop_menu","section_"+tab,"hidden",s.Tab!=tab);HudClass(s,"bhop_menu","tab_"+tab,"chosen",s.Tab==tab);}
        foreach(var period in new[]{"all","7d"})HudClass(s,"bhop_menu",period,"chosen",s.Period==period);
        foreach(var (key,on) in new[]{("hidden",!prefs.HideTimerHud),("keys",!prefs.HideKeys),("players",prefs.HidePlayers),("speed",prefs.BhopHudSpeed),("records",prefs.BhopHudRecords),("small",prefs.BhopHudSize=="small"),("normal",prefs.BhopHudSize=="normal"),("large",prefs.BhopHudSize=="large")})
            HudClass(s,"bhop_menu","pref_"+key,"chosen",on);
        foreach(var (key,style) in new[]{("auto",0),("sw",2),("hsw",9)})HudClass(s,"bhop_menu","style_"+key,"chosen",s.Style==style);
        long total=(s.Period=="all"?s.All:s.Week)?.Total??0;
        HudClass(s,"bhop_menu","prev","muted",s.Loading||s.Offset==0);
        HudClass(s,"bhop_menu","next","muted",s.Loading||s.Offset+10>=total);
        HudVar(s,"bhop_menu","size_hint","Размер HUD");
        for(int i=0;i<10;i++){
            var row=s.Rows.ElementAtOrDefault(i);
            HudClass(s,"bhop_menu","Row_"+i,"hidden",row==null);
            HudVar(s,"bhop_menu","row_"+i,row==null?"—":$"#{row.Place} {row.FormattedTime} · {Presentation.Text(row.PlayerName,48)} · {(row.ReplayState=="ready"?"реплей":"без записи")}");
        }
        HudVar(s,"bhop_menu","page",s.Loading?"Загрузка результатов…":s.Rows.Count==0?"Нет строк для отображения":$"{(s.Period=="all"?"За всё время":"За 7 дней")} · {s.Offset+1}–{s.Offset+s.Rows.Count} из {total}");
        HudClass(s,"bhop_menu","Root","show",true);
        HudPut(s,"bhop_menu","Root","","capture","1");s.ClickAfter=HudNow+0.3;
    }
    void BhopHudClick(CCSPlayerController p,CCSCustomHudLayout layout,string button)
    {
        if(!bhopViews.TryGetValue(p.Slot,out var x)||!BhopHudValid(x.State.Viewer)||!bhopSurface.Owns("bhop_menu",layout))return;
        BhopHudAction(p,button);
    }
    void BhopHudAction(CCSPlayerController p,string button)
    {
        if(!bhopViews.TryGetValue(p.Slot,out var x)||!BhopHudValid(x.State.Viewer))return;
        var s=x.State;var t=x.Timer;
        if(button=="close"){BhopHudClose(s);return;}
        if(!s.Menu||HudNow<s.ClickAfter||BhopOtherCapture(p)||!HudContract.Buttons.Contains(button)||t.currentStyle!=s.Style||s.Course!=(bhopAdmission?.CourseRevisionId??0))return;
        if(button.StartsWith("tab_")){s.Tab=button[4..];BhopHudRenderMenu(s);return;}
        if(button is "all" or "7d" or "prev" or "next" or "refresh"){
            if(s.Loading)return;
            if(button is "all" or "7d"){s.Period=button;s.Offset=0;}
            if(button=="prev")s.Offset=Math.Max(0,s.Offset-10);
            if(button=="next"&&s.Offset+10<((s.Period=="all"?s.All:s.Week)?.Total??0))s.Offset+=10;
            s.Invalidate();s.NextRead=0;BhopHudRenderMenu(s);return;
        }
        if(button.StartsWith("replay_")){
            if(button=="replay_stop")BhopStopRequest(p);
            else BhopRequestReplay(p.SteamID.ToString(),p.Slot,t,button[7..],1);
            s.Status="Запрос отправлен · итог в чате";BhopHudRenderMenu(s);return;
        }
        if(button.StartsWith("pref_")){
            switch(button){
                case "pref_hidden":t.HideTimerHud=!t.HideTimerHud;break;
                case "pref_keys":t.HideKeys=!t.HideKeys;break;
                case "pref_players":t.HidePlayers=!t.HidePlayers;break;
                case "pref_speed":t.BhopHudSpeed=!t.BhopHudSpeed;break;
                case "pref_records":t.BhopHudRecords=!t.BhopHudRecords;break;
                case "pref_small":t.BhopHudSize="small";break;
                case "pref_normal":t.BhopHudSize="normal";break;
                case "pref_large":t.BhopHudSize="large";break;
            }
            BhopSavePreferences(p);s.Status="Настройки поставлены в очередь сохранения";BhopHudRenderMenu(s);return;
        }
        if(!BhopPlayable(p))return;
        BhopHudClose(s);
        switch(button){
            case "restart":BhopRestart(p);break;
            case "style_auto":setStyle(p,0);break;
            case "style_sw":setStyle(p,2);break;
            case "style_hsw":setStyle(p,9);break;
            case "practice":BhopPractice(p,"practice");break;
            case "noclip":BhopNoclip(p);break;
            case "cp":if(cpEnabled&&!ReplayCheck(p))SetPlayerCP(p,null!,p.Slot);break;
            case "tp":if(cpEnabled&&!ReplayCheck(p))TpPlayerCP(p,null!,p.Slot);break;
        }
    }
}
