using CounterStrikeSharp.API.Core;
using SharpTimerAPI.Bhop;

namespace SharpTimer;

public partial class SharpTimer
{
    void BhopHudFinished(CCSPlayerController p,BhopRunCompletedV1 run)
    {
        if(!bhopViews.TryGetValue(p.Slot,out var x)||!BhopHudValid(x.State.Viewer))return;
        var s=x.State;var viewer=s.Viewer;
        s.Finished(run.RunId,HudNow,BhopRunCompletedV1.Format(run.DurationNs),"PB уточняется");
        _=Task.Run(async()=>{
            LeaderboardPage? previous=null;
            try {previous=await ReadBhop(new(run.CourseRevisionId,run.Style,"all",run.FinishedAtUtcMs-1,0,1,run.SteamId64));}catch{}
            bhopMain.Enqueue(()=>{
                if(!BhopHudValid(viewer)||s.Finish!=run.RunId||HudNow>=s.FinishUntil)return;
                s.FinishDelta=previous==null||previous.Stale?"PB недоступен":previous.Self==null?"первый финиш":run.DurationNs<previous.Self.DurationNs?
                    "−"+BhopRunCompletedV1.Format(previous.Self.DurationNs-run.DurationNs):"без улучшения";
            });
        });
    }
    void BhopHudCommitted(CCSPlayerController p,BhopRunCompletedV1 run)
    {
        if(!bhopViews.TryGetValue(p.Slot,out var x)||x.State.Finish!=run.RunId)return;
        var s=x.State;var viewer=s.Viewer;
        s.UpdateFinish(run.RunId,"committed");
        _=Task.Run(async()=>{
            LeaderboardPage? all=null,week=null;
            long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            try {
                all=await ReadBhop(new(run.CourseRevisionId,run.Style,"all",now,0,1,run.SteamId64));
                week=await ReadBhop(new(run.CourseRevisionId,run.Style,"7d",now,0,1,run.SteamId64));
            }catch{}
            bhopMain.Enqueue(()=>{
                if(!BhopHudValid(viewer)||s.Finish!=run.RunId||HudNow>=s.FinishUntil)return;
                s.FinishPlaces=$"Общее #{all?.Self?.Place.ToString()??"—"} · 7 дней #{week?.Self?.Place.ToString()??"—"}";
                // Commit is independent of display availability; never extend the six-second lease.
            });
        });
    }
}
