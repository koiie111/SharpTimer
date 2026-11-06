using CounterStrikeSharp.API.Core;
using SharpTimer.Bhop;
using System.Collections.Concurrent;

namespace SharpTimer;

public partial class SharpTimer
{
    readonly ConcurrentDictionary<string,BhopPreferences> bhopDirtyPreferences=new();
    void BhopSavePreferences(CCSPlayerController p)
    {
        if(p.IsBot||!playerTimers.TryGetValue(p.Slot,out var t))return;
        t.BhopUiRevision++;
        if(bhopDirtyPreferences.Count>=256&&!bhopDirtyPreferences.ContainsKey(p.SteamID.ToString())) {
            Utils.PrintToChat(p,"BHOP: настройки не сохранены (очередь заполнена)");return;
        }
        bhopDirtyPreferences[p.SteamID.ToString()]=new(t.currentStyle,t.HideTimerHud,t.HideKeys,t.HidePlayers,Size:t.BhopHudSize,Speed:t.BhopHudSpeed,Records:t.BhopHudRecords);
    }
    void BhopLoadPreferences(CCSPlayerController p)
    {
        if(p.IsBot||bhopStore==null||!playerTimers.TryGetValue(p.Slot,out var timer))return;
        int slot=p.Slot,gen=bhopGeneration,revision=timer.BhopUiRevision;ulong steam=p.SteamID;
        _=Task.Run(async()=> {
            BhopPreferences? value=null;string? error=null;
            try{value=bhopDirtyPreferences.TryGetValue(steam.ToString(),out var pending)?pending:await bhopStore.LoadPreferences(steam.ToString());}catch{error="настройки недоступны или стиль/версия отклонены";}
            bhopMain.Enqueue(()=>{
                if(gen!=bhopGeneration||!connectedPlayers.TryGetValue(slot,out var current)||!current.IsValid||current.SteamID!=steam||!playerTimers.TryGetValue(slot,out var t)||!ReferenceEquals(t,timer)||t.BhopUiRevision!=revision)return;
                if(error!=null){Utils.PrintToChat(current,$"BHOP: {error}");return;}
                if(value==null)return;
                t.BhopHudSize=value.Size;t.BhopHudSpeed=value.Speed;t.BhopHudRecords=value.Records;
                t.HideTimerHud=value.HideTimerHud;t.HideKeys=value.HideKeys;t.HidePlayers=value.HidePlayers;
                if(t.currentStyle!=value.Style) {
                    t.currentStyle=value.Style;
                    if(BhopPlayable(current))setStyle(current,value.Style);
                }
            });
        });
    }
    async Task BhopFlushPreferences()
    {
        if(bhopStore==null)return;
        foreach(var item in bhopDirtyPreferences.Take(32)) {
            await bhopStore.SavePreferences(item.Key,item.Value);
            ((ICollection<KeyValuePair<string,BhopPreferences>>)bhopDirtyPreferences).Remove(item);
        }
    }
}
