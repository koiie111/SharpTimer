using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Modules.Memory;
using System.Runtime.InteropServices;

namespace SharpTimer;

public partial class SharpTimer
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate ulong LoadedAddonReader();
    LoadedAddonReader? bhopNativeGetAddon;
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
                // MAM already detours the first bytes. The unchanged body starts
                // 17 bytes after entry (verified on the pinned Linux binary).
                var body = NativeAPI.FindSignature(Addresses.ServerPath, GameData.GetSignature("BhopGetLoadedAddonBody"));
                if (body == IntPtr.Zero) return null;
                var entry = body - 17;
                var first = Marshal.ReadByte(entry);
                if (first != 0x55 && first != 0xE9 && first != 0xFF) return null;
                bhopNativeGetAddon = Marshal.GetDelegateForFunctionPointer<LoadedAddonReader>(entry);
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
