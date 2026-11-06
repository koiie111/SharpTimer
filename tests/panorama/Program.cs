using System.Collections;
using System.Reflection;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using SharpTimer;
using SharpTimer.Bhop.Panorama;
using SharpTimerAPI.Bhop;
int count=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;Console.WriteLine("PASS "+name);}
object Get(object o,string n)=>o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(o)!;
void Set(object o,string n,object? v)=>o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(o,v);
object? Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(o,args);
Environment.SetEnvironmentVariable("BHOP_PANORAMA_ENABLED","true");
double now=100;var plugin=new SharpTimer.SharpTimer();Set(plugin,"bhopHudClock",(Func<double>)(()=>now));
var players=(Dictionary<int,CCSPlayerController>)Get(plugin,"connectedPlayers");var timers=(Dictionary<int,PlayerTimerInfo>)Get(plugin,"playerTimers");
CCSPlayerController Add(int slot,ulong steam){var p=new CCSPlayerController{Slot=slot,SteamID=steam};players[slot]=p;timers[slot]=new();return p;}
var a=Add(1,76561198000000001);var b=Add(2,76561198000000002);
void Tick(){now+=.11;Server.TickCount++;Call(plugin,"BhopHudTick");}
Presentation State(CCSPlayerController p)=>(Presentation)Call(plugin,"BhopHudSession",p)!;
NativeSurface Surf()=>(NativeSurface)Get(plugin,"bhopSurface");
void Flush(){var q=(System.Collections.Concurrent.ConcurrentQueue<Action>)Get(plugin,"bhopMain");while(q.TryDequeue(out var f))f();}
void Click(CCSPlayerController p,string id){now+=.6;Call(plugin,"BhopHudClick",p,Surf().Layouts["bhop_menu"],id);Tick();}
Call(plugin,"InitializeBhopPanorama");Tick();
Check(Surf().Writes.All(x=>x.Write.Key.Kind!="capture"||x.Write.Value=="0"),"persistent HUD never captures");
Call(plugin,"BhopHudToggle",a);Tick();var sa=State(a);Check(sa.Menu,"command opens menu");
Check(!State(b).Menu,"personal menu isolation");
Click(a,"style_sw");Check(plugin.Actions.Last()=="style2"&&!sa.Menu,"style click invokes server handler and closes");
Call(plugin,"BhopHudToggle",a);Tick();Click(a,"pref_small");Check(timers[1].BhopHudSize=="small"&&plugin.Actions.Last()=="prefs","whitelisted size persisted");
now+=.6;plugin.Commands["css_bhopmenu"](a,new(){Args=["css_bhopmenu","tab_help"]});Check(sa.Tab=="help","command alternative uses same authorized action handler");
int before=plugin.Actions.Count;Click(a,"pref_evil");Check(plugin.Actions.Count==before,"unknown button rejected");
Click(a,"tab_practice");Click(a,"cp");Check(plugin.Actions.Last()=="cp","checkpoint calls B2 gate path");
Call(plugin,"BhopHudToggle",a);Tick();Click(a,"replay_weekly");Check(plugin.Actions.Last()=="replay:weekly","weekly replay uses B2 server selection");
before=plugin.Actions.Count;Click(a,"row_0");Check(plugin.Actions.Count==before,"table rows cannot reinterpret replay IDs");
Call(plugin,"BhopHudToggle",a);Tick();Check(!sa.Menu,"repeat command closes");
Check(!Surf().Layouts["bhop_menu"].IsInputCaptureEnabled(a),"repeat command releases capture");
foreach(var kind in new[]{"death","team"}){
 Call(plugin,"BhopHudToggle",a);Tick();Call(plugin,"BhopHudCloseSlot",1);Tick();
 Check(!sa.Menu&&!Surf().Layouts["bhop_menu"].IsInputCaptureEnabled(a),kind+" releases capture");
}
var foreign=new CCSCustomHudLayout{Name="foreign"};foreign.Capture[1]=true;Utilities.Layouts.Add(foreign);
Call(plugin,"BhopHudToggle",a);Check(!sa.Menu,"foreign capture blocks opening");
foreign.Capture[1]=false;Call(plugin,"BhopHudToggle",a);Tick();foreign.Capture[1]=true;Tick();
Check(!sa.Menu&&foreign.Capture[1],"other menu acquires capture; BHOP releases only own");Utilities.Layouts.Remove(foreign);
// Delayed reads use actual presenter callbacks: close, identity, layout and map changes invalidate them.
foreach(var race in new[]{"close","reuse","steam","map","layout","style","target"}){
 for(int settle=0;settle<100;settle++){await Task.Delay(2);Flush();if(((HashSet<Viewer>)Get(plugin,"bhopHudReads")).Count==0)break;}
 sa=State(a);sa.Invalidate();sa.Course=1;sa.Style=0;sa.NextRead=now+100;
 var gate=new TaskCompletionSource<LeaderboardPage>(TaskCreationOptions.RunContinuationsAsynchronously);
 plugin.ReadHandler=q=>gate.Task;Call(plugin,"BhopHudRead",sa,a,timers[a.Slot]);
 var old=sa;
 switch(race){
  case "close":Call(plugin,"BhopHudClose",sa);break;
  case "reuse":Call(plugin,"BhopHudRemove",a.Slot);a=Add(1,76561198000000003);State(a);break;
  case "steam":a.SteamID++;break;
  case "map":Call(plugin,"BhopHudReset");Set(plugin,"bhopGeneration",(int)Get(plugin,"bhopGeneration")+1);break;
  case "layout":Surf().Layouts["bhop_hud"].IsValid=false;Tick();break;
  case "style":sa.Style=2;sa.Invalidate();break;
  case "target":sa.Target=2;sa.Invalidate();break;
 }
 gate.SetResult(new(new(1,0,"all",1000),[],0,null,1,false,1000));
 for(int i=0;i<100;i++){await Task.Delay(2);Flush();if(((HashSet<Viewer>)Get(plugin,"bhopHudReads")).Count==0)break;}
 Check(old.All==null,race+" late await rejected");
 plugin.ReadHandler=q=>Task.FromResult(new LeaderboardPage(q,[],0,null,1,false,q.AsOfUtcMs));Tick();Flush();
}
// Same slot, new connection generation even with the same SteamID.
sa=State(a);var oldViewer=sa.Viewer;Call(plugin,"BhopHudRemove",a.Slot);a=Add(1,a.SteamID);Tick();Check(State(a).Viewer.Connection!=oldViewer.Connection,"same Steam reconnect has new connection generation");
// A spectator target can reconnect into the same slot without a target-index change.
var targets=(Dictionary<uint,CCSPlayerController>)Get(plugin,"specTargets");
a.PawnIsAlive=false;targets[0]=b;Tick();
foreach(bool sameSteam in new[]{false,true}){
 for(int i=0;i<100;i++){await Task.Delay(2);Flush();if(((HashSet<Viewer>)Get(plugin,"bhopHudReads")).Count==0)break;}
 sa=State(a);sa.NextRead=now+100;
 var gate=new TaskCompletionSource<LeaderboardPage>(TaskCreationOptions.RunContinuationsAsynchronously);
 plugin.ReadHandler=q=>gate.Task;Call(plugin,"BhopHudRead",sa,b,timers[b.Slot]);int oldEpoch=sa.Epoch;
 b=Add(2,sameSteam?b.SteamID:b.SteamID+1);targets[0]=b;Tick();
 Check(sa.Epoch>oldEpoch&&sa.All==null,sameSteam?"same-Steam target timer replacement clears snapshot":"target Steam replacement in same slot clears snapshot");
 gate.SetResult(new(new(1,0,"all",1000),[],0,null,1,false,1000));
 for(int i=0;i<100;i++){await Task.Delay(2);Flush();if(((HashSet<Viewer>)Get(plugin,"bhopHudReads")).Count==0)break;}
 Check(sa.All==null,"reused spectator target rejects old async page");
}
plugin.ReadHandler=q=>Task.FromResult(new LeaderboardPage(q,[],0,null,1,false,q.AsOfUtcMs));a.PawnIsAlive=true;Tick();
// Delete entity and reopen: full state recreated, no stale capture.
Call(plugin,"BhopHudToggle",a);Tick();Surf().Layouts["bhop_menu"].IsValid=false;Tick();Check(!State(a).Menu&&Surf().Ready,"deleted layout rebuilds hidden snapshot");
var s=State(a);var run=Guid.NewGuid();s.Finished(run,now,"00:20.000","−00:01.000");double expiry=s.FinishUntil;
s.UpdateFinish(run,"queued");Check(s.FinishStorage=="queued"&&s.FinishUntil==expiry,"storage update never extends six-second finish lease");
s.Start();Check(!s.UpdateFinish(run,"committed")&&s.Finish==Guid.Empty,"new attempt rejects old finish achievement");
var epoch=s.BeginRead();s.Invalidate();Check(!s.Apply(epoch,null,null,"late"),"epoch rejects old page");
epoch=s.BeginRead();s.Apply(epoch,null,null,"");Check(s.Status.Contains("Ошибка"),"error explicit");
epoch=s.BeginRead();var empty=new LeaderboardPage(new(1,0,"all",1000),[],0,null,1,false,1000);s.Apply(epoch,empty,empty,"");Check(s.Status.Contains("Нет"),"empty explicit");
Check(Presentation.Text("<b>Ник\n</b>").Contains('<')==false,"HUD strips markup and controls");
// Actual finish presenter reads prior PB at finish time and updates committed places without replaying the achievement.
var dto=new BhopRunCompletedV1(Guid.NewGuid(),1,a.SteamID.ToString(),"Тестер",1,1,"main",0,1280,15625000,1800000000000,new string('a',64),new string('b',64),"ok");
long queriedAsOf=0;
plugin.ReadHandler=q=>{queriedAsOf=q.AsOfUtcMs;var row=new LeaderboardRow(q.Period=="all"?12:3,Guid.NewGuid(),a.SteamID.ToString(),"Тестер",1344,15625000,q.AsOfUtcMs-1,"ready");return Task.FromResult(new LeaderboardPage(q,[row],20,row,1,false,q.AsOfUtcMs));};
Call(plugin,"BhopHudFinished",a,dto);
for(int i=0;i<30;i++){await Task.Delay(2);Flush();if(s.FinishDelta!="PB уточняется")break;}
Check(queriedAsOf==dto.FinishedAtUtcMs-1&&s.FinishDelta=="−00:01.000","actual finish uses historical PB and raw duration delta");
var lease=s.FinishUntil;Call(plugin,"BhopHudCommitted",a,dto);
for(int i=0;i<30;i++){await Task.Delay(2);Flush();if(s.FinishPlaces.Contains("#12"))break;}
Check(s.FinishStorage=="committed"&&s.FinishPlaces=="Общее #12 · 7 дней #3"&&s.FinishUntil==lease,"actual commit shows two places without extending toast");
s.Start();Call(plugin,"BhopHudCommitted",a,dto);Check(s.Finish==Guid.Empty,"late actual commit cannot rearm old finish");
// Optional visual fixtures come from actual presenter writes, including active classes.
if(args.Length==2&&args[0]=="--preview-states"){
 var snapshots=new Dictionary<string,object>();
 s=State(a);s.Menu=true;s.Style=9;s.Period="7d";s.Offset=10;
 var rows=Enumerable.Range(0,10).Select(i=>new LeaderboardRow(11+i,Guid.NewGuid(),a.SteamID.ToString(),"ОченьДлинныйКириллическийНик_"+new string('Я',60),9880,15625000,1800000000000,"ready")).ToArray();
 var page=new LeaderboardPage(new(1,0,"7d",1800000000000),rows,35,rows[0],1,false,1800000000000);
 void Capture(string name,string tab,string status="",bool loading=false){
  s.Tab=tab;s.Status=status;s.Loading=loading;s.Rows=name=="records"?rows:[];s.All=page;s.Week=page;
  ((Dispatcher)Get(plugin,"bhopDispatch")).Cancel(s.Viewer);Surf().Writes.Clear();Call(plugin,"BhopHudRenderMenu",s);
  for(int frame=0;frame<6;frame++){Server.TickCount++;Call(plugin,"BhopHudPump");}
  var writes=Surf().Writes.Where(x=>x.Viewer==s.Viewer&&x.Write.Key.Layout=="bhop_menu").Select(x=>x.Write).ToArray();
  var vars=writes.Where(w=>w.Key.Kind=="var").ToDictionary(w=>w.Key.Name,w=>w.Value);
  var add=writes.Where(w=>w.Key.Kind=="class"&&w.Value=="1").GroupBy(w=>w.Key.Target).ToDictionary(g=>g.Key,g=>string.Join(' ',g.Select(w=>w.Key.Name)));
  var remove=writes.Where(w=>w.Key.Kind=="class"&&w.Value=="0").GroupBy(w=>w.Key.Target).ToDictionary(g=>g.Key,g=>string.Join(' ',g.Select(w=>w.Key.Name)));
  snapshots[name]=new{vars,add,remove};
  Check(add.GetValueOrDefault("tab_"+tab)=="chosen"&&add.GetValueOrDefault("7d")=="chosen",name+" presenter exports active tab/period");
  Check(!vars["page"].Contains("1–0"),name+" page avoids inverted empty range");
 }
 Capture("records","records");Capture("loading","records",loading:true);Capture("empty","records","Нет результатов");
 Capture("error","records","Ошибка хранилища · повторите запрос");Capture("practice","practice","Тренировка — без рекорда");
 Capture("prefs","prefs","Настройки поставлены в очередь сохранения");Capture("replay","replay","Запрос отправлен · итог в чате");
 Capture("home","home");Capture("style","style");Capture("progress","progress");Capture("help","help");
 System.IO.File.WriteAllText(args[1],System.Text.Json.JsonSerializer.Serialize(snapshots,new System.Text.Json.JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping})+Environment.NewLine);
}
Environment.SetEnvironmentVariable("BHOP_PANORAMA_PROBE","true");Call(plugin,"BhopHudReset");Tick();
int probeStart=Surf().Writes.Count;Call(plugin,"BhopHudToggle",a);Tick();Check(State(a).Menu,"minimal delivery probe opens using same presenter");
Check(!Surf().Writes.Skip(probeStart).Any(x=>x.Write.Key.Layout=="bhop_hud"&&x.Write.Key.Name=="show"&&x.Write.Value=="1"),"probe keeps persistent HUD hidden");
Click(a,"close");Check(!State(a).Menu&&!Surf().Layouts["bhop_menu"].IsInputCaptureEnabled(a),"probe close uses actual cleanup handler");
Environment.SetEnvironmentVariable("BHOP_PANORAMA_PROBE",null);
Call(plugin,"BhopHudUnload");Check(!Surf().Ready&&Surf().Layouts.Count==0,"unload removes only owned layouts and releases capture");
// Actual bounded dispatcher: fairness, coalescing, lifecycle promotion, hard per-frame budget.
var d=new Dispatcher();var viewers=Enumerable.Range(0,64).Select(i=>new Viewer(i,(ulong)i+1,1,1)).ToArray();
foreach(var v in viewers)for(int i=0;i<100;i++)d.Put(v,new(new("bhop_hud","Root","n"+i,"var"),"x"),0);
var delivered=new List<Write>();
foreach(var v in viewers)d.Put(v,new(new("bhop_menu","Root","","capture"),"0",true),1);
d.Pump(1,_=>true,_=>40,(v,w)=>{delivered.Add(w);return true;},_=>{},1,3);
Check(d.LastOps<=256&&d.EstimatedBytes<=65536,"dispatcher hard global operations/bytes cap");
Check(delivered.Take(64).All(w=>w.Cleanup),"cleanup precedes cosmetic backlog for all viewers");
var single=new Dispatcher();var viewer=viewers[0];var key=new WriteKey("bhop_menu","Root","show","class");
single.Put(viewer,new(key,"1"),0);single.Put(viewer,new(key,"0",true),1);
single.Pump(1,_=>true,_=>4,(v,w)=>{Check(w.Cleanup&&w.Value=="0","coalesced cleanup promoted");return true;},_=>{},1,3);
Check(single.Depth==0,"coalesced only one write");
single.Put(viewer,new(key,"0"),2);Check(single.Depth==0,"diff suppresses unchanged state");
single.Cancel(viewer);single.Put(viewer,new(key,"0"),2);Check(single.Depth==1,"full snapshot invalidates diff cache");
single.Pump(3,_=>false,_=>40,(_,_)=>throw new Exception(),_=>{},2);Check(single.Depth==0,"invalid viewer drops writes before native send");
Console.WriteLine($"PASS {count} Panorama lifecycle/transport checks; native surface is stubbed, not live evidence");
