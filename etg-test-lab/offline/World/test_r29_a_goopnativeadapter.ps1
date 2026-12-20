#requires -Version 7.0
# Offline R29A: compile unmodified production members and wire units with Framework C# 5.
# The native cell map and render callbacks are local stand-ins, not a Unity run.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_v8_r4_goop_baseline_request.ps1')
. (Join-Path $PSScriptRoot 'test_goop_cell_capture.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $PSScriptRoot '../../../src')
$root = (Join-Path $PSScriptRoot '../../..')
function Plain([string]$p) {
    $it = Get-Item -LiteralPath $p -Force
    while ($null -ne $it) {
        if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $($it.FullName)" }
        $it = [IO.Directory]::GetParent($it.FullName)
    }
}
Plain $PSCommandPath
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($name) {
    $file = $byLeaf.get_Item("EtgMultiplayer$name.cs")
    Plain $file
    $text = if ($name -in 'Goop','Projectiles') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain $name
    } else { [IO.File]::ReadAllText($file) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $opt)
    $bad = $tree.GetDiagnostics() | Where-Object Severity -eq Error
    if ($bad) { throw "$name syntax: $bad" }
    $tree.GetRoot().Members[0]
}
function Pick($scope, [string]$names) {
    foreach ($n in ($names.Trim() -split '\s+')) {
        $items = @($scope.Members | Where-Object { $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n })
        if (!$items.Count) { throw "Missing member $n" }
        foreach ($i in $items) { $i.ToString() }
    }
}
$units = @{}
foreach ($s in 'GoopNativeAdapter','Goop','GoopBaseline','GoopCausality','Projectiles','GoopFriendly','GoopReplayApply',
    'ProjectileTrapBridge','PlayerChainLightningDamage') {
    $units[$s]=(Unit $s).Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
# Keep the actual birth commit and its host-mediated lease deferral together.
$birthRuntime = (Unit ProjectileBirthRuntime).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileBirthGroupFlow' }
$birthHostOwner = (Unit EnemyProjectileSpeed).Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$birthHost = @($birthHostOwner.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileBirthHost' })
if (@($birthRuntime).Count -ne 1 -or $birthHost.Count -ne 1) { throw 'Missing birth runtime/port owner' }
$birthFlow = @(Pick $birthRuntime 'CommitBirthGroupMembers CommitBirthGroupBatch CommitPreparedGroupMember PrefetchTier0Reflection ReleaseBirthGroupMember BirthGroupTraceRecord RestorePreparedHideColliders RestorePreparedHideRenderers ReturnPreparedHideState AbandonPreparedHideState AbandonPreparedProjectile')
$birthBody = ($birthFlow -join [Environment]::NewLine).
    Replace('private static void CommitBirthGroupMembers(', 'internal static void CommitBirthGroupMembers(').
    Replace('EtgMultiplayerProjectilesState','EtgMultiplayerPlugin').
    Replace('SpeculativeRigidbody rigidbody','Body rigidbody').Replace('BirthHost','ProjectileBirthHost')
$birthPort = @(
    ($birthHost[0].Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'owner' }).ToString()
    Pick $birthHost[0] 'ProjectileBirthHost State ExtrapolationLimit TraceEnabled Frame Now UnpausedDelta NowMs CommitWithLeaseDeferral InitialVelocity IgnoreCollisionLayers ApplyVisual StartPresentation RecordSpawn QueueTier0 StopPresentation RestoreRange RestoreReused RecycleOrDestroy ReturnState'
) -join [Environment]::NewLine
$birthPort = $birthPort.Replace('EtgMultiplayerProjectilesState','EtgMultiplayerPlugin').Replace('UnityEngine.','')
$plugin = @(
    Pick $units.GoopNativeAdapter @'
GoopNativeCell GoopNativeLightCell GoopNativeTryReadLight GoopNativeLightToWire GoopNativeToWire QuantizeSeconds
GoopNativeCells GoopNativeWrite GoopNativeChunkKey GoopNativeRestoreBatch GoopNativeAddRefresh GoopReadAddRefresh
GoopNativeCellState GoopNativeCellExists GoopNativeRemoveCell GoopReplayCellAdd MarkGoopCellDirty
'@
    Pick $units.GoopBaseline @'
GoopCutSample GoopAgeCountdown GoopBaselineElapsed GoopBaselineClaimDeadline GoopWireCellToNative GoopDecodeCountdown
GoopBaselineChunk GoopBaselineBudgetMath GoopBaselineInstallation GoopBaselineCommitStep
GoopDefinitionByIndexForClaim GoopManagerForClaim GoopInstallQueued EnqueueGoopInstall CompactGoopInstallQueue GoopBaselineDrainStep
'@
    Pick $units.Goop @'
GoopTickClock GoopAddObservation GoopAddObservationHook GoopAddPositionScope GoopObserveAddCreation GoopObserveAddRefresh
GoopAddPositionPrefix GoopAddPositionPostfix GoopAddChanged GoopPrimitiveBurnOutcome GoopCellRefreshKey
GoopTransformTiming GoopAgeTransformOp ApplyGoopOp IsGoopOpApplied MarkGoopOpApplied NoteGoopUnresolved
PublishGoopBaselineCut PendingGoopOp GoopRepairSettled RequestGoopReplay RequestGoopBaseline SettleGoopOp
IsGoopIgniteKind IsGoopTransformKind GoopTransformLifespanSeconds SanitizeGoopFadePeriod IsFiniteGoopCell
'@
    Pick $units.GoopCausality 'GoopCausalAddPrefix GoopCausalAddWritten GoopCausalRemovePostfix'
    Get-GoopCausalityProjection (Join-Path $root 'src')
    Pick $units.Projectiles 'PreparedHideState'
    Pick $units.GoopFriendly 'FriendlyGoopReplayGuardCore'
    Pick $units.GoopReplayApply 'ShouldObserveGoopPosition TryReadGoopCaptureRefresh'
    "internal struct ProjectileBirthHost { $birthPort }"
    "private static class ProjectileBirthGroupFlow { $birthBody }"
    'private EtgMultiplayerPlugin projectilesState { get { return this; } }'
    Pick $units.PlayerChainLightningDamage @'
ReflectionTransportScope ReflectionTransportPeer ReflectionTransportInbound ReflectionTransportTickBudget ReflectionTransportTick
FlushReflectionTransportBatch TickProjectileReflectionTransport SendReflectionTransportPacket ReflectionTransportDue
CloseReflectionTransportPeer ReleaseLeaseChannel PeekProjectileReflectionMessage ConsumeProjectileReflectionMessage
EnsureProjectileReflectionTransport ReflectionTransportPeerCurrent GetReflectionTransportPeer SendReflectionTransportOffer
'@
    $units.PlayerChainLightningDamage.Members | Where-Object {
        $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'ReflectionTransportFlow.IPort<ReflectionTransportPeer>' -and
        $_.Identifier.ValueText -cnotin 'CaptureScope','CapturePeer','IdentityCurrent','RetryAndPublish'
    } | ForEach-Object { $_.ToString() }
    (Pick $units.ProjectileTrapBridge @'
PendingReflectionLeaseQuery TierZeroProjectileLeaseFlushCore ReflectionLeases
LeaseDiscoveryClient LeaseDiscoveryLifetime LeaseRemoteProjectiles TryGetLeaseProjectileId LeasePeerCurrent IsManualLeasePeer LeaseQueriesFor
ReadLeaseObjectIdentity TryEnqueueImmediateTier0LeaseQuery ReflectionLeaseObjectCurrent ReleaseLeaseChannel TryGetProjectileReflectionLease NoteProjectileReflectionLeaseDemand
'@) | ForEach-Object { $_.Replace('EtgMultiplayer.ReflectionLeaseDiscoveryFlow','ReflectionLeaseDiscoveryFlow').Replace('UnityEngine.','') }
    $lease = @((Unit ProjectileReflectionLeaseDiscovery).Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReflectionLeaseDiscoveryFlow' })
    if ($lease.Count -ne 1) { throw 'Missing or ambiguous reflection discovery owner' }
    'internal sealed partial class ReflectionLeaseDiscoveryFlow {'
    $lease[0].Members | Where-Object {
        $_.Identifier.ValueText -cnotin @('ReleaseLeaseLifetime','CaptureLeaseBirth',
            'InvalidateLeaseBirth','LeaseReplicaMaterialized','LeaseSnapshotChanged','RetireProjectileReflectionLease',
            'ApplyProjectileReflectionLeaseReply','HandleProjectileReflectionLeaseLookup')
    } | ForEach-Object { $_.ToString().Replace('ReflectionTransportPeer','ReflectionTransportFlow.PeerState').Replace('UnityEngine.','') }
    '}'
)
# Include fields actually referenced by the selected members, also across partial class files.
$units['GoopState']=(Unit GoopState).Members[0]
$units['ProjectilesState']=(Unit ProjectilesState).Members[0]
$recovery = @((Unit GoopRecovery).Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopRecoveryFlow' })
$recoveryPort = @($units.GoopReplayApply.Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopRecoveryPort' })
if ($recovery.Count -ne 1 -or $recoveryPort.Count -ne 1) { throw 'Expected real GoopRecoveryFlow and GoopRecoveryPort' }
$recoveryNames=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($hit in [regex]::Matches(($plugin -join [char]10),'\bGoopRecoveryFlow\.(\w+)')) { $null=$recoveryNames.Add($hit.Groups[1].Value) }
$recoveryNodes=[Collections.Generic.HashSet[int]]::new()
do {
    $old=$recoveryNodes.Count
    foreach ($node in $recovery[0].Members) {
        if ($node.Identifier.ValueText -and $recoveryNames.Contains($node.Identifier.ValueText) -and $recoveryNodes.Add($node.SpanStart)) {
            foreach ($tok in $node.DescendantTokens()) { $null=$recoveryNames.Add($tok.ValueText) }
        }
    }
} while ($recoveryNodes.Count -ne $old)
if (!$recoveryNodes.Count) { throw 'No live GoopRecoveryFlow use' }
$recoveryText = ($recovery[0].Members.Where({$recoveryNodes.Contains($_.SpanStart)}).ForEach({$_.ToString()})) -join [char]10
$portCalls = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($hit in [regex]::Matches($recoveryText,'\b(?:Port|port)\.(\w+)')) { $null=$portCalls.Add($hit.Groups[1].Value) }
$portText = @($recoveryPort[0].Members | Where-Object {
    ($_.Identifier.ValueText -and ($_.Identifier.ValueText -ceq 'GoopRecoveryPort' -or $portCalls.Contains($_.Identifier.ValueText))) -or
    ($_.Declaration -and ($_.Declaration.Type.ToString() -ceq 'EtgMultiplayerPlugin' -or
        @($_.Declaration.Variables | Where-Object {$portCalls.Contains($_.Identifier.ValueText)}).Count))
} | ForEach-Object {$_.ToString()}) -join [char]10
$plugin += "private struct GoopRecoveryPort { $($portText.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin')) }"
$plugin += "private static class GoopRecoveryFlow { $($recoveryText.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('Port port','GoopRecoveryPort port').Replace('Port.','GoopRecoveryPort.')) }"
# Flatten only the fixture's state holder reference, not real birth methods' local state variables.
$plugin = @($plugin -creplace '\bgoopState\.','') + 'private EtgMultiplayerPlugin goopState { get { return this; } }'
$allGoopOwners = @(Unit GoopState | ForEach-Object Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerGoopState'
})
if ($allGoopOwners.Count -ne 1) { throw 'Expected one Goop state holder' }
$liveTokens = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($tok in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens(($plugin -join [char]10))) { $null=$liveTokens.Add($tok.ValueText) }
$plugin += @($allGoopOwners[0].Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $liveTokens.Contains($_.Identifier.ValueText)
} | ForEach-Object { $_.ToString() })
# Bind legacy observations to the real read-only state, not mirrored test fields.
$plugin += 'private ulong appliedGoopOpPrefix { get { return Capture.AppliedGoopOpPrefix; } }'
foreach ($item in @(@('GoopCaptureReplayCore','Capture'),@('GoopRepairWatermarkCore','Repair'))) {
    $type,$access=$item
    $core = @((Unit $type).Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    })
    if ($core.Count -ne 1) { throw "Expected one declared $type" }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches(($plugin -join [char]10), "\b(?:$access|$type)\.(\w+)")) { $null=$names.Add($hit.Groups[1].Value) }
    $keep=[Collections.Generic.HashSet[int]]::new()
    do {
        $old=$keep.Count
        foreach ($node in $core[0].Members) {
            $keys = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($node.Declaration.Variables.Identifier.ValueText)
            } else { @($node.Identifier.ValueText) }
            if (@($keys | Where-Object { $_ -and $names.Contains($_) }).Count -and $keep.Add($node.SpanStart)) {
                foreach ($token in $node.DescendantTokens()) { $null=$names.Add($token.ValueText) }
            }
        }
    } while ($keep.Count -ne $old)
    if (!$keep.Count) { throw "No real members selected for $type" }
    $plugin += "private sealed class $type {"
    $plugin += @($core[0].Members | Where-Object {$keep.Contains($_.SpanStart)} | ForEach-Object { $_.ToString().Replace('UnityEngine.','') })
    $plugin += '}'
}
$plugin += @(Get-V8GoopMembers $byLeaf BaselineRequestCore | ForEach-Object { $_.ToString() })
$ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($tok in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens(($plugin -join [Environment]::NewLine))) { $null=$ids.Add($tok.ValueText) }
$null=$ids.Add('GoopCellComparer')
$null=$ids.Add('RemoteProjectileExtrapolationLimit')
$projectedFields = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$null = $projectedFields.Add('projectilesState')
$null = $projectedFields.Add('goopState')
$null = $projectedFields.Add('birthGroupTrace')
$fields = foreach ($unit in $units.Values) {
    foreach ($m in $unit.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
        foreach ($v in $m.Declaration.Variables) {
            if ($ids.Contains($v.Identifier.ValueText) -and $projectedFields.Add($v.Identifier.ValueText)) {
                foreach ($fv in $m.Declaration.Variables) { $null = $projectedFields.Add($fv.Identifier.ValueText) }
                ($m.ToString() -creplace '^internal ', 'private ').Replace('EtgMultiplayer.ReflectionLeaseDiscoveryFlow','ReflectionLeaseDiscoveryFlow').Replace('EtgMultiplayerPlugin.',''); break
            }
        }
    }
}
$proto = Unit Protocol
$program = @(
@'
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using PeerHandle=System.Int32;
namespace EtgMultiplayer {
static class WireProtocol {
'@
    ($proto.Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' }).Members | Where-Object {
        $_.Declaration.Variables.Identifier.ValueText -cin 'Magic','Revision','CompatibilityRevision','DatagramBudget','EnvelopeSize','MaxInnerPayload'
    } | ForEach-Object { $_.ToString() }
    '} static class EnvelopeCodec {'
    Pick ($proto.Members | Where-Object { $_.Identifier.ValueText -ceq 'EnvelopeCodec' }) 'ReadGuid'
    '}'
    $transport = @((Unit ProjectileReflectionTransport).Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReflectionTransportFlow' })
    if ($transport.Count -ne 1) { throw 'Missing or ambiguous reflection transport owner' }
    'internal static class ReflectionTransportFlow {'
    $transport[0].Members | Where-Object { $_.Identifier.ValueText -cne 'Arbitrate' } | ForEach-Object { $_.ToString() }
    '}'
    Pick (Unit ProjectileMotion) 'ProjectileMotionHistory'
    Pick (Unit ProjectileReflectionHandoff) 'ProjectileReflectionParticipant ProjectileReflectionLease ProjectileReflectionRequest ProjectileReflectionGrant'
    foreach ($s in 'GoopWire','GoopReplayTimingRules','BirthGroupPolicy','ProjectileReflectionDelivery','ProjectileReflectionTransportWire',
        'ProjectileReflectionMessages','ProjectileReflectionObservation','ProjectileReflectionState','ProjectileReflectionReplicaState') {
        (Unit $s).Members | ForEach-Object { $_.ToString() }
    }
@'
static class Time { public static int frameCount; public static float unscaledTime, realtimeSinceStartup, unscaledDeltaTime=.02f; }
static class BraveTime { public static float ScaledTimeSinceStartup, DeltaTime=.02f; }
class GameManager { public static GameManager Instance=new GameManager(); public bool IsLoadingLevel; }
public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
public struct Vector3 { public Vector3(float x,float y,float z){} }
public struct IntVector2 : IEquatable<IntVector2> {
    public int x,y;
    public IntVector2(int a,int b){x=a;y=b;}
    public bool Equals(IntVector2 b){return x==b.x && y==b.y;}
    public override int GetHashCode(){return x*397 ^ y;}
}
class IntVector2EqualityComparer : IEqualityComparer<IntVector2> {
    public bool Equals(IntVector2 a,IntVector2 b){return a.Equals(b);}
    public int GetHashCode(IntVector2 a){return a.GetHashCode();}
}
public class GoopDefinition {
    public DeadlyDeadlyGoopManager manager;
    public bool usesLifespan=true,ignitionChangesLifetime,CanBeFrozen,CanBeElectrified,CanBeIgnited;
    public float fadePeriod=1f,lifespan=4f,ignitedLifetime,freezeLifespan,electrifiedTime;
}
public class DeadlyDeadlyGoopManager {
    public class GoopPositionData {
        public bool IsOnFire,IsFrozen,IsElectrified,eternal,selfIgnites,lifespanOverridden,HasPlayedFireIntro,HasPlayedFireOutro,unfrozeLastFrame;
        public int frameGooped,lastSourceID,hasBeenFrozen;
        public uint elecTriggerSemaphore;
        public float remainingLifespan,remainingFireTimer,remainingFreezeTimer,remainingElecTimer,remainingElectrifiedTime,
            remainingTimeTilSelfIgnition,totalOnFireTime,totalFrozenTime;
    }
    public static readonly Dictionary<IntVector2,DeadlyDeadlyGoopManager> allGoopPositionMap=new Dictionary<IntVector2,DeadlyDeadlyGoopManager>();
    public readonly Dictionary<IntVector2,GoopPositionData> m_goopedCells=new Dictionary<IntVector2,GoopPositionData>();
    public readonly GoopDefinition goopDefinition=new GoopDefinition();
    public int width=1, lastFrame, refused;
    public DeadlyDeadlyGoopManager(){goopDefinition.manager=this;}
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d){return d.manager;}
    public int GetInstanceID(){return GetHashCode();}
    public void SetDirty(IntVector2 p){}
    public void RemoveGoopedPosition(IntVector2 p){
        m_goopedCells.Remove(p); allGoopPositionMap.Remove(p);
        EtgMultiplayerPlugin.GoopCausalRemovePostfix(this,p,true);
    }
    // Model the native replacement rule at DeadlyDeadlyGoopManager.cs:1954-1969
    // and explicitly call the two production observation sites in lieu of Harmony.
    public void AddGoopedPosition(IntVector2 p,float fraction,bool suppress,int cause,int frame){
        lastFrame=frame;
        EtgMultiplayerPlugin.GoopAddObservation state;
        if(!EtgMultiplayerPlugin.GoopAddPositionPrefix(this,p,out state))return;
        try {
            GoopPositionData d;
            if(!m_goopedCells.TryGetValue(p,out d)){
                int stamp=frame<0 ? Time.frameCount : frame;
                DeadlyDeadlyGoopManager owner;
                if(allGoopPositionMap.TryGetValue(p,out owner)){
                    var old=owner.m_goopedCells[p];
                    if(old.frameGooped>stamp || old.eternal){refused++;return;}
                    owner.RemoveGoopedPosition(p);
                }
                d=new GoopPositionData{frameGooped=stamp};
                m_goopedCells.Add(p,d); allGoopPositionMap.Add(p,this);
                EtgMultiplayerPlugin.GoopObserveAddCreation();
            } else EtgMultiplayerPlugin.GoopObserveAddRefresh(d);
            d.remainingLifespan=5f; d.lastSourceID=cause;
            EtgMultiplayerPlugin.GoopCausalAddWritten(this,p);
        } finally { EtgMultiplayerPlugin.GoopAddPositionPostfix(this,p,fraction,suppress,cause,frame,state); }
    }
    public void AddGoopCircle(Vector2 center,float radius,int cause,bool suppress,int frame){
        for(int i=0;i<width;i++) AddGoopedPosition(new IntVector2(i,0),1f,suppress,cause,frame);
    }
    public void AddGoopRing(Vector2 p,float a,float b,int c,bool d,int e){throw new NotSupportedException();}
    public void AddGoopRect(Vector2 p,Vector2 q){throw new NotSupportedException();}
    public void AddGoopLine(Vector2 p,Vector2 q,float r){throw new NotSupportedException();}
    public void RemoveGoopCircle(Vector2 p,float r){throw new NotSupportedException();}
    public void FreezeGoopCircle(Vector2 p,float r){throw new NotSupportedException();}
    public void IgniteGoopCircle(Vector2 p,float r){throw new NotSupportedException();}
    public void ElectrifyGoopCircle(Vector2 p,float r){throw new NotSupportedException();}
    public void FreezeGoopLine(Vector2 p,Vector2 q,float r){throw new NotSupportedException();}
    public void IgniteGoopLine(Vector2 p,Vector2 q,float r){throw new NotSupportedException();}
    public void ElectrifyGoopLine(Vector2 p,Vector2 q,float r){throw new NotSupportedException();}
}
public partial class EtgMultiplayerPlugin : ReflectionTransportFlow.IPort<EtgMultiplayerPlugin.ReflectionTransportPeer> {
'@
    $fields
    $plugin
@'
    static EtgMultiplayerPlugin Instance;
    bool hosting,sessionStarted=true,IsClient=true,goopApplyingFriendly;
    uint sessionEpoch=1;
    struct GoopTransformWrite {public struct Owners {}}
    void ResetGoopFloods(){}
    void LogBoth(string msg){throw new Exception(msg);}
    GoopDefinition GoopDefinitionByIndex(ushort index){return goopDefinitions[index];}
    void NoteGoopDefinitionNeed(){throw new NotSupportedException();}
    uint GoopCut(){return (uint)appliedGoopOpPrefix;}
    void GoopAgeReplayedOp(GoopDefinition d,DeadlyDeadlyGoopManager m,GoopOpWire op,bool replay,float age){}
    bool GoopReplayCellRemove(DeadlyDeadlyGoopManager m,IntVector2 cell){throw new NotSupportedException();}
    bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager m,IntVector2 cell){throw new NotSupportedException();}
    bool GoopReplayCellForceClear(int x,int y){throw new NotSupportedException();}
    void TrackFriendlyGoopCellAdd(DeadlyDeadlyGoopManager m,IntVector2 cell){}
    void TrackFriendlyGoopCellRemove(DeadlyDeadlyGoopManager m,IntVector2 cell){}
    void SetFriendlyGoopCell(DeadlyDeadlyGoopManager m,IntVector2 cell,bool f){}
    static bool GoopCellAuthorityHost(EtgMultiplayerPlugin p){return false;}
    static bool GoopCellCaptureGate(EtgMultiplayerPlugin p){return false;}
    static void GoopRecordCell(EtgMultiplayerPlugin p,DeadlyDeadlyGoopManager m,byte k,int x,int y,float f,bool burn){throw new NotSupportedException();}
    bool ShouldThrottleGoopCellRefresh(DeadlyDeadlyGoopManager m,IntVector2 cell){throw new NotSupportedException();}
    void NoteGoopUnjournaledMutation(DeadlyDeadlyGoopManager m){throw new NotSupportedException();}

    internal class Transform {public Vector3 position;}
    internal class Body {public Vector2 Velocity;public bool CollideWithTileMap,enabled;public void Reinitialize(){}}
    internal class Projectile {
        public bool IsReflectedBySword=true,enabled,collidesWithPlayer;
        public object gameObject;
        public Action<Projectile> OnDestruction;
        public void OnDespawned(){throw new NotSupportedException("native despawn");}
        public Transform transform=new Transform();
        public Body specRigidbody=new Body();
        public void UpdateCollisionMask(){}
    }
    internal class NetworkProjectile {
        public uint id,birthGroupKey;
        public Projectile projectile=new Projectile(),reflectionLeaseProjectile;
        public ProjectileReflectionMessageDelivery reflectionLeaseChannel;
        public ProjectileReflectionLeaseLookup reflectionLease;
        public ProjectileReflectionReplicaState reflection;
        public float reflectionLeaseAttemptAt,reflectionLeaseDemandUntil,angle,clientPendingSampleTime,clientVisualAngle,receivedAt;
        public bool? reflectionLeaseNativeSource;
        public bool reflectionLeaseRetired,isTier0Reflectable,clientSnapped,clientHasPendingSample,clientVisualAngleInit;
        public byte flags;
        public int committedFrame;
        public Vector2 velocity,clientSmoothVel;
        public ProjectileMotionHistory motion;
        public Clock clock;
    }
    internal struct Clock {
        public bool Seeded;
        public void Align(float time){}
        public void Advance(float t,float delta,int frame){}
        public void SampleTarget(ref ProjectileMotionHistory motion,float limit,float a,float b,out float x,out float y,out float z){x=y=z=0;}
    }
    internal class Collider {public bool enabled;}
    internal class Renderer {public bool enabled;}
    internal class Rigidbody2D {public bool simulated;}
    internal class ArcProjectile : Projectile {}
    static class Object {public static void Destroy(object go){throw new NotSupportedException("native destroy");}}

    static class ProjectileReflectionAgunimNative {public static bool IsReflectable(Projectile p){return p.IsReflectedBySword;}}
    static class CollisionLayer {public const int HighObstacle=1,LowObstacle=2,EnemyCollider=4,EnemyHitBox=8,PlayerHitBox=16;}
    static class CollisionMask {public static int LayerToMask(int a,int b=0,int c=0,int d=0){return a|b|c|d;}}
    const bool birthGroupOff=false;
    const bool birthGroupTrace=false;
    int manualPeer=7;
    object projectileReflectionLifetime=new object();
    class Peer {}
    partial void MarkLeaseTopologyDirty(uint id,Projectile projectile);
    bool NativeReflectionQuarantined(Projectile p){return false;}
    // The group is seeded with complete managed members. No abort of a native object is a successful fixture action.
    void RetireMeduziArc(uint id,Projectile p){throw new NotSupportedException("native retire");}
    void StopRemoteProjectilePresentation(Projectile p,bool retire,int slot,bool native){throw new NotSupportedException("native stop");}
    void RestoreProjectileRange(Projectile p){throw new NotSupportedException("native range");}
    void RestoreReusedComponentState(Projectile p){throw new NotSupportedException("native reuse");}
    bool TryReturnProjectileToPool(Projectile p){throw new NotSupportedException("native return");}
    void ReturnClientNetworkProjectile(NetworkProjectile p){throw new NotSupportedException("native state return");}
    void ApplyProjectileVisual(NetworkProjectile s){}
    void AddTrackedCollisionLayerIgnoreOverride(Projectile p,int mask){}
    static Vector2 InitialRemoteProjectileVelocity(NetworkProjectile s,Vector3 pos){return s.velocity;}
    void PerfDangerSpawn(double ms){}
    void PerfRemoteProjectileSpawn(){}
    void BirthGroupTraceRecord(byte a,uint id,uint key,int b,int c,int d){}
    void StartRemoteProjectilePresentation(Projectile p){}
    void RememberClientReflectionProjection(Projectile p,uint id){}
    bool IsFinite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
    // The test seeds peers, not the game admission/native identity machinery.
    uint currentEnvelopeBinding;
    bool ReflectionTransportScopeCurrent(ReflectionTransportScope s){return s!=null && ReferenceEquals(s.lifetime,projectileReflectionLifetime);}
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CaptureScope(){
        return new ReflectionTransportScope {lifetime=projectileReflectionLifetime,client=IsClient,epoch=(uint)sessionEpoch};
    }
    ReflectionTransportPeer ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CapturePeer(int h){return null;}
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.IdentityCurrent(ReflectionTransportPeer p){
        ReflectionTransportPeer live;
        return reflectionTransportPeers.TryGetValue(p.handle,out live) && ReferenceEquals(live,p);
    }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.RetryAndPublish(ReflectionTransportPeer p,float now,ProjectileReflectionMessageDelivery c){
        ReflectionLeases.QueueProjectileReflectionLeaseQueries(this,p,now);
    }
    void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer p){}
    bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer p,ProjectileReflectionReplicaState s){throw new NotSupportedException();}
    bool HandleInboundProjectileReflection(ReflectionTransportPeer p,ProjectileReflectionMessage m){throw new NotSupportedException();}
    void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery d,Dictionary<uint,ulong> seen){}

    enum SendResult {Sent,WouldBlock}
    static int checks,failures;
    const int N=6000;
    static void Check(bool ok,string label){
        checks++;
        if(!ok){failures++;Console.WriteLine("FAIL "+label);}
    }
    static bool Near(float a,float b){return Math.Abs(a-b)<.0001f;}
    static readonly IntVector2 origin=new IntVector2(0,0);
    readonly DeadlyDeadlyGoopManager a=new DeadlyDeadlyGoopManager(),b=new DeadlyDeadlyGoopManager();
    readonly byte[] cellBytes=new byte[GoopWire.CellRecordSize];
    GoopCutSample sample;
    readonly DeadlyDeadlyGoopManager.GoopPositionData scratch=new DeadlyDeadlyGoopManager.GoopPositionData();
    GoopOpWire Creation(ulong id,ushort def,byte kind){
        return new GoopOpWire {opId=id,kind=kind,definitionIndex=def,sourceCauseId=73,remainingTicks=250,bx=1f};
    }
    void Terrain(){
        Instance=this;
        GoopAddObservationHook.installed=goopNativeAdapterReady=true;
        goopDefinitions.Add(a.goopDefinition);goopDefinitions.Add(b.goopDefinition);
        clientGoopBaselineId=9;
        Time.frameCount=8;
        var raw=new GoopNativeLightCell{occupied=true,frameGooped=700000u,remainingLifespan=1.1f,
            remainingFreezeTimer=3f,isFrozen=true,sourceId=55};
        sample=new GoopCutSample {wire=GoopNativeLightToWire(raw,0),sampleTick=100};
        GoopCellRecord wire=sample.At(110,1f);
        Check(wire.frameGooped==700000 && wire.remainingLife==55 && wire.freezeTimer==140
            && (wire.stateFlags & GoopCellFlags.Frozen)!=0,"host pin pauses life");
        GoopWire.EncodeCell(wire,cellBytes,0);
        var decoded=GoopWire.DecodeCell(cellBytes,0);
        uint hash=GoopWire.HashCells(new List<GoopCellRecord>{decoded});
        decoded.frameGooped++;
        Check(GoopWire.HashCells(new List<GoopCellRecord>{decoded})!=hash,"host frame covered by hash");
        decoded.frameGooped--;
        goopBaselineClaim=new Dictionary<DeadlyDeadlyGoopManager,Dictionary<IntVector2,float>>();
        goopBaselineKeep=new Dictionary<DeadlyDeadlyGoopManager,HashSet<IntVector2>>();
        goopBaselineCommitChunks=new List<GoopBaselineChunk>{
            new GoopBaselineChunk{partCount=1,partCells=new[]{new List<GoopCellRecord>{decoded}}}};
        Check(GoopBaselineCommitStep() && GoopInstallQueued==1 && goopBaselineClaim[a][origin]==-1f
            && !a.m_goopedCells.ContainsKey(origin),"commit reserves a cell, not a write receipt");
        var queued=goopBaselineInstall[goopBaselineInstallHead].Value;
        Check(Near(GoopBaselineClaimDeadline(0f,queued.remainingLifespan,0f,queued.isFrozen,
            queued.remainingFreezeTimer,a.goopDefinition.fadePeriod),3.8f),"coverage includes thaw plus capped fade");
        Time.frameCount=12;
        clientGoopBaselineSnapshotTick=110;clientGoopBaselineBeginTick=120;
        GoopBaselineDrainStep();
        var resident=a.m_goopedCells[origin];
        Check(Near(goopBaselineClaim[a][origin],3.6f),"drain deducts measured age once from coverage");
        Check(a.lastFrame==-1 && resident.frameGooped==12 && resident.lastSourceID==55,"local frame at drain, not decode");
        Check(resident.IsFrozen && Near(resident.remainingFreezeTimer,2.6f) && Near(resident.remainingLifespan,1.1f),"second stage pauses life");
        PublishGoopBaselineCut(30);
        bool repair;
        Check(!ApplyGoopOp(Creation(30,1,GoopWire.OpCircle),true,out repair) && !repair
            && a.m_goopedCells.ContainsKey(origin),"cut guards baseline");
        Check(ApplyGoopOp(Creation(31,1,GoopWire.OpCircle),true,out repair)
            && !a.m_goopedCells.ContainsKey(origin) && b.m_goopedCells[origin].lastSourceID==73
            && b.refused==0 && appliedGoopOpPrefix==31,"same frame post-cut overwrite");
        Check(ApplyGoopOp(Creation(33,1,GoopWire.OpAddCell),false,out repair)
            && ApplyGoopOp(Creation(32,0,GoopWire.OpCircle),true,out repair)
            && appliedGoopOpPrefix==33 && b.m_goopedCells.ContainsKey(origin),"older replay cannot replace later write");
        b.m_goopedCells[origin].frameGooped=13;
        var denied=Creation(34,0,GoopWire.OpAddCell);
        Check(!ApplyGoopOp(denied,false,out repair) && repair && !IsGoopOpApplied(34) && goopUnresolvedAsks.ContainsKey(34)
            && b.m_goopedCells.ContainsKey(origin) && !Causality.Creating,"native no-op remains repairable");
        Time.frameCount++;
        Check(ApplyGoopOp(denied,true,out repair) && !repair && a.m_goopedCells.ContainsKey(origin)
            && appliedGoopOpPrefix==34 && !goopUnresolvedAsks.ContainsKey(34),"successful repair closes gap");
        a.m_goopedCells[origin].frameGooped=14;
        b.width=2;
        var mixed=Creation(35,1,GoopWire.OpCircle);
        Check(!ApplyGoopOp(mixed,false,out repair) && repair && !IsGoopOpApplied(35)
            && b.m_goopedCells.Count==1 && a.m_goopedCells.Count==1,"partial overwrite not settled by neighbor");
        Time.frameCount++;
        Check(ApplyGoopOp(mixed,true,out repair) && b.m_goopedCells.Count==2 && appliedGoopOpPrefix==35,"partial retry");
        b.m_goopedCells[origin].eternal=true;
        Check(!ApplyGoopOp(Creation(36,0,GoopWire.OpAddCell),false,out repair) && repair
            && b.m_goopedCells[origin].eternal && !IsGoopOpApplied(36),"no forced permanent replacement");
        Console.WriteLine("goop cut=30 localFrame=12 hostFrame=700000 postCut=31 repairPrefix={0} refused={1}",
            appliedGoopOpPrefix,a.refused+b.refused);
    }
    void Freeze(){
        clientGoopBaselineBeginTick=clientGoopBaselineSnapshotTick=0;
        foreach(int pin in new[]{0,10,149,150,151,175,199,200,225})
        foreach(int lag in new[]{0,1,10,25,49,50,100,150,190,230}){
            var cell=sample.At((uint)(100+pin),1f);
            GoopNativeCell native;
            Check(GoopWireCellToNative(cell,out native),"decode freeze");
            clientGoopBaselineBeginTick=(uint)lag;
            GoopNativeWrite(scratch,native,a,origin,true);
            float age=(pin+lag)/50f;
            float expected=age<3 ? 1.1f : Math.Max(0f,4f-age);
            // R32C: the three-second timer starts the one-second frozen tint fade.
            Check(((cell.stateFlags & GoopCellFlags.Frozen)!=0)==(pin<200) && cell.freezeTimer==Math.Max(0,150-pin)
                && cell.remainingLife==(pin<150?55:Math.Max(0,200-pin)),"pinned freeze/fade/expire");
            Check(scratch.IsFrozen==(age<4) && Near(scratch.remainingFreezeTimer,Math.Max(0f,3f-age))
                && Near(scratch.remainingLifespan,expected) && (age<4 || scratch.remainingLifespan==0f),
                "split freeze/fade/expire pin="+pin+" lag="+lag);
        }
        var t=sample; t.sampleTick=uint.MaxValue-4;
        var wrapped=t.At(5,1f);
        Check(wrapped.remainingLife==55 && wrapped.freezeTimer==140,"clock wrap");
        t.sampleTick=0;t.wire.remainingLife=20;
        Check(t.At(75,1f).freezeTimer==75 && t.At(75,1f).remainingLife==20
            && t.At(160,1f).remainingLife==10,"thaw never expands short life");
        t.wire.remainingLife=ushort.MaxValue;
        var eternal=t.At(350,1f);
        Check(eternal.remainingLife==ushort.MaxValue && eternal.freezeTimer==0
            && (eternal.stateFlags & GoopCellFlags.Frozen)==0,"eternal sentinel has no finite fade");
        t.wire.remainingLife=55;t.wire.freezeTimer=ushort.MaxValue;
        Check(t.At(99999,1f).remainingLife==55 && t.At(99999,1f).freezeTimer==ushort.MaxValue,"endless freeze");
        t.wire.stateFlags=0;
        Check(t.At(10,1f).remainingLife==45,"inactive timer does not suspend age");
        clientGoopBaselineBeginTick=10;
    }
    void WarmReplay(){
        bool repair;
        var next=Creation(appliedGoopOpPrefix+1,1,GoopWire.OpAddCell);
        if(!ApplyGoopOp(next,false,out repair) || repair || appliedGoopOpPrefix!=next.opId)
            throw new Exception("replay witness");
    }
    void WarmCell(){
        GoopWire.EncodeCell(sample.At(110,1f),cellBytes,0);
        GoopNativeCell native;
        if(!GoopWireCellToNative(GoopWire.DecodeCell(cellBytes,0),out native)) throw new Exception("decode");
        GoopNativeWrite(scratch,native,a,origin,true);
        if(!scratch.IsFrozen || !Near(scratch.remainingFreezeTimer,2.6f))throw new Exception("age");
    }

    static readonly ProjectileReflectionParticipant local=new ProjectileReflectionParticipant(1,Guid.NewGuid(),42);
    static readonly ProjectileReflectionParticipant host=new ProjectileReflectionParticipant(0,Guid.NewGuid(),41);
    static ProjectileReflectionDeliveryRoute Route(){
        return new ProjectileReflectionDeliveryRoute(Guid.NewGuid(),Guid.NewGuid(),host.Incarnation,1,Guid.NewGuid(),local,host);
    }
    ReflectionTransportPeer PreparePeer(int handle){
        if(!EnsureProjectileReflectionTransport()) throw new Exception("fixture scope");
        var p=new ReflectionTransportPeer{scope=reflectionTransportScope,handle=handle,ready=true,lastHello=Time.unscaledTime,
            delivery=new ProjectileReflectionMessageDelivery(Route())};
        reflectionTransportPeers.Add(handle,p);
        return p;
    }
    readonly byte[][] packets=new byte[17][];
    ProjectileReflectionMessageDelivery receiver;
    int attempts,otherAttempts,expectCommitted;
    bool reenter,acknowledge,throwOnce,retire,accept;
    SendResult TrySendWorldPacketToPeer(byte[] packet,int handle){
        if(handle!=manualPeer){otherAttempts++;return SendResult.WouldBlock;}
        var peer=reflectionTransportPeers[handle];
        if(deferTier0LeaseFlush || remoteProjectiles.Count<expectCommitted || peer.leaseQueries.Count<expectCommitted)
            throw new Exception("sent before the group committed");
        int seq=(int)BitConverter.ToUInt64(packet,ProjectileReflectionTransportWire.HeaderSize+112);
        if(packets[seq]!=null && !ReferenceEquals(packets[seq],packet)) throw new Exception("retry allocated a new world packet");
        packets[seq]=packet; attempts++;
        if(reenter){reenter=false;FlushReflectionTransportBatch(handle);TickProjectileReflectionTransport();}
        if(throwOnce){throwOnce=false;throw new InvalidOperationException("transport callback");}
        if(retire){CloseReflectionTransportPeer(peer);return SendResult.WouldBlock;}
        if(acknowledge){
            ProjectileReflectionTransportWire.Frame frame;
            byte[] ack,ignored;
            if(!ProjectileReflectionTransportWire.TryRead(packet,out frame)
                || !receiver.Receive(frame.Packet,local,out ack)
                || !peer.delivery.Receive(ack,host,out ignored))throw new Exception("ACK");
        }
        return accept ? SendResult.Sent : SendResult.WouldBlock;
    }
    void Group(uint key,int count){
        int committed=0;
        uint first=(uint)remoteProjectiles.Count+1;
        for(uint i=0;i<count;i++){
            var s=new NetworkProjectile{id=first+i,birthGroupKey=key};
            birthGroupLedger.NoteMember(key,s.id,Time.unscaledTime,true);
            birthGroupLedger.NotePrepared(key,s.id,Time.unscaledTime);
            preparedProjectiles.Add(s.id,s);
            preparedProjectileIds.Add(s.projectile,s.id);
        }
        birthGroupLedger.NoteSeal(key,count,Time.unscaledTime);
        expectCommitted+=count;
        ProjectileBirthGroupFlow.CommitBirthGroupMembers(new ProjectileBirthHost(this),key,Time.unscaledTime,false,ref committed);
        Check(committed==count && preparedProjectiles.Count==0 && birthGroupLedger.GroupPreparedOutstanding(key)==0,
            "group ledger complete");
    }
    void WarmBlocked(){
        Time.frameCount++;
        int start=attempts;
        TickProjectileReflectionTransport();
        FlushReflectionTransportBatch(manualPeer);
        TickProjectileReflectionTransport();
        if(attempts-start!=4)throw new Exception("not one blocked attempt per entry/frame");
    }
    static long Measure(Action run){
        for(int i=0;i<1024;i++)run();
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<N;i++)run();
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    long Blocked(){
        Time.unscaledTime=.5f;
        var p=PreparePeer(manualPeer);
        reenter=true;
        Group(7,4);
        Check(p.delivery.OutboxCount==4 && attempts==4 && p.leaseQueries.Count==4,"group sends 4 not 10");
        for(int i=1;i<=4;i++){
            ProjectileReflectionTransportWire.Frame outer;
            Check(ProjectileReflectionTransportWire.TryRead(packets[i],out outer) && outer.Slot==1
                && outer.Kind==ProjectileReflectionTransportWire.Delivery && outer.Route.Same(p.delivery.Route)
                && BitConverter.ToUInt64(outer.Packet,112)==(ulong)i,"wire route + sequence");
        }
        TickProjectileReflectionTransport();
        FlushReflectionTransportBatch(manualPeer);
        Check(attempts==4,"same-frame callback and ordinary tick do not retry");
        long bytes=Measure(WarmBlocked);
        Check(attempts==4*(1+1024+N),"warm blocked attempts actually ran");
        Time.frameCount++;
        int before=attempts;
        acknowledge=true;
        receiver=new ProjectileReflectionMessageDelivery(p.delivery.Route.Reverse());
        FlushReflectionTransportBatch(manualPeer);
        Check(attempts-before==4 && p.delivery.OutboxCount==4,"ACK before WouldBlock not evidence");
        accept=true;
        FlushReflectionTransportBatch(manualPeer);
        Check(attempts-before==4,"same frame cannot retry after WouldBlock");
        Time.frameCount++;
        TickProjectileReflectionTransport();
        Check(attempts-before==8 && p.delivery.OutboxCount==0 && receiver.InboxCount==4,"accepted retry settles deferred ACK");
        Console.WriteLine("group=4 blockedFirst=4 sameFrameExtra=0 warmAttempts={0} acked=4",4*N);
        return bytes;
    }
    void Budget(){
        var p=PreparePeer(manualPeer);
        Group(11,4);Group(12,6);
        Check(attempts==8 && p.delivery.OutboxCount==10,"multiple groups share budget");
        TickProjectileReflectionTransport();
        Check(attempts==8,"ordinary tick observes immediate attempts");
        var second=PreparePeer(9);
        ulong seq;
        Check(second.delivery.TryEnqueue(ProjectileReflectionMessageCodec.CreateLeaseQuery(51,1),out seq),"second peer queued");
        FlushReflectionTransportBatch(9);
        Check(otherAttempts==1,"peer budget independent");
        CloseReflectionTransportPeer(second);
        Time.frameCount++;
        TickProjectileReflectionTransport();
        FlushReflectionTransportBatch(manualPeer);
        Check(attempts==16,"immediate observes regular tick budget");
        Time.frameCount++;
        throwOnce=true;
        bool caught=false;
        try{FlushReflectionTransportBatch(manualPeer);}catch(InvalidOperationException){caught=true;}
        TickProjectileReflectionTransport();
        Check(caught && attempts==24 && p.delivery.OutboxCount==10,"throw also charges one attempt");
        Time.frameCount++;accept=true;
        TickProjectileReflectionTransport();
        Check(attempts==32,"next frame eligible even at identical float time");
        Time.frameCount++;Time.unscaledTime+=.125f;
        TickProjectileReflectionTransport();
        Check(attempts==34,"two first sends; eight wait for retry deadline");
        Time.frameCount++;Time.unscaledTime+=.125f;
        TickProjectileReflectionTransport();
        Check(attempts==42,"successful retry cadence");
        Time.frameCount++;Time.unscaledTime+=.25f;
        retire=true;FlushReflectionTransportBatch(manualPeer);
        Check(p.closed && p.delivery.Closed && attempts==43,"retirement stops batch");
        var channel=new ProjectileReflectionDeliveryChannel(Route());
        var body=new byte[]{7};
        channel.TryEnqueue(body,out seq);
        channel.Flush(0,delegate(byte[] packet){packet[packet.Length-1]=99;return false;},1);
        Check(channel.Flush(0,delegate(byte[] packet){return packet[packet.Length-1]==7;},1)==1,
            "ordinary public callback still owns its copy");
    }
    public static int Main(){
        try{return Run();}
        catch(Exception e){Console.WriteLine("FAIL "+e);return 1;}
    }
    static int Run(){
        // Retain strict equality with the explicitly upgraded compatibility of this baseline.
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410,"protocol");
        var sim=new EtgMultiplayerPlugin();
        sim.Terrain();sim.Freeze();
        long cells=Measure(sim.WarmCell);
        sim.PublishGoopBaselineCut(36);
        long replay=Measure(sim.WarmReplay);
        long blocked=new EtgMultiplayerPlugin().Blocked();
        new EtgMultiplayerPlugin().Budget();
        Check(cells==0 && replay==0 && blocked==0,"warm bytes");
        Console.WriteLine("R29A checks={0} failures={1} iterations={2} cellBytes={3} replayBytes={4} blockedBytes={5} allocatedBytes={6} wire={7} compat={8} native=false",
            checks,failures,N,cells,replay,blocked,cells+replay+blocked,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
static class TransactionDomains {public const byte ProjectileReflection=1;}
public struct TransactionKey {
    public readonly ulong TxnId;
    public TransactionKey(Guid branch,Guid origin,byte domain,ulong n){TxnId=n;}
    public bool IsValid{get{return TxnId!=0;}}
}
static class TxnState {public const byte Unknown=0,Executing=1,Executed=2,Indeterminate=3,Aborted=4;}
}
'@
) -join [Environment]::NewLine
Invoke-H2Fixture R29A $program @()
