namespace SharpTimer;

// 4ill B0: one versioned physics profile; do not mix with upstream global records.
public static class BhopProfile
{
    public const float AirAccelerate = 1000f;
    public const float Accelerate = 5f;
    public const float Wishspeed = 30f;
    public const float Friction = 4f;
    public static bool IsStyleAllowed(int style) => style is 0 or 2 or 9;
    public static bool TryParseStyle(string input, out int style)
    {
        if (int.TryParse(input, out style)) return IsStyleAllowed(style);
        style = input.Trim().ToLowerInvariant() switch
        {
            "auto" or "default" or "normal" or "nrm" => 0,
            "sideways" or "sw" => 2,
            "half_sideways" or "halfsideways" or "hsw" => 9,
            _ => -1
        };
        return IsStyleAllowed(style);
    }
}
