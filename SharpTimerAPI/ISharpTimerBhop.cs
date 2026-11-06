using CounterStrikeSharp.API.Core.Capabilities;
using SharpTimerAPI.Bhop;

namespace SharpTimerAPI;

// Additive capability; existing event_sender/manager/database signatures are unchanged.
public interface ISharpTimerBhop
{
    public static readonly PluginCapability<ISharpTimerBhop> Capability = new("sharptimer:bhop_records_v1");
    event Action<BhopRunCompletedV1>? RunCompleted;
    Task<LeaderboardPage> Read(LeaderboardRequest request);
    BhopStorageState Storage { get; }
    Task<PlayerPoints> ReadPoints(string steamId64,long asOfUtcMs)
        => Task.FromException<PlayerPoints>(new NotSupportedException("gameplay_unavailable"));
}
