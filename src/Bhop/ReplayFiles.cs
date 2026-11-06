using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace SharpTimer.Bhop;

// Same v1 bytes as upstream DumpReplayToBinary: version Int32, 9 floats + 3 Int32/frame.
public readonly record struct ReplaySample(float X,float Y,float Z,float Pitch,float Yaw,float Roll,
    float VX,float VY,float VZ,int Buttons,int Flags,int MoveType)
{
    public const int Bytes=48;
    public void Write(BinaryWriter w) {
        w.Write(X);w.Write(Y);w.Write(Z);w.Write(Pitch);w.Write(Yaw);w.Write(Roll);
        w.Write(VX);w.Write(VY);w.Write(VZ);w.Write(Buttons);w.Write(Flags);w.Write(MoveType);
    }
    public static ReplaySample Read(BinaryReader r)=>new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
    public bool Finite=>float.IsFinite(X)&&float.IsFinite(Y)&&float.IsFinite(Z)&&float.IsFinite(Pitch)&&float.IsFinite(Yaw)&&float.IsFinite(Roll)&&float.IsFinite(VX)&&float.IsFinite(VY)&&float.IsFinite(VZ);
}
public sealed record ReplayManifest(Guid RunId,Guid ReplayId,long Course,int Style,long Frames,long Bytes,string Checksum,string Format);

public sealed class ReplayFiles
{
    public const string Format="SharpTimer-v0.4.2-deaf860-4ill-b2-binary1";
    public const int BlockFrames=128,BufferedBlocks=8,MaxFrames=460800; // two hours at pinned 64 ticks/s
    public const long MinimumFreeBytes=256L*1024*1024;
    readonly string root;
    int failed,active;
    internal Action? BeforeFileWrite {get;set;} // deterministic offline storage failure/stall probe
    public bool Healthy=>Volatile.Read(ref failed)==0;
    public void Fail()=>Interlocked.Exchange(ref failed,1);
    public ReplayFiles(string directory) {
        if(!Path.IsPathFullyQualified(directory))throw new ArgumentException("absolute_replay_root");
        root=Path.GetFullPath(directory);Directory.CreateDirectory(root);CheckRoot();
    }
    void CheckRoot() {
        for(var p=new DirectoryInfo(root);p!=null;p=p.Parent)
            if(p.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("replay_root_link");
    }
    public string PathFor(Guid id,string suffix) {
        if(id==Guid.Empty || suffix is not (".dat" or ".tmp" or ".json" or ".json.tmp"))throw new ArgumentException("replay_key");
        CheckRoot();var path=Path.Combine(root,id.ToString("N")+suffix);
        if(File.Exists(path)&&File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("replay_link");
        return path;
    }
    public bool CheckSpace() {
        try {if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace>=MinimumFreeBytes)return Healthy;}catch{}
        Fail();return false;
    }
    public Recording Begin(Guid run,Guid replay,long course,int style) {
        if(Interlocked.Increment(ref active)>24){Interlocked.Decrement(ref active);throw new IOException("recorder_capacity");}
        return new(this,run,replay,course,style);
    }
    public IEnumerable<ReplayManifest> Manifests() {
        CheckRoot();
        foreach(var path in Directory.EnumerateFiles(root,"*.json",SearchOption.TopDirectoryOnly)) {
            ReplayManifest? m=null;
            try {if(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))m=JsonSerializer.Deserialize<ReplayManifest>(File.ReadAllText(path));}catch{}
            if(m!=null&&PathFor(m.ReplayId,".json")==path)yield return m;
        }
    }
    public ReplayManifest? ReadManifest(Guid id) {
        try {return JsonSerializer.Deserialize<ReplayManifest>(File.ReadAllText(PathFor(id,".json")));}catch{return null;}
    }
    public void Delete(Guid id) {File.Delete(PathFor(id,".dat"));File.Delete(PathFor(id,".json"));}
    public IEnumerable<Guid> OldManagedIds(long now) {
        CheckRoot();
        foreach(var path in Directory.EnumerateFiles(root,"*",SearchOption.TopDirectoryOnly)) {
            string name=Path.GetFileName(path);
            if(name.Length<36||!Guid.TryParseExact(name[..32],"N",out var id))continue;
            string suffix=name[32..];if(suffix is not (".dat" or ".json" or ".tmp" or ".json.tmp"))continue;
            if(new DateTimeOffset(File.GetLastWriteTimeUtc(PathFor(id,suffix))).ToUnixTimeMilliseconds()<=now-604800000)yield return id;
        }
    }
    public void DeleteOrphan(Guid id) {Delete(id);File.Delete(PathFor(id,".tmp"));File.Delete(PathFor(id,".json.tmp"));}
    public string Validate(ReplayManifest m) {
        try {
            if(m.Bytes==0&&m.Frames==0)return m.Format=="pending"?"pending":"missing";
            if(m.Format!=Format || m.Frames<1 || m.Frames>MaxFrames || m.Style is not (0 or 2 or 9))return "incompatible";
            using var stream=File.OpenRead(PathFor(m.ReplayId,".dat"));
            if(stream.Length!=m.Bytes || m.Bytes!=4+m.Frames*ReplaySample.Bytes)return "incompatible";
            if(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()!=m.Checksum)return "incompatible";
            stream.Position=0;using var r=new BinaryReader(stream);
            return r.ReadInt32()==1?"ready":"incompatible";
        }catch(FileNotFoundException){return "missing";}catch{return "incompatible";}
    }
    public async Task Feed(ReplayManifest m,ChannelWriter<ReplaySample[]> writer,CancellationToken stop) {
        try {
            if(Validate(m)!="ready")throw new IOException("replay_unavailable");
            using var r=new BinaryReader(File.OpenRead(PathFor(m.ReplayId,".dat")));r.ReadInt32();
            for(long count=0;count<m.Frames;) {
                var block=new ReplaySample[(int)Math.Min(BlockFrames,m.Frames-count)];
                for(int i=0;i<block.Length;i++) {block[i]=ReplaySample.Read(r);if(!block[i].Finite)throw new IOException("replay_nonfinite");}
                await writer.WriteAsync(block,stop);count+=block.Length;
            }
            writer.TryComplete();
        }catch(Exception e){writer.TryComplete(e);}
    }
    public sealed class Recording
    {
        readonly ReplayFiles files;
        readonly Guid run,replay;readonly long course;readonly int style;
        readonly Channel<ReplaySample[]> blocks=Channel.CreateBounded<ReplaySample[]>(new BoundedChannelOptions(BufferedBlocks){SingleReader=true,SingleWriter=true});
        readonly Task<ReplayManifest?> worker;
        ReplaySample[] block=new ReplaySample[BlockFrames];int used,count;volatile bool aborted;bool finished;
        public Guid RunId=>run;
        public string? Error {get;private set;}
        public Recording(ReplayFiles files,Guid run,Guid replay,long course,int style) {
            this.files=files;this.run=run;this.replay=replay;this.course=course;this.style=style;
            worker=Task.Run(Write);
        }
        public void Add(ReplaySample sample) {
            if(aborted||finished)return;
            if(count>=MaxFrames||!sample.Finite){Abort("replay_limit_or_invalid");return;}
            block[used++]=sample;count++;
            if(used==BlockFrames)Flush();
        }
        void Flush() {
            if(used==0)return;
            var value=used==BlockFrames?block:block[..used];
            if(!blocks.Writer.TryWrite(value)){Abort("replay_slow_storage");files.Fail();return;}
            block=new ReplaySample[BlockFrames];used=0;
        }
        public void Abort(string reason="replay_cancelled") {aborted=true;Error=reason;blocks.Writer.TryComplete();}
        public Task<ReplayManifest?> Finish() {if(!finished){if(!aborted)Flush();finished=true;blocks.Writer.TryComplete();}return worker;}
        async Task<ReplayManifest?> Write() {
            try {
                if(!files.CheckSpace())throw new IOException("replay_disk_low");
                files.BeforeFileWrite?.Invoke();
                using(var stream=new FileStream(files.PathFor(replay,".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    using var w=new BinaryWriter(stream);w.Write(1);
                    await foreach(var values in blocks.Reader.ReadAllAsync())foreach(var f in values)f.Write(w);
                    w.Flush();stream.Flush(true);
                }
                if(aborted||count==0){File.Delete(files.PathFor(replay,".tmp"));return null;}
                File.Move(files.PathFor(replay,".tmp"),files.PathFor(replay,".dat"));
                using var data=File.OpenRead(files.PathFor(replay,".dat"));
                var manifest=new ReplayManifest(run,replay,course,style,count,data.Length,Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(),Format);
                using(var stream=new FileStream(files.PathFor(replay,".json.tmp"),FileMode.CreateNew)) {
                    JsonSerializer.Serialize(stream,manifest);stream.Flush(true);
                }
                File.Move(files.PathFor(replay,".json.tmp"),files.PathFor(replay,".json"));return manifest;
            }catch {Error="replay_storage_error";files.Fail();aborted=true;blocks.Writer.TryComplete();return null;}
            finally {Interlocked.Decrement(ref files.active);}
        }
    }
}

// Game-thread owner; queued and playing entries are references held until stopped.
public sealed class ReplayQueue
{
    readonly LinkedList<(string Owner,ReplayManifest Entry)> pending=new();
    public (string Owner,ReplayManifest Entry)? Playing {get;private set;}
    public IEnumerable<Guid> References=>pending.Select(x=>x.Entry.ReplayId).Concat(Playing is {} p?[p.Entry.ReplayId]:Array.Empty<Guid>());
    public void Request(string owner,ReplayManifest entry) {
        Cancel(owner);if(pending.Count>=24)throw new InvalidOperationException("replay_queue_full");pending.AddLast((owner,entry));
    }
    public void Cancel(string owner) {for(var n=pending.First;n!=null;) {var next=n.Next;if(n.Value.Owner==owner)pending.Remove(n);n=next;}}
    public (string Owner,ReplayManifest Entry)? Next() {Playing=null;if(pending.First==null)return null;Playing=pending.First.Value;pending.RemoveFirst();return Playing;}
    public void Stop()=>Playing=null;
    public void Clear(){pending.Clear();Playing=null;}
}
