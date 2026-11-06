using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharpTimerAPI.Bhop;

// Value-only public contract: never captures a controller, native pointer or callback.
public sealed record BhopRunCompletedV1(Guid RunId, int ServerId, string SteamId64,
    string PlayerName, long MapId, long CourseRevisionId, string Route, int Style,
    long TimerTicks, long TickIntervalNs, long FinishedAtUtcMs, string PhysicsHash,
    string ZonesHash, string CheckpointSummary, Guid? ReplayId = null,
    string ReplayState = "missing", int SchemaVersion = 1)
{
    [JsonIgnore]
    public long DurationNs => checked(TimerTicks * TickIntervalNs);
    public void Validate()
    {
        if (SchemaVersion != 1 || RunId == Guid.Empty || ServerId <= 0 || MapId <= 0 || CourseRevisionId <= 0 ||
            SteamId64 is null || SteamId64.Length != 17 || !SteamId64.All(char.IsAsciiDigit) || PlayerName is null || PlayerName.Length > 128 ||
            PlayerName.Any(char.IsControl) || Route != "main" || Style is not (0 or 2 or 9) ||
            TimerTicks <= 0 || TickIntervalNs <= 0 || DurationNs <= 0 || FinishedAtUtcMs <= 0 ||
            !IsHash(PhysicsHash) || !IsHash(ZonesHash) || CheckpointSummary is null || CheckpointSummary.Length > 4096 ||
            ReplayState is not ("pending" or "missing" or "incompatible") || (ReplayState == "pending" && ReplayId == null))
            throw new ArgumentException("invalid_run_payload");
    }
    static bool IsHash(string? h) => h is {Length:64} && h.All(Uri.IsHexDigit);
    [JsonIgnore]
    public string Payload => JsonSerializer.Serialize(this);
    [JsonIgnore]
    public string Hash => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Payload)));
    public static string CleanName(string name) => new(name.Where(c => !char.IsControl(c)).Take(128).ToArray());
    public static string Format(long ns)
    {
        long ms=ns/1_000_000;
        var tail=string.Create(CultureInfo.InvariantCulture,$"{ms/60000%60:00}:{ms/1000%60:00}.{ms%1000:000}");
        return ms>=3600000?string.Create(CultureInfo.InvariantCulture,$"{ms/3600000:00}:")+tail:tail;
    }
}

public sealed record LeaderboardRequest(long CourseRevisionId, int Style, string Period, long AsOfUtcMs,
    int Offset = 0, int Limit = 10, string? SelfSteamId64 = null, string Route = "main")
{
    public void Validate()
    {
        if (CourseRevisionId <= 0 || Style is not (0 or 2 or 9) || Period is not ("all" or "7d") ||
            AsOfUtcMs <= 0 || Offset < 0 || Limit is < 1 or > 100 || Route != "main" ||
            (SelfSteamId64 is not null && (SelfSteamId64.Length!=17 || !SelfSteamId64.All(char.IsAsciiDigit))))
            throw new ArgumentException("invalid_leaderboard_request");
    }
}
public sealed record LeaderboardRow(long Place, Guid RunId, string SteamId64, string PlayerName,
    long TimerTicks, long TickIntervalNs, long FinishedAtUtcMs, string ReplayState)
{
    public long DurationNs => checked(TimerTicks * TickIntervalNs);
    public string FormattedTime => BhopRunCompletedV1.Format(DurationNs);
}
public sealed record LeaderboardPage(LeaderboardRequest Query, IReadOnlyList<LeaderboardRow> Rows,
    long Total, LeaderboardRow? Self, long Revision, bool Stale, long FetchedAtUtcMs);
public sealed record Admission(long CourseRevisionId, long MapId, string MapName, string PhysicsHash,
    string ZonesHash, long TickIntervalNs, long Revision, bool Allowed, string WorkshopId = "", string ContentHash = "");
public sealed record BhopStorageState(string State, int PendingLocal, long Queued, long OldestAgeMs,
    long FreeBytes, long? LastSuccessUtcMs, bool RankedStartAllowed);

public sealed record PlayerPoints(string SteamId64,long Points,long? UpdatedAtUtcMs,bool Pending);
