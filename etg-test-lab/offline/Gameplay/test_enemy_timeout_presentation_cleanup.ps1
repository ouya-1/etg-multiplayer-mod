#requires -Version 7.0
# Timeout retirement must release every per-enemy presentation ledger before the
# replica state is removed.  The fixture executes the production retirement loop.
param([string]$Baseline)
$ErrorActionPreference = 'Stop'

foreach ($dll in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$relative = 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
if ($Baseline) {
    $source = (git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $root show "${Baseline}:$relative") -join "`n"
    if ($LASTEXITCODE) { throw "Missing ${Baseline}:$relative" }
} else {
    $source = Get-Content -LiteralPath (Join-Path $root $relative) -Raw
}

$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
$errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw "lifecycle syntax: $($errors -join [Environment]::NewLine)" }

$methods = @($tree.GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$ghost = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'TickEnemyGhosts' })
if ($ghost.Count -ne 1) { throw 'enemy lifecycle TickEnemyGhosts is missing or duplicated' }
$cleanup = @($ghost[0].Body.DescendantNodes() |
    Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
        $_.ToString() -match 'gone\.Count'
    })
if ($cleanup.Count -ne 1) { throw "expected one stale-enemy cleanup loop, found $($cleanup.Count)" }

$cleanupText = $cleanup[0].ToString()
$required = @(
    'DropEnemyFlash(gone[i], null);',
    'DropEnemyStatusVfx(gone[i]);',
    'DropEnemyLaser(gone[i]);',
    'DropMeduziRoot(gone[i]);',
    'DropBossActorVisual(gone[i]);',
    'RestoreLichCosmic(gone[i]);',
    'DropMimicBeam(gone[i]);',
    'DropDaggerReticles(gone[i]);',
    'DropTreadnaughtPresentation(gone[i]);',
    'DropBeholsterCharge(gone[i]);',
    'DropBossChildren(gone[i], true);',
    'RemoveSpectreView(gone[i]);',
    'RemoveEnemyState(gone[i]);'
)
foreach ($call in $required) {
    if (!$cleanupText.Contains($call)) { throw "RED: timeout cleanup is missing $call" }
}

$fixture = @"
using System;
using System.Collections.Generic;
public sealed class EnemyTimeoutCleanupProbe
{
    private readonly HashSet<int> live = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> flash = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> status = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> laser = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> meduzi = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> bossActor = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> lich = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> mimic = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> dagger = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> treadnaught = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> beholster = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> children = new HashSet<int> { 1, 2, 3 };
    private readonly HashSet<int> spectre = new HashSet<int> { 1, 2, 3 };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private void DropEnemyFlash(int id, object actor) { flash.Remove(id); }
    private void DropEnemyStatusVfx(int id) { status.Remove(id); }
    private void DropEnemyLaser(int id) { laser.Remove(id); }
    private void DropMeduziRoot(int id) { meduzi.Remove(id); }
    private void DropBossActorVisual(int id) { bossActor.Remove(id); }
    private void RestoreLichCosmic(int id) { lich.Remove(id); }
    private void DropMimicBeam(int id) { mimic.Remove(id); }
    private void DropDaggerReticles(int id) { dagger.Remove(id); }
    private void DropTreadnaughtPresentation(int id) { treadnaught.Remove(id); }
    private void DropBeholsterCharge(int id) { beholster.Remove(id); }
    private void DropBossChildren(int id, bool dropFrame) { children.Remove(id); }
    private void RemoveSpectreView(int id) { spectre.Remove(id); }
    private void DropReplicaBodyParts(int id) { }
    private void DropClientSpecialEnemyReplica(int id) { }
    private void RemoveEnemyState(int id)
    {
        Check(!ContainsAnyLedger(id), "per-enemy presentation state survived until enemy state removal: " + id);
        live.Remove(id);
    }

    private bool ContainsAnyLedger(int id)
    {
        return flash.Contains(id) || status.Contains(id) || laser.Contains(id)
            || meduzi.Contains(id) || bossActor.Contains(id) || lich.Contains(id)
            || mimic.Contains(id) || dagger.Contains(id) || treadnaught.Contains(id)
            || beholster.Contains(id) || children.Contains(id) || spectre.Contains(id);
    }

    public void Run()
    {
        var gone = new List<int> { 1, 2 };
        CLEANUP
        Check(live.SetEquals(new[] { 3 }), "timeout retirement removed a surviving enemy");
        Check(!ContainsAnyLedger(1) && !ContainsAnyLedger(2), "timeout retirement left an old per-enemy ledger");
        Check(ContainsAnyLedger(3), "timeout retirement cleared an unrelated enemy");
    }
}
"@
$fixture = $fixture.Replace('CLEANUP', $cleanupText)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture
[EnemyTimeoutCleanupProbe]::new().Run()
'ENEMY-TIMEOUT-PRESENTATION PASS: all per-enemy ledgers release before state removal'
