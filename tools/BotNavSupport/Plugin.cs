// GPL-3.0. Only bot admission without a navigation mesh; no movement hooks.
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
namespace BhopBotNav;
public class Plugin:BasePlugin {
 public override string ModuleName=>"BHOP bot navigation support";
 public override string ModuleVersion=>"1.0.0";
 public override string ModuleAuthor=>"4ill; upstream CS2Fixes bot guard";
 volatile bool applied,stopped;long address;string failure="initializing";
 [DllImport("libc",SetLastError=true)]static extern int mprotect(nint addr,nuint len,int protection);
 public override void Load(bool hotReload){
  if(!OperatingSystem.IsLinux()||Environment.GetEnvironmentVariable("BHOP_SERVER_ID")!="12")throw new PlatformNotSupportedException("BHOP12 pinned Linux deployment only");
  Capabilities.RegisterPluginCapability(new PluginCapability<Func<bool>>("bhop:botnav_ready"),()=>()=>applied&&!stopped);
  AddCommand("css_bhop_botnav_status","Console-only pinned bot guard status",(p,c)=>{if(p==null)Console.WriteLine("BHOP_BOTNAV "+JsonSerializer.Serialize(new {applied,stopped,failure,serverSha256=PatchContract.ServerSha256,upstream=PatchContract.UpstreamCommit}));});
  string path=Path.GetFullPath(Path.Combine(ModuleDirectory,"../../../../bin/linuxsteamrt64/libserver.so"));
  _=Task.Run(()=>{
   try{
    using var file=File.OpenRead(path);if(Convert.ToHexStringLower(SHA256.HashData(file))!=PatchContract.ServerSha256)throw new InvalidOperationException("server_build_changed");
    file.Position=PatchContract.FileOffset;byte[] original=new byte[6];file.ReadExactly(original);if(!original.AsSpan().SequenceEqual(PatchContract.Original))throw new InvalidOperationException("file_opcode_changed");
    long found=PatchContract.Locate(File.ReadAllText("/proc/self/maps"),path,PatchContract.FileOffset);
    Server.NextFrame(()=>{if(stopped)return;try{address=found;byte[] memory=new byte[6];Marshal.Copy((nint)address,memory,0,6);if(!memory.AsSpan().SequenceEqual(PatchContract.Original))throw new InvalidOperationException("live_opcode_owned_elsewhere");Write(PatchContract.Replacement.ToArray());applied=true;failure="";Console.WriteLine("BHOP_BOTNAV applied pinned six-byte bot nav guard; physics unchanged");}catch(Exception e){failure=e.Message;Console.WriteLine("BHOP_BOTNAV unavailable "+failure);}});
   }catch(Exception e){failure=e.Message;Console.WriteLine("BHOP_BOTNAV unavailable "+failure);}
  });
 }
 void Write(byte[] bytes){
  var range=PatchContract.Pages(address,bytes.Length,Environment.SystemPageSize);
  if(mprotect((nint)range.Start,(nuint)range.Length,7)!=0)throw new InvalidOperationException("patch_page_not_writable");
  Marshal.Copy(bytes,0,(nint)address,bytes.Length);
  if(mprotect((nint)range.Start,(nuint)range.Length,5)!=0){
   Marshal.Copy(PatchContract.Original.ToArray(),0,(nint)address,6);
   mprotect((nint)range.Start,(nuint)range.Length,5);
   throw new InvalidOperationException("patch_page_protection_restore_failed_original_restored");
  }
 }
 public override void Unload(bool hotReload){
  stopped=true;if(!applied)return;
  byte[] memory=new byte[6];Marshal.Copy((nint)address,memory,0,6);
  if(!memory.AsSpan().SequenceEqual(PatchContract.Replacement))throw new InvalidOperationException("live_patch_changed_do_not_overwrite");
  Write(PatchContract.Original.ToArray());applied=false;Console.WriteLine("BHOP_BOTNAV original opcode restored");
 }
}
