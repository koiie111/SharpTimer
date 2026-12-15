namespace SharpTimer.Bhop;

internal enum IdleAction { None, Warn, Spectate, Kick }

// Owned by one player session. Only spectators moved by this policy are on its kick clock.
internal sealed class IdleState
{
    long ticks;
    bool moved;
    float pitch, yaw;
    ulong buttons;

    public IdleAction Update(int seconds, bool spectator, bool alive, bool moving,
                             ulong input, float x, float y)
    {
        bool changed = input != buttons || pitch != x || yaw != y;
        (buttons, pitch, yaw) = (input, x, y);
        long limit = seconds * 64L; // BHOP course is fixed at 64 ticks/s
        if (seconds <= 0 || (!spectator && !alive))
        {
            Reset();
            return IdleAction.None;
        }
        if (spectator)
        {
            if (!moved) { ticks = 0; return IdleAction.None; }
            if (changed) ticks = 0;
            if (++ticks >= limit * 2)
            {
                Reset();
                return IdleAction.Kick;
            }
            return IdleAction.None;
        }
        if (moved || moving || changed)
        {
            Reset();
            return IdleAction.None;
        }
        if (++ticks >= limit)
        {
            moved = true;
            ticks = 0;
            return IdleAction.Spectate;
        }
        return ticks == limit * 3 / 4 ? IdleAction.Warn : IdleAction.None;
    }

    public void Reset() { ticks = 0; moved = false; }
}
