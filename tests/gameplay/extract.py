from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[2]
def method(source, signature):
    a = source.index(signature)
    b = source.index('{', a)
    depth = 1
    end = b + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[a:end]

pin = 'deaf86087389e76178730607e3a26c7ac82bdeef'
def upstream(path):
    return subprocess.check_output(['git','show',pin+':'+path],cwd=root).decode('utf-8-sig')
arithmetic = upstream('src/Features/Points.cs').replace('namespace SharpTimer','namespace Pinned')
serializer = method(upstream('src/Features/ReplayUtils.cs'),'public string SerializeFrameToBinaryString')
native = (root/'src/Bhop/GamePractice.cs').read_text(encoding='utf-8')
methods = '\n'.join(method(native,s) for s in [
    'void BhopPractice(', 'bool BhopCheckPawn(', 'bool BhopObservePlayer(', 'void BhopMapTeleport(',
    'bool BhopCheckpointGate(', 'bool BhopCheckpointValid('])
cleanup = method((root/'src/Bhop/GameReplays.cs').read_text(encoding='utf-8'),'async Task BhopCleanup(')
header = 'using CounterStrikeSharp.API;\nusing CounterStrikeSharp.API.Core;\nusing CounterStrikeSharp.API.Modules.Utils;\nusing CounterStrikeSharp.API.Modules.Entities.Constants;\nusing System.Text;\n'
(Path(__file__).parent/'Extracted.cs').write_text(header + arithmetic + '\nnamespace Pinned { public partial class SharpTimer { '+serializer+' } }\nnamespace SharpTimer { public partial class NativeAdapter { '+methods+' } public partial class CleanupAdapter { '+cleanup+' } }',encoding='utf-8')
