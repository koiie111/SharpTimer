using CounterStrikeSharp.API.Core;
// Native game calls are replaced only in this offline reviewer harness.
using SharpTimerAPI.Bhop;
namespace CounterStrikeSharp.API
{
    public static class Server { public static string GameDirectory=""; public static string MapName="bhop_b1_test"; public static float TickInterval=0.015625f; public static void NextFrame(Action action)=>action(); }
}
namespace CounterStrikeSharp.API.Core
{
    public sealed class CCSPlayerController { public bool IsValid=true; public ulong SteamID=76561198010000999; public int Slot=1; public string PlayerName="review"; }
}
namespace CounterStrikeSharp.API.Modules.Commands { public sealed class CommandInfo {} }
namespace CounterStrikeSharp.API.Modules.Timers { public enum TimerFlags { REPEAT } }
namespace CounterStrikeSharp.API.Core.Capabilities
{
    public sealed class PluginCapability<T>(string name) {}
    public static class Capabilities { public static void RegisterPluginCapability<T>(PluginCapability<T> c,Func<T> f) {} }
}
namespace SharpTimerAPI.Events
{
    public sealed record FinishMapEvent(CounterStrikeSharp.API.Core.CCSPlayerController Player,bool IsSr,bool IsPb,int Tier);
}
namespace SharpTimer
{
    public sealed class ReviewUtils
    {
        public readonly List<string> Messages=new();
        public void LogError(string s)=>Messages.Add(s);
        public void LogDebug(string s)=>Messages.Add(s);
        public void PrintToChat(CounterStrikeSharp.API.Core.CCSPlayerController p,string s)=>Messages.Add(s);
        public void PrintToChatAll(string s)=>Messages.Add(s);
        public string FormatTime(int ticks)=>ticks.ToString();
    }
    public sealed class ReviewSender { public int Events; public void TriggerEvent(SharpTimerAPI.Events.FinishMapEvent e)=>Events++; }
    public static class StEventSenderCapability { public static readonly ReviewSender Sender=new(); public static ReviewSender Get()=>Sender; }
    public sealed class PlayerTimerInfo
    {
        public global::SharpTimer.Bhop.AttemptState BhopAttempt=new(); public Guid BhopRunId; public global::SharpTimer.Bhop.VerifiedRules? BhopRules; public int BhopStyle,currentStyle,CurrentMapStage,CurrentMapCheckpoint;
        public bool IsTimerBlocked,IsNoclip,IsTimerRunning,IsRecordingReplay;
    }
    public sealed class PlayerRecord { public string? SteamID,PlayerName,MapName; public int TimerTicks; public bool Replay; }
    public sealed class ReviewLocalizer { public string this[string key,params object[] args]=>key+":"+string.Join(",",args); }
    public partial class SharpTimer
    {
        global::SharpTimer.Bhop.ReplayFiles? bhopReplayFiles;
        readonly Dictionary<int,Guid> bhopReplayIds=new();
        void InitializeBhopReplayFiles(){bhopReplayFiles=new(Path.Combine(Path.GetTempPath(),"bhop-ruleset-replays-"+Guid.NewGuid()));}
        bool bhopGameplayReady;
        void InitializeBhopGameplay(){bhopGameplayReady=true;}
        void BhopObservePlayer(CCSPlayerController p){}
        void BhopPractice(CCSPlayerController p,string reason){playerTimers[p.Slot].BhopAttempt.Practice(reason);}
        void BhopFinishReplay(int slot){}
        void BhopRecordStart(CCSPlayerController p){}
        void BhopClearReplays(){}

        public ReviewUtils Utils=new();
        public readonly Dictionary<int,CounterStrikeSharp.API.Core.CCSPlayerController> connectedPlayers=new();
        public readonly Dictionary<int,PlayerTimerInfo> playerTimers=new();
        public int? currentMapTier=1;
        public string? currentMapName="bhop_b1_test";
        public void AddCommand(string name,string help,Action<CounterStrikeSharp.API.Core.CCSPlayerController?,CounterStrikeSharp.API.Modules.Commands.CommandInfo> action) {}
        Action? reviewTimer;
        public object AddTimer(float seconds,Action action,CounterStrikeSharp.API.Modules.Timers.TimerFlags flags) { reviewTimer=action;return new object(); }
        public bool IsPlayerOrSpectator(CounterStrikeSharp.API.Core.CCSPlayerController? p)=>p!=null;
        public void Init()=>InitializeBhop();
        Action<EventServerSpawn,object>? spawn;
        public void RegisterEventHandler<T>(Func<T,object,HookResult> action) { spawn=(e,i)=>action((T)(object)e,i); }
        public bool ContentReady=>bhopContent?.Hash!=null;
        public string Reason=>bhopRulesReason;
        public global::SharpTimer.Bhop.LoadedRules? Capture()=>BhopCaptureLoaded();
        public void LoadMap() { BhopMapChanged();BhopBindContentAtLoad();EmitSpawn("3070665979"); }
        public void EmitSpawn(string addon) { spawn!(new EventServerSpawn{Mapname=CounterStrikeSharp.API.Server.MapName,Addonname=addon},new()); }
        public void Observe()=>BhopCheckContext();
        public void SetAdmission(Admission? a) { bhopAdmission=a;bhopAdmissionFetched=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        public void Refresh()=>PollBhop();
        public bool AdmissionReady=>bhopAdmission is {Allowed:true}&&bhopOutbox?.CanStart==true;
        public void Pump()=>BhopPump();
        public void Start(CounterStrikeSharp.API.Core.CCSPlayerController p,PlayerTimerInfo t){t.BhopAttempt.Restart();BhopStart(p,t,0);}
        public void Finish(CounterStrikeSharp.API.Core.CCSPlayerController p,PlayerTimerInfo t,int ticks)=>BhopFinish(p,t,ticks);
        public void Backlog(int count) { for(int i=0;i<count;i++)bhopMain.Enqueue(()=>{}); }
        public bool HasCommitStatus=>bhopStatuses.Any(s=>s.Item2=="committed");
        bool isADServerRecordTimerRunning; float adServerRecordTimer=240; int defaultMode;
        public ReviewLocalizer Localizer=new();
        public readonly TaskCompletionSource AdEntered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<Dictionary<int,PlayerRecord>> AdRelease=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string GetModeName(int mode)=>"Standard";
        public async Task<Dictionary<int,PlayerRecord>> GetSortedRecordsFromDatabase(int limit,int bonus,string map,int style,string mode)
        { AdEntered.SetResult();return await AdRelease.Task; }
        public void RunAd() { ADtimerServerRecord();reviewTimer!(); }
        public void ChangeMap() { bhopGeneration++;currentMapName="other_map";CounterStrikeSharp.API.Server.MapName="other_map"; }
        public async Task Close() { bhopStop.Cancel();bhopContent?.Dispose(); if(bhopOutbox!=null)await bhopOutbox.DisposeAsync(); }
    }
}

namespace FixVectorLeak { public record struct Vector_t(float X=0,float Y=0,float Z=0); }
namespace CounterStrikeSharp.API.Core
{
    public enum HookResult {Continue}
    public class EventServerSpawn { public string Mapname="",Addonname=""; }
    public class CBaseTrigger
    {
        public bool IsValid=true; public nint Handle=1; public Named Entity=new();
        public Vec AbsOrigin=new(),AbsRotation=new();public Bounds Collision=new();
    }
    public class Named { public string Name="trigger_startzone"; }
    public class Vec {public float X=1,Y=2,Z=3;}
    public class Bounds { public Vec Mins=new(),Maxs=new(); }
}
namespace CounterStrikeSharp.API
{
    public static class Utilities
    {
        public static readonly List<CounterStrikeSharp.API.Core.CBaseTrigger> Triggers=new();
        public static IEnumerable<T> FindAllEntitiesByDesignerName<T>(string name)=>Triggers.Cast<T>();
    }
}
namespace CounterStrikeSharp.API.Modules.Cvars
{
    public class ConVar
    {
        public string StringValue="1";
        public static readonly Dictionary<string,ConVar> Values=new();
        public static ConVar? Find(string name)=>Values.GetValueOrDefault(name);
    }
}
namespace SharpTimer
{
    public partial class SharpTimer
    {

        public bool useTriggers=false,useTriggersAndFakeZones,Box3DZones,useStageTriggers,useCheckpointTriggers,useCheckpointVerification=true;
        public string currentMapStartTrigger="trigger_startzone",currentMapEndTrigger="trigger_endzone";
        public FixVectorLeak.Vector_t currentMapStartC1=new(1,2,3),currentMapStartC2=new(2,3,4),currentMapEndC1=new(3,4,5),currentMapEndC2=new(4,5,6);
        public float fakeTriggerHeight=50;
        public int stageTriggerCount,cpTriggerCount;
        public bool currentMapOverrideStageRequirement;
        public Dictionary<nint,int> stageTriggers=new(),cpTriggers=new();
        public bool maxStartingSpeedEnabled=true,use2DSpeed,forcePlayerSpeedEnabled,resetTriggerTeleportSpeedEnabled,startzoneSingleJumpEnabled,removeCrouchFatigueEnabled=true;
        public int maxStartingSpeed=320,bhopBlockTime=16;
        public float forcedPlayerSpeed=250;
        public string[] currentMapOverrideDisableTelehop=[],currentMapOverrideMaxSpeedLimit=[];
        public void SeedCvars() { foreach(var name in BhopPhysicsCvars)CounterStrikeSharp.API.Modules.Cvars.ConVar.Values[name]=new(); }
    }
}
