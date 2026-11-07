namespace SharpTimer.Bhop;

// A server_spawn can arrive inside StartupServer, before CSS's post-hook OnMapStart.
// Consume that witness once; never carry it across a second start or map end.
public sealed class MapLoadIdentity
{
    bool awaitingStart = true;
    string pendingMap = "", pendingAddon = "";
    public string MapName { get; private set; } = "";
    public string AddonName { get; private set; } = "";
    public int SpawnCount { get; private set; }
    public string LastSpawnPhase { get; private set; } = "none";

    public void ObserveSpawn(string? map, string? addon)
    {
        SpawnCount++;
        LastSpawnPhase = awaitingStart ? "before_start" : "after_start";
        if (awaitingStart) { pendingMap = map ?? ""; pendingAddon = addon ?? ""; }
        else { MapName = map ?? ""; AddonName = addon ?? ""; }
    }

    public void BeginMap(string map)
    {
        MapName = AddonName = "";
        if (awaitingStart && pendingMap == map)
        {
            MapName = pendingMap;
            AddonName = pendingAddon;
        }
        pendingMap = pendingAddon = "";
        awaitingStart = false;
    }

    public void EndMap()
    {
        MapName = AddonName = pendingMap = pendingAddon = "";
        awaitingStart = true;
    }
}
