#requires -Version 7.0
# In-memory, reflection-only C# 5 test. No generated files, sockets, Unity or game assemblies.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
function Source([string]$path) {
    $item = Get-Item -LiteralPath $path -Force
    while ($null -ne $item) {
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Link in input path: $($item.FullName)"
        }
        $item = [IO.Directory]::GetParent($item.FullName)
    }
    [IO.File]::ReadAllText($path)
}
function ReflectionUnit([string]$suffix) {
    $text = Source (Resolve-EtgmSrc $project "EtgMultiplayerProjectileReflection$suffix.cs")
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Parse failed: $suffix" }
    $tree.GetRoot().Members[0]
}
function Pick($scope, [string[]]$names) {
    foreach ($name in $names) {
        $matchesByName = @($scope.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($matchesByName.Count -ne 1) { throw "Expected one reflection member: $name" }
        $matchesByName[0].ToString()
    }
}

$leaseUnit = ReflectionUnit LeaseDiscovery
$flow = @($leaseUnit.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReflectionLeaseDiscoveryFlow' })
if ($flow.Count -ne 1) { throw 'Expected one real lease discovery owner' }
$aliases = @($leaseUnit.Parent.Usings | Where-Object Alias | ForEach-Object { $_.ToString() })
$leaseSource = $leaseUnit.ToString().Insert($leaseUnit.OpenBraceToken.Span.End - $leaseUnit.Span.Start,
    [Environment]::NewLine + ($aliases -join [Environment]::NewLine))
$enums = @($flow[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'LeaseMetric' })
if ($enums.Count -ne 1 -or $enums[0].Members.Count -ne 10) { throw 'Expected ten production lease metrics' }
$metricConstants = @($enums[0].Members | ForEach-Object {
    $n = $_.Identifier.ValueText
    "internal const int $n = (int)LeaseMetric.$n;"
}) -join [Environment]::NewLine
$fixture = (Source (Join-Path $PSScriptRoot 'ProjectileReflectionLeaseDiscoveryTests.cs')).Replace([string][char]13,'')
$legacyMetrics = @'
        private readonly int[] metrics = new int[10];
        private readonly List<PendingReflectionLeaseQuery> admissions = new List<PendingReflectionLeaseQuery>();
        partial void CountLeaseDiscovery(LeaseMetric metric) { metrics[(int)metric]++; }
        partial void RecordLeaseAdmission(PendingReflectionLeaseQuery admission) { admissions.Add(admission); }
        private int Metric(LeaseMetric metric) { return metrics[(int)metric]; }
'@
$observers = @'
        // Frozen scan oracle uses its own scratch list, never the candidate index's buffers.
        private readonly List<uint> reflectionLeaseQueryScratchKeys = new List<uint>(16);
        private int[] metrics { get { return ReflectionLeases.FixtureMetrics; } }
        private List<PendingReflectionLeaseQuery> admissions { get { return ReflectionLeases.FixtureAdmissions; } }
        private void CountLeaseDiscovery(int metric) { ReflectionLeases.FixtureCount(metric); }
        private void RecordLeaseAdmission(PendingReflectionLeaseQuery admission) { ReflectionLeases.FixtureRecord(admission); }
        private int Metric(int metric) { return metrics[metric]; }
'@
$legacyMetrics = $legacyMetrics.Replace([string][char]13,'')
if ([regex]::Matches($fixture,[regex]::Escape($legacyMetrics)).Count -ne 1) { throw 'Expected one legacy fixture metrics block' }
$fixture = $fixture.Replace($legacyMetrics,$observers)
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture).GetRoot()
$fixturePlugin = @($fixtureTree.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($fixturePlugin.Count -ne 1) { throw 'Expected one legacy fixture plugin' }
# Keep index and timer witnesses in the partial that actually owns those private types.
$heapProbe = (Pick $fixturePlugin[0] @('HeapInvariant')).Replace('HeapInvariant(LeaseHeap heap)', 'HeapInvariant(LeaseHeap heap, Action<bool,string> Check)')
$oldInvariant = Pick $fixturePlugin[0] @('Invariants')
$indexProbe = $oldInvariant.Replace('private void Invariants()', 'internal void FixtureInvariants(EtgMultiplayerPlugin host, ReflectionTransportFlow.PeerState peer, Action<bool,string> Check)')
$indexProbe = $indexProbe.Replace('projectileReflectionLifetime','host.LeaseDiscoveryLifetime').Replace('projectilesState.remoteProjectiles','host.LeaseRemoteProjectiles').Replace('peer.leaseQueries','EtgMultiplayerPlugin.LeaseQueriesFor(peer)')
$indexProbe = $indexProbe.Replace('ReflectionLeaseObjectCurrent(world,','ReflectionLeaseObjectCurrent(host, world,').Replace('TryGetProjectileReflectionLease(peer,','TryGetProjectileReflectionLease(host, peer,')
foreach ($timer in 'demand','active','dormant','future') {
    $indexProbe = $indexProbe.Replace("HeapInvariant(d.$timer);","HeapInvariant(d.$timer, Check);")
}
$fixture = $fixture.Replace((Pick $fixturePlugin[0] @('HeapInvariant')), '')
$fixture = $fixture.Replace($oldInvariant, 'private void Invariants() { ReflectionLeases.FixtureInvariants(this, peer, Check); }')
$oldClean = Pick $fixturePlugin[0] @('Clean')
$cleanProbe = $oldClean.Replace('private static void Clean(LeaseNode n)', 'internal static void FixtureClean(object node, Action<bool,string> Check)')
$brace = $cleanProbe.IndexOf('{')
if ($brace -lt 0) { throw 'Missing detached-node assertion body' }
$cleanProbe = $cleanProbe.Insert($brace + 1, [Environment]::NewLine + 'LeaseNode n = (LeaseNode)node;')
$fixture = $fixture.Replace($oldClean, 'private static void Clean(object node) { ReflectionLeaseDiscoveryFlow.FixtureClean(node, Check); }')
# Keep opaque observations of actual nodes and indexes; do not export their private types.
$relocations = [ordered]@{
    'LeaseDiscoveryIndex successor=a.leaseDiscovery;' = 'object successor=a.ReflectionLeases.FixtureIndex;'
    'successor==a.leaseDiscovery && successor.owner==a.peer' = 'successor==a.ReflectionLeases.FixtureIndex && a.ReflectionLeases.FixtureOwner(successor)==a.peer'
    'LeaseNode old=a.leaseDiscovery.byId[1];' = 'object old=a.ReflectionLeases.FixtureNode(1);'
    'LeaseNode n=a.leaseDiscovery.byId[1];' = 'object n=a.ReflectionLeases.FixtureNode(1);'
    'a.leaseDiscovery.nodes.Count' = 'a.ReflectionLeases.FixtureNodeCount'
    'n.urgent && n.demanded && n.demandUntil==2+ReflectionLeaseDemandSeconds' = 'a.ReflectionLeases.FixtureDemand(n, 2+ReflectionLeaseDemandSeconds)'
    'n.retry==a.leaseDiscovery.active' = 'a.ReflectionLeases.FixtureActiveRetry(n)'
    'ulong birth=old.birth;' = 'ulong birth=a.ReflectionLeases.FixtureBirth(old);'
    'old.birth!=birth' = 'a.ReflectionLeases.FixtureBirth(old)!=birth'
    'a.leaseDiscovery.byId[1]' = 'a.ReflectionLeases.FixtureNode(1)'
    'a.leaseDiscovery.byId[2].projectile' = 'a.ReflectionLeases.FixtureProjectile(2)'
    'a.leaseDiscovery.byId[2].world' = 'a.ReflectionLeases.FixtureWorld(2)'
    'a.leaseDiscovery.byId[2]' = 'a.ReflectionLeases.FixtureNode(2)'
    'a.leaseDiscovery.byId.ContainsKey(' = 'a.ReflectionLeases.FixtureHasNode('
    'a.leaseDiscovery.byId[3].lane==LeaseLane.None' = 'a.ReflectionLeases.FixtureIdle(3)'
    'LeaseDiscoveryIndex d=a.leaseDiscovery;' = 'object d=a.ReflectionLeases.FixtureIndex;'
    'old=d.byId[3];' = 'old=a.ReflectionLeases.FixtureNode(3);'
    'a.leaseDiscovery==null && d.owner==null && d.channel==null && d.lifetime==null' = 'a.ReflectionLeases.FixtureIndex==null && a.ReflectionLeases.FixtureClearedIndex(d)'
    'a.leaseDiscovery==null' = 'a.ReflectionLeases.FixtureIndex==null'
}
foreach ($old in $relocations.Keys) {
    if (!$fixture.Contains($old)) { throw "Missing private observation anchor: $old" }
    $fixture = $fixture.Replace($old, $relocations[$old])
}
$fixture = $fixture.Replace('LeasePendingCurrent(peer,a)', 'ReflectionLeases.FixturePendingCurrent(this, peer,a)')
$fixture = $fixture.Replace('a.LeasePendingCurrent(a.peer,retry)', 'a.ReflectionLeases.FixturePendingCurrent(a, a.peer,retry)')
$oldPeer = Pick $fixturePlugin[0] @('ReflectionTransportPeer')
$transport = Source (Resolve-EtgmSrc $project 'EtgMultiplayerPlayerChainLightningDamage.cs')
$transportPlugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($transport).GetRoot().Members[0].Members[0]
$peerSource = (Pick $transportPlugin @('ReflectionTransportScope','ReflectionTransportPeer')) -join [Environment]::NewLine
$fixture = $fixture.Replace($oldPeer,('private sealed class Peer { }' + [Environment]::NewLine + $peerSource))
$fixture = $fixture.Replace('new ReflectionTransportPeer();','new ReflectionTransportPeer { handle=7, ready=true };')
$fixture = $fixture.Replace('private sealed class NetworkProjectile','internal sealed class NetworkProjectile')
# Only the pre-existing in-memory Unity motion stand-in follows its fixture record visibility.
$fixture = $fixture.Replace('private sealed class ProjectileMotionHistory','internal sealed class ProjectileMotionHistory')
$fixture = $fixture.Replace('new object(), reflectionTransportScope;', 'new object(); private ReflectionTransportFlow.ScopeState reflectionTransportScope;')
$fixture = 'using LeaseMetric = EtgMultiplayer.ReflectionLeaseDiscoveryFlow.FixtureMetric;' + [Environment]::NewLine + $fixture
$flowProbe = @"
namespace EtgMultiplayer { using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile; internal sealed partial class ReflectionLeaseDiscoveryFlow {
    $heapProbe
    $indexProbe
    $cleanProbe
    internal object FixtureIndex { get { return leaseDiscovery; } }
    internal ReflectionTransportFlow.PeerState FixtureOwner(object index) { return ((LeaseDiscoveryIndex)index).owner; }
    internal bool FixtureClearedIndex(object index) {
        LeaseDiscoveryIndex value = (LeaseDiscoveryIndex)index;
        return value.owner == null && value.channel == null && value.lifetime == null;
    }
    internal int FixtureNodeCount { get { return leaseDiscovery.nodes.Count; } }
    internal bool FixtureHasNode(uint id) { return leaseDiscovery.byId.ContainsKey(id); }
    internal object FixtureNode(uint id) { return leaseDiscovery.byId[id]; }
    internal bool FixtureIdle(uint id) { return leaseDiscovery.byId[id].lane == LeaseLane.None; }
    internal Projectile FixtureProjectile(uint id) { return leaseDiscovery.byId[id].projectile; }
    internal NetworkProjectile FixtureWorld(uint id) { return leaseDiscovery.byId[id].world; }
    internal ulong FixtureBirth(object node) { return ((LeaseNode)node).birth; }
    internal bool FixtureDemand(object node, float until) {
        LeaseNode value = (LeaseNode)node;
        return value.urgent && value.demanded && value.demandUntil == until;
    }
    internal bool FixtureActiveRetry(object node) { return ((LeaseNode)node).retry == leaseDiscovery.active; }
    internal bool FixturePendingCurrent(EtgMultiplayerPlugin host, ReflectionTransportFlow.PeerState peer,
        EtgMultiplayerPlugin.PendingReflectionLeaseQuery pending) { return LeasePendingCurrent(host, peer, pending); }
    internal static class FixtureMetric { $metricConstants }
    internal readonly int[] FixtureMetrics = new int[10];
    internal readonly List<EtgMultiplayerPlugin.PendingReflectionLeaseQuery> FixtureAdmissions =
        new List<EtgMultiplayerPlugin.PendingReflectionLeaseQuery>();
    partial void CountLeaseDiscovery(LeaseMetric metric) { FixtureCount((int)metric); }
    partial void RecordLeaseAdmission(EtgMultiplayerPlugin.PendingReflectionLeaseQuery value) { FixtureRecord(value); }
    internal void FixtureCount(int metric) { FixtureMetrics[metric]++; }
    internal void FixtureRecord(EtgMultiplayerPlugin.PendingReflectionLeaseQuery value) { FixtureAdmissions.Add(value); }
} }
"@
$transportFlow = 'namespace EtgMultiplayer { internal static class ReflectionTransportFlow { ' +
    ((Pick (ReflectionUnit Transport).Members[0] @('ScopeState','PeerState','IPort','DropChannel','ClosePeer','Clear','Current','Due','Flush','CreateSender')) -join [Environment]::NewLine) + ' } }'
# Production message/lease/clock/snapshot operations; only their surrounding
# non-reflection dependencies (Unity, world maps, protocol primitives) are fake.
$parts = @(
    $fixture
    $leaseSource
    $flowProbe
    $transportFlow
    (ReflectionUnit Replicas).ToString()
    foreach ($unit in 'Delivery','Messages','Observation','State','ReplicaState') {
        (ReflectionUnit $unit).ToString()
    }
    (ReflectionUnit Capability).ToString()
    'namespace EtgMultiplayer {'
    Pick (ReflectionUnit Handoff) @('ProjectileReflectionParticipant','ProjectileReflectionLease',
        'ProjectileReflectionRequest','ProjectileReflectionGrant')
    'internal static class ProjectileReflectionAgunimNative {'
    Pick (ReflectionUnit Agunim).Members[0] @('IsReflectable')
    '} public partial class EtgMultiplayerPlugin : ReflectionTransportFlow.IPort<EtgMultiplayerPlugin.ReflectionTransportPeer> {'
    @'
    // This reflection-only fixture installs no Site7 borrow.
    private void ProjectileAudioRetire(Projectile p) { }
    Dictionary<int,ReflectionTransportPeer> ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Peers { get { return reflectionTransportPeers; } }
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Scope {
        get { return reflectionTransportScope; } set { reflectionTransportScope = value; }
    }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ScopeCurrent(ReflectionTransportFlow.ScopeState s) { return sessionStarted && ReferenceEquals(s, reflectionTransportScope); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.IdentityCurrent(ReflectionTransportPeer p) { return ReflectionTransportPeerCurrent(p); }
    float ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Now { get { return Time.unscaledTime; } }
    int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Frame { get { return Time.frameCount; } }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Send(ReflectionTransportPeer p, byte[] b) { return SendReflectionTransportPacket(p,b); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Release(ReflectionTransportPeer p, ProjectileReflectionMessageDelivery c) { ReleaseLeaseChannel(p,c); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Retired() { reflectionTransportRetired++; }
    // WF-5 supplies a memory stream directly; no live handshake or transport tick.
    ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextClient { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextHost { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Client { get { throw new NotSupportedException(); } }
    int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ManualPeer { get { throw new NotSupportedException(); } }
    uint ReflectionTransportFlow.IPort<ReflectionTransportPeer>.EnvelopeBinding { get { throw new NotSupportedException(); } }
    ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CaptureScope() { throw new NotSupportedException(); }
    ReflectionTransportPeer ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CapturePeer(int h) { throw new NotSupportedException(); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Rejected() { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.HasConsumer { get { throw new NotSupportedException(); } }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ApplyPending(ReflectionTransportPeer p) { throw new NotSupportedException(); }
    bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Dispatch(ReflectionTransportPeer p, ProjectileReflectionMessage m) { throw new NotSupportedException(); }
    void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.RetryAndPublish(ReflectionTransportPeer p, float n, ProjectileReflectionMessageDelivery c) { throw new NotSupportedException(); }
'@
    # Run the real pool prefix before the native birth hooks. Only this callback
    # is projected from the world layer; unrelated housekeeping is stubbed.
    $world = Source (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileNativeCapture.cs')
    $plugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($world).GetRoot().Members[0].Members[0]
    Pick $plugin @('NetworkProjectileReused')
    $projectiles = Source (Resolve-EtgmSrc $project 'EtgMultiplayerProjectiles.cs')
    $projectilePlugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($projectiles).GetRoot().Members[0].Members[0]
    Pick $projectilePlugin @('ClientReflectionPredictionPhase','ClientReflectionPredictionState')
    $trap = Source (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileTrapBridge.cs')
    $trapPlugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($trap).GetRoot().Members[0].Members[0]
    Pick $trapPlugin @('LeaseSnapshotChanged','LeaseReplicaMaterialized','ReleaseLeaseChannel',
        'ReleaseLeaseLifetime','CaptureLeaseBirth','InvalidateLeaseBirth','MarkLeaseTopologyDirty',
        'PendingReflectionLeaseQuery','TierZeroProjectileLeaseFlushCore','tier0LeaseFlush','ReflectionLeases',
        'LeaseDiscoveryClient','LeaseDiscoveryLifetime','LeaseRemoteProjectiles','TryGetLeaseProjectileId',
        'LeasePeerCurrent','IsManualLeasePeer','LeaseQueriesFor','ReadLeaseObjectIdentity',
        'ReadHostProjectileReflectionLease','ReflectionLeaseObjectCurrent','TryGetProjectileReflectionLease',
        'RetireProjectileReflectionLease','NoteProjectileReflectionLeaseDemand','TryEnqueueImmediateTier0LeaseQuery',
        'QueueProjectileReflectionLeaseQueries','ApplyProjectileReflectionLeaseReply','HandleProjectileReflectionLeaseLookup',
        'reflectionLeaseQueries','reflectionLeasePrefetch','deferTier0LeaseFlush',
        'ReflectionLeaseQueryInterval','ReflectionLeaseQueryTimeout','ReflectionLeaseDemandSeconds','SetReflectionLeasePrefetch')
    $callers = (ReflectionUnit Callers).Members[0]
    Pick $callers @('LeaseSnapshotChanged','LeaseReplicaMaterialized','ApplyProjectileReflectionSnapshot')
    $adapter = @($callers.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReflectionReplicaAdapter' })
    if ($adapter.Count -ne 1) { throw 'Expected real snapshot adapter owner' }
    'private struct ReflectionReplicaAdapter : ProjectileReflectionReplicaFlow.IWorld {'
    Pick $adapter[0] @('owner','peer','ReflectionReplicaAdapter','Delivery','Accepts','Removed','TryFind','HasPending',
        'NewerSample','BoundBody','Adopt','ReflectionReplicaCurrent')
    @'
    // WF-5 injects lease materialization notifications; #2130 separately runs engine-body replay.
    public void Reassert(NetworkProjectile s, Projectile p, ProjectileReflectionObservation o) { throw new NotSupportedException("engine replay"); }
    public void Materialize(NetworkProjectile s, Projectile p, ProjectileReflectionObservation o,
        ProjectileReflectionAgunimState a) { throw new NotSupportedException("engine replay"); }
'@
    '}'
    Pick (ReflectionUnit Native).Members[0] @(
        'ReleaseLeaseLifetime','CaptureLeaseBirth','InvalidateLeaseBirth','MarkLeaseTopologyDirty',

        'RememberClientReflectionProjection','RememberClientReflectionProjections','RememberedClientReflectionProjection',
        'ForgetClientReflectionBirth','NativeReflectionSpawn','NativeReflectionQuarantine','NativeReflectionQuarantined',
        'FindNativeReflectionQuarantine','StopNativeReflectionObject','ProjectileReflectionSpawnPrefix',
        'ProjectileReflectionSpawnObserveFinalizer','ProjectileReflectionSpawnFinalizer')
    Pick $transportPlugin @('ReleaseLeaseChannel','ReflectionTransportDue',
        'CloseReflectionTransportPeer','ClearProjectileReflectionTransport','FlushReflectionTransportBatch')
    $nativePlugin = (ReflectionUnit Native).Members[0]
    $holder = @($nativePlugin.Members | Where-Object { $_.Declaration -and $_.Declaration.Type -and $_.Declaration.Type.ToString() -ceq 'ProjectileReflectionCapability' })
    if ($holder.Count -ne 1) { throw 'Expected one native capability owner' }
    $holder[0].ToString()
    Pick $nativePlugin @('NoteRuntimeObservedReflector','UpdateProjectileReflectionLeasePrefetch')
    # Project only this self-contained memory test. No loopback/sockets or test executable.
    $cases = Source (Join-Path $PSScriptRoot 'ProjectileReflectionDeliveryTests.cs')
    $deliveryFixture = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($cases).GetRoot().Members[0]
    Pick $deliveryFixture @('LeaseQueryAckHole')
    '} }'
)
$compilerErrors = @()
$types = @(Add-Type -TypeDefinition ($parts -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/warn:0' -PassThru -ErrorAction Continue -ErrorVariable +compilerErrors)
if ($compilerErrors.Count) {
    throw (($compilerErrors | ForEach-Object { $_.Exception.Message }) -join [Environment]::NewLine)
}
$entry = @($types | Where-Object FullName -CEQ 'EtgMultiplayer.EtgMultiplayerPlugin')
if ($entry.Count -ne 1) { throw 'Expected one freshly compiled lease fixture entry' }
$entry[0]::RunLeaseDiscoveryTests()
