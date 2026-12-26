#requires -Version 7.0
# Exercise flash baselines and status VFX retirement across enemy replica lifetimes.
$ErrorActionPreference = 'Stop'

foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}

$sourcePath = Join-Path $PSScriptRoot '../../../src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$source = Get-Content -LiteralPath $sourcePath -Raw
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
$errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw "lifecycle syntax: $($errors -join [Environment]::NewLine)" }

$methods = @($tree.GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$ghost = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'TickEnemyGhosts' })
$remove = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'HandleEnemyRemove' })
if ($ghost.Count -ne 1 -or $remove.Count -ne 1) { throw 'enemy lifecycle methods are missing or duplicated' }

$cleanup = @($ghost[0].Body.DescendantNodes() |
    Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
        $_.ToString() -match 'gone\.Count'
    })
if ($cleanup.Count -ne 1) { throw "expected one stale-enemy cleanup loop, found $($cleanup.Count)" }

$explicitRemove = $remove[0].Body.ToFullString()
if (!$explicitRemove.Contains('DropEnemyStatusVfx(id);')) {
    throw 'explicit enemy removal no longer uses status VFX cleanup'
}

$statusPath = Join-Path (Split-Path $sourcePath) 'EtgMultiplayerEnemyStatus.cs'
$status = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Content $statusPath -Raw), $options)
$flashMethods = $status.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -in 'ReceiveEnemyFlashSequence', 'DropEnemyFlash'
}

# Run the production retirement loop and flash logic, substituting only their surroundings.
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
public class EnemyStatusRetirement {
    class AIActor {}
    class EnemyFlashState {
        public float elapsed;
        public bool firstFrame;
        public int hitCollider;
    }
    class Counters { public int enemyStatusFlashStarted; }
    readonly Counters enemyStatusState = new Counters();
    readonly Dictionary<int, byte> enemyFlashSeqSeen = new Dictionary<int, byte>();
    readonly Dictionary<int, EnemyFlashState> enemyFlashByEntity = new Dictionary<int, EnemyFlashState>();
    readonly HashSet<int> vfx = new HashSet<int> { 1, 2, 3 };
    readonly HashSet<int> live = new HashSet<int> { 1, 2, 3 };
    int restored;
    void RestoreEnemyFlash(AIActor actor, EnemyFlashState flash) { restored++; }
    void DropEnemyStatusVfx(int id) { vfx.Remove(id); }
    void DropEnemyLaser(int id) {}
    void DropMeduziRoot(int id) {}
    void DropBossActorVisual(int id) {}
    void RestoreLichCosmic(int id) {}
    void DropMimicBeam(int id) {}
    void DropDaggerReticles(int id) {}
    void DropTreadnaughtPresentation(int id) {}
    void DropBeholsterCharge(int id) {}
    void DropBossChildren(int id, bool dropFrame) {}
    void RemoveSpectreView(int id) {}
    void DropReplicaBodyParts(int id) {}
    void DropClientSpecialEnemyReplica(int id) {}
    void RemoveEnemyState(int id) {
        if (vfx.Contains(id)) throw new Exception("status VFX still present at state removal");
        live.Remove(id);
    }
    $($flashMethods -join "`n")
    public void Run() {
        ReceiveEnemyFlashSequence(1, 7); // Baseline only, no animation for TickEnemyFlash to visit.
        ReceiveEnemyFlashSequence(2, 4);
        ReceiveEnemyFlashSequence(2, 5);
        ReceiveEnemyFlashSequence(3, 255);
        var gone = new List<int> { 1, 2 };
        $($cleanup[0].ToString())
        if (!live.SetEquals(new[] { 3 }) || !vfx.SetEquals(live))
            throw new Exception("retirement affected the wrong enemies");
        ReceiveEnemyFlashSequence(1, 10);
        if (enemyStatusState.enemyStatusFlashStarted != 1)
            throw new Exception("first snapshot after timeout replayed historical hits");
        if (restored != 1 || enemyFlashByEntity.ContainsKey(2))
            throw new Exception("active flash was not released");
        ReceiveEnemyFlashSequence(1, 11);
        ReceiveEnemyFlashSequence(3, 0);
        if (enemyStatusState.enemyStatusFlashStarted != 3)
            throw new Exception("new hit or surviving enemy sequence wrap was lost");
    }
}
"@
[EnemyStatusRetirement]::new().Run()
'ENEMY-TIMEOUT-STATUS-VFX PASS: retirement order, flash release, fresh baseline and surviving enemy wrap'
