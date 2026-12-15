using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using SharpTimer.Bhop;

namespace SharpTimer;

public partial class SharpTimer
{
    const string BhopWorkshop = "3738112784";
    ContentSeal? bhopContent;
    ContentSeal? bhopLoadedContent;
    string bhopLoadedWorkshop = "";
    string bhopSpawnMap = "";
    readonly MapLoadIdentity bhopMapIdentity = new();
    string bhopIdentitySource = "unknown";
    ulong? bhopNativeAddonAtLoad;
    LoadedRules? bhopLoadedRules;
    string bhopRulesReason = "loaded_context_unknown";
    static readonly string[] BhopPhysicsCvars = [
        "sv_airaccelerate", "sv_enablebunnyhopping", "sv_autobunnyhopping", "sv_falldamage_scale",
        "sv_staminajumpcost", "sv_staminalandcost", "sv_timebetweenducks", "sv_staminarecoveryrate",
        "sv_staminamax", "sv_ladder_scale_speed", "sv_jump_impulse", "sv_friction",
        "sv_accelerate_use_weapon_speed", "sv_accelerate", "sv_maxvelocity", "sv_air_max_wishspeed",
        "sv_gravity", "sv_standable_normal", "sv_wateraccelerate", "sv_subtick_movement_view_angles"];

    void InitializeBhopContext()
    {
        // Pinned B0 Linux engine Workshop cache, NOT a caller-supplied hash/path
        // and NOT WorkShop_iD (upstream's name-based web lookup).
        var directory = Path.Combine(Server.GameDirectory, "bin", "linuxsteamrt64",
            "steamapps", "workshop", "content", "730", BhopWorkshop);
        _ = Task.Run(() =>
        {
            var seal = ContentSeal.Prepare(directory);
            // Also dispose if unload happens before the queued game callback is
            // pumped. Cancellation registration owns the watcher's lifetime.
            bhopStop.Token.Register(() => seal?.Dispose());
            bhopMain.Enqueue(() => { if (bhopStop.IsCancellationRequested) seal?.Dispose(); else bhopContent = seal; });
        });
        RegisterEventHandler<EventServerSpawn>((ev, info) =>
        {
            // Engine event, not host_workshop_map (which can describe a request).
            // Unknown/non-numeric addon identity stays closed; never guess by name.
            bhopMapIdentity.ObserveSpawn(ev.Mapname, ev.Addonname);
            BhopApplyMapIdentity();
            BhopCheckContext();
            return HookResult.Continue;
        });
    }
    void BhopBindContentAtLoad()
    {
        bhopMapIdentity.BeginMap(Server.MapName);
        BhopApplyMapIdentity();
        // CSS OnMapStart is the native StartupServer post-hook. Capture once here;
        // a later filesystem result or a hot reload cannot certify an old load.
        bhopNativeAddonAtLoad = BhopReadNativeAddon();
        if (bhopNativeAddonAtLoad is ulong addon)
        {
            bhopSpawnMap = Server.MapName;
            bhopLoadedWorkshop = addon.ToString() == BhopWorkshop ? BhopWorkshop : "";
            bhopIdentitySource = "native_getaddon_map_start";
        }
        // Only an already computed seal can witness the bytes at load. A worker
        // completing after this event cannot certify this map retroactively.
        bhopLoadedContent = bhopContent?.Hash != null ? bhopContent : null;
    }
    void BhopApplyMapIdentity()
    {
        bhopSpawnMap = bhopMapIdentity.MapName;
        bhopLoadedWorkshop = bhopMapIdentity.AddonName == BhopWorkshop ? bhopMapIdentity.AddonName : "";
        bhopIdentitySource = bhopLoadedWorkshop.Length == 0 ? "unknown" : "server_spawn";
    }
    LoadedRules? BhopCaptureLoaded()
    {
        if (bhopLoadedContent?.Hash is not string content || bhopSpawnMap != Server.MapName ||
            bhopLoadedWorkshop.Length == 0) return null;
        try
        {
            var cvars = BhopPhysicsCvars.Select(name => new { name, value = ConVar.Find(name)?.StringValue }).ToArray();
            if (cvars.Any(c => c.value == null)) return null;
            // Effective zone fields, not the JSON file's alleged hash. Native
            // trigger bounds/position and the actual checkpoint/stage bindings
            // participate too. Enumeration is strictly on the game thread.
            var triggers = Utilities.FindAllEntitiesByDesignerName<CBaseTrigger>("trigger_multiple")
                .Where(e => e.IsValid).Select(e => new {
                    name = e.Entity?.Name, origin = e.AbsOrigin == null ? null : new[] { e.AbsOrigin.X, e.AbsOrigin.Y, e.AbsOrigin.Z },
                    angles = e.AbsRotation == null ? null : new[] { e.AbsRotation.X, e.AbsRotation.Y, e.AbsRotation.Z },
                    mins = e.Collision == null ? null : new[] { e.Collision.Mins.X, e.Collision.Mins.Y, e.Collision.Mins.Z },
                    maxs = e.Collision == null ? null : new[] { e.Collision.Maxs.X, e.Collision.Maxs.Y, e.Collision.Maxs.Z },
                    stage = stageTriggers.GetValueOrDefault(e.Handle), checkpoint = cpTriggers.GetValueOrDefault(e.Handle)
                }).OrderBy(e => e.name, StringComparer.Ordinal).ThenBy(e => RulesContext.Hash(e), StringComparer.Ordinal).ToArray();
            if (triggers.Any(e => e.origin == null || e.angles == null || e.mins == null || e.maxs == null)) return null;
            if (useTriggers && (!triggers.Any(e => e.name == currentMapStartTrigger) || !triggers.Any(e => e.name == currentMapEndTrigger))) return null;
            if (!useTriggers && (currentMapStartC1.Equals(new FixVectorLeak.Vector_t()) || currentMapStartC2.Equals(new FixVectorLeak.Vector_t()) ||
                currentMapEndC1.Equals(new FixVectorLeak.Vector_t()) || currentMapEndC2.Equals(new FixVectorLeak.Vector_t()))) return null;
            var zones = RulesContext.Hash(new { schema = 1, useTriggers, useTriggersAndFakeZones, currentMapStartTrigger, currentMapEndTrigger,
                start1 = new[] { currentMapStartC1.X, currentMapStartC1.Y, currentMapStartC1.Z },
                start2 = new[] { currentMapStartC2.X, currentMapStartC2.Y, currentMapStartC2.Z },
                end1 = new[] { currentMapEndC1.X, currentMapEndC1.Y, currentMapEndC1.Z },
                end2 = new[] { currentMapEndC2.X, currentMapEndC2.Y, currentMapEndC2.Z },
                fakeTriggerHeight, Box3DZones, useStageTriggers, useCheckpointTriggers, useCheckpointVerification,
                stageTriggerCount, cpTriggerCount, currentMapOverrideStageRequirement, triggers });
            var physics = RulesContext.Hash(new { schema = 1, cvars, maxStartingSpeedEnabled, maxStartingSpeed, use2DSpeed,
                forcePlayerSpeedEnabled, forcedPlayerSpeed, resetTriggerTeleportSpeedEnabled, startzoneSingleJumpEnabled,
                removeCrouchFatigueEnabled, bhopBlockTime, currentMapOverrideDisableTelehop, currentMapOverrideMaxSpeedLimit });
            return new(Server.MapName, bhopLoadedWorkshop, content, zones, physics,
                (long)Math.Round(Server.TickInterval * 1_000_000_000d), bhopGeneration);
        }
        catch { return null; }
    }
    void BhopCheckContext()
    {
        bhopLoadedRules = BhopCaptureLoaded();
        var reason = RulesContext.Mismatch(bhopAdmission, bhopLoadedRules);
        if (reason == null && !BhopReplayBotReady) reason = "replay_bot_unavailable";
        if (reason == null && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - bhopAdmissionFetched > 15000) reason = "admission_stale";
        var next = reason ?? "verified";
        if (next != bhopRulesReason) { bhopRulesReason = next; Utils.LogError($"BHOP rules={next}"); }
        foreach (var pair in playerTimers)
        {
            var rules = pair.Value.BhopRules;
            if (rules == null || (reason == null && rules.Loaded == bhopLoadedRules &&
                rules.Admission.CourseRevisionId == bhopAdmission?.CourseRevisionId)) continue;
            // Latch the same loss of eligibility in the timer, recorder and HUD.
            if (connectedPlayers.TryGetValue(pair.Key, out var p) && p.IsValid && !p.IsBot)
            {
                BhopPractice(p, reason ?? "course_changed");
                Utils.PrintToChat(p, "BHOP: условия карты изменились — попытка переведена в тренировку");
            }
            else pair.Value.BhopRules = null;
        }
    }
}
