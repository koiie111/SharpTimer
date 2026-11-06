// Adapted from koiie111/4illDrops 255a21761606de58dd9b8cf0270ea545864a6ec7 (owner project).
using System.Text;
namespace SharpTimer.Bhop.Panorama;
public readonly record struct Viewer(int Slot, ulong Steam, long Connection, int Generation);
public readonly record struct WriteKey(string Layout, string Target, string Name, string Kind);
public sealed record Write(WriteKey Key, string Value, bool Cleanup = false);

/// All transport writes, capture/reveal included, consume one operation. Stable key position survives coalescing.
public sealed class Dispatcher
{
    sealed class PendingWrite(Write value, double since) { public Write Value = value; public double Since = since; public int Tries; }
    sealed class Queue
    {
        public readonly LinkedList<WriteKey> Order = new();
        public readonly Dictionary<WriteKey, PendingWrite> Pending = new();
        public readonly Dictionary<WriteKey, string> Sent = new();
    }
    readonly Dictionary<Viewer, Queue> viewers = new();
    int cursor;
    long frame = long.MinValue; readonly Dictionary<Viewer,int> frameUsed = new();
    public int LastOps { get; private set; }
    public long TotalOps { get; private set; }
    public int EstimatedBytes {get;private set;}
    readonly Dictionary<Viewer,int> byteUsed=new();
    readonly Dictionary<Viewer,int> normalUsed=new(); int normalOps;
    public int PeakOps {get;private set;}
    public long Failures { get; private set; }
    public int Depth => viewers.Values.Sum(q => q.Pending.Count);
    public double Oldest(double now) => viewers.Values.SelectMany(q => q.Pending.Values).Select(p => now-p.Since).DefaultIfEmpty().Max();
    public void Put(Viewer v, Write w, double now, bool force = false)
    {
        if (!viewers.TryGetValue(v, out var q)) viewers[v] = q = new();
        if (q.Pending.TryGetValue(w.Key, out var p)) {
            if(w.Cleanup&&!p.Value.Cleanup){q.Order.Remove(w.Key);q.Order.AddFirst(w.Key);}
            p.Value = w; return;
        }
        if (!force && q.Sent.GetValueOrDefault(w.Key) == w.Value) return;
        if (q.Pending.Count >= 128) throw new InvalidOperationException("fixed layout write cap exceeded");
        q.Pending[w.Key] = new(w, now);
        if (w.Cleanup) q.Order.AddFirst(w.Key); else q.Order.AddLast(w.Key);
    }
    /// Drops the pending writes of a layout and forgets what was sent, so everything is delivered again.
    /// keepClasses: class writes are netvar diffs that were really delivered, so what was sent stays known and an unchanged class is not resent
    /// (used when only the content changes, e.g. tab/page switches); variables are text without an ACK and are always redelivered.
    public void Cancel(Viewer v, string? layout = null, bool keepClasses = false)
    {
        if (!viewers.TryGetValue(v, out var q)) return;
        foreach(var k in q.Order.Where(k => layout == null || k.Layout == layout).ToArray()) { q.Pending.Remove(k); q.Order.Remove(k); }
        foreach(var k in q.Sent.Keys.Where(k => (layout == null || k.Layout == layout) && !(keepClasses && k.Kind == "class")).ToArray()) q.Sent.Remove(k);
    }
    public void Forget(Viewer v) => viewers.Remove(v);
    public int PendingTotal(Viewer v) => viewers.TryGetValue(v,out var q) ? q.Pending.Count : 0;
    public int Pending(Viewer v, string layout) => viewers.TryGetValue(v,out var q) ? q.Pending.Keys.Count(k=>k.Layout==layout) : 0;
    public void Pump(double now, Func<Viewer,bool> valid, Func<Viewer,int> limit, Func<Viewer,Write,bool> send, Action<Viewer> failed, long frameId, int cleanupReserve = 0)
    {
        if(frameId!=frame){frame=frameId;LastOps=0;EstimatedBytes=0;frameUsed.Clear();byteUsed.Clear();normalUsed.Clear();normalOps=0;}
        var keys = viewers.Keys.ToArray(); if(keys.Length==0) return;
        var used = frameUsed;
        var start = cursor++ % keys.Length;
        // Round robin players AND keys. Failed key moves to tail; cosmetics cannot starve another viewer.
        for(int pass=0; pass<40 && LastOps<256; pass++) for(int i=0;i<keys.Length && LastOps<256;i++)
        {
            var v=keys[(start+i)%keys.Length];
            if(!valid(v)) { Forget(v); continue; }
            if(!viewers.TryGetValue(v,out var q) || q.Order.First is not {} node || used.GetValueOrDefault(v)>=Math.Clamp(limit(v),4,40)) continue;
            var k=node.Value; var p=q.Pending[k];
            // Reserve three lifecycle writes per possible viewer within the SAME hard limits.
            // Unused reserve is deliberately not lent to cosmetics later in the frame.
            int reserve=Math.Clamp(cleanupReserve,0,3);
            if(!p.Value.Cleanup && (normalUsed.GetValueOrDefault(v)>=Math.Clamp(limit(v),4,40)-reserve || normalOps>=256-64*reserve)) continue;
            int bytes=64+Encoding.UTF8.GetByteCount(k.Target+k.Name+p.Value.Value);
            int byteReserve=p.Value.Cleanup?0:reserve*192;
            if(EstimatedBytes+bytes>65536-64*byteReserve||byteUsed.GetValueOrDefault(v)+bytes>8192-byteReserve)continue;
            EstimatedBytes+=bytes;byteUsed[v]=byteUsed.GetValueOrDefault(v)+bytes;q.Order.RemoveFirst();
            if(!p.Value.Cleanup){normalOps++;normalUsed[v]=normalUsed.GetValueOrDefault(v)+1;}
            used[v]=used.GetValueOrDefault(v)+1; LastOps++; PeakOps=Math.Max(PeakOps,LastOps);TotalOps++;
            bool ok; try { ok=send(v,p.Value); } catch { ok=false; }
            if(ok) { q.Sent[k]=p.Value.Value; q.Pending.Remove(k); }
            else { Failures++; if(++p.Tries>=3) { q.Pending.Remove(k); failed(v); } else q.Order.AddLast(k); }
        }
    }
}
