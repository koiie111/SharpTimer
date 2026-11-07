using SharpTimer;
foreach(var name in new string?[]{null,"bhop_emevaelx3","surf_test"}){var plugin=new SharpTimer.SharpTimer{currentMapName=name};var player=new Player();plugin.PrintAllEnabledCommands(player);var wanted=name?.StartsWith("surf_")==true?"console_saveloc":"console_cp";if(!player.Lines.Contains(wanted))throw new Exception("Missing help command "+wanted);Console.WriteLine("PASS actual welcome method, map="+(name??"<initializing>"));}
namespace SharpTimer {
public class Player{public string PlayerName=>"fixture";public List<string> Lines=new();public void PrintToConsole(string text)=>Lines.Add(text);}
public class Messages{public string this[string key]=>key;}
public class Helpers{public void LogDebug(string s){}public void PrintToChat(Player p,string s){}}
public partial class SharpTimer{
public string? currentMapName; public Helpers Utils=new();public Messages Localizer=new();
public bool respawnEnabled=true,topEnabled=true,rankEnabled=true,globalRanksEnabled=true,goToEnabled=true,cpEnabled=true,enableReplays=true,enableStyles=true;
public Dictionary<int,int> bonusRespawnPoses=new(),stageTriggerPoses=new();
}}
