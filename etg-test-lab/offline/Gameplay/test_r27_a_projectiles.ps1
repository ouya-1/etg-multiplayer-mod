#requires -Version 7.0
param([switch]$BeholsterOnly)
# Offline C# 5 probe. Compile production methods/slices; no Unity, native pool or network.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
function Resolve-ProjectileSource([string]$name) {
    $matches = @(Get-ChildItem -LiteralPath $src -Filter ("EtgMultiplayer" + $name + ".cs") -Recurse -File)
    if ($matches.Count -ne 1) { throw "Expected one source file for $name; found $($matches.Count)" }
    $matches[0].FullName
}
function Read-Source($name) {
    [IO.File]::ReadAllText((Resolve-ProjectileSource $name))
}
function Part([string]$source, [string]$start, [string]$end) {
    $a = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $source.IndexOf($end, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end after $start" }
    $source.Substring($a, $b - $a)
}
# Native types are stubbed; the lifecycle service, private-record adapter, gun
# description/resolution and wire map translation methods are production source.
$beholster = Read-Source BeholsterCharge
$shots = Read-Source PlayerShots
$adapterDecl = (Part $beholster 'public partial class EtgMultiplayerPlugin' '        // Beholster projectile adapter.').TrimEnd()
$adapter = Part $beholster '        // Beholster projectile adapter.' '        // End Beholster projectile adapter.'
$methods = Part $shots '        private static tk2dBaseSprite PlayerShotSprite(' '        private NetworkProjectile DescribePlayerShot('
$mapping = Part (Read-Source PlayerMeshes) '        private ushort ToWireGunId(' '        internal sealed class RemoteWeaponDescriptor'
$owner = Part (Read-Source ProjectileReplicaLifecycle) 'internal readonly BeholsterProjectileSources BeholsterSources' 'internal NetworkProjectile RentClientNetworkProjectile('
$projection = @('using System; using System.Collections.Generic; using UnityEngine;','namespace EtgMultiplayer {',
    "internal sealed class ProjectileReplicaLifecycle { $owner }",$adapterDecl,$adapter,$methods,$mapping,'} }') -join [Environment]::NewLine
$probeDir = Join-Path ([IO.Path]::GetTempPath()) ('.r27-a-beholster-' + [guid]::NewGuid().ToString('N'))
$probeCs = Join-Path $probeDir 'Adapter.cs'
$probeExe = Join-Path $probeDir 'Beholster.exe'
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$oldTmp,$oldTemp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $probeDir
try {
    $env:TMP=$env:TEMP=$probeDir
    [IO.File]::WriteAllText($probeCs,$projection)
    $core = Resolve-ProjectileSource BeholsterProjectiles
    $test = Join-Path $PSScriptRoot 'BeholsterProjectileTests.cs'
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 /nowarn:0649 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$probeExe" $core $probeCs $test
    if ($LASTEXITCODE) { throw "Beholster compile failed: $LASTEXITCODE" }
    & $probeExe
    if ($LASTEXITCODE) { throw "Beholster test failed: $LASTEXITCODE" }
} finally {
    $env:TMP,$env:TEMP=$oldTmp,$oldTemp
    [IO.File]::Delete($probeExe)
    [IO.File]::Delete($probeCs)
    [IO.Directory]::Delete($probeDir,$false)
}
if ($BeholsterOnly) { return }

$p = Read-Source Projectiles
$wire = Read-Source Protocol
if (!$wire.Contains('public const byte Revision = 255;') -or
    !$wire.Contains('public const int CompatibilityRevision = 410;')) { throw 'Unexpected protocol' }
# The capture owner index is now per-projectile-state, rather than a plug-in field.
# Bind the declaration and all three capture/cleanup edges before projecting the wire constants.
$stateOwner = Read-Source ProjectilesState
$captureOwner = Read-Source ProjectileNativeCapture
if ($stateOwner -cnotmatch 'internal readonly Dictionary<AIBulletBank, int> enemyScriptOwners\s*=\s*new Dictionary<AIBulletBank, int>\(\);' -or
    $captureOwner -cnotmatch 'plugin\.projectilesState\.enemyScriptOwners\[bank\]\s*=\s*owner;' -or
    $captureOwner -cnotmatch 'projectilesState\.enemyScriptOwners\.TryGetValue\(bank,\s*out owner\)' -or
    $captureOwner -cnotmatch 'plugin\.projectilesState\.enemyScriptOwners\.Remove\(__instance\.BulletManager\)' -or
    $p -cnotmatch 'projectilesState\.enemyScriptOwners\.Clear\(\);') { throw 'Enemy script owner capture/cleanup is not bound to the projectile state' }
# The probe projects the real declarations into its isolated host. Keep named
# AST owners so a moved field cannot capture an unrelated neighboring service.
function TypeNode($source,$type) {
    $nodes=@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
    if($nodes.Count -ne 1){throw "Expected one type $type"}
    $nodes[0]
}
function Decl($type,[string]$name) {
    $hits=@($type.Members|Where-Object {$_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name})
    if($hits.Count -ne 1){throw "Expected one real $($type.Identifier.ValueText).$name"}
    $hits[0].ToString()
}
function FlatState([string]$text) { $text.Replace('projectilesState.','').Replace('EtgMultiplayerPlugin.','') -creplace '^internal ', 'private ' }
function Replica([string]$text) {
    $text.Replace('Port port, ','').Replace('Port port','').Replace('(port, ','(').
        Replace('port.State.','').Replace('Port.','').Replace('port.','').
        Replace('ResolveBeholsterProjectilePrefab(state, owner)','ResolveBeholsterProjectilePrefab(state, (EnemyState)owner)')
}
function Birth([string]$text) {
    $text.Replace('EtgMultiplayerProjectilesState projectilesState = host.State;','').
        Replace('BirthHost host, ','').Replace('BirthHost.NowMs()','BirthGroupNowMs()').
        Replace('BirthHost.Now','Time.unscaledTime').Replace('BirthHost.UnpausedDelta','(BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f)').
        Replace('BirthHost.Frame','Time.frameCount').Replace('BirthHost.ExtrapolationLimit','RemoteProjectileExtrapolationLimit').
        Replace('BirthHost.InitialVelocity','InitialRemoteProjectileVelocity').Replace('host.IgnoreCollisionLayers','AddTrackedCollisionLayerIgnoreOverride').
        Replace('host.ApplyVisual','ApplyProjectileVisual').Replace('host.StartPresentation','StartPresentation').
        Replace('host.RecordSpawn','RecordSpawn').Replace('host.QueueTier0','QueueTier0').
        Replace('(projectilesState, ','(').Replace('(host, ','(').Replace('SpeculativeRigidbody rigidbody','Body rigidbody').
        Replace('private static bool CommitPreparedGroupMember','private bool CommitPreparedGroupMember').
        Replace('internal static void PrefetchTier0Reflection','private void PrefetchTier0Reflection').
        Replace('projectilesState.','')
}
$null=Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
$null=Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$state=TypeNode $stateOwner EtgMultiplayerProjectilesState
$hostType=TypeNode $p EtgMultiplayerPlugin
$nativeType=TypeNode $captureOwner EtgMultiplayerPlugin
$runtime=Read-Source ProjectileReplicaLifecycle
$replicaType=TypeNode $runtime ProjectileReplicaLifecycle
$birthType=TypeNode (Read-Source ProjectileBirthRuntime) ProjectileBirthGroupFlow
$birthPort=TypeNode (Read-Source EnemyProjectileSpeed) ProjectileBirthHost
$captureLedgerSource=Read-Source ProjectileCaptureLedgerCore
$captureLedger=TypeNode $captureLedgerSource ProjectileCaptureLedgerCore
$members = @(
    foreach($name in 'MsgProjectileRemove','TrapOwnerFamily','EnemyBulletTemplateCapacity','OwnerResourceIndexCapacity','RemoteProjectileExtrapolationLimit',
        'RemoteProjectileExplosion','RemoteProjectileCollision'){ (Decl $hostType $name) -creplace '^internal ', 'private ' }
    foreach($name in 'hostProjectiles','hostProjectileIds','remoteProjectiles','remoteProjectileIds','pendingProjectiles',
        'projectileRemovePacket','projectileImpactPacket','projectileExplosionPacket','scratchPlainRemoveIds','plainProjectileRemovePackets',
        'removedProjectileIds','preparedProjectiles','preparedProjectileIds','preparedHideStates','captureLedger',
        'enemyBulletTemplates','enemyBulletTemplateUse','enemyBulletTemplateEvictions','enemyBulletTemplateLiveRefs','enemyBulletTemplatePendingRefs',
        'ownerResourceKeys','scratchResourceOwners','scratchReferencedResources','evictionKeys','evictionUse','evictionRefs','replicaMetrics',
        'SampleOwnerIndex','SampleTemplates','ResetOwnerIndex','ProjectileReplicaMetricsCore'){
        FlatState (Decl $state $name)
    }
    'sealed class ProjectileCaptureLedgerCore {'
    foreach($name in 'plainRemoveFrame','NeedsRemoveFlush','QueuePlainRemove'){ Decl $captureLedger $name }
    '}'
    foreach($name in 'RemoveHostProjectile','UnlinkHostProjectile','ClearHostReflectionFlags','RemoveHostProjectilesBatched','FlushPlainProjectileRemoves','BankProjectileComponent'){
        FlatState (Decl $nativeType $name)
    }
    FlatState (Decl $state 'bankProjectileComponents')
    Decl (TypeNode (Read-Source PlayerProjectileTargets) EtgMultiplayerPlugin) BroadcastProjectilePacket
    $gate=@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source PacketValidation)).GetRoot().DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompleteProjectileRemoveRange' })
    if($gate.Count -ne 1){throw 'Missing real projectile remove range gate'}
    $gate[0].ToString().Replace('Values.IsFinite(', 'IsFinite(')
    Decl (TypeNode (Read-Source ProjectileTrapBridge) EtgMultiplayerPlugin) IsTrapOwner
    foreach($name in 'ResourceGuidFor','ResolveResourceKey','ResolveProjectilePrefab','RememberBulletTemplate','RefreshResourceTelemetry','ReferencedResourceKeys','ReplicaBorrowCurrent'){
        Replica ((Decl $replicaType $name) -creplace '^internal ', 'private ')
    }
    (Decl $birthPort 'NowMs').Replace('NowMs()', 'BirthGroupNowMs()')
    foreach($name in 'StartPresentation','RecordSpawn','QueueTier0'){
        ((Decl $birthPort $name) -creplace '^internal ', 'private ').Replace('owner.','')
    }
    foreach($name in 'CommitPreparedGroupMember','PrefetchTier0Reflection'){ Birth (Decl $birthType $name) }
    ((Replica ((Part $runtime 'internal void ApplyProjectileVisual(' 'if (!primed || state.appliedDamage') + '}')) -creplace '^internal ', 'private ')
) -join [Environment]::NewLine
$ordinary = Replica (Part $runtime '// #13: O(1) reflection projection' 'if (Port.auditNoReplicaRigidbody)')
$floor = FlatState (@(
    Part $p 'loopCache.Clear(); hostLoopAnimSuppressedResends = 0;' 'projectilesState.retiredHostProjectileStates.Clear();'
    Part $p 'projectilesState.enemyBulletTemplates.Clear();' '// R5 (plan 8.2.1)'
    Part $p 'projectilesState.ownerResourceKeys.Clear();' 'projectilesState.trapBulletTemplates.Clear();'
) -join [Environment]::NewLine)
# Bind the actual Unity frame-entry method, not a same-named call elsewhere in Mod.
function LateKey($node) { ($node.DescendantTokens() | ForEach-Object { $_.Text }) -join '' }
function Assert-LateProjectileFlush([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $null, '', $null, [Threading.CancellationToken]::None)
    $owners = @($tree.GetRoot().Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } |
        ForEach-Object { $_.Members } | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
    $methods = @($owners.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'LateUpdate'
    })
    if ($methods.Count -ne 1 -or !$methods[0].Body -or $methods[0].ContainsDiagnostics -or $methods[0].ContainsDirectives -or
        $methods[0].Modifiers.ToString() -cne 'private' -or $methods[0].ReturnType.ToString() -cne 'void' -or
        $methods[0].ParameterList.Parameters.Count) { throw 'Expected one real EtgMultiplayerPlugin.LateUpdate()' }
    $method = $methods[0]
    $flushes = @($method.Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        ($_.Expression.Identifier.ValueText -ceq 'FlushPlainProjectileRemoves' -or
         $_.Expression.Name.Identifier.ValueText -ceq 'FlushPlainProjectileRemoves')
    })
    if ($flushes.Count -ne 1) { throw 'LateUpdate: expected one remove flush' }

    $stages = @('TickLateGameplay();','DrawSmoothing.Tick();','FlushPlainProjectileRemoves();','FlushBirthGroupBatch(false);',
        'FlushStateCoalescer();','if(steamSocketsTransport!=null)steamSocketsTransport.FlushFrame();')
    $selected = @{}
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('LateFrameReachability').AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]] @($tree))
    $model = $compilation.GetSemanticModel($tree)
    $previous = -1
    foreach ($stage in $stages) {
        $matches = @($method.Body.Statements | Where-Object { (LateKey $_) -ceq $stage })
        if ($matches.Count -ne 1) { throw "LateUpdate: missing or nested stage $stage" }
        $statement = $matches[0]
        $flow = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($model,$statement)
        if (!$flow.Succeeded -or !$flow.StartPointIsReachable) { throw "LateUpdate: unreachable stage $stage" }
        if ($statement.SpanStart -le $previous) { throw "LateUpdate: frame flush order changed at $stage" }
        $selected[$stage] = $statement
        $previous = $statement.SpanStart
    }
    # Reachability alone accepts "if (ready) return;" before an otherwise live
    # flush. Treat that CFG block as a cut: any normal exit reachable without
    # visiting it means at least one frame can quietly retain remove packets.
    $flushStatement = $selected[$stages[2]]
    $cfg = [Microsoft.CodeAnalysis.FlowAnalysis.ControlFlowGraph]::Create($method,$model,[Threading.CancellationToken]::None)
    $flushBlocks = @($cfg.Blocks | Where-Object {
        $_.IsReachable -and @($_.Operations | Where-Object { $_.Syntax.Span.Equals($flushStatement.Span) }).Count -eq 1
    })
    if ($flushBlocks.Count -ne 1) { throw 'LateUpdate: expected one executable remove-flush block' }
    $todo = [Collections.Generic.Queue[int]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    $todo.Enqueue($cfg.Blocks[0].Ordinal)
    while ($todo.Count -gt 0) {
        $ordinal = $todo.Dequeue()
        if ($ordinal -eq $flushBlocks[0].Ordinal -or !$seen.Add($ordinal)) { continue }
        $block = $cfg.Blocks[$ordinal]
        if ($block.Kind -eq 'Exit') { throw 'LateUpdate: normal exit bypasses remove flush' }
        # Roslyn provides no ordinary predecessor edge for some exception
        # handlers. A new protected region before the cut needs its own proof.
        for ($region=$block.EnclosingRegion; $region; $region=$region.EnclosingRegion) {
            if ($region.Kind -in 'Try','Catch','Filter','Finally') { throw 'LateUpdate: unreviewed protected flow before remove flush' }
        }
        $edges = @($block.FallThroughSuccessor,$block.ConditionalSuccessor)
        $value = $block.BranchValue
        if ($null -ne $value -and $value.ConstantValue.HasValue -and $value.ConstantValue.Value -is [bool]) {
            if ($block.ConditionKind -eq 'WhenTrue') { $edges = @($edges[[int]$value.ConstantValue.Value]) }
            if ($block.ConditionKind -eq 'WhenFalse') { $edges = @($edges[[int](!$value.ConstantValue.Value)]) }
        }
        foreach ($edge in $edges) {
            if ($null -eq $edge -or $null -eq $edge.Destination -or !$edge.Destination.IsReachable) { continue }
            if ($edge.FinallyRegions.Length -gt 0) { throw 'LateUpdate: unreviewed finally edge before remove flush' }
            if ($edge.Semantics -in 'Regular','Return') { $todo.Enqueue($edge.Destination.Ordinal) }
        }
    }

    $gameplay = @($method.Parent.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickLateGameplay' -and $_.Body
    })
    if ($gameplay.Count -ne 1) { throw 'Expected one TickLateGameplay in the frame owner' }
    [pscustomobject]@{ Method=$method; Remove=$selected[$stages[2]]; Birth=$selected[$stages[3]]; Gameplay=$gameplay[0] }
}
$mod = Read-Source Mod
$frame = Assert-LateProjectileFlush $mod
$remove = $frame.Remove
$birth = $frame.Birth
$deleted = $mod.Remove($remove.SpanStart,$remove.Span.Length)
$moveAt = $frame.Gameplay.Body.OpenBraceToken.Span.End
if ($moveAt -le $remove.Span.End) { throw 'Unable to relocate remove flush for negative control' }
$moved = $deleted.Insert($moveAt - $remove.Span.Length, [Environment]::NewLine + $remove.ToString() + [Environment]::NewLine)
$swapped = $mod.Remove($birth.SpanStart,$birth.Span.Length).Insert($birth.SpanStart,$remove.ToString()).
    Remove($remove.SpanStart,$remove.Span.Length).Insert($remove.SpanStart,$birth.ToString())
$variants = @(
    @('deleted', $deleted, 'expected one remove flush'),
    @('moved to TickLateGameplay', $moved, 'expected one remove flush'),
    @('swapped with birth', $swapped, 'frame flush order changed'),
    @('unreachable', $mod.Insert($remove.SpanStart,'return; '), 'unreachable stage FlushPlainProjectileRemoves'),
    @('conditional early return', $mod.Insert($remove.SpanStart,'if (profileEnabled) return; '), 'normal exit bypasses remove flush')
)
foreach ($variant in $variants) {
    if ($variant[1] -ceq $mod) { throw "Ineffective LateUpdate variant: $($variant[0])" }
    try { $null = Assert-LateProjectileFlush $variant[1] }
    catch {
        if (!$_.Exception.Message.Contains($variant[2])) { throw }
        continue
    }
    throw "LateUpdate variant escaped: $($variant[0])"
}
Write-Output "R27A_LATEUPDATE mutationsRejected=$($variants.Count)"
$lateUpdate = $frame.Method.ToString()
$fixture = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
class Probe {
    $members

    const uint Magic = 0x4D475445;
    const byte BeholsterOverrideProjectileKind = 3, ForgeHammerProjectileKind = 3, RoomChallengeProjectileKind = 4;
    static class Time { public static float unscaledTime=1, unscaledDeltaTime=0.016f; public static int frameCount=1; }
    static class BraveTime { public static float DeltaTime=0.016f; }
    struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
    struct Vector3 { public Vector3(float x,float y,float z){} }
    class Transform { public Vector3 position; }
    class Body { public Vector2 Velocity; public bool CollideWithTileMap; public void Reinitialize(){} }
    class Projectile {
        public bool IsReflectedBySword, nativeTier, enabled, collidesWithPlayer;
        public int LastReflectedSlashId;
        public Transform transform=new Transform();
        public Body specRigidbody=new Body();
        public void UpdateCollisionMask(){}
    }
    class NetworkProjectile {
        public uint id,birthGroupKey,replicaGeneration;
        public int owner,committedFrame;
        public byte kind,module,variant,terminalEffects,flags,appliedFlags;
        public ushort template;
        public Projectile projectile;
        public RemoteProjectileExplosion terminalExplosion;
        public RemoteProjectileCollision terminalCollision;
        public Vector2 velocity,clientSmoothVel;
        public float angle,clientPendingSampleTime,clientVisualAngle,receivedAt;
        public bool visualPrimed,clientSnapped,clientHasPendingSample,clientVisualAngleInit,isTier0Reflectable;
        public bool? reflectionLeaseNativeSource;
        public ProjectileMotionHistory motion;
        public Clock clock;
    }
    static int checks,failures;
    const int Iterations=6000;
    static void Check(bool ok,string label) {
        checks++;
        if(!ok) throw new Exception(label);
    }
    static void Run(string name,Action test) {
        try { test(); }
        catch(Exception error){ failures++; Console.WriteLine("FAIL {0}: {1}",name,error.Message); }
    }
    static long Measure(Action step,int warm=256) {
        for(int i=0;i<warm;i++) step();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<Iterations;i++) step();
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static bool IsFinite(float x){return !float.IsInfinity(x) && !float.IsNaN(x);}
    List<int> loopCache=new List<int>();
    long hostLoopAnimSuppressedResends;
    void FloorReset() { $floor }

    // The whole real frame-entry body runs. Only the unrelated gameplay, profiling,
    // presentation and transport boundaries below are inert or record their call phase.
    $lateUpdate
    bool profileEnabled, auditFrame;
    System.Diagnostics.Stopwatch profileClock;
    OfflineSteamFrame steamSocketsTransport;
    int latePhase;
    static int frameChecks;
    static void CheckFrame(bool ok,string label) {
        frameChecks++;
        if(!ok) throw new Exception(label);
    }
    void TickLateGameplay(){
        if(auditFrame) { CheckFrame(latePhase==0 && sent==0,"no remove before late gameplay"); latePhase=1; }
    }
    void AllocLateProbe(){}
    static class DrawSmoothing { internal static void Tick(){} }
    void FlushBirthGroupBatch(bool force){
        if(auditFrame) { CheckFrame(!force && latePhase==1 && sent==1,"send before birth flush"); latePhase=2; }
    }
    void FlushStateCoalescer(){
        if(auditFrame) { CheckFrame(latePhase==2,"state flush after birth"); latePhase=3; }
    }
    void ProfileLateUpdate(long start){}
    sealed class OfflineSteamFrame {
        readonly Probe owner;
        internal OfflineSteamFrame(Probe owner){this.owner=owner;}
        internal void FlushFrame(){
            if(owner.auditFrame) { CheckFrame(owner.latePhase==3,"transport flush after state"); owner.latePhase=4; }
        }
    }

    // Capture at the synchronous world-send boundary. Exercise the real 0x31 shape gate.
    int sent, plainCount, specialCount, returned, retired;
    bool rebind,nestSend;
    void RetireHostProjectileReflection(Projectile p) {
        retired++;
        if(!rebind) return;
        rebind=false;
        hostProjectileIds[p]=900;
        hostProjectiles[900]=new NetworkProjectile {id=900,projectile=p};
        p.IsReflectedBySword=true;
        p.LastReflectedSlashId=900;
    }
    void RemoveMineFlayerTrailCapture(uint id){}
    void ForgetMeduziProjectileVisual(uint id){}
    void ReturnHostNetworkProjectile(NetworkProjectile s){returned++;}
    bool BroadcastWorldPacket(byte[] packet) {
        if(auditFrame) CheckFrame(latePhase==1 && sent==0,"one remove in frame-end send phase");
        Check(BitConverter.ToUInt32(packet,0)==Magic && packet[4]==0x31 && packet[5]==0 &&
            IsCompleteProjectileRemoveRange(packet,0,packet.Length),"remove shape");
        sent++;
        if(packet[7]!=0) {
            uint id=BitConverter.ToUInt32(packet,8);
            Check(packet[6]==1 && (packet[7]==8 && packet.Length==28 && id==201 && BitConverter.ToSingle(packet,12)==13f ||
                packet[7]==1 && packet.Length==44 && id==202 && BitConverter.ToSingle(packet,28)==17f),"terminal payload");
            specialCount++;
        } else {
            for(int i=0;i<packet[6];i++)
                Check(BitConverter.ToUInt32(packet,8+4*i)==++plainCount,"remove id/order");
            if(nestSend){
                nestSend=false;
                scratchPlainRemoveIds.Add(3); scratchPlainRemoveIds.Add(4);
                FlushPlainProjectileRemoves();
                Check(BitConverter.ToUInt32(packet,8)==1 && BitConverter.ToUInt32(packet,12)==2,"nested batch alias");
            }
        }
        return true;
    }
    readonly NetworkProjectile[] host=new NetworkProjectile[130];
    readonly List<uint> ids=new List<uint>(140);
    void Bind(int count) {
        sent=plainCount=returned=retired=specialCount=0;
        ids.Clear();
        for(int i=0;i<count;i++){
            NetworkProjectile s=host[i];
            if(s==null) host[i]=s=new NetworkProjectile{id=(uint)i+1,projectile=new Projectile()};
            s.projectile.IsReflectedBySword=true;
            s.projectile.LastReflectedSlashId=77;
            hostProjectiles.Add(s.id,s);
            hostProjectileIds.Add(s.projectile,s.id);
            ids.Add(s.id);
        }
    }
    void Batch(int count) {
        Bind(count);
        ids.Add(1); ids.Add(999);
        RemoveHostProjectilesBatched(ids); LateUpdate();
        Check(sent==(count+63)/64 && plainCount==count && retired==count && returned==count &&
            hostProjectiles.Count==0 && hostProjectileIds.Count==0,"dedup/split");
    }
    void BatchFlags() {
        Batch(130);
        for(int i=0;i<130;i++) Check(!host[i].projectile.IsReflectedBySword &&
            host[i].projectile.LastReflectedSlashId==0,"stale batch reflection");
    }
    void Mixed() {
        Bind(65);
        for(uint id=201;id<=202;id++){
            var s=new NetworkProjectile{id=id,projectile=new Projectile()};
            if(id==201){s.terminalEffects=8; s.terminalCollision=new RemoteProjectileCollision{x=13};}
            else {s.terminalEffects=1; s.terminalExplosion=new RemoteProjectileExplosion{position=new Vector2(17,0)};}
            ids.Insert(2,id);
            hostProjectiles.Add(id,s); hostProjectileIds.Add(s.projectile,id);
        }
        RemoveHostProjectilesBatched(ids); LateUpdate();
        Check(plainCount==65 && specialCount==2 && sent==4 && returned==67 && retired==67,"terminal separation");
    }
    void NestedSend(){
        Bind(2); nestSend=true; RemoveHostProjectilesBatched(ids); LateUpdate();
        Check(plainCount==4 && sent==2,"nested count");
    }
    void Rebind() {
        Bind(1); rebind=true;
        int frame=Time.frameCount;
        RemoveHostProjectilesBatched(ids);
        CheckFrame(sent==0 && scratchPlainRemoveIds.Count==1 && returned==1,"sub-capacity remove remains queued");
        auditFrame=true;
        steamSocketsTransport=new OfflineSteamFrame(this);
        LateUpdate();
        CheckFrame(latePhase==4 && Time.frameCount==frame && sent==1 && plainCount==1 &&
            scratchPlainRemoveIds.Count==0,"sub-capacity remove sent in the same LateUpdate");
        auditFrame=false;
        try {
            ++Time.frameCount;
            LateUpdate();
            CheckFrame(Time.frameCount==frame+1 && sent==1 && plainCount==1 &&
                scratchPlainRemoveIds.Count==0 && captureLedger.NeedsRemoveFlush(Time.frameCount),
                "empty next frame must not resend the retired ID");
        } finally { Time.frameCount=frame; }
        Projectile p=host[0].projectile;
        Check(hostProjectileIds.ContainsKey(p) && hostProjectileIds[p]==900 && p.IsReflectedBySword &&
            p.LastReflectedSlashId==900 && hostProjectiles.Count==1,"replacement bind erased");
    }
    void HostReset(){
        Bind(2); FloorReset();
        Check(hostProjectiles.Count==0 && hostProjectileIds.Count==0 &&
            !host[0].projectile.IsReflectedBySword && host[1].projectile.LastReflectedSlashId==0,"floor flags");
    }
    int size;
    void BatchStep(){ Batch(1+size++%64); }

    // The Unity prefab factories are stubs; cache lookup, identity, pin scan and admission are real.
    class KilledEnemiesBecomeProjectileModifier { public Projectile BaseProjectile; }
    class GameObject { public T GetComponent<T>() where T:class { return null; } }
    class Bullet { public GameObject BulletObject; }
    class AIBulletBank { public List<Bullet> Bullets; }
    class Module { public Projectile[] projectiles; }
    class Gun { public Module DefaultModule; }
    class Shooter { public Gun EquippedGun; }
    class AIActor { public AIBulletBank bulletBank; public Shooter aiShooter; public Projectile prefab; }
    class EnemyState { public string guid; public AIActor actor; }
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    readonly Dictionary<int,string> dead=new Dictionary<int,string>();
    int trapBulletIndexMisses,notes;
    bool TryEnemy(int id,out object state) {EnemyState value;bool found=enemyStates.TryGetValue(id,out value);state=value;return found;}
    string EnemyGuid(object state){return ((EnemyState)state).guid;}
    AIActor EnemyActor(object state){return ((EnemyState)state).actor;}
    string DeadEnemyGuid(int id){string guid; return dead.TryGetValue(id,out guid)?guid:null;}
    void NoteRemoteProjectile(NetworkProjectile s,Projectile p){notes++;}
    Projectile ResolveBeholsterProjectilePrefab(NetworkProjectile s,EnemyState owner){
        return owner!=null && owner.actor!=null ? owner.actor.prefab : null;
    }
    Projectile ResolveRoomChallengeProjectile(NetworkProjectile s){return null;}
    Projectile ResolveForgeHammerProjectilePrefab(NetworkProjectile s){return null;}
    Projectile ResolvePlayerShotPrefab(NetworkProjectile s){return null;}
    Projectile LookupTrapBulletPrefab(NetworkProjectile s){return null;}
    KilledEnemiesBecomeProjectileModifier FullStarModifier(){return null;}
    AIActor ResolveEnemyTemplate(int owner){return null;}
    bool EnsureTrapBulletIndex(){return false;}
    readonly Projectile prefab=new Projectile();
    readonly NetworkProjectile shot=new NetworkProjectile {kind=3,owner=17,template=32};
    void Identity() {
        var a=new EnemyState{guid="a",actor=new AIActor{prefab=prefab}};
        var b=new EnemyState{guid="b",actor=new AIActor{prefab=new Projectile()}};
        enemyStates[17]=a; RememberBulletTemplate(shot,prefab);
        enemyStates[17]=b;
        Check(ResolveProjectilePrefab(shot,b)==b.actor.prefab,"kind 3 reused other owner prefab");
        RememberBulletTemplate(shot,b.actor.prefab);
        enemyStates.Remove(17);
        Check(ResolveProjectilePrefab(shot,null)==null,"unknown source cache hit");
        dead[17]="a";
        Check(ResolveProjectilePrefab(shot,null)==prefab,"terminal owner cache miss");
        ProjectileResourceKey key,other;
        shot.owner=18; enemyStates[18]=a;
        Check(ResolveResourceKey(shot,out key) && key.Source=="a" && ResolveProjectilePrefab(shot,a)==prefab,"shared source");
        shot.owner=65535;
        Check(!ResolveResourceKey(shot,out key),"forge cache pollution");
        shot.owner=17; shot.kind=1; Check(ResolveResourceKey(shot,out key),"gun");
        shot.owner=18; enemyStates[18]=b;
        Check(ResolveResourceKey(shot,out other) && key.Equals(other) && key.Source=="","stock gun split");
        shot.kind=0; Check(ResolveResourceKey(shot,out key) && key.Source=="b","bank identity");
        FloorReset();
        Check(enemyBulletTemplates.Count==0 && enemyBulletTemplateUse.Count==0 && ownerResourceKeys.Count==0,"floor cache");
    }
    void Fill(bool pin) {
        for(int i=0;i<EnemyBulletTemplateCapacity;i++){
            var s=new NetworkProjectile {id=(uint)i+1,kind=1,owner=i,template=(ushort)i};
            RememberBulletTemplate(s,prefab);
            if(pin) (i%2==0 ? remoteProjectiles : pendingProjectiles).Add(s.id,s);
        }
    }
    void Pressure() {
        Fill(true);
        shot.kind=1; shot.template=513; shot.owner=513;
        RememberBulletTemplate(shot,prefab);
        Check(enemyBulletTemplates.Count==512 && enemyBulletTemplateUse.Count==512 && enemyBulletTemplatePinned==1 &&
            enemyBulletTemplateEvictions==0 && notes==513 && ResolveProjectilePrefab(shot,null)==null,"all pinned overflow");
        remoteProjectiles.Remove(1);
        RememberBulletTemplate(shot,prefab);
        Check(enemyBulletTemplates.Count==512 && enemyBulletTemplateEvictions==1 &&
            !enemyBulletTemplates.ContainsKey(new ProjectileResourceKey(null,0,1,0,0)) &&
            ResolveProjectilePrefab(shot,null)==prefab,"pin release");
        RememberBulletTemplate(shot,new Projectile());
        Check(enemyBulletTemplates.Count==512 && enemyBulletTemplateEvictions==1,"same key evicted");
        RefreshResourceTelemetry();
        Check(enemyBulletTemplateLiveRefs==255 && enemyBulletTemplatePendingRefs==256,"pin set");
    }
    void Lru(){
        Fill(false);
        var zero=new ProjectileResourceKey(null,0,1,0,0);
        var one=new ProjectileResourceKey(null,1,1,0,0);
        var two=new ProjectileResourceKey(null,2,1,0,0);
        enemyBulletTemplateUse[zero]=20000;
        CacheStep();
        Check(enemyBulletTemplates.ContainsKey(zero) && !enemyBulletTemplates.ContainsKey(one) &&
            enemyBulletTemplates.ContainsKey(two),"LRU / stable tie");
    }
    int next=600;
    void CacheStep() {
        Time.unscaledTime+=1;
        shot.kind=1; shot.template=(ushort)next; shot.owner=next++;
        RememberBulletTemplate(shot,prefab);
        Check(enemyBulletTemplates.Count==512 && ownerResourceKeys.Count<=2048 &&
            ResolveProjectilePrefab(shot,null)==prefab,"eviction churn");
    }

    // Exercise real commit and ordinary registration. Physics, rendering and lease delivery are stubs.
    struct ProjectileMotionHistory { public const float Delay=0.1f; public int Count; public float NewestTime; }
    struct Clock {
        public bool Seeded;
        public void Align(float time){}
        public void Advance(float t,float delta,int frame){}
        public void SampleTarget(ref ProjectileMotionHistory motion,float limit,float a,float b,out float x,out float y,out float z){x=y=z=0;}
    }
    static class BirthCommitSample { public static void Plan(bool a,float b,float c){} }
    class PreparedHideState { public bool projectileEnabled; }
    class Ledger {
        public int committed,tombstones;
        public void NoteCommitted(uint key,uint id,float now){ Check(key==7,"commit key"); committed++; }
        public void NoteCommitTombstoned(uint key,uint id,float now){tombstones++;}
    }
    readonly Ledger birthGroupLedger=new Ledger();
    static class BirthGroupTraceRow { public const byte StageCommit=2; }
    static class ProjectileReflectionAgunimNative { public static bool IsReflectable(Projectile p){return p.nativeTier;} }
    static class CollisionLayer { public const int HighObstacle=1,LowObstacle=2,EnemyCollider=4,EnemyHitBox=8,PlayerHitBox=16; }
    static class CollisionMask { public static int LayerToMask(int a,int b=0,int c=0,int d=0){return a|b|c|d;} }
    float replicaPresentationTime;
    long birthGroupCommitTombstoned,birthGroupCommitFrames;
    double birthGroupCommitEnableTotalMs,birthGroupCommitEnableMaxMs;
    int seen,demands,queries,starts;
    bool reenter;
    HashSet<Projectile> watchedProjectiles=new HashSet<Projectile>();
    Dictionary<Projectile,bool> replicaRangeOverrides=new Dictionary<Projectile,bool>();
    void AbandonPreparedProjectile(NetworkProjectile s,bool destroy){preparedProjectiles.Remove(s.id);preparedProjectileIds.Remove(s.projectile);}
    void RestorePreparedHideColliders(PreparedHideState h){}
    void RestorePreparedHideRenderers(PreparedHideState h){}
    void ReturnPreparedHideState(PreparedHideState h){}
    void AddTrackedCollisionLayerIgnoreOverride(Projectile p,int mask){}
    Vector2 InitialRemoteProjectileVelocity(NetworkProjectile s,Vector3 pos){return s.velocity;}
    void PerfDangerSpawn(double ms){}
    void PerfRemoteProjectileSpawn(){}
    void BirthGroupTraceRecord(byte a,uint id,uint key,int b,int c,int d){}
    void StartRemoteProjectilePresentation(Projectile p){starts++;}
    void RememberClientReflectionProjection(Projectile p,uint id){
        Check(remoteProjectiles[id].projectile==p && remoteProjectileIds[p]==id && !preparedProjectileIds.ContainsKey(p),"projection order");
        seen++;
    }
    void NoteProjectileReflectionLeaseDemand(uint id,Projectile p){
        Check(remoteProjectileIds[p]==id && remoteProjectiles[id].projectile==p && !preparedProjectiles.ContainsKey(id),"early demand");
        demands++;
    }
    void TryEnqueueImmediateTier0LeaseQuery(NetworkProjectile s){
        Check(seen==demands && demands==queries+1 && s.isTier0Reflectable && s.reflectionLeaseNativeSource==true,"urgency");
        queries++;
        if(reenter){remoteProjectiles.Remove(s.id); remoteProjectileIds.Remove(s.projectile); s.replicaGeneration++;}
    }
    bool Ordinary(NetworkProjectile state){
        Projectile projectile=state.projectile;
        uint spawnId=state.id,generation=state.replicaGeneration;
        $ordinary
        return true;
    }
    readonly NetworkProjectile client=new NetworkProjectile{id=23,projectile=new Projectile()};
    void Lease(bool staged,bool flag,bool native,bool tombstone) {
        NetworkProjectile s=client; Projectile p=s.projectile;
        seen=demands=queries=starts=0;
        s.flags=(byte)(flag ? 0x40 : 0); p.nativeTier=native;
        s.isTier0Reflectable=false; s.reflectionLeaseNativeSource=null;
        s.birthGroupKey=staged ? 7u : 0u;
        watchedProjectiles.Add(p); replicaRangeOverrides[p]=true;
        if(staged) {
            preparedProjectiles.Add(s.id,s); preparedProjectileIds.Add(p,s.id);
            if(tombstone) removedProjectileIds.Add(s.id);
            Check(CommitPreparedGroupMember(s,Time.unscaledTime)!=tombstone,"commit");
            removedProjectileIds.Clear();
            Check(starts==(tombstone?0:1),"presentation count");
        } else {
            remoteProjectiles.Add(s.id,s); remoteProjectileIds.Add(p,s.id);
            Check(Ordinary(s)!=reenter,"retired during ordinary lease flush");
        }
        int expected=!tombstone && (flag||native) ? 1:0;
        Check(seen==(tombstone?0:1) && queries==expected && demands==expected &&
            s.isTier0Reflectable==(expected!=0),"tier-0 query count");
        remoteProjectiles.Clear(); remoteProjectileIds.Clear();
    }
    void LeaseStep() {
        Lease(true,true,false,false); Lease(true,false,true,false); Lease(true,false,false,false);
        Lease(true,true,true,true); Lease(false,true,false,false); Lease(false,false,false,false);
    }
    void LeaseReentry(){reenter=true; Lease(false,true,false,false);Lease(true,true,false,false);}
    static int Main() {
        Run("batch flags",new Probe().BatchFlags);
        Run("mixed",new Probe().Mixed);
        Run("nested send",new Probe().NestedSend);
        Run("host rebind",new Probe().Rebind);
        Run("host floor",new Probe().HostReset);
        Run("resource identity",new Probe().Identity);
        Run("pressure",new Probe().Pressure);
        Run("stable LRU",new Probe().Lru);
        Run("grouped leases",new Probe().LeaseStep);
        Run("lease reentry",new Probe().LeaseReentry);
        var cache=new Probe(); cache.Fill(true);
        for(uint id=257;id<=512;id++){cache.remoteProjectiles.Remove(id);cache.pendingProjectiles.Remove(id);}
        long hostBytes=Measure(new Probe().BatchStep);
        // Reach the 2048-owner limit before measuring; keep 128 live + 128 pending pins during churn.
        long cacheBytes=Measure(cache.CacheStep,OwnerResourceIndexCapacity);
        cache.RefreshResourceTelemetry();
        Check(cache.enemyBulletTemplateLiveRefs==128 && cache.enemyBulletTemplatePendingRefs==128,"warm pins");
        long leaseBytes=failures==0 ? Measure(new Probe().LeaseStep) : -1;
        long allocated=hostBytes+cacheBytes+Math.Max(0L,leaseBytes);
        if(allocated!=0) failures++;
        Console.WriteLine("R27A_FRAME_END checks={0}",frameChecks);
        Console.WriteLine("R27A checks={0} failures={1} iterations={2} batchBytes={3} cacheBytes={4} leaseHookBytes={5} allocatedBytes={6} wire=255 compat=410 native=false",
            checks,failures,Iterations,hostBytes,cacheBytes,leaseBytes,allocated);
        return failures==0 ? 0 : 1;
    }
}
"@
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs = foreach($name in 'ProjectileTemplateCache','ProjectileTemplateKey','ProjectileWire','ProjectileDescriptor'){
    Resolve-ProjectileSource $name
}
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r27-a-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'Probe.cs'
$exe = Join-Path $dir 'Probe.exe'
$oldTmp,$oldTemp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $dir
try {
    $env:TMP=$env:TEMP=$dir
    [IO.File]::WriteAllText($cs,$fixture)
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 '/nowarn:0649,0414,0169' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs @refs
    if ($LASTEXITCODE) { throw "R27A compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "R27A test failed: $LASTEXITCODE" }
} finally {
    $env:TMP,$env:TEMP = $oldTmp,$oldTemp
    [IO.File]::Delete($exe)
    [IO.File]::Delete($cs)
    [IO.Directory]::Delete($dir,$false)
}
