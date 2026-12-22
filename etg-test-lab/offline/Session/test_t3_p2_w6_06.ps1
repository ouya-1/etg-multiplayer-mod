#requires -Version 7.0
# #2695: all product sources; only this actual owner and a scalar harness are emitted in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
function Check([bool]$ok,[string]$why) { if (!$ok) { throw $why } }
$owner = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PlayerShotLifecycleCountersCore'
$p = 'EtgMultiplayer.EtgMultiplayerPlugin'
$h = 'playerShotLifecycleCounters'
$f = Get-TestMember -Index $index -Id "F:$p.$h"
Check ($f.Node.Modifiers.ToString() -ceq 'private readonly' -and $f.Node.Declaration.Type.ToString() -ceq $owner.Name -and $f.Node.Declaration.Variables[0].Initializer.Value.ToString() -ceq 'new PlayerShotLifecycleCountersCore()') 'per-plugin owner lifetime'
$view = Get-TestMember -Index $index -Id "P:$p.teammateShotsEnded"
Check ($view.Node.Modifiers.ToString() -ceq 'private' -and $view.Node.Type.ToString() -ceq 'long' -and $view.Node.AccessorList.Accessors.Count -eq 1 -and $view.Node.AccessorList.Accessors[0].Keyword.Text -ceq 'get' -and $view.Node.AccessorList.Accessors[0].Body.Statements[0].ToString() -ceq "return $h.EndedCount;") 'exact logging view'
$names = 'nextPlayerShotId','playerShotTimer','teammateShotsEnded'
$types = 'uint','float','long'
$views = 'CurrentId','SnapshotDelay','EndedCount'
$fields = @($owner.Node.Members | Where-Object { $_.Kind().ToString() -ceq 'FieldDeclaration' })
Check ($fields.Count -eq 3) 'unexpected owner storage'
for ($i=0;$i -lt $names.Count;$i++) {
    $m = Get-TestMember -Index $index -Id ("F:EtgMultiplayer.PlayerShotLifecycleCountersCore." + $names[$i])
    Check ($m.Node.Modifiers.ToString() -ceq 'private' -and $m.Node.Declaration.Type.ToString() -ceq $types[$i] -and !$m.Node.Declaration.Variables[0].Initializer) "scalar declaration $($names[$i])"
}
foreach ($m in $owner.Node.Members) {
    if ($m.Kind().ToString() -ceq 'FieldDeclaration') { continue }
    if ($m.Kind().ToString() -ceq 'PropertyDeclaration') {
        Check ($m.Type.ToString() -cin $types -and $m.AccessorList.Accessors.Count -eq 1 -and $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "mutable property $m"
    } else {
        Check ($m.Kind().ToString() -ceq 'MethodDeclaration' -and $m.ReturnType.ToString() -cin @('void','uint') -and @($m.ParameterList.Parameters | Where-Object { $_.Type.ToString() -cnotin @('uint','float','int') -or $_.Modifiers.Count }).Count -eq 0) "mutable API $m"
    }
}
# Fail closed for any old storage use other than the one legitimate outside diagnostic read.
# Also reject writes/ref/out to the owner's read-only scalar views, even in broken C#.
function Leaks($tree) {
    if ($tree.ToString() -cnotmatch 'nextPlayerShotId|playerShotTimer|teammateShotsEnded|CurrentId|SnapshotDelay|EndedCount|\\[uU]') { return }
    $r=$tree.GetRoot()
    if ($r.ContainsDirectives) {
        foreach ($tr in $r.DescendantTrivia()) {
            if ($tr.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) {
                foreach ($token in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($tr.ToString())) {
                    if ($token.ValueText -cin $names) { "unchecked disabled target $($tree.FilePath)"; break }
                }
            }
        }
    }
    foreach ($t in $r.DescendantTokens()) {
        $n=$t.Parent; $s=$t.ValueText
        if ($s -cnotin $names -and $s -cnotin $views) { continue }
        if ($tree.FilePath -ceq $owner.Path -and $owner.Node.Span.Contains($t.Span)) { continue }
        if ($n.Kind().ToString() -ceq 'PropertyDeclaration' -and $tree.FilePath -ceq $view.Path -and $view.Node.Span.Equals($n.Span)) { continue }
        if ($s -cin $names -and !($s -ceq 'teammateShotsEnded' -and [IO.Path]::GetFileName($tree.FilePath) -ceq 'EtgMultiplayerPerfSwitches.cs' -and $n.Kind().ToString() -ceq 'IdentifierName')) { "outside storage/reference $s in $($tree.FilePath)"; continue }
        if ($n.Kind().ToString() -cne 'IdentifierName') { continue }
        while ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $n.Parent.Name.Span.Equals($n.Span))) { $n=$n.Parent }
        $q=$n.Parent
        if (($q -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $q.Left.Span.Equals($n.Span)) -or ($q -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $q.RefKindKeyword.Text -cin @('ref','out','in')) -or $q.Kind().ToString() -cin @('PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression','RefExpression','MakeRefExpression','AddressOfExpression')) { "outside write/ref/out: $q" }
    }
}
$bad=@(foreach ($tree in $index.Compilation.SyntaxTrees) { Leaks $tree })
Check (!$bad.Count) ($bad -join '; ')
$negative='z.@nextPlayerShotId = 3;', 'z.CurrentId++;','F(ref z.SnapshotDelay);','F(out z.EndedCount);','z.teammateShotsEnded += 2;'
foreach ($x in $negative) {
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class X { void Test() { $x } }", $owner.Node.SyntaxTree.Options)
    Check (@(Leaks $t).Count -eq 1) "missed control $x"
}
# Pin the production guards and sequencing, including what is *not* reset.
function Ordered([string]$name,[string[]]$anchors,[string]$leaf,[string]$type) {
    $match=@(foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($leaf -and [IO.Path]::GetFileName($tree.FilePath) -cne $leaf) { continue }
        if ($tree.ToString().IndexOf($name,[StringComparison]::Ordinal) -lt 0) { continue }
        foreach ($n in $tree.GetRoot().DescendantNodes()) {
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $n.Identifier.ValueText -ceq $name -and (!$type -or $n.Parent.Identifier.ValueText -ceq $type)) { $n.ToString() }
        }
    })
    Check ($match.Count -eq 1) "ambiguous method $name"
    $flat=($match[0] -replace '\s+',' '); $pos=0
    foreach ($a in $anchors) {
        $next=$flat.IndexOf($a,$pos,[StringComparison]::Ordinal)
        Check ($next -ge 0) "$name missing/out-of-order: $a"
        $pos=$next+$a.Length
    }
}
# #3342 shares an already allocated audio identity only within its actual projectile/lease.
Ordered 'ProjectileAudioReservedWire' @('if(!projectileAudioBorrows.TryGetValue(p,out b) || b.shot==0 || !ReferenceEquals(b.scope,CaptureAuthoredAudioOrigin().lease) || b.binding!=LocalOriginBinding()) return 0;', 'return b.shot;')
Ordered 'ProjectileAudioBirth' @('if(!projectileAudioBorrows.TryGetValue(p,out b) || b.shot!=0)return;', "if(shot==0) { if($h.CurrentId==uint.MaxValue) return; shot=$h.AllocateShotId(); }", 'b.shot=shot;')
Ordered 'CapturePlayerShotNative' @('uint reservedAudioWire=ProjectileAudioReservedWire(projectile);',"if (reservedAudioWire==0 && !shotCapture.CheckNextId($h.CurrentId)) return;","productionPool.Reserve(PlayerShotKey(context.slot, reservedAudioWire!=0 ? reservedAudioWire : $h.CurrentId + 1u), true)",'if (entry == null)','bool keep = false; try {','shot.ownerLease = owner;', "shot.frame.id = reservedAudioWire!=0 ? reservedAudioWire : $h.AllocateShotId();",'if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry)) return;', "keep = true; ProjectileAudioBirth(projectile, shot.frame.id); $h.WakeSnapshots(); } finally", 'productionPool.AbortReserved(ticket);','finally { productionPool.Unpin(ticket); }')
Ordered 'PreparePlayerShotProduction' @('if (!PlayerShotProductionContextCurrent(p, context)) return false;', "if (playerShotIdNamespace.valid && !SamePlayerShotIdNamespace(playerShotIdNamespace, context)) p.Lifecycle.BeginNewIdNamespace();",'playerShotIdNamespace = new PlayerShotIdNamespace', "if (p.Lifecycle.CurrentId != uint.MaxValue) p.Pool.Warm();")
Ordered 'TickPlayerShotProduction' @('playerShotProductionTickAt = now;',"p.Lifecycle.ArmSnapshots(Port.ProjectileSnapshotInterval);",'ProcessPlayerShotCaptureCandidates(p);') 'EtgMultiplayerPlayerShotProduction.cs'
Ordered 'TickPlayerShotProduction' @('ShotProduction.TickPlayerShotProduction(new PlayerShotProductionPort(this), dt);') 'EtgMultiplayerWeapons.cs'
Ordered 'ForgetLocalPlayerShot' @('if (!ticket.Matches(this) || !entry.ended) return;','RemoveLocalPlayerShotMapping(ticket);','ChallengeFriendlyFireVisualEnded(ticket.key);',"if (ticket.Matches(this)) $h.WakeSnapshots(); } finally { productionPool.Unpin(ticket); }")
Ordered 'PrepareLocalPlayerShotOwner' @('return PlayerShotLeasePolicy.PrepareLocalPlayerShotOwner(ShotLeasePort);') 'EtgMultiplayerBigShotgun.cs' 'EtgMultiplayerPlugin'
Ordered 'PrepareLocalPlayerShotOwner' @('if (!p.Started || p.Session == Guid.Empty || p.Epoch == 0) return false;','p.Bind(floor, slot, binding); return true;') 'EtgMultiplayerPlayerShotLease.cs' 'PlayerShotLeasePolicy'
Ordered 'Bind' @('p.pendingPlayerShotEnds.Clear();','p.playerShotSourceClock.BindLocalLease(', "p.$h.WakeSnapshots();") 'EtgMultiplayerBigShotgun.cs' 'PlayerShotLeasePort'
Ordered 'DestroyTeammateShot' @('if (shot == null) return;', "$h.RecordRetiredShot(); ReleaseTeammateShotToPool(shot);")
Ordered 'RetirePlayerShotOwner' @("if (ReferenceEquals(pair.Value.ownerLease, expected)) { teammateShots.Remove(pair.Key); $h.RecordRetiredShot(); }", 'RetirePlayerMeshes(slot);')
Ordered 'ClearPlayerShotState' @('new List<PlayerShot>(teammateShots.Values);','teammateShots.Clear();',"$h.WakeSnapshots(); $h.RecordRetiredBatch(retired.Count); if (!preservePools)")
$rec=[IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerRecoveryCompletion.cs'))
foreach ($a in @("shot = $h.CurrentId,", "nextShot = Math.Max($h.CurrentId, BitConverter.ToUInt32(packet, 100))", "&& $h.CurrentId == completion.shot", "coopLifeReplication.ResumeRescueSequence(completion.nextRescue); $h.ResumeRecoveredId(completion.nextShot); playerMeshIdCursor.PublishRecoveredId(completion.nextMesh);")) {
    Check (($rec -replace '\s+',' ').Contains($a)) "recovery ordering/identity: $a"
}
$fixture=$owner.Source + @'
public static class ShotLifecycleW606Probe {
    static int checks;
    static void C(bool ok) { if (!ok) throw new System.Exception("lifecycle check " + (checks + 1)); checks++; }
    public static int Run() {
        var a = new PlayerShotLifecycleCountersCore();
        var b = new PlayerShotLifecycleCountersCore();
        C(a.CurrentId == 0 && a.SnapshotDelay == 0f && a.EndedCount == 0);
        C(a.AllocateShotId() == 1u && a.AllocateShotId() == 2u);
        a.ArmSnapshots(.125f); C(a.SnapshotDelay == .125f);
        a.RecordRetiredShot(); a.RecordRetiredBatch(3); C(a.EndedCount == 4);
        a.WakeSnapshots(); C(a.SnapshotDelay == 0 && a.CurrentId == 2 && a.EndedCount == 4);
        a.RecordRetiredBatch(0); C(a.EndedCount == 4);
        a.ResumeRecoveredId(100u); C(a.CurrentId == 100u && a.AllocateShotId() == 101u);
        a.ResumeRecoveredId(uint.MaxValue - 1); C(a.AllocateShotId() == uint.MaxValue);
        a.ArmSnapshots(.25f); a.BeginNewIdNamespace();
        C(a.CurrentId == 0 && a.SnapshotDelay == .25f && a.EndedCount == 4);
        C(a.AllocateShotId() == 1u);
        a.WakeSnapshots(); a.RecordRetiredBatch(2);
        C(a.SnapshotDelay == 0 && a.CurrentId == 1 && a.EndedCount == 6);
        C(b.CurrentId == 0 && b.SnapshotDelay == 0 && b.EndedCount == 0);
        b.ResumeRecoveredId(7); b.RecordRetiredShot(); b.ArmSnapshots(.5f);
        C(a.CurrentId == 1 && a.EndedCount == 6 && a.SnapshotDelay == 0);
        return checks;
    }
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$n=[ShotLifecycleW606Probe]::Run()
"PASS T3-P2-W6-06 sources=$($index.Sources.Count) privateScalars=3 pluginFields=3->1 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$($negative.Count) order=PASS C#5=$n instances=2"
