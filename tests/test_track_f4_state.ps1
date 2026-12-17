#requires -Version 7.0
# F4: compare the actual cache declarations and logic against the frozen pre-move
# revision, then execute the real reset / repeat-input methods with small engine
# stand-ins. No Unity, framework compiler installation or disk output needed.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = '38454ccdb330697ac6c433d12ff0c0762404e3f3'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Plugin([string]$text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.Text -ceq 'EtgMultiplayerPlugin'
    })
    if ($found.Count -ne 1) { throw 'missing or duplicate plugin' }
    $found[0]
}
function Fields($type) {
    $type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.Text -notcontains 'const' -and $_.Modifiers.Text -notcontains 'static'
    }
}
function Layout($fields) {
    foreach ($field in $fields) {
        foreach ($v in $field.Declaration.Variables) {
            '{0}:{1}:{2}' -f ($field.Modifiers.Text -contains 'readonly'), $field.Declaration.Type, ($v.ToString() -replace '\r?\n\s*',' ')
        }
    }
}
function Project($plugin, $state) {
    foreach ($field in (Fields $plugin)) { $field.ToString() }
    if ($state) { $state.ToString() }
    foreach ($member in $plugin.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $member.Declaration.Variables[0].Identifier.Text -cin $constants) { $member.ToString() }
        if ($member.Identifier.Text -cin $methods) { $member.ToString() }
    }
}
$constants = @('ReplicaDiagSeconds','EnemyChildPendingSeconds','EnemyVfxPendingSeconds',
    'EnemyChildPendingMax','EnemyVfxPendingMax')
$methods = @(
    'ClearEnemyChildAnimator','ClearEnemyLaserSights','ClearEnemyVfx',
    'ClearReplicaStackViews','ClearEnemySubPartsState','QueueEnemyChildRecord',
    'QueueEnemyVfx','EnemyVfxHasPending','ReplicaLastSummary','GetEnemySubPartRecord',
    'HideEnemyLaser'
)
$paths = @(
    'Gameplay/Combat/EtgMultiplayerEnemyChildAnimator.cs',
    'Gameplay/Combat/EtgMultiplayerEnemyLaserSights.cs',
    'Presentation/EtgMultiplayerEnemyVfx.cs',
    'Presentation/EtgMultiplayerEnemyVisuals.cs',
    'Presentation/EtgMultiplayerEnemySubParts.cs'
)
$refs = @('childAnimState','laserState','vfxState','visualState','partsState')
$counts = @(38,15,35,30,22)
# External references, including tests and literal reflection, remain on the plugin.
$protected = @(
    'enemyChildPresentedSprites','hostEnemyLasers','enemyLaserViews',
    'enemyVfxQueue','enemyVfxPending','enemyVfxDying',
    'replicaTouchCalls','replicaTouchSkipHost','replicaTouchSkipNoBody',
    'enemySubPartsSentRecords','enemySubPartsReceived','enemySubPartsApplied',
    'enemySubPartsInvalid','enemySubPartsStaleSeq','enemySubPartsMissing',
    'enemySubPartsClipMissing','enemySubPartsAnimatorEnabled','enemySubPartsShadowApplied',
    'enemySubPartsSpriteMismatch','enemySubPartsPendingDropped','enemySubPartsResolveFailed'
)
$before = @()
$after = @()
$map = @{}
$net = 0
for ($i = 0; $i -lt $paths.Length; $i++) {
    $file = 'src/' + $paths[$i]
    $oldText = git -C $root show ($base + ':' + $file)
    if ($LASTEXITCODE) { throw "Cannot read baseline $base $file" }
    $old = Read-Plugin ($oldText -join [Environment]::NewLine)
    $new = Read-Plugin ([IO.File]::ReadAllText((Join-Path $root $file)))
    $name = [IO.Path]::GetFileNameWithoutExtension($file).Substring('EtgMultiplayer'.Length) + 'State'
    $ref = $refs[$i]
    $state = @($new.Members | Where-Object { $_.Identifier.Text -ceq $name })
    if ($state.Count -ne 1 -or ($state[0].Modifiers.Text -join ' ') -cne 'private sealed') {
        throw "State shape: $name"
    }
    $state = $state[0]
    $original = @(Fields $old)
    $outer = @(Fields $new)
    $inner = @(Fields $state)
    $names = @($inner.Declaration.Variables.Identifier.Text)
    $direct = @($outer.Declaration.Variables.Identifier.Text)
    $reference = @($outer | Where-Object { $_.ToString() -ceq "private readonly $name $ref = new $name();" })
    if ($reference.Count -ne 1 -or $inner.Count -ne $state.Members.Count -or $names.Count -ne $counts[$i]) {
        throw "Bad reference, non-field member or migration count: $name"
    }
    $left = @($outer | Where-Object { $_ -ne $reference[0] })
    $oldLayout = @(Layout $original)
    foreach ($id in $original.Declaration.Variables.Identifier.Text) {
        if (($id -cin $protected) -ne ($id -cin $direct)) { throw "Wrong migration boundary: $id" }
    }
    $expected = @($oldLayout | Where-Object { (($_ -split ':',3)[2] -split ' ')[0] -cin $names })
    $kept = @($oldLayout | Where-Object { $_ -cnotin $expected })
    if (($expected -join '|') -cne ((Layout $inner) -join '|') -or
        ($kept -join '|') -cne ((Layout $left) -join '|')) {
        Compare-Object $expected @(Layout $inner) | Out-String | Write-Host
        throw "Field type, initialization, order or readonly mismatch: $name"
    }
    # Includes every original method, property, nested type, static and constant,
    # not just the subset that is compiled below.
    $logic = @($old.Members | Where-Object { $_ -notin $original } | ForEach-Object ToString)
    $updated = @($new.Members | Where-Object { $_ -notin $outer -and $_ -ne $state } | ForEach-Object ToString)
    if ((($logic -join '|') -replace '\r\n',"`n") -cne (($updated -join '|').Replace("$ref.",'') -replace '\r\n',"`n")) { throw "Logic drift: $name" }
    $pattern = '\b(?:' + ($names -join '|') + ')\b'
    $newBody = $updated -join '|'
    foreach ($hit in [regex]::Matches($newBody,$pattern)) {
        $start = $hit.Index - $ref.Length - 1
        if ($start -lt 0 -or $newBody.Substring($start,$ref.Length + 1) -cne "$ref.") {
            throw "Unqualified field: $($hit.Value)"
        }
    }
    foreach ($n in $names) { $map[$n] = "$ref.$n" }
    $before += Project $old $null
    $after += Project $new $state
    $net += $oldLayout.Count - $direct.Count
    "$name direct=$($oldLayout.Count)->$($direct.Count) moved=$($names.Count)"
}
if ($net -ne 135) { throw "Net reduction $net" }

$fixtures = @'
    class Time { public static float unscaledTime = 3f; }
    class tk2dSpriteAnimator {} class tk2dBaseSprite {} class EnemyChildSlotTable {}
    class EnemyChildSlot {} class EnemyChildEntity {} class Gun {} class AIActor {}
    class EnemyChildAnimatorWire {
        public const int MaxRecords = 26;
        public struct Record { public ushort id; public byte slot; public uint seq; }
        public static bool IsNewer(uint a,uint b) { return a != b && (int)(a - b) > 0; }
    }
    class EnemyChildPending { public EnemyChildAnimatorWire.Record record; public float expiresAt; }
    void ForgetEnemyChildEntity(EnemyChildEntity e) {}
    class HostEnemyLaser {} class EnemyLaserTemplate {}
    class EnemyLaserWire { public class Replay { public int n; public void Clear() { n = 0; } } }
    class Renderer { public bool enabled = true; }
    class Sprite { public Renderer renderer = new Renderer(); public object gameObject = new object(); }
    class EnemyLaserView { public Sprite sprite = new Sprite(); }
    class EnemyVfxWire { public const int MaxRecords = 16; public struct Record { public ushort id; } }
    class EnemyVfxPending { public EnemyVfxWire.Record record; public float expiresAt; }
    class EnemyVfxDyingBody {} void EnemyVfxDropOverflow(EnemyVfxWire.Record r) { throw new Exception(); }
    class ReplicaStackView {} struct StatusLogSample {}
    class SubPartView {} class PendingSubPart {} class ToadieScepterView {}
    class EnemySubPartsWire { public class Record {} }
    static void Check(bool ok) { if (!ok) throw new Exception("F4 projection failed"); }
'@
$exercise = @'
    public string Run() {
        Check(replicaDiagTimer == 30f && replicaFirstWindowPending && replicaLastId == -1);
        Check(ReplicaLastSummary() == "none" && replicaLastGuid == "-" && replicaLastClip == "-");
        Check(enemyChildPending.Count == 0 && enemyLaserSequence == 0 && enemyVfxQueued == 0);
        var child = new EnemyChildAnimatorWire.Record { id = 2, slot = 1, seq = 9 };
        QueueEnemyChildRecord(child); QueueEnemyChildRecord(child);
        child.seq = 8; QueueEnemyChildRecord(child);
        Check(enemyChildPending[33].record.seq == 9 && enemyChildQueuedPending == 1);
        child.seq = 10; QueueEnemyChildRecord(child);
        Check(enemyChildPending[33].record.seq == 10 && enemyChildPending.Count == 1);
        enemyChildBatchSlots[0] = new EnemyChildSlot(); enemyChildQueued = 3;
        var view = new EnemyLaserView(); enemyLaserViews.Add(1, view);
        HideEnemyLaser(1); HideEnemyLaser(1); Check(!view.sprite.renderer.enabled);
        enemyLaserReplay.n = 5; enemyLaserSequence = 7; enemyLaserSampleTimer = 3f;
        var fx = new EnemyVfxWire.Record { id = 4 };
        QueueEnemyVfx(fx); QueueEnemyVfx(fx);
        Check(EnemyVfxHasPending(4) && !EnemyVfxHasPending(5) && enemyVfxQueued == 2);
        replicaStackViews.Add(1, new ReplicaStackView()); replicaStackPruneTimer = 1f;
        replicaLastId = 5; replicaLastFlags = 33; replicaLastGuid = "g"; replicaLastClip = "idle";
        string visual = ReplicaLastSummary(); Check(visual == ReplicaLastSummary());
        var part = GetEnemySubPartRecord(3);
        Check(Object.ReferenceEquals(part, GetEnemySubPartRecord(3)) && enemySubPartsBatch.Count == 4);
        enemySubPartsQueued = 7; enemySubPartsAppliedSeq.Add(3, 1); toadieScepterAppliedSeq.Add(3, 2);
        for (int i = 0; i < 2; i++) {
            ClearEnemyChildAnimator(); ClearEnemyLaserSights(); ClearEnemyVfx();
            ClearReplicaStackViews(); ClearEnemySubPartsState();
            Check(enemyChildPending.Count == 0 && enemyChildBatchSlots[0] == null && enemyChildQueued == 0);
            Check(enemyLaserViews.Count == 0 && enemyLaserReplay.n == 0 && enemyLaserSequence == 0 && enemyLaserSampleTimer == 0f);
            Check(!EnemyVfxHasPending(4) && enemyVfxQueued == 2 && enemyChildQueuedPending == 1);
            Check(replicaStackViews.Count == 0 && replicaStackPruneTimer == 0 && ReplicaLastSummary() == visual);
            Check(enemySubPartsBatch.Count == 0 && enemySubPartsQueued == 0 && enemySubPartsAppliedSeq.Count == 0 && toadieScepterAppliedSeq.Count == 0);
        }
        return visual + ":" + enemyVfxQueued + ":" + enemyChildQueuedPending;
    }
'@
$qualified = [regex]::Replace($exercise, ('\b(?:' + ($map.Keys -join '|') + ')\b'), { param($m) $map[$m.Value] })
$source = @"
using System;
using System.Collections.Generic;
namespace UnityEngine { class Object { public static void Destroy(object target) {} } }
public sealed class F4Before { $fixtures
$($before -join [Environment]::NewLine)
$exercise
}
public sealed class F4After { $fixtures
$($after -join [Environment]::NewLine)
$qualified
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue
$a = [F4Before]::new().Run()
$b = [F4After]::new().Run()
if ($a -cne $b -or $b -cne [F4After]::new().Run()) { throw 'Baseline or instance discrepancy' }
"F4 PASS: net=$net C#5 initial/repeated input/double reset/fresh instance, output=$b"
