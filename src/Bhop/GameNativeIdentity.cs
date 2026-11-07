using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;

namespace SharpTimer;

public partial class SharpTimer
{
    MemoryFunctionWithReturn<ulong>? bhopNativeGetAddon;
    bool bhopNativeGetAddonBound;

    ulong? BhopReadNativeAddon()
    {
        if (!OperatingSystem.IsLinux()) return null; // native acceptance is pinned to Linux
        try
        {
            if (!bhopNativeGetAddonBound)
            {
                bhopNativeGetAddonBound = true;
                // The same no-argument uint64 engine function used by MAM1.7.3's
                // Hook_ScriptGetAddon. Reads the current map addon, not host_workshop_map.
                // ABI: Source2ZE/MultiAddonManager v1.7.3 src/multiaddonmanager.cpp.
                // Pattern: untrustedmodders/plugify-plugin-s2sdk assets/gamedata.jsonc,
                // ScriptGetAddon; checked unique on the pinned build before deployment.
                bhopNativeGetAddon = new(GameData.GetSignature("BhopGetLoadedAddon"));
            }
            return bhopNativeGetAddon?.Invoke();
        }
        catch
        {
            bhopNativeGetAddon = null;
            return null; // no signature/native read: no invented Workshop identity
        }
    }
}
