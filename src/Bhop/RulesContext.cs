using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharpTimerAPI.Bhop;

namespace SharpTimer.Bhop;

// All members are values copied on the game thread. No native handles/delegates.
public sealed record LoadedRules(string MapName, string WorkshopId, string ContentHash,
    string ZonesHash, string PhysicsHash, long TickIntervalNs, int Generation);
public sealed record VerifiedRules(Admission Admission, LoadedRules Loaded);

public static class RulesContext
{
    public static string Hash(object value) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    public static string? Mismatch(Admission? a, LoadedRules? loaded)
    {
        if (a is not {Allowed:true}) return "admission_closed";
        if (loaded == null) return "loaded_context_unknown";
        if (loaded.MapName != a.MapName) return "map_mismatch";
        if (string.IsNullOrEmpty(loaded.WorkshopId) || loaded.WorkshopId != a.WorkshopId) return "workshop_mismatch_or_unknown";
        if (string.IsNullOrEmpty(loaded.ContentHash) || loaded.ContentHash != a.ContentHash) return "content_mismatch_or_unknown";
        if (string.IsNullOrEmpty(loaded.ZonesHash) || loaded.ZonesHash != a.ZonesHash) return "zones_mismatch_or_unknown";
        if (string.IsNullOrEmpty(loaded.PhysicsHash) || loaded.PhysicsHash != a.PhysicsHash) return "physics_mismatch_or_unknown";
        if (loaded.TickIntervalNs <= 0 || loaded.TickIntervalNs != a.TickIntervalNs) return "tick_interval_mismatch";
        return null;
    }
}

// Construct/hash BEFORE a map load. A mutation or watcher overflow poisons this
// seal permanently, including change-then-restore. Never re-certify a loaded map
// from new on-disk bytes. Re-arm requires plugin reload followed by a map load.
// Only the background worker touches the filesystem.
public sealed class ContentSeal : IDisposable
{
    readonly string root;
    readonly FileSystemWatcher watcher;
    int changed;
    string? hash;
    public string? Hash => Volatile.Read(ref changed) == 0 ? Volatile.Read(ref hash) : null;
    ContentSeal(string directory)
    {
        root = directory;
        watcher = new FileSystemWatcher(root) { IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
        watcher.Changed += (_, _) => Poison(); watcher.Created += (_, _) => Poison();
        watcher.Deleted += (_, _) => Poison(); watcher.Renamed += (_, _) => Poison();
        watcher.Error += (_, _) => Poison(); watcher.EnableRaisingEvents = true;
    }
    void Poison() => Interlocked.Exchange(ref changed, 1);
    public static ContentSeal? Prepare(string directory)
    {
        ContentSeal? seal = null;
        try
        {
            seal = new ContentSeal(directory);
            seal.hash = seal.Fingerprint();
            return seal;
        }
        catch { seal?.Dispose(); return null; }
    }
    string Fingerprint()
    {
        // Same canonical format as B0 fingerprint-map.py (sorted JSON keys).
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories))
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        var paths = Directory.GetFiles(root, "*.vpk", SearchOption.AllDirectories)
            .OrderBy(p => Path.GetRelativePath(root, p).Replace('\\', '/'), StringComparer.Ordinal).ToArray();
        if (paths.Length == 0) throw new IOException();
        var files = paths.Select(path =>
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException();
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return new { path = Path.GetRelativePath(root, path).Replace('\\', '/'),
                sha256 = Convert.ToHexStringLower(SHA256.HashData(stream)), size = stream.Length };
        }).ToArray();
        return RulesContext.Hash(files);
    }
    public bool Recheck(string expected)
    {
        try { return Hash == expected && Fingerprint() == expected && Hash == expected; }
        catch { Poison(); return false; }
    }
    public void Dispose() { Poison(); watcher.Dispose(); }
}
