$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$p = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../src') -Domain Projectiles
$w = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs')
function Extract($src, $begin, $end) {
    $i = $src.IndexOf($begin)
    $j = $src.IndexOf($end, $i)
    if ($i -lt 0 -or $j -le $i) { throw "Missing $begin or $end" }
    $src.Substring($i, $j-$i)
}
$fast = Extract $p 'private bool TryFindEnemyActor(' 'private void ObserveEnemyShooter('
$slow = Extract $p 'private bool ScanProjectileOwner(' 'private string ResourceGuidFor('
$world = Extract $w 'private sealed class EnemyActorIdentity' 'private bool TryGetEnemyStateByActor('
$lookup = Extract $w 'private bool TryGetEnemyStateByActor(' 'return enemyStatesByActor.TryGetValue(actor, out state);'
$lookup += 'return enemyStatesByActor.TryGetValue(actor, out state);'
$lookup += '        }'
$lookup = $lookup.Replace('return enemyStatesByActor.TryGetValue', 'probes++; return enemyStatesByActor.TryGetValue')
$slow = $slow.Replace('if (entry.Value.actor == actor', 'if (++fallbackChecks > 0 && entry.Value.actor == actor')
$stub = @'
using System;
using System.Collections.Generic;
public class OwnerProbe {
    class AIActor {}
    class EnemyState { public AIActor actor; public ushort wireId; public int floor; }
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    int hostFloorCounter = 1, probes, fallbackChecks, comparisons;
    bool sessionStarted = true;
'@
$cases = @'
    void Compare(AIActor actor) {
        int expected = -1, actual;
        foreach (KeyValuePair<int, EnemyState> pair in enemyStates) {
            comparisons++;
            if (pair.Value.actor == actor && (!sessionStarted || pair.Value.floor == hostFloorCounter)) {
                expected = pair.Key;
                break;
            }
        }
        if (TryFindEnemyActor(actor, out actual) != (expected != -1) || actual != expected)
            throw new Exception("Expected " + expected + ", got " + actual);
    }
    public string Run() {
        AIActor[] actors = new AIActor[80];
        for (int i=0; i<80; ++i) {
            actors[i] = new AIActor();
            BindEnemyState(i, new EnemyState { actor=actors[i], floor=1 });
        }
        for (int i=0; i<10000; ++i) Compare(actors[i%80]);
        if (comparisons!=405000 || probes!=10000 || fallbackChecks!=0)
            throw new Exception("Fast path counts: "+comparisons+"/"+probes+"/"+fallbackChecks);
        string report = comparisons+" linear comparisons -> "+probes+" actor probes, "+fallbackChecks+" fallback comparisons";
        Compare(null); Compare(new AIActor());
        EnemyState first = enemyStates[0];
        first.floor=2; Compare(actors[0]);
        sessionStarted=false; Compare(actors[0]); sessionStarted=true;
        first.floor=1;
        AIActor replacement = new AIActor();
        RebindEnemyActor(first,replacement);
        Compare(actors[0]); Compare(replacement);
        enemyStatesByActor[replacement]=enemyStates[1]; Compare(replacement);
        enemyStatesByActor.Remove(replacement); Compare(replacement);
        RebindEnemyActor(first,replacement);
        BindEnemyState(81,new EnemyState {actor=replacement, floor=1});
        Compare(replacement);
        RemoveEnemyState(81); Compare(replacement);
        RebindEnemyActor(first,null); Compare(null); Compare(replacement);
        ClearEnemyStates(); Compare(null);
        return "PASS found/missing/null/floor/rebind/stale/absent/duplicate; 80 enemies x 10000: "+report;
    }
}
'@
Add-Type -TypeDefinition (($stub,$world,$lookup,$fast,$slow,$cases) -join "`n")
[OwnerProbe]::new().Run()
