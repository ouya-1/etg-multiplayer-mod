#requires -Version 7.0
# Offline I6: only parse source and compile the real state fields and lifecycle
# methods in memory. Do not invoke legacy runners, build the mod, or load Unity.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$cases = @(
    @('GoopBaseline',254,3,'TryGoopBaselineWarmUp'),
    @('Corpses',55,31,'ResetCorpseState ReleaseCorpseFollowers'),
    @('SpecialBosses',19,17,'ClearClientDragunSpotlight ClearClientDemonWallPlay ClearClientBossArenaPlay'),
    @('HelicopterDeath',17,16,'ClearHelicopterDeaths NextHelicopterSequence'),
    @('MineFlayerTrailHost',14,13,'ClearMineFlayerTrailSender'),
    @('FuselierTraps',13,13,'ClearFuselierTraps'),
    @('BabyDragun',15,11,'ClearBabyDragun EnsureBabyDragunScope BabyDragunScopeCurrent'),
    @('DemonWallDeathHost',10,10,'ClearDemonWallDeathSender'),
    @('Targets',17,14,'ClearRemoteTargets'),
    @('MovingHazards',11,11,'ClearMovingHazards')
)
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
$index = New-TestInputIndex -SourceFiles @(foreach ($row in $cases) {
    $leaf = "EtgMultiplayer$($row[0]).cs"
    $found = @($sourceFiles | Where-Object Name -ieq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    $found[0].FullName
})
# These standalone leaves keep their per-plugin state in a neighboring partial.
# Only the listed, pre-existing neighbor fields are outside the I6 census.
$relocated = @{
    SpecialBosses = @{
        Core = 'SpecialBossReplicaFlow'; Adapter = 'EtgMultiplayerBossWall.cs'; Prior = @('bossWallCursor')
    }
    MineFlayerTrailHost = @{
        Core = 'MineFlayerTrailHostPump'; Adapter = 'EtgMultiplayerBossChildren.cs'
        Prior = 'bossChildren','bossChildrenFrames','bossChildrenRetirements','bossChildrenExpired',
            'bossChildrenSampleScratch','bossChildCollectionKeys','bossChildrenEncodeScratch',
            'bossChildrenSequence','bossChildrenRejectedLogs'
    }
    MovingHazards = @{
        Core = 'MovingHazardReplication'; Adapter = 'EtgMultiplayerMovingHazardPhysics.cs'
        Prior = 'movingHazardCorrections','movingHazardNodeWaits','movingHazardRemoteWaits','movingHazardNodeWaitSequence'
    }
}
function LeafProjection($type, $members) {
    $header = $type.ToString().Substring(0, $type.OpenBraceToken.SpanStart - $type.SpanStart)
    $header + '{' + [Environment]::NewLine + (($members | ForEach-Object ToString) -join [Environment]::NewLine) + '}'
}
function I6InstanceFields($type) {
    $type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.Text -notcontains 'static' -and $_.Modifiers.Text -notcontains 'const'
    }
}
function I6Named($type, [string]$id) {
    $hits = @($type.Members | Where-Object {
        $_.Identifier.Text -ceq $id -or $_.Declaration.Variables.Identifier.Text -ccontains $id
    })
    if ($hits.Count -ne 1) { throw "Expected one $id in $($type.Identifier.Text), got $($hits.Count)" }
    $hits[0]
}
function I6FrozenPlugin([string]$name) {
    $repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
    $text = git --no-optional-locks --no-lazy-fetch -C $repo show "482c1432b:src/Gameplay/ItemsAndOther/Enemies/$name"
    if ($LASTEXITCODE) { throw "Missing I6 corpse census baseline $name" }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($text -join [Environment]::NewLine), $options).GetRoot()
    I6Named $root.Members[0] 'EtgMultiplayerPlugin'
}
function I6Flat($node) { $node.DescendantTokens().Text -join '' }
$leafParts = [Collections.Generic.List[string]]::new()
$parts = [Collections.Generic.List[string]]::new()
$before = $after = $moved = $physicalAfter = 0
foreach ($row in $cases) {
    $name,$old,$count,$extract = $row
    $state = $name + 'State'
    $owner = $state.Substring(0,1).ToLowerInvariant() + $state.Substring(1)
    $tree = $index.Compilation.SyntaxTrees | Where-Object { [IO.Path]::GetFileName($_.FilePath) -ieq "EtgMultiplayer$name.cs" }
    if ($name -ceq 'Corpses') {
        # W20 moved exactly the legacy census into a neighboring partial and added
        # one lazy service reference in the existing state. Verify both surfaces.
        $ns = $tree.GetRoot().Members[0]
        $flow = I6Named $ns 'CorpseReplication'
        if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
            $flow.Modifiers.ToString() -cne 'internal sealed') { throw 'Corpse replication standalone type' }
        $hostFile = @($sourceFiles | Where-Object Name -ceq 'EtgMultiplayerNativeCorpseCapture.cs')
        if ($hostFile.Count -ne 1) { throw 'Corpse native census host file' }
        $hostTree = (New-TestInputIndex -SourceFiles @($hostFile[0].FullName)).Compilation.SyntaxTrees[0]
        $corpseHost = I6Named $hostTree.GetRoot().Members[0] 'EtgMultiplayerPlugin'
        $frozenCorpse = I6FrozenPlugin 'EtgMultiplayerCorpses.cs'
        $frozenNative = I6FrozenPlugin 'EtgMultiplayerNativeCorpseCapture.cs'
        $box = I6Named $corpseHost $state
        $oldBox = I6Named $frozenCorpse $state
        $service = I6Named $box 'flow'
        if ($oldBox.Modifiers.ToString() -cne 'private sealed' -or $box.Modifiers.ToString() -cne 'internal sealed' -or
            (I6Flat $service) -cne 'internalEtgMultiplayer.CorpseReplicationflow;' -or
            ((@($box.Members | Where-Object { $_ -ne $service }) | ForEach-Object { I6Flat $_ }) -join '|') -cne
            (($oldBox.Members | ForEach-Object { I6Flat $_ }) -join '|') -or
            @($oldBox.Members.Declaration.Variables).Count -ne $count) { throw 'Corpse state field shape or service lifetime' }
        $expectedDirect = @(I6InstanceFields $frozenCorpse) + @(I6InstanceFields $frozenNative)
        $actualDirect = @(I6InstanceFields $corpseHost)
        if ((($expectedDirect | ForEach-Object { I6Flat $_ } | Sort-Object -CaseSensitive) -join '|') -cne
            (($actualDirect | ForEach-Object { I6Flat $_ } | Sort-Object -CaseSensitive) -join '|')) { throw 'Corpse host direct census' }
        $ref = I6Named $corpseHost $owner
        if ((I6Flat $ref) -cne 'privatereadonlyCorpsesStatecorpsesState=newCorpsesState();') { throw 'Corpse host state binding' }
        $left = @((I6InstanceFields $frozenCorpse).Declaration.Variables).Count
        if ($left -ne ($old - $count + 1)) { throw 'Corpse historical direct count' }

        $port = I6Named $corpseHost 'CorpsePort'
        $ctor = I6Named $port 'CorpsePort'
        if ($port.Modifiers.ToString() -cne 'internal sealed' -or (I6Flat $ctor.Body) -cne '{this.owner=owner;}') {
            throw 'Corpse port owner'
        }
        $portOwner = @($port.Members | Where-Object { $_.Declaration.Variables.Identifier.Text -ccontains 'owner' })
        if ($portOwner.Count -ne 1 -or (I6Flat $portOwner[0]) -cne 'privatereadonlyEtgMultiplayerPluginowner;') { throw 'Corpse port storage' }
        $getter = I6Named $corpseHost 'CorpseFlow'
        if ((I6Flat $getter) -cne 'privateEtgMultiplayer.CorpseReplicationCorpseFlow{get{returncorpsesState.flow??(corpsesState.flow=newEtgMultiplayer.CorpseReplication(newCorpsePort(this)));}}') {
            throw 'Corpse lazy service binding'
        }
        $names = $extract.Split(' ')
        $methods = @(foreach ($method in $names) {
            $forward = I6Named $corpseHost $method
            $forwardArgs = if ($method -ceq 'ResetCorpseState') {'reason'} else {''}
            if ((I6Flat $forward.Body) -cne "{CorpseFlow.$method($forwardArgs);}") { throw "Corpse forwarding: $method" }
            $parts.Add($forward.ToString())
            I6Named $flow $method
        })
        $ports = @($methods.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $_.Expression.ToString() -ceq 'port'
        } | ForEach-Object { $_.Name.Identifier.Text } | Sort-Object -Unique)
        $needed = @('CorpseKickRecordSize','CorpseRecordSize','CorpseMaxRecordsPerPacket',
            'CorpseRemovalMaxPerPacket','CorpseStateSendLimit','CorpseRemovalSendLimit')
        $parts.Add($box.ToString()); $parts.Add($ref.ToString()); $parts.Add($getter.ToString())
        $portParts = @($portOwner[0], $ctor)
        foreach ($n in $ports) {
            $binding = I6Named $port $n
            $portParts += $binding
            if ($binding -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
                if ((I6Flat $binding.AccessorList) -cne "{get{returnowner.$n;}}") { throw "Corpse port field binding: $n" }
                if ($n -cne $owner) { $needed += $n }
            }
        }
        foreach ($n in $needed) { $parts.Add((I6Named $corpseHost $n).ToString()) }
        $parts.Add((LeafProjection $port $portParts).Replace('EtgMultiplayerPlugin','TrackI6Check'))
        $flowParts = @((I6Named $flow 'port'), (I6Named $flow 'CorpseReplication')) + $methods
        $leafParts.Add((LeafProjection $flow $flowParts).Replace('EtgMultiplayerPlugin.','TrackI6Check.'))
        $physicalAfter += $left; $before += $old; $after += $left; $moved += $count
        "$name historical direct $old -> $left (moved $count)"
        continue
    }
    if ($name -ceq 'DemonWallDeathHost') {
        # W15 routes the private census holder through a standalone binding. Compile
        # both constructors, the live order list, and each step of the actual clear path.
        $types = @($tree.GetRoot().Members[0].Members)
        if ($types.Count -ne 1 -or $types[0].Identifier.Text -cne $name -or
            $types[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Wall sender standalone type' }
        $hostFields = @($types[0].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.Text -notcontains 'const'
        })
        if (@($hostFields.Declaration.Variables).Count -ne $count -or
            @($hostFields | Where-Object { $_.Modifiers.ToString() -cnotin 'private','private readonly' }).Count) {
            throw 'Wall sender storage or visibility'
        }
        $bindingFile = @($sourceFiles | Where-Object Name -ceq 'EtgMultiplayerDemonWallDeathHostBinding.cs')
        $capFile = @($sourceFiles | Where-Object Name -ceq 'EtgMultiplayerCorpsePresentation.cs')
        if ($bindingFile.Count -ne 1 -or $capFile.Count -ne 1) { throw 'Wall binding or census host file' }
        $bindingTree = (New-TestInputIndex -SourceFiles @($bindingFile[0].FullName)).Compilation.SyntaxTrees[0]
        $bindingNs = $bindingTree.GetRoot().Members[0]
        $bindingTypes = @($bindingNs.Members)
        if ($bindingNs.Name.ToString() -cne 'EtgMultiplayer' -or $bindingTypes.Count -ne 1 -or
            $bindingTypes[0].Identifier.Text -cne 'DemonWallDeathBinding' -or
            $bindingTypes[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Wall standalone binding' }
        $binding = $bindingTypes[0]
        $bindingFields = @($binding.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
        $bindingOps = @($binding.Members | Where-Object { $_.Identifier.Text -cin 'DemonWallDeathBinding','ClearSender' })
        if ($bindingOps.Count -ne 2) { throw 'Wall binding constructor or clear entry' }
        $capTree = (New-TestInputIndex -SourceFiles @($capFile[0].FullName)).Compilation.SyntaxTrees[0]
        $cap = $capTree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
        $box = @($cap.Members | Where-Object { $_.Identifier.Text -ceq $state })
        $ref = @($cap.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq $state })
        $clear = @($cap.Members | Where-Object { $_.Identifier.Text -ceq $extract })
        $hostOps = @($types[0].Members | Where-Object { $_.Identifier.Text -cin $name,'Clear' })
        if ($box.Count -ne 1 -or $box[0].Modifiers.ToString() -cne 'private sealed' -or
            $ref.Count -ne 1 -or $ref[0].ToString() -cne "private readonly $state $owner = new $state();" -or
            $clear.Count -ne 1 -or $hostOps.Count -ne 2) { throw 'Wall census owner or clear entry' }
        $leafParts.Add((LeafProjection $types[0] (@($hostFields) + @($hostOps))))
        $leafParts.Add((LeafProjection $binding (@($bindingFields) + @($bindingOps))))
        $parts.Add($box[0].ToString()); $parts.Add($ref[0].ToString()); $parts.Add($clear[0].ToString())
        $left = $ref.Count
        $physicalAfter += $left; $before += $old; $after += $left; $moved += $count
        "$name historical direct $old -> $left (moved $count)"
        continue
    }
    $relocation = $relocated[$name]
    if ($relocation) {
        $types = $tree.GetRoot().Members[0].Members
        $core = @($types | Where-Object { $_.Identifier.Text -ceq $relocation.Core })
        if ($core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne 'internal static' -or
            @($types | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }).Count) {
            throw "$name standalone owner"
        }
        if ($name -ceq 'SpecialBosses') {
            # Both host clear paths now unbind through the same real static leaf.
            $bind = @($core[0].Members.Where({$_.Identifier.Text -ceq 'BindRestrictor'}))
            if ($types.Count -ne 1 -or $core[0].Parent.Name.ToString() -cne 'EtgMultiplayer' -or
                $bind.Count -ne 1 -or $bind[0].Modifiers.ToString() -cne 'internal static') { throw 'Special boss restrictor entry' }
            $leafParts.Add((LeafProjection $core[0] $bind))
        }
        $adapter = @($sourceFiles | Where-Object Name -ceq $relocation.Adapter)
        if ($adapter.Count -ne 1) { throw "$name state adapter" }
        $tree = (New-TestInputIndex -SourceFiles @($adapter[0].FullName)).Compilation.SyntaxTrees[0]
    }
    $plugin = $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
    $boxes = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq $state })
    if ($boxes.Count -ne 1 -or $boxes[0].Modifiers.ToString() -cne 'private sealed') { throw "$state type" }
    $box = $boxes[0]
    foreach ($f in $box.Members) {
        if ($f -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $f.Modifiers.ToString() -cnotin 'internal','internal readonly') { throw "$state non-instance member: $f" }
    }
    $fields = @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
    $direct = @($fields | Where-Object { $_.Modifiers.Text -notcontains 'static' -and $_.Modifiers.Text -notcontains 'const' })
    if ($relocation) {
        $prior = @($direct | Where-Object { $_.Declaration.Variables[0].Identifier.Text -cin $relocation.Prior })
        $priorNames = @($prior.Declaration.Variables.Identifier.Text)
        if (($priorNames -join '|') -cne ($relocation.Prior -join '|')) { throw "$name adjacent fields" }
        $direct = @($direct | Where-Object { $_ -notin $prior })
    }
    $refs = @($fields | Where-Object { $_.Declaration.Type.ToString() -ceq $state })
    $n = @($box.Members.Declaration.Variables).Count
    $left = @($direct.Declaration.Variables).Count
    $physicalAfter += $left
    # Expand the verified receipt owner only for the original I6 count.
    if ($name -ceq 'GoopBaseline') {
        $receipt = @($sourceFiles | Where-Object Name -ceq 'EtgMultiplayerGoopBaselineReceiptCore.cs')
        if ($receipt.Count -ne 1 -or @($direct.Where({$_.ToString() -ceq 'private readonly GoopBaselineReceiptCore baselineReceipts = new GoopBaselineReceiptCore();'})).Count -ne 1) {
            throw 'Goop receipt owner'
        }
        $rtree = (New-TestInputIndex -SourceFiles @($receipt[0].FullName)).Compilation.SyntaxTrees[0]
        $rtype = $rtree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'GoopBaselineReceiptCore' }
        $rfields = @($rtype.Members.Where({$_.Kind().ToString() -eq 'FieldDeclaration'}))
        if ((($rfields | ForEach-Object ToString) -join '|') -cne
            'private uint hostGoopBaselineId;|private uint clientGoopBaselineNewestId;|private AppliedReceipt? goopBaselineAppliedReceipt;') { throw 'Goop receipt storage' }
        $left += $rfields.Count - 1
    }
    if ($refs.Count -ne 1 -or $refs[0].ToString() -cne "private readonly $state $owner = new $state();" -or
        $n -ne $count -or $left -ne ($old - $n + 1)) { throw "$state shape or count" }
    $parts.Add($box.ToString())
    $parts.Add($refs[0].ToString())

    # Goop fixtures take named methods and their direct fields but not nested
    # classes. A field can be required even if its name never occurs in a test.
    if ($name -ceq 'GoopBaseline') {
        $anchors = @('GoopBaselineCutCollectStep') # R12 adds this to R8 + R9.
        foreach ($fixture in 'test_r8_a_goopbaseline','test_r9_a_mod','test_r34_a_goop','test_r36_c_goopbaseline') {
            $tokens = $errors = $null
            $path = (Get-TestInputPlainItem (Join-Path $PSScriptRoot $(switch -Exact ($fixture) { 'test_r34_a_goop' {'../World/test_r34_a_goop.ps1';break} 'test_r36_c_goopbaseline' {'../World/test_r36_c_goopbaseline.ps1';break} 'test_r8_a_goopbaseline' {'../World/test_r8_a_goopbaseline.ps1';break} 'test_r9_a_mod' {'../Networking/test_r9_a_mod.ps1';break} default {"$fixture.ps1"} }))).FullName
            $null = [Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
            $lists = @($tokens | Where-Object Kind -eq HereStringLiteral)
            if ($errors -or !$lists.Count) { throw "$fixture member list" }
            $anchors += $lists[0].Value -split '\s+'
        }
        foreach ($method in $plugin.Members | Where-Object { $_.Identifier.Text -cin $anchors }) {
            if ($method.DescendantTokens().ValueText -ccontains $owner) { throw "Goop projection: $($method.Identifier)" }
        }
    }

    # Project the actual clear paths and the retained plugin fields they use.
    $needed = @()
    foreach ($method in $extract.Split(' ')) {
        $fn = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq $method })
        if ($fn.Count -ne 1) { throw "$state method $method" }
        $parts.Add($fn[0].ToString())
        $needed += $fn[0].DescendantTokens().ValueText
    }
    if ($name -ceq 'Corpses') {
        $needed += 'CorpseKickRecordSize','CorpseRecordSize','CorpseMaxRecordsPerPacket',
            'CorpseRemovalMaxPerPacket','CorpseStateSendLimit','CorpseRemovalSendLimit'
    }
    foreach ($f in $fields) {
        if ($f -eq $refs[0]) { continue }
        foreach ($var in $f.Declaration.Variables) {
            if ($var.Identifier.ValueText -cin $needed) { $parts.Add($f.ToString()); break }
        }
    }
    $before += $old
    $after += $left
    $moved += $n
    "$name historical direct $old -> $left (moved $n)"
}
if ($before - $after -ne 129 -or $moved -ne 139) { throw 'I6 totals' }

$code = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
namespace EtgMultiplayer {
    internal struct PeerHandle { public int id; }
    internal sealed class DemonWallDeathTransport {}
    __LEAF_PROJECTIONS__
}
namespace UnityEngine {
    static class Object { public static void Destroy(object obj) {} }
}
internal struct IntVector2 {}
internal class GameObject {}
internal class SpeculativeRigidbody {
    public delegate void MovementRestrictorDelegate(SpeculativeRigidbody body, IntVector2 oldOffset, IntVector2 offset, ref bool valid);
    public MovementRestrictorDelegate MovementRestrictor;
    public GameObject gameObject; public bool enabled, CollideWithOthers;
}
public sealed class TrackI6Check {
    // Engine and adjacent modules are substitutes; the state, initializers and
    // lifecycle paths come from the production owners.
    internal struct Vector2 {} struct Vector3 { public static Vector3 zero; }
    class RoomHandler {} class AIActor { public SpeculativeRigidbody OverrideTarget; }
    class AdditionalBraveLight { public GameObject gameObject; }
    void ClientBossArenaMovementRestrictor(SpeculativeRigidbody b, IntVector2 p, IntVector2 n, ref bool valid) {}
    void ClientDemonWallMovementRestrictor(SpeculativeRigidbody b, IntVector2 p, IntVector2 n, ref bool valid) {}
    void ReleaseClientAgunimCameraFocus() {}

    bool IsClient, hosting, sessionStarted;
    Guid wireSessionId = Guid.NewGuid();
    uint sessionEpoch = 1;
    int myFloor = 3, hostFloorCounter = 1;
    bool IsWorldSessionEnvelopeReady() { return true; }
    void LogBoth(string message) {}

    struct GoopCellRecord {} struct GoopNativeCell {} struct GoopNativeLightCell {}
    class DeadlyDeadlyGoopManager {}
    DeadlyDeadlyGoopManager manager;
    int conversions, restores;
    void GoopWireCellToNative(GoopCellRecord w, out GoopNativeCell c) { conversions++; c = new GoopNativeCell(); }
    void GoopNativeLightToWire(GoopNativeLightCell c, int t) { conversions++; }
    DeadlyDeadlyGoopManager GoopBaselineWarmupManager() { return manager; }
    void GoopNativeRestoreBatch(DeadlyDeadlyGoopManager m, List<IntVector2> p, List<GoopNativeCell> c,
        bool authoritative, int start, int end, object keep, bool sweep) { restores++; }

    static class WireProtocol { public const int MaxInnerPayload = 512; }
    internal class CorpseRemoval {} internal struct CorpseSample {} internal struct CorpseFollower {} internal struct CorpseClaim {}
    internal struct CorpseCandidate {} internal struct CorpseStamp {} internal struct CorpseRefresh {} internal struct PendingCorpsePosition {}
    internal class CorpseDelivery { public void Reset() {} }
    const int MaxPeers = 3;
    void ResetNativeCorpseCapture() {} void ClearGullOutro() {}

    class HelicopterDeathCapture {}
    class HelicopterDeathEffect { public GameObject Instance; }
    class HelicopterDeathLease {
        public bool Ended;
        public List<HelicopterDeathEffect> Effects = new List<HelicopterDeathEffect>();
    }
    static class HelicopterDeathWire { public struct Record {} public const int MaxRecords = 4; }
    class VisualWireScratch<T> { public VisualWireScratch(int count) {} }
    int retired;
    void RetireHelicopterDeath(HelicopterDeathLease l) { retired++; }

    enum SendResult { Sent }
    class MineFlayerTrailCapture {}
    class MineFlayerTrailSender { public int clears; public void Clear() { clears++; } }
    internal sealed class DemonWallDeathCapture {}
    class FuselierTrapOwner { public int enemy; } class FuselierTrapBinding {}
    class FuselierTrapReplica { public GameObject instance; } class FuselierTrapPoof { public GameObject instance; }
    static class FuselierTrapWire { public const int KindClear = 1; public struct Record {} }
    static class SpawnManager { public static void Despawn(GameObject obj) {} }
    int sent;
    void SendFuselierTrap(int kind, int enemy, int ordinal, Vector3 pos) { sent++; }

    class PlayerOrbital {} class BabyDragunLife {} class BabyDragunHost {}
    class BabyDragunCapture {} class BabyDragunController {}
    class SceneAssetCache<T,U> { public void Clear() {} }
    void RetireBabyDragunView(string reason) {} void RetireBabyDragunHost(string reason) {}
    class EnemyTargetTrack {} struct TargetCandidate {}
    class MovingPathHazardEntry {} class MovingSpinHazardEntry {}
    static class MovingHazardWire { public struct Record {} }
    void ClearMovingHazardCorrections() {}
'@ + [Environment]::NewLine + ($parts -join [Environment]::NewLine) + @'

    static void Check(bool condition, string message) {
        if (!condition) throw new Exception(message);
    }
    static FieldInfo WallField(string name) {
        return typeof(DemonWallDeathHost<DemonWallDeathCapture>).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    }
    public static void Run() {
        TrackI6Check a = new TrackI6Check(), b = new TrackI6Check();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        int boxes = 0;
        foreach (FieldInfo ownerField in typeof(TrackI6Check).GetFields(flags)) {
            if (!ownerField.FieldType.Name.EndsWith("State", StringComparison.Ordinal)) continue;
            object first = ownerField.GetValue(a), second = ownerField.GetValue(b);
            Check(first != null && second != null && first != second, ownerField.Name + " isolation");
            foreach (FieldInfo slot in ownerField.FieldType.GetFields(flags)) {
                if (slot.FieldType.IsValueType || slot.GetValue(first) == null) continue;
                Check(slot.GetValue(first) != slot.GetValue(second), slot.Name + " shared reference");
            }
            boxes++;
        }
        Check(boxes == 10, "ten independent states");
        var g = a.goopBaselineState;
        Check(!g.goopBaselineWarmupConversionsDone && g.goopBaselineRoomFallbackLoggedCut == uint.MaxValue &&
            g.goopBaselineRoomFallbacks == 0, "goop defaults");
        a.TryGoopBaselineWarmUp();
        Check(g.goopBaselineWarmupConversionsDone && a.conversions == 2 && !a.goopBaselineWarmupDone, "warmup pending");
        a.manager = new DeadlyDeadlyGoopManager();
        a.TryGoopBaselineWarmUp();
        a.TryGoopBaselineWarmUp();
        Check(a.conversions == 2 && a.restores == 1 && a.goopBaselineWarmupDone &&
            !b.goopBaselineState.goopBaselineWarmupConversionsDone, "warmup once");

        var c = a.corpsesState;
        Check(c.flow == null && b.corpsesState.flow == null, "corpse service starts lazy");
        Check(ReferenceEquals(a.CorpseFlow, a.CorpseFlow) && !ReferenceEquals(a.CorpseFlow, b.CorpseFlow),
            "one stable corpse service for each plugin");
        Check(c.corpseOffersLeft == 1 && c.corpseOfferPacket.Length == 8 &&
            c.corpseQueryPacket.Length == 8 + 3 * CorpseKickRecordSize &&
            c.corpseBatch.Length == CorpseStateSendLimit && c.corpseRemovalPacketScratch.Length == CorpseRemovalSendLimit + 1,
            "corpse buffers");
        c.corpseRemovals.Add(3); c.corpseScanInstances.Add(5); c.corpseKickScratch.Add(7);
        c.corpseSendTimer = c.corpseRemovalResendTimer = 1; c.corpseCanEcho = true; c.corpseOffersLeft = 0;
        c.corpseSampleSequence = 4;
        var s = a.specialBossesState;
        s.clientDragunSpotlightElapsed = 3; s.clientDemonWallActor = new AIActor();
        s.clientBossArenaHasMinY = true; s.clientBossArenaMinY = 22;
        var wallBody = new SpeculativeRigidbody(); var arenaBody = new SpeculativeRigidbody();
        // Each cleanup must remove its own callback, without dropping the other subscriber.
        wallBody.MovementRestrictor = a.ClientBossArenaMovementRestrictor;
        arenaBody.MovementRestrictor = a.ClientDemonWallMovementRestrictor;
        SpecialBossReplicaFlow.BindRestrictor(ref s.clientDemonWallBoundBody, wallBody, a.ClientDemonWallMovementRestrictor);
        SpecialBossReplicaFlow.BindRestrictor(ref s.clientBossArenaBoundBody, arenaBody, a.ClientBossArenaMovementRestrictor);
        Check(wallBody.MovementRestrictor.GetInvocationList().Length == 2 &&
            arenaBody.MovementRestrictor.GetInvocationList().Length == 2, "real restrictor binding");
        var h = a.helicopterDeathState;
        h.helicopterCaptures.Add(2,new HelicopterDeathCapture());
        h.helicopterEnded.Add(new HelicopterDeathLease());
        h.helicopterSequence = uint.MaxValue;
        Check(a.NextHelicopterSequence() == 1, "sequence wrap");
        var m = a.mineFlayerTrailHostState;
        m.mineFlayerTrailBound = true; m.mineFlayerTrailEpoch = 6; m.mineFlayerTrailQueued.Add(2);
        m.mineFlayerTrailWorld = new object(); m.mineFlayerTrailHostClock = 7;
        var f = a.fuselierTrapsState;
        f.fuselierTrapOwners.Add(1,new FuselierTrapOwner()); f.fuselierTrapRetryKeys.Add(1);
        f.fuselierTrapRoomKnown = true; f.fuselierTrapRetryCursor = 4; f.fuselierTrapSequence = 42;
        a.hosting = a.sessionStarted = true;
        var bdy = a.babyDragunState;
        bdy.babyDragunOrbitals.Add(1,new PlayerOrbital()); bdy.babyDragunLatest = 2;
        bdy.babyDragunCapture = new BabyDragunCapture(); bdy.existingNativeBabyDragun = new BabyDragunController();
        var sender = typeof(DemonWallDeathBinding<DemonWallDeathCapture>).GetField("sender", flags);
        Check(sender != null && sender.IsPrivate && sender.IsInitOnly &&
            sender.FieldType == typeof(DemonWallDeathHost<DemonWallDeathCapture>), "wall binding owns typed sender");
        var d = sender.GetValue(a.demonWallDeathHostState.Binding);
        var d2 = sender.GetValue(b.demonWallDeathHostState.Binding);
        var dPeers = (PeerHandle[])WallField("demonWallSendPeers").GetValue(d);
        var nextPeers = (PeerHandle[])WallField("demonWallNextPeers").GetValue(d);
        var clock = WallField("demonWallSendClock");
        var sentFrame = WallField("demonWallSentFrame");
        var bytes = WallField("demonWallAdapterBytes");
        var order = a.demonWallDeathHostState.demonWallSendOrder;
        Check(d != d2 && dPeers != WallField("demonWallSendPeers").GetValue(d2) &&
            nextPeers != WallField("demonWallNextPeers").GetValue(d2) &&
            object.ReferenceEquals(order, WallField("demonWallSendOrder").GetValue(d)) &&
            !object.ReferenceEquals(order, WallField("demonWallSendOrder").GetValue(d2)), "wall census and isolation");
        Check((float)clock.GetValue(d) == -1f && nextPeers.Length == 3, "wall defaults");
        dPeers[0].id = 1; sentFrame.SetValue(d, true); bytes.SetValue(d, 8L);
        order.Add(new DemonWallDeathCapture()); clock.SetValue(d, 7f);
        var t = a.targetsState;
        Check(t.targetLocalFootprintFrame == -1 && t.targetCandidateScratch.Length == 8 &&
            t.targetLosIgnoreScratch.Length == 16, "target defaults");
        t.targetLocalFootprintFrame = 6; t.targetSelectionTimer = 2; t.targetSelectionRooms.Add(new RoomHandler());
        var v = a.movingHazardsState;
        Check(v.movingHazardCacheFloor == -1 && v.movingHazardRebuildAt == -10, "hazard defaults");
        v.movingPathById.Add(3,new MovingPathHazardEntry()); v.movingHazardRxSeq = 5;
        v.movingHazardCacheFloor = 6; v.movingHazardRebuildAt = 4;
        Check(b.corpsesState.corpseRemovals.Count == 0 && b.helicopterDeathState.helicopterSequence == 0 &&
            ((PeerHandle[])WallField("demonWallSendPeers").GetValue(d2))[0].id == 0, "second instance");
        for (int i=1; i<=2; ++i) {
            a.ResetCorpseState("test");
            a.ClearClientDragunSpotlight(); a.ClearClientDemonWallPlay(); a.ClearClientBossArenaPlay();
            a.ClearHelicopterDeaths(); a.ClearMineFlayerTrailSender(); a.ClearFuselierTraps();
            a.ClearBabyDragun(); a.ClearDemonWallDeathSender(); a.ClearRemoteTargets(); a.ClearMovingHazards();
            Check(c.corpseRemovals.Count == 0 && c.corpseScanInstances.Count == 0 && c.corpseKickScratch.Count == 0 &&
                c.corpseSendTimer == 0 && c.corpseRemovalResendTimer == 0 && !c.corpseCanEcho &&
                c.corpseOffersLeft == 1 && c.corpseSampleSequence == 4, "corpse reset");
            Check(s.clientDragunSpotlightElapsed == 0 && s.clientDemonWallActor == null &&
                !s.clientBossArenaHasMinY && s.clientBossArenaMinY == 0, "boss cleanup");
            Check(s.clientDemonWallBoundBody == null && s.clientBossArenaBoundBody == null &&
                wallBody.MovementRestrictor == a.ClientBossArenaMovementRestrictor &&
                arenaBody.MovementRestrictor == a.ClientDemonWallMovementRestrictor, "real restrictor unbinding");
            Check(h.helicopterCaptures.Count == 0 && h.helicopterEnded.Count == 0 &&
                h.helicopterCaptureGeneration == i && a.retired == 1, "helicopter generation");
            Check(!m.mineFlayerTrailBound && m.mineFlayerTrailEpoch == 0 && m.mineFlayerTrailQueued.Count == 0 &&
                m.mineFlayerTrailWorld == null && m.mineFlayerTrailHostClock == 0 && m.mineFlayerTrailSender.clears == i,
                "trail reset");
            Check(f.fuselierTrapOwners.Count == 0 && f.fuselierTrapRetryKeys.Count == 0 &&
                !f.fuselierTrapRoomKnown && f.fuselierTrapRetryCursor == 0 && f.fuselierTrapSequence == 42 && a.sent == 1,
                "trap cleanup once");
            Check(bdy.babyDragunCapture == null && bdy.existingNativeBabyDragun == null &&
                bdy.babyDragunLatest == 0 && bdy.babyDragunOrbitals.Count == 0 && a.BabyDragunScopeCurrent(), "baby scope");
            Check(dPeers[0].id == 0 && !(bool)sentFrame.GetValue(d) && (long)bytes.GetValue(d) == 0 &&
                order.Count == 0 && (float)clock.GetValue(d) == -1f, "wall reset");
            Check(t.targetSelectionRooms.Count == 0 && t.targetSelectionTimer == 0 &&
                t.targetLocalFootprintFrame == -1, "targets reset");
            Check(v.movingPathById.Count == 0 && v.movingHazardRxSeq == 0 &&
                v.movingHazardCacheFloor == -1 && v.movingHazardRebuildAt == -10f, "hazards reset");
        }
        bdy.babyDragunOrbitals.Add(2, new PlayerOrbital());
        a.ClearBabyDragun();
        Check(bdy.babyDragunOrbitals.Count == 1, "same-scope orbital witness");
        a.sessionEpoch++;
        a.ClearBabyDragun();
        Check(bdy.babyDragunOrbitals.Count == 0 && bdy.babyDragunEpoch == 2, "new-scope cleanup");
    }
}
'@
$code = $code.Replace('__LEAF_PROJECTIONS__', ($leafParts -join [Environment]::NewLine))
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
[TrackI6Check]::Run()
"PASS I6 C#5: historical direct $before -> $after, moved $moved, net $($before-$after); physical after P2=$physicalAfter; Goop anchors, defaults, isolation, repeated cleanup."
