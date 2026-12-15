using CounterStrikeSharp.API.Core;
// Native game calls are replaced only in this offline reviewer harness.
using SharpTimerAPI.Bhop;
namespace CounterStrikeSharp.API
{
    public static class Server { public static int TickCount; public static string GameDirectory=""; public static string MapName="bhop_b1_test"; public static float TickInterval=0.015625f; public static void NextFrame(Action action)=>action(); }
}
namespace CounterStrikeSharp.API.Core
{
    public sealed class CCSPlayerController { public bool IsValid=true,IsBot,PawnIsAlive=true; public PawnHandle PlayerPawn=new(); public bool TeamCT()=>true; public bool TeamT()=>false; public ulong SteamID=76561198010000999; public int Slot=1; public string PlayerName="review"; }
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
        public void ConPrint(string s)=>Messages.Add(s);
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
        public bool IsTimerBlocked,IsNoclip,IsTimerRunning,IsRecordingReplay,IsBonusTimerRunning;
        public int TimerTicks,BonusTimerTicks,StageTicks,StartZoneJumps;public object? SetRespawnPos,SetRespawnAng;
    }
    public sealed class PlayerRecord { public string? SteamID,PlayerName,MapName; public int TimerTicks; public bool Replay; }
    public sealed class ReviewLocalizer { public string this[string key,params object[] args]=>key+":"+string.Join(",",args); }
    public partial class SharpTimer
    {
        global::SharpTimer.Bhop.ReplayFiles? bhopReplayFiles;
        bool BhopReplayBotReady=>true; // Native bot binding is covered by tests/botnav.
        readonly Dictionary<int,Guid> bhopReplayIds=new();
        void InitializeBhopReplayFiles(){bhopReplayFiles=new(Path.Combine(Path.GetTempPath(),"bhop-ruleset-replays-"+Guid.NewGuid()));}
        bool bhopGameplayReady;
        void InitializeBhopGameplay(){bhopGameplayReady=true;}
        readonly Dictionary<int,(int Tick,int MapPermit)> bhopTeleports=new();
        readonly Dictionary<int,global::SharpTimer.Bhop.ReplayFiles.Recording> bhopRecordings=new();
        readonly Dictionary<int,object> playerCheckpoints=new();
        public FixVectorLeak.Vector_t? currentRespawnPos=new(1,2,3);
        public FixVectorLeak.Vector_t? currentRespawnAng=new();
        void RemovePlayerCollision(CCSPlayerController p) {p.PlayerPawn.Value!.Collision.CollisionGroup=16;p.PlayerPawn.Value.Collision.CollisionAttribute.CollisionGroup=16;}
        void SetMoveType(CCSPlayerController p,MoveType_t value){p.PlayerPawn.Value!.MoveType=value;p.PlayerPawn.Value.ActualMoveType=value;}
        public Action? DuringRestartTeleport;
        void TeleportPlayerWithViewAngles(CCSPlayerController p,FixVectorLeak.Vector_t? pos,FixVectorLeak.Vector_t ang,FixVectorLeak.Vector_t velocity){p.PlayerPawn.Value!.Teleport(pos,ang,new(velocity.X,velocity.Y,velocity.Z));p.PlayerPawn.Value.InterpolationFrame++;DuringRestartTeleport?.Invoke();}
        public void MapTeleport(CCSPlayerController p)=>BhopMapTeleport(p);
        public void ObservePawn(CCSPlayerController p)=>BhopObservePlayer(p);
        public void Restart(CCSPlayerController p)=>BhopRestart(p);
        public void RawStart(CCSPlayerController p,PlayerTimerInfo t)=>BhopStart(p,t,0);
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
        ulong? BhopReadNativeAddon()=>null; // this harness exercises server_spawn fallback, not native code
        public string Reason=>bhopRulesReason;
        public global::SharpTimer.Bhop.LoadedRules? Capture()=>BhopCaptureLoaded();
        public void LoadMap(bool spawnBefore = false) {
            BhopMapChanged(); // previous map end
            if(spawnBefore)EmitSpawn("3738112784");
            BhopMapChanged(starting:true);
            BhopBindContentAtLoad();
            if(!spawnBefore)EmitSpawn("3738112784");
        }
        public void EmitSpawn(string addon) { spawn!(new EventServerSpawn{Mapname=CounterStrikeSharp.API.Server.MapName,Addonname=addon},new()); }
        public void Observe()=>BhopCheckContext();
        public void SetAdmission(Admission? a) { bhopAdmission=a;bhopAdmissionFetched=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        public void Refresh()=>PollBhop();
        public bool AdmissionReady=>bhopAdmission is {Allowed:true}&&bhopOutbox?.CanStart==true;
        public void Pump()=>BhopPump();
        public void Start(CounterStrikeSharp.API.Core.CCSPlayerController p,PlayerTimerInfo t){BhopRestart(p);BhopStart(p,t,0);}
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

namespace CounterStrikeSharp.API.Modules.Utils {public sealed record Vector(float X,float Y,float Z);}
namespace CounterStrikeSharp.API.Modules.Entities.Constants {public enum CollisionGroup {COLLISION_GROUP_DISSOLVING=16}}
namespace CounterStrikeSharp.API.Core {
    public enum MoveType_t {MOVETYPE_NONE=0,MOVETYPE_WALK=2,MOVETYPE_FLY=3,MOVETYPE_FLYGRAVITY=4,MOVETYPE_VPHYSICS=5,MOVETYPE_PUSH=6,MOVETYPE_NOCLIP=7,MOVETYPE_OBSERVER=8,MOVETYPE_LADDER=9,MOVETYPE_CUSTOM=10}
    public sealed class PawnHandle {
        Pawn? pawn=new();public bool ThrowOnRead;
        public Pawn? Value {get=>ThrowOnRead?throw new InvalidOperationException("unknown pawn handle"):pawn;set=>pawn=value;}
    }
    public sealed class Pawn {
        public bool IsValid=true,ThrowOnInterpolationRead;int interpolationFrame;
        public int InterpolationFrame {get=>ThrowOnInterpolationRead?throw new InvalidOperationException("unknown interpolation witness"):interpolationFrame;set=>interpolationFrame=value&3;}
        public MoveType_t MoveType=MoveType_t.MOVETYPE_WALK,ActualMoveType=MoveType_t.MOVETYPE_WALK;
        public float GravityScale=1,TimeScale=1,VelocityModifier=1,Friction=1;
        float actualGravityScale=1;public bool ThrowOnPhysicsRead;
        public float ActualGravityScale {get=>ThrowOnPhysicsRead?throw new InvalidOperationException("unknown schema"):actualGravityScale;set=>actualGravityScale=value;}
        public bool GravityDisabled,GravityActuallyDisabled;public Collision Collision=new();public Angles EyeAngles=new();
        public CounterStrikeSharp.API.Modules.Utils.Vector Velocity=new(0,0,0);public int VelocityTeleports;
        public void Teleport(object? pos,object? ang,CounterStrikeSharp.API.Modules.Utils.Vector velocity){Velocity=velocity;VelocityTeleports++;}
    }
    public sealed class Angles {public FixVectorLeak.Vector_t ToQAngle_t()=>new();}
    public sealed class Collision {public byte CollisionGroup;public Attr CollisionAttribute=new();}
    public sealed class Attr {public byte CollisionGroup;}
}

namespace SharpTimer {
 public class OfflineHud { public void Start(){} public bool UpdateFinish(Guid id,string s)=>false; }
 public partial class SharpTimer {
  readonly Dictionary<int,(OfflineHud State,int Unused)> bhopViews=new();
  void BhopHudReset(){}
  void BhopHudCommitted(CounterStrikeSharp.API.Core.CCSPlayerController p,SharpTimerAPI.Bhop.BhopRunCompletedV1 r){}
  void BhopHudFinished(CounterStrikeSharp.API.Core.CCSPlayerController p,SharpTimerAPI.Bhop.BhopRunCompletedV1 r){}
 }
}
