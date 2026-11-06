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

# Link the actual native observer/restart methods alongside actual GameRecords gates.
def method(text, signature):
    start=text.index(signature); brace=text.index('{',start); depth=1; end=brace+1
    while depth:
        depth+=(text[end]=='{')-(text[end]=='}'); end+=1
    return text[start:end]
practice=(src/'Bhop/GamePractice.cs').read_text(encoding='utf-8-sig')
methods='\n'.join(method(practice,x) for x in ['void BhopPractice(', 'bool BhopCheckPawn(', 'bool BhopObservePlayer(', 'void BhopMapTeleport(', 'bool BhopPlayable(', 'void BhopRestart('])
Path(__file__).with_name('ActualPractice.cs').write_text('using CounterStrikeSharp.API; using CounterStrikeSharp.API.Core; using CounterStrikeSharp.API.Modules.Utils; using CounterStrikeSharp.API.Modules.Entities.Constants; using SharpTimer.Bhop; using FixVectorLeak; namespace SharpTimer; public partial class SharpTimer {'+methods+'}',encoding='utf-8')
