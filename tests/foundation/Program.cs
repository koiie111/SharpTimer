using SharpTimer;
for (int id = -2; id <= 15; id++)
{
    bool expected = id is 0 or 2 or 9;
    if (BhopProfile.TryParseStyle(id.ToString(), out var actual) != expected ||
        (expected && actual != id)) throw new Exception($"style {id}");
}
foreach (var (alias, expected) in new[] { ("auto", 0), ("normal", 0), ("SW", 2), ("sideways", 2), ("hsw", 9), ("half_sideways", 9) })
    if (!BhopProfile.TryParseStyle(alias, out var actual) || actual != expected) throw new Exception(alias);
foreach (var alias in new[] { "tas", "lowgrav", "lg", "onlyw", "400vel", "scroll", "", "unknown", "2147483648" })
    if (BhopProfile.TryParseStyle(alias, out _)) throw new Exception(alias);
Console.WriteLine("PASS: style whitelist, aliases, invalid/overflow inputs");
