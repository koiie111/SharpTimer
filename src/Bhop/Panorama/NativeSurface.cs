// Adapted from koiie111/4illDrops 255a21761606de58dd9b8cf0270ea545864a6ec7 (owner project).
using CounterStrikeSharp.API.Modules.Utils; using CounterStrikeSharp.API; using CounterStrikeSharp.API.Core; using CounterStrikeSharp.API.Modules.Extensions; using CounterStrikeSharp.API.Modules.Memory;
namespace SharpTimer.Bhop.Panorama;
/// Direct CSS public setters avoid PanelHandle.Open/Restored's unbounded internal RenderRows/redraws.
/// This adapter never writes outside Dispatcher.Send. Creation happens only in readiness warm-up.
public sealed class NativeSurface
{
    public const string Revision="4ill.b4";
    readonly Dictionary<string,CCSCustomHudLayout> layouts=new();
    public bool Ready => layouts.Count==3 && layouts.Values.All(l=>l.IsValid);
    public bool Warm()
    {
        foreach(var name in new[]{"bhop_toast","bhop_hud","bhop_menu"})
        {
            if(layouts.TryGetValue(name,out var old) && old.IsValid) continue;
            string resource=name=="bhop_menu"&&Environment.GetEnvironmentVariable("BHOP_PANORAMA_PROBE")=="true"?"bhop_probe":name;
            string path=$"panorama/layout/custom_game/{resource}.vxml_c";
            var found=Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout").Where(e=>e.IsValid && e.StrLayout==path).ToArray();
            if(found.Length>0) return false; // Never adopt, scrub or delete another writer's entity.
            var ptr=VirtualFunctions.UTIL_CreateEntityByName("custom_hud_layout",-1); if(ptr==IntPtr.Zero) return false;
            var entity=new CCSCustomHudLayout(ptr);
            using var kv=new CEntityKeyValues(); kv.SetString("layout",path); kv.SetBool("observable",false); kv.SetVector("origin",0,0,0);entity.DispatchSpawn(kv);
            if(!entity.IsValid) return false; layouts[name]=entity;
        }
        return Ready;
    }
    public bool Owns(string name,CCSCustomHudLayout entity) => layouts.TryGetValue(name,out var l)&&l.IsValid&&l.Handle==entity.Handle;
    public bool Send(Viewer v,Write w)
    {
        if(!HudContract.Accepts(w)||!layouts.TryGetValue(w.Key.Layout,out var l)||!l.IsValid) return false;
        var p=Utilities.GetPlayerFromSlot(v.Slot);if(p is not {IsValid:true}||p.SteamID!=v.Steam || v.Slot>=l.PlayerLayoutStates.Count) return false;
        switch(w.Key.Kind)
        {
            case "var": l.SetDialogVariableStringForPlayer(p,w.Key.Target,w.Key.Name,w.Value);return true; // NO text ACK: bounded redelivery required
            case "class": l.SetHasClassForPlayer(p,w.Key.Target,w.Key.Name,w.Value=="1");return true;
            case "capture": l.SetInputCaptureEnabled(p,w.Value=="1");return l.IsInputCaptureEnabled(p)==(w.Value=="1");
            default:return false;
        }
    }
    public void Invalidate() => layouts.Clear();
    public void Destroy() { foreach(var l in layouts.Values) if(l.IsValid) l.Remove(); layouts.Clear(); }
}
