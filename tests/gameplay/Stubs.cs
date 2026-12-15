using SharpTimer.Bhop;
namespace Pinned {
    public static class Utils {
        public static int Tier=1;
        public static string GetMapInfoSource()=>"";
        public static Task<(int?,string?)> FindMapInfoFromLocal(string a,string b)=>Task.FromResult<(int?,string?)>((Tier,null));
        public static Task<(int?,string?)> FindMapInfoFromHTTP(string a,string b)=>FindMapInfoFromLocal(a,b);
    }
    public sealed class IndexedReplayFrames {public PlayerReplays.ReplayFrames Frame=new();}
    public sealed class PlayerReplays {
        public sealed class ReplayFrames {
            public Vec Position=new(),Rotation=new(),Speed=new();public int Buttons,Flags,MoveType;
        }
    }
    public sealed class Vec {public float X,Y,Z,Pitch,Yaw,Roll;}
    public partial class SharpTimer {
        public bool disableRemoteData=true;public int? currentMapTier=1;
        public int baselineT1=25,baselineT2=50,baselineT3=100,baselineT4=200,baselineT5=400,baselineT6=600,baselineT7=800,baselineT8=1000,maxRecordPointsBase=250;
        public double top10_1=1,top10_2=.8,top10_3=.75,top10_4=.7,top10_5=.65,top10_6=.6,top10_7=.55,top10_8=.5,top10_9=.45,top10_10=.4;
        public double group1=3.125,group2=6.25,group3=12.5,group4=25,group5=50;
        public const int REPLAY_VERSION=1;
    }
}
namespace CounterStrikeSharp.API { public static class Server {public static int TickCount;} }
namespace CounterStrikeSharp.API.Modules.Utils {}
namespace CounterStrikeSharp.API.Modules.Entities.Constants {public enum CollisionGroup {COLLISION_GROUP_DISSOLVING=16} }
namespace CounterStrikeSharp.API.Core {
    public sealed class CCSPlayerController {
        public bool IsValid=true;public int Slot=1;public ulong SteamID=76561198010000111;public bool IsBot;public PawnHandle PlayerPawn=new();
    }
    public sealed class PawnHandle {
        Pawn? pawn=new();public bool ThrowOnRead;
        public Pawn? Value {get=>ThrowOnRead?throw new InvalidOperationException("unknown pawn handle"):pawn;set=>pawn=value;}
    }
    public enum MoveType_t {MOVETYPE_NONE=0,MOVETYPE_WALK=2,MOVETYPE_NOCLIP=7,MOVETYPE_LADDER=9}
    public sealed class Pawn {
        public bool IsValid=true,ThrowOnInterpolationRead;byte interpolationFrame;
        public byte InterpolationFrame {get=>ThrowOnInterpolationRead?throw new InvalidOperationException("unknown interpolation witness"):interpolationFrame;set=>interpolationFrame=(byte)(value&3);}
        public MoveType_t MoveType=MoveType_t.MOVETYPE_WALK,ActualMoveType=MoveType_t.MOVETYPE_WALK;
        public float GravityScale=1,ActualGravityScale=1,TimeScale=1,VelocityModifier=1,Friction=1;
        public bool GravityDisabled,GravityActuallyDisabled;public Collision Collision=new();
    }
    public sealed class Collision {public byte CollisionGroup;public Attr CollisionAttribute=new();}
    public sealed class Attr {public byte CollisionGroup;}
}
namespace SharpTimer {
    public sealed class PlayerCheckpoint {public ulong Owner;public int MapGeneration,Style;public long Course;}
    public sealed class NativeTimer {public Guid BhopRunId=Guid.NewGuid();public AttemptState BhopAttempt=new();public object? BhopRules;public int currentStyle;}
    public sealed class NativeUtils {
        public readonly List<string> Messages=new();
        public readonly List<string> Diagnostics=new();
        public void PrintToChat(CounterStrikeSharp.API.Core.CCSPlayerController p,string s)=>Messages.Add(s);
        public void ConPrint(string s)=>Diagnostics.Add(s);
        public void LogError(string s)=>Messages.Add(s);
    }
    public partial class CleanupAdapter {
        public RecordStore? bhopStore;public ReplayFiles? bhopReplayFiles;public DurableOutbox? bhopOutbox;public int bhopVerifying;
        public System.Collections.Concurrent.ConcurrentDictionary<Guid,int> bhopReplayReferences=new();
        readonly SemaphoreSlim bhopReplayGate=new(1,1);
        IEnumerator<Guid>? bhopOrphanScan;
        public System.Collections.Concurrent.ConcurrentQueue<Action> bhopMain=new();public NativeUtils Utils=new();
        public Task Cleanup(bool apply)=>BhopCleanup(apply);
    }
    public partial class NativeAdapter {
        public readonly Dictionary<int,NativeTimer> playerTimers=new();
        public readonly Dictionary<int,ReplayFiles.Recording> bhopRecordings=new();
        public readonly Dictionary<int,List<PlayerCheckpoint>> playerCheckpoints=new();
        readonly Dictionary<int,(int Tick,int MapPermit)> bhopTeleports=new();
        public int bhopGeneration=1;public SharpTimerAPI.Bhop.Admission? bhopAdmission;
        public NativeUtils Utils=new();
        bool IsAllowedPlayer(CounterStrikeSharp.API.Core.CCSPlayerController p)=>playerTimers.ContainsKey(p.Slot);
        void RemovePlayerCollision(CounterStrikeSharp.API.Core.CCSPlayerController p) {
            p.PlayerPawn.Value!.Collision.CollisionGroup=16;p.PlayerPawn.Value.Collision.CollisionAttribute.CollisionGroup=16;
        }
        public void Observe(CounterStrikeSharp.API.Core.CCSPlayerController p)=>BhopObservePlayer(p);
        public void MapTeleport(CounterStrikeSharp.API.Core.CCSPlayerController p)=>BhopMapTeleport(p);
        public bool Save(CounterStrikeSharp.API.Core.CCSPlayerController p)=>BhopCheckpointGate(p,true);
        public bool Load(CounterStrikeSharp.API.Core.CCSPlayerController p,PlayerCheckpoint cp)=>BhopCheckpointGate(p,false)&&BhopCheckpointValid(p,cp);
    }
}
