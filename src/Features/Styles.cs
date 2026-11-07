using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory;
using FixVectorLeak;

namespace SharpTimer
{
    public partial class SharpTimer
    {
        public void setStyle(CCSPlayerController player, int style)
        {
            if (!BhopProfile.IsStyleAllowed(style)) return;
            if (!IsAllowedPlayer(player)) return;
            var t=playerTimers[player.Slot];
            BhopPractice(player,"style_changed");
            playerCheckpoints.Remove(player.Slot);
            t.SetRespawnPos=null;t.SetRespawnAng=null;
            SetNormalStyle(player);
            if(style==2)SetSideways(player);
            if(style==9)SetHalfSideways(player);
            BhopRestart(player);
            BhopSavePreferences(player);
        }

        public void SetNormalStyle(CCSPlayerController player)
        {
            // The generic Pawn handle can still be absent during connect/spawn.
            // Use the same valid CS player pawn as the connection handler.
            if (!playerTimers.TryGetValue(player.Slot, out var timer) ||
                player.PlayerPawn.Value is not { IsValid: true } pawn) return;
            timer.currentStyle = 0;
            timer.changedStyle = true;
            Schema.SetSchemaValue(pawn.Handle, "CBaseEntity", "m_flActualGravityScale", 1f);
        }

        public void SetLowGravity(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 1; // 1 = low-gravity
            Schema.SetSchemaValue(player!.Pawn.Value!.Handle, "CBaseEntity", "m_flActualGravityScale", 0.5f);
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetHighGravity(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 5; // 5 = high-gravity
            Schema.SetSchemaValue(player!.Pawn.Value!.Handle, "CBaseEntity", "m_flActualGravityScale", 1.5f);
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetSlowMo(CCSPlayerController player)
        {
            //playerTimers[player.Slot].currentStyle = ?; // ? = slowmo (its broken)
            //Schema.SetSchemaValue(player!.Pawn.Value!.Handle, "CBaseEntity", "m_flTimeScale", 0.5f);
            //Utilities.SetStateChanged(player!.Pawn.Value!, "CBaseEntity", "m_flTimeScale");
        }

        public void SetSideways(CCSPlayerController player)
        {
            playerTimers[player.Slot].currentStyle = 2; // 2 = sideways
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetHalfSideways(CCSPlayerController player)
        {
            playerTimers[player.Slot].currentStyle = 9; // 9 = halfsideways
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetFastForward(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 10; // 10 = fastforward
            playerTimers[player.Slot].changedStyle = true;
        }

        public void SetOnlyW(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 3; // 3 = only w
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetOnlyA(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 6; // 6 = only a
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetOnlyD(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 7; // 7 = only d
            playerTimers[player.Slot].changedStyle = true;
        }
        public void SetOnlyS(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 8; // 8 = only s
            playerTimers[player.Slot].changedStyle = true;
        }

        public void Set400Vel(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 4; // 4 = 400vel
            playerTimers[player.Slot].changedStyle = true;
        }
        
        public void SetParachute(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 11; // 11 = parachute
            playerTimers[player.Slot].changedStyle = true;
        }
        
        public void SetTAS(CCSPlayerController player)
        {
            if (BhopRecordsEnabled) return;
            playerTimers[player.Slot].currentStyle = 12; // 12 = TAS
            playerTimers[player.Slot].changedStyle = true;
        }

        public void SetVelocity(CCSPlayerController player, Vector_t currentVel, int desiredVel)
        {
            if(currentVel.X > desiredVel) player!.PlayerPawn.Value!.AbsVelocity.X = desiredVel;
            if(currentVel.X < -desiredVel) player!.PlayerPawn.Value!.AbsVelocity.X = -desiredVel;
            if(currentVel.Y > desiredVel) player!.PlayerPawn.Value!.AbsVelocity.Y = desiredVel;
            if(currentVel.Y < -desiredVel) player!.PlayerPawn.Value!.AbsVelocity.Y = -desiredVel;
            //do not cap z velocity
        }

        public void IncreaseVelocity(CCSPlayerController player)
        {
            var currentSpeedXY = Math.Round(player!.Pawn.Value!.AbsVelocity.Length2D());
            var targetSpeed = currentSpeedXY + 5;

            AdjustPlayerVelocity2D(player, (float)targetSpeed);
        }

        public string GetNamedStyle(int style)
        {
            switch(style)
            {
                case 0:
                    return "Normal";
                case 1:
                    return "Low Gravity";
                case 2:
                    return "Sideways";
                case 3:
                    return "OnlyW";
                case 4:
                    return "400vel";
                case 5:
                    return "High Gravity";
                case 6:
                    return "OnlyA";
                case 7:
                    return "OnlyD";
                case 8:
                    return "OnlyS";
                case 9:
                    return "Half Sideways";
                case 10:
                    return "Fast Forward";
                case 11:
                    return "Parachute";
                case 12:
                    return "TAS";
                default:
                    return "null";
            }
        }

        public double GetStyleMultiplier(int style, bool global = false)
        {
            if (global)
            {
                switch(style)
                {
                    case 0:
                        return 1;
                    case 1:
                        return 0.8;
                    case 2:
                        return 1.3;
                    case 3:
                        return 1.3;
                    case 4:
                        return 1.5;
                    case 5:
                        return 1;
                    case 6:
                        return 1.33;
                    case 7:
                        return 1.33;
                    case 8:
                        return 1.33;
                    case 9:
                        return 1.3;
                    case 10:
                        return 0.8;
                    case 11:
                        return 0.8;
                    case 12:
                        return 0.0;
                    default:
                        return 1;
                }
            }
            switch(style)
            {
                case 0:
                    return 1; // 1.0x for normal
                case 1:
                    return lowgravPointModifier; //1.1x for lowgrav
                case 2:
                    return sidewaysPointModifier; // 1.3x for sideways
                case 3:
                    return onlywPointModifier; // 1.33x for onlyw
                case 4:
                    return velPointModifier; // 1.5x for 400vel
                case 5:
                    return highgravPointModifier; // 1.3x for highgrav
                case 6:
                    return onlyaPointModifier; // 1.33x for onlya
                case 7:
                    return onlydPointModifier; // 1.33x for onlyd
                case 8:
                    return onlysPointModifier; // 1.33x for onlys
                case 9:
                    return halfSidewaysPointModifier; // 1.3x for halfsideways
                case 10:
                    return fastForwardPointModifier; // 1.3x for ff
                case 11:
                    return parachutePointModifier; // 0.8x for parachute
                case 12:
                    return tasPointModifier; // 0.0x for TAS
                default:
                    return 1;
            }
        }
    }
}