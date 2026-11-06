from pathlib import Path
src = Path(__file__).resolve().parents[2] / "src"
s = next(p.read_text(encoding='utf-8-sig') for p in src.rglob("*.cs") if "private void ADtimerServerRecord()" in p.read_text(encoding='utf-8-sig'))
start = s.index("    private void ADtimerServerRecord()")
brace = s.index("{", start)
depth = 1
end = brace + 1
while depth:
    depth += (s[end] == "{") - (s[end] == "}")
    end += 1
Path(__file__).with_name("ActualAd.cs").write_text("using CounterStrikeSharp.API; using CounterStrikeSharp.API.Modules.Timers; namespace SharpTimer; public partial class SharpTimer {" + s[start:end] + "}")
