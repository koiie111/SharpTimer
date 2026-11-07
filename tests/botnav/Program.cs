using BhopBotNav;
int count=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;}
void Refuse(Action action,string name){try{action();}catch(ArgumentException){count++;return;}catch(InvalidOperationException){count++;return;}catch(OverflowException){count++;return;}throw new Exception(name);}
const string file="/game/csgo/bin/linuxsteamrt64/libserver.so";
string Map(string permissions="r-xp",string path=file)=>"100000-104000 "+permissions+" 00002000 08:01 123 "+path;
Check(PatchContract.Locate(Map(),file,0x2100)==0x100100,"file offset maps to executable address");
Check(PatchContract.Locate(Map()+"\n200000-204000 r--p 00002000 08:01 123 "+file,file,0x2100)==0x100100,"readonly segment cannot own executable patch");
Refuse(()=>PatchContract.Locate(Map()+"\n"+Map(),file,0x2100),"ambiguous executable mapping refused");
Refuse(()=>PatchContract.Locate(Map(path:file+" (deleted)"),file,0x2100),"replaced mapped file refused");
Refuse(()=>PatchContract.Locate(Map("rwxp"),file,0x2100),"unexpected protection refused");
Refuse(()=>PatchContract.Locate(Map(),file,0x6000),"outside segment refused");
Refuse(()=>PatchContract.Locate(Map(),file,0x5ffd),"cross segment patch refused");
Check(PatchContract.Pages(0x100123,6,4096)==(0x100000L,4096L),"one page protection range");
Check(PatchContract.Pages(0x100ffd,6,4096)==(0x100000L,8192L),"cross page protection range");
Refuse(()=>PatchContract.Pages(0,6,4096),"null address refused");
Refuse(()=>PatchContract.Pages(0x100000,0,4096),"empty patch refused");
Refuse(()=>PatchContract.Pages(0x100000,6,4095),"non power-of-two page refused");
Refuse(()=>PatchContract.Pages(long.MaxValue-1,6,4096),"overflow refused");
Check(!SharpTimer.Bhop.ReplayAvailability.Available(()=>null),"missing capability closes admission");
Check(!SharpTimer.Bhop.ReplayAvailability.Available(()=>throw new Exception()),"resolver failure closes admission");
Check(!SharpTimer.Bhop.ReplayAvailability.Available(()=>()=>throw new Exception()),"provider failure closes admission");
Check(!SharpTimer.Bhop.ReplayAvailability.Available(()=>()=>false),"unavailable support closes admission");
bool live=false;Func<bool> provider=()=>live;
Check(!SharpTimer.Bhop.ReplayAvailability.Available(()=>provider),"initializing support closed");
live=true;Check(SharpTimer.Bhop.ReplayAvailability.Available(()=>provider),"ready support opens dependency gate");
live=false;Check(!SharpTimer.Bhop.ReplayAvailability.Available(()=>provider),"unloaded support closes gate without stale cache");
Console.WriteLine($"PASS {count} actual patch mapping/range/readiness guards; no native writes");
