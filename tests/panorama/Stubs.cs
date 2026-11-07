using CounterStrikeSharp.API.Core;
using SharpTimer.Bhop;
using SharpTimer.Bhop.Panorama;
using SharpTimerAPI.Bhop;
using System.Collections.Concurrent;
namespace CounterStrikeSharp.API {
 public enum PlayerButtons:ulong {Jump=1UL<<1,Duck=1UL<<2,Forward=1UL<<3,Back=1UL<<4,Moveleft=1UL<<9,Moveright=1UL<<10}
 public static class Server {public static int TickCount;public static string MapName="bhop_test";public static float TickInterval=0.015625f;}
 public static class Utilities {public static List<CCSCustomHudLayout> Layouts=[];public static IEnumerable<T> FindAllEntitiesByDesignerName<T>(string s)=>Layouts.Cast<T>();}
}
namespace CounterStrikeSharp.API.Core {
 public enum HookResult {Continue}
 public class CCSPlayerController {public int Slot;public ulong SteamID;public bool IsValid=true,IsBot,PawnIsAlive=true;public string PlayerName="Игрок";public Handle<Pawn> PlayerPawn=new(new());public Handle<Pawn> Pawn=new(new());public int Buttons=5;}
 public class Handle<T>(T value){public T Value=value;}
 public class Pawn {public bool IsValid=true;public Observer ObserverServices=new();public Velocity AbsVelocity=new();}
 public class Observer {public Target ObserverTarget=new();}public class Target {public uint Index;}
 public class Velocity {public float X=100,Y=200;}
 public class CCSCustomHudLayout {public List<int> PlayerLayoutStates=Enumerable.Range(0,64).ToList();public string Name="";public bool IsValid=true;public Dictionary<int,bool> Capture=[];public bool IsInputCaptureEnabled(CCSPlayerController p)=>Capture.GetValueOrDefault(p.Slot);}
 public class EventPlayerDeath {public CCSPlayerController? Userid;}
 public class EventPlayerTeam {public CCSPlayerController? Userid;}
 public class EventRoundStart {}
 public static class Listeners {public delegate void OnTick();public delegate void OnCustomHudClicked(CCSPlayerController p,CCSCustomHudLayout l,string button);}
}
namespace CounterStrikeSharp.API.Modules.Extensions {public class Placeholder{}}
namespace CounterStrikeSharp.API.Modules.Timers {public class Placeholder{}}
namespace CounterStrikeSharp.API.Modules.Commands {public class CommandInfo {public string[] Args=[];public string GetArg(int n)=>Args.ElementAtOrDefault(n)??"";}}
namespace CounterStrikeSharp.API.Modules.Menu {public static class MenuManager{public static void CloseActiveMenu(CCSPlayerController p){}}}
namespace SharpTimer.Bhop.Panorama {
 public sealed class NativeSurface {
  public bool Ready=>Layouts.Count==3&&Layouts.Values.All(l=>l.IsValid);public List<(Viewer Viewer,Write Write)> Writes=[];
  public Dictionary<string,CCSCustomHudLayout> Layouts=[];
  public bool Warm(){foreach(var n in new[]{"bhop_menu","bhop_hud","bhop_toast"}){var l=new CCSCustomHudLayout{Name=n};Layouts[n]=l;CounterStrikeSharp.API.Utilities.Layouts.Add(l);}return Ready;}
  public bool Owns(string n,CCSCustomHudLayout l)=>Layouts.GetValueOrDefault(n)==l;
  public bool Send(Viewer v,Write w){if(!HudContract.Accepts(w))throw new Exception("contract write");if(!Layouts.TryGetValue(w.Key.Layout,out var l)||!l.IsValid)return false;Writes.Add((v,w));if(w.Key.Kind=="capture")l.Capture[v.Slot]=w.Value=="1";return true;}
  public void Destroy(){foreach(var l in Layouts.Values){l.Capture.Clear();l.IsValid=false;CounterStrikeSharp.API.Utilities.Layouts.Remove(l);}Layouts.Clear();}
 }
}
namespace SharpTimer {
 public class PlayerTimerInfo {public int currentStyle,TimerTicks,BhopUiRevision;public bool HideTimerHud,HideKeys=true,HidePlayers,BhopHudSpeed=true,BhopHudRecords=true,IsReplaying;public string BhopHudSize="normal";public AttemptState BhopAttempt=new();}
 public class Playback{public int CurrentPlaybackFrame;}
 public static class Utils {public static List<string> Chats=[];public static void PrintToChat(CCSPlayerController p,string s)=>Chats.Add(s);}
 public partial class SharpTimer {
  int bhopGeneration;bool cpEnabled=true;
  readonly Dictionary<int,CCSPlayerController> connectedPlayers=[];
  readonly Dictionary<int,PlayerTimerInfo> playerTimers=[];
  readonly Dictionary<int,Playback> playerReplays=[];
  readonly Dictionary<uint,CCSPlayerController> specTargets=[];
  readonly ConcurrentQueue<Action> bhopMain=new();
  Admission? bhopAdmission=new(1,1,"bhop_test","","",15625000,1,false);
  string BhopStorageHealth=>"ready";BhopStorageState BhopStorage=>new("ready",0,0,0,0,null,false);
  public readonly Dictionary<string,Delegate> ListenersMap=[];public readonly Dictionary<Type,Delegate> Events=[];public readonly Dictionary<string,Action<CCSPlayerController?,CounterStrikeSharp.API.Modules.Commands.CommandInfo>> Commands=[];
  void RegisterListener<T>(T d) where T:Delegate=>ListenersMap[typeof(T).Name]=d;
  void RemoveListener<T>(T d) where T:Delegate=>ListenersMap.Remove(typeof(T).Name);
  void RegisterEventHandler<T>(Func<T,object?,HookResult> d)=>Events[typeof(T)]=d;
  void AddCommand(string n,string desc,Action<CCSPlayerController?,CounterStrikeSharp.API.Modules.Commands.CommandInfo> d)=>Commands[n]=d;
  public Func<LeaderboardRequest,Task<LeaderboardPage>> ReadHandler=q=>Task.FromResult(new LeaderboardPage(q,[],0,null,1,false,q.AsOfUtcMs));
  public Task<LeaderboardPage> ReadBhop(LeaderboardRequest q)=>ReadHandler(q);
  public Task<SharpTimerAPI.Bhop.PlayerPoints> ReadBhopPoints(string s,long n)=>Task.FromResult(new SharpTimerAPI.Bhop.PlayerPoints(s,100,n,false));
  string GetNamedStyle(int s)=>s switch{0=>"Normal",2=>"Sideways",9=>"Half-Sideways",_=>s.ToString()};bool BhopPlayable(CCSPlayerController p)=>p.PawnIsAlive;
  public readonly List<string> Actions=[];
  void BhopRestart(CCSPlayerController p)=>Actions.Add("restart");void setStyle(CCSPlayerController p,int s)=>Actions.Add("style"+s);
  void BhopPractice(CCSPlayerController p,string s)=>Actions.Add(s);void BhopNoclip(CCSPlayerController p)=>Actions.Add("noclip");
  bool ReplayCheck(CCSPlayerController p)=>false;void SetPlayerCP(CCSPlayerController p,object? c,int slot)=>Actions.Add("cp");void TpPlayerCP(CCSPlayerController p,object? c,int slot)=>Actions.Add("tp");
  void BhopSavePreferences(CCSPlayerController p)=>Actions.Add("prefs");void BhopStopRequest(CCSPlayerController p)=>Actions.Add("stop");void BhopRequestReplay(string o,int slot,PlayerTimerInfo t,string s,int index)=>Actions.Add("replay:"+s);
 }
}
