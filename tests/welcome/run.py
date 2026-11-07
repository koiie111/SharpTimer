"""Compile the actual welcome method with console-only stubs; no native acceptance."""
from pathlib import Path
import argparse,subprocess
p=argparse.ArgumentParser();p.add_argument('--out',type=Path,required=True);a=p.parse_args();root=Path(__file__).resolve().parents[2];out=a.out.resolve();assert not out.exists();assert root not in out.parents;out.mkdir(parents=True)
for n in ['Program.cs','Welcome.csproj']:(out/n).write_bytes(Path(__file__).with_name(n).read_bytes())
text=(root/'src/Player/PlayerUtils.cs').read_text(encoding='utf-8');start=text.index('        public void PrintAllEnabledCommands(');end=text.index('        public void ForcePlayerSpeed(',start);method=text[start:end].replace('CCSPlayerController','Player');(out/'Actual.cs').write_text('namespace SharpTimer {public partial class SharpTimer {\n'+method+'\n}}',encoding='utf-8')
subprocess.run(['dotnet','run','--project',str(out/'Welcome.csproj'),'-c','Release','--nologo'],check=True)
