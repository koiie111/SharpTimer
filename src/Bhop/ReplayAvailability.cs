namespace SharpTimer.Bhop;

// Never cache readiness: failed resolution and a stopped native helper close admission.
public static class ReplayAvailability
{
    public static bool Available(Func<Func<bool>?> resolve)
    {
        try { return resolve()?.Invoke() == true; }
        catch { return false; }
    }
}
