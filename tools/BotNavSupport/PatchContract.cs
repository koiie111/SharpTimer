// GPL-3.0; narrow bot navigation guard from CS2Fixes, pinned commit below.
using System.Globalization;
namespace BhopBotNav;
public static class PatchContract {
 public const string ServerSha256="ee0cc32a4b83c4a11bdd6bc32c5347000165ee236b5c6ff0b1901f49827405e3";
 public const string UpstreamCommit="687f51acb2b717218f6e1e42710f14cfd58a1960";
 public const long FileOffset=0xc1ff21;
 public static ReadOnlySpan<byte> Original=>[0x0f,0x84,0xb9,0,0,0];
 public static ReadOnlySpan<byte> Replacement=>[0xe9,0x22,0,0,0,0x90];
 public static long Locate(string maps,string path,long offset){
  long address=0;
  foreach(var line in maps.Split('\n')){
   var s=line.Split(' ',6,StringSplitOptions.RemoveEmptyEntries);
   if(s.Length!=6||s[5]!=path||s[1]!="r-xp")continue;
   var range=s[0].Split('-');long start=long.Parse(range[0],NumberStyles.HexNumber),end=long.Parse(range[1],NumberStyles.HexNumber),file=long.Parse(s[2],NumberStyles.HexNumber);
   if(offset<file||offset+6>file+end-start)continue;
   if(address!=0)throw new InvalidOperationException("ambiguous_executable_mapping");
   address=checked(start+offset-file);
  }
  return address!=0?address:throw new InvalidOperationException("pinned_executable_mapping_missing");
 }
 public static (long Start,long Length) Pages(long address,long length,int pageSize){
  if(address<=0||length<=0||pageSize<=0||(pageSize&(pageSize-1))!=0)throw new ArgumentException("invalid_patch_range");
  long first=address&~(pageSize-1L),end=checked((address+length+pageSize-1)&~(pageSize-1L));return(first,end-first);
 }
}
