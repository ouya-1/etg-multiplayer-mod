#requires -Version 7.0
# C06: compile the actual ingress methods, B05 spawn adapter, route binding and
# coalesced wire scan. Instrument only domain leaves, policy/shape and transport.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($file) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $file)), $opt)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Invalid C#5: $file" }
    $tree.GetRoot()
}
function Pick($node, $kind, $name) {
    $matches = @($node.DescendantNodes() | Where-Object { $_.Kind().ToString() -ceq $kind -and $_.Identifier.ValueText -ceq $name })
    if ($matches.Count -ne 1) { throw "Expected exactly one $kind $name" }
    $matches[0].ToString()
}
$ingress = Unit 'src/Networking/EtgMultiplayerModProtocolIngress.cs'
$enemy = Unit 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$ingressHost = Unit 'src/Networking/EtgMultiplayerIngressAdapter.cs'
$ingressStateFile = Join-Path $root 'src/Networking/EtgMultiplayerIngressState.cs'

$wire = Unit 'src/Networking/EtgMultiplayerStateCoalesce.cs'
$routes = Join-Path $root 'src/Runtime/EtgDomainRoutes.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
# Keep the production routing and borrow loops. The fixture flattens value
# ports onto its local owner so counters and native/transport seams remain local.
function Project-Ingress([string]$method) {
    $method = $method.Replace('<Port>(Port port, ', '(').Replace(' where Port : struct, IPort','').
        Replace('(port, data,', '(data,').Replace('owner.','').
        Replace('ActorPacketWire.','').Replace('DeathStreamWire.','').Replace('EnemySnapWire.Message','MsgEnemySnap').
        Replace('GoopWire.MsgGoopChunk','MsgGoopChunk').Replace('PacketValidationDispatcher.TryValidatePacketShape','TryValidatePacketShape').
        Replace('PacketValidationDispatcher.IsCompletePacketCore(sub, 0, sub.Length, PacketEntry.Whole)','IsCompletePacket(sub)').
        Replace('port.RejectBatch();', 'sessionAdmission.RecordEnvelopeReject(); ProfileInvalidPacket(StateFrameCoalesceWire.Message);').
        Replace('port.ProfileEnabled', 'profileEnabled').
        Replace('port.ElapsedTicks', 'profileClock.ElapsedTicks').
        Replace('SpawnEnemy(data);', 'RouteFixtureSpawnEnemy(data);').
        Replace('UnpackScratch', 'coalescedUnpackScratch')
    $method.Replace('port.','')
}
$spawn = Pick $ingressHost MethodDeclaration SpawnEnemy
$spawn = $spawn.Replace('private void SpawnEnemy(', 'private void RouteFixtureSpawnEnemy(') -creplace '\bowner\b','this'
$members = @(
    foreach ($name in 'TryHandleControl','TryDownProgressAndActors') { Project-Ingress (Pick $ingressHost MethodDeclaration $name) }
    foreach ($name in 'HandleWorldPacket','HandleStateCoalescedBatch','DispatchStateCoalescedBatch','TryDeliverClientSlice') {
        Project-Ingress (Pick $ingress MethodDeclaration $name)
    }
    $spawn
    Pick $enemy MethodDeclaration SpawnEnemy
) -join [Environment]::NewLine
$fixture = @'
using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
internal class AIActor { }
namespace EtgMultiplayer {
internal struct PeerHandle { internal int Id; }
internal enum ChannelId { State }
internal enum DeliveryKind { UnreliableNoDelay }
internal struct TransportOpcodePolicy { internal ChannelId Channel; internal DeliveryKind Delivery; }
internal static class EtgMultiplayerTransportPolicy {
    internal static bool TryGet(byte op,out TransportOpcodePolicy p) {
        p = new TransportOpcodePolicy { Channel=ChannelId.State, Delivery=DeliveryKind.UnreliableNoDelay };
        return op==0x10; // The batch probe uses one State opcode, not a second production policy table.
    }
}
internal static class WireProtocol {
    internal const byte Revision=255;
    internal const uint Magic=0x4d475445; internal const int MaxInnerPayload=1164;
    internal const byte MsgWorldEnvelope=0x0f, ScopeFloor=2, MsgEnemyHitBatchAck=0x3a, MsgPlayerPoseBatch=0x0a;
    internal static byte ScopeOf(byte op) { return ScopeFloor; }
}
internal static class ProjectileDescriptorWire { internal const byte MsgEnemyTerminalDefinition=0x15; }
internal static class GoopWire { internal const byte MsgGoopOps=0x48; internal const int OpsFlagsOffset=11; }
internal static class EnemyLaserWire { internal const byte MsgEnemyLaser=0xB0; }
internal static class ProjectileDescriptorCatalog { internal const byte MsgTemplateCatalog=0x17; }
WIRE_DECL
internal sealed class Port : IEtgEnemyLifecycleRoute, IEtgWorldPacketRoute, IEtgCleanupRoute {
    internal int Spawns; internal byte[] Expected;
    public void SpawnEnemy(byte[] p) { if (!ReferenceEquals(Expected,p)) throw new Exception("wrong packet"); Spawns++; }
    public void TickEnemy(float dt) { throw new NotSupportedException(); }
    public void EnableEnemy(AIActor a) { throw new NotSupportedException(); }
    public void RetireEnemy(byte[] p) { throw new NotSupportedException(); }
    public void OnDisconnect() { throw new NotSupportedException(); } public void OnRebind() { throw new NotSupportedException(); }
    public void OnFloorTransition() { throw new NotSupportedException(); } public void OnDestroy() { throw new NotSupportedException(); }
    public void SendWorldPacket(byte[] p,PeerHandle h) { throw new NotSupportedException(); }
    public bool BroadcastWorldPacket(byte[] p) { throw new NotSupportedException(); }
    public void HandleAdmittedUpstream(byte[] p,PeerHandle h) { throw new NotSupportedException(); }
    public void HandleAdmittedDownstream(byte[] p,PeerHandle h) { throw new NotSupportedException(); }
}
internal partial class EtgMultiplayerPlugin : IEtgEnemyLifecycleRoute {
    const byte MsgFloorDescriptor=11,MsgSessionStart=4,MsgFloorSync=5,MsgEnemySpawn=0x13,MsgEnemySnap=0x10,
        MsgEnemyRemove=0x11,MsgEnemyDeath=0x1a,MsgRoomSeal=0x12,MsgEnemyHitAck=0x21,MsgRunStats=0x22,MsgGoopChunk=0x4e,
        MsgHuntProgress=0xe5,MsgEnemyKillProgress=0xe7,MsgBossFlagProgress=0xe9;
    EtgDomainRouteBinding domainRoutes;
    bool IsClient, profileEnabled;
    int groupTrace, floorCount, localSpawn, snapshots, shape, whole, up, down, profiled, mask, invalidOuter;
    int enemyRemoveArrivals; long runStatsDispatchReached, hwpStatsEntered, hwpChunkEntered;
    readonly Stopwatch profileClock=Stopwatch.StartNew();
    readonly Admission sessionAdmission=new Admission();
    readonly EtgMultiplayerIngressState ingressState=new EtgMultiplayerIngressState();
    StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch { get { return ingressState.UnpackScratch; } }
    sealed class Admission { internal int Count; internal void RecordEnvelopeReject() { Count++; } }
    METHODS
    void IEtgEnemyLifecycleRoute.EnableEnemy(AIActor actor) { throw new NotSupportedException(); }
    void IEtgEnemyLifecycleRoute.RetireEnemy(byte[] p) { throw new NotSupportedException(); }
    void IEtgEnemyLifecycleRoute.TickEnemy(float dt) { throw new NotSupportedException(); }
    byte[] expectedCold;
    void HandleEnemySpawn(byte[] p) { if (localSpawn==0 && !ReferenceEquals(p,expectedCold)) throw new Exception("cold identity"); localSpawn++; }
    bool Group(byte op, int x) { groupTrace=unchecked(10*groupTrace+x); return op==0x70+x; }
    bool TryDownProjectilesAndEconomy(byte t,byte[] p,PeerHandle h) { return Group(t,2); }
    bool TryDownBossEffects(byte t,byte[] p) { return Group(t,3); }
    bool TryDownPlayerPresentation(byte t,byte[] p) { return Group(t,4); }
    bool TryDownSceneAndRoom(byte t,byte[] p,PeerHandle h) { return Group(t,5); }
    bool TryDownActionsAndCorpses(byte t,byte[] p,PeerHandle h) { return Group(t,6); }
    bool TryDownEnemyAndChallenge(byte t,byte[] p) { return Group(t,7); }
    bool TryDownRunAndEquipment(byte t,byte[] p,PeerHandle h) { return Group(t,8); }
    void AcceptFloorDescriptor(byte[] p) { floorCount++; }
    void LogBoth(string s) { throw new Exception("unexpected removal log"); }
    void HandleHuntProgress(byte[] p) {} void HandleEnemyKillProgress(byte[] p) {} void DispatchBossFlagProgress(byte[] p) {}
    void HandleEnemySnap(byte[] p) { snapshots=unchecked(snapshots*10+p[6]); }
    void HandleEnemyRemove(byte[] p) {} void HandleEnemyDeath(byte[] p) {} void HandleRoomSeal(byte[] p) {}
    void HandleEnemyTerminalDefinition(byte[] p) {} void HandleTemplateCatalogChunk(byte[] p) {}
    void HandleEnemyHitAck(byte[] p) {} void HandleEnemyHitBatchAck(byte[] p) {} void HandlePlayerPoseBatch(byte[] p,PeerHandle h) {}
    void HandleRunStats(byte[] p) {}
    static byte[] Frame(byte op) { return new byte[]{69,84,71,77,op,0,0,0}; }
    static byte[] Batch() {
        byte[] p=new byte[58]; StateFrameCoalesceWire.WriteHeader(p,0,5);
        for(int i=0;i<5;i++) { int at=8+10*i; p[at]=8; byte[] f=Frame(MsgEnemySnap); f[6]=(byte)(1+i); Buffer.BlockCopy(f,0,p,at+2,8); }
        return p;
    }
    bool TryValidatePacketShape(byte[] d,int at,int n,byte op,out bool valid) {
        if(n!=8||op!=MsgEnemySnap||d[at+4]!=op) throw new Exception("wrong slice");
        int tag=d[at+6]; shape++; valid=tag!=2; return tag!=3 && tag!=4;
    }
    bool CanBorrowEnvelopeInner(byte op) { return op==MsgEnemySnap; }
    bool IsCompletePacket(byte[] p) { whole++; return p[6]!=4; }
    void ProfileInvalidPacket(byte op) { if (op!=StateFrameCoalesceWire.Message) throw new Exception("outer opcode"); invalidOuter++; }
    void ProfileCoalescedChild(byte op,long ticks) { if(op!=MsgEnemySnap) throw new Exception("child opcode"); profiled++; }
    void DispatchClientWorldPacket(byte[] p,PeerHandle h) {
        if(h.Id!=73) throw new Exception("wrong source"); down++; mask=10*mask+p[6];
        HandleWorldPacket(p,h); // test seam for the world owner's synchronous physical-entry bridge
    }
    void HandleClientWorldPacket(byte[] p,PeerHandle h) {
        if(h.Id!=73) throw new Exception("wrong source"); up++; mask=10*mask+p[6];
    }
    static int checks;
    static void Check(bool ok,string what) { checks++; if(!ok) throw new Exception(what); }
    static void Run() {
        var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin(); var peer=new PeerHandle{Id=73};
        p.IsClient=true; q.IsClient=true;
        var a=new Port{Expected=Frame(MsgEnemySpawn)}; var b=new Port{Expected=Frame(MsgEnemySpawn)};
        p.expectedCold=a.Expected; q.expectedCold=b.Expected;
        p.HandleWorldPacket(a.Expected,peer);
        Check(p.localSpawn==1 && q.localSpawn==0 && p.groupTrace==0,"unbound owner");
        EtgDomainRouteBinding.BindOnce(ref p.domainRoutes,a,a,a); EtgDomainRouteBinding.BindOnce(ref q.domainRoutes,b,b,b);
        p.HandleWorldPacket(a.Expected,peer); q.HandleWorldPacket(b.Expected,peer);
        Check(a.Spawns==1 && b.Spawns==1 && p.localSpawn==1 && q.localSpawn==0,"bound spawn");
        q.IsClient=false; q.HandleWorldPacket(b.Expected,peer);
        Check(b.Spawns==1 && q.groupTrace==0,"wrong role consumed");
        p.HandleWorldPacket(Frame(MsgFloorDescriptor),peer); p.HandleWorldPacket(Frame(MsgSessionStart),peer); p.HandleWorldPacket(Frame(MsgFloorSync),peer);
        Check(p.floorCount==1 && p.groupTrace==0,"control precedence");
        int prefix=0;
        for(int i=2;i<=8;i++) {
            prefix=10*prefix+i; p.groupTrace=0; p.HandleWorldPacket(Frame((byte)(0x70+i)),peer);
            Check(p.groupTrace==prefix,"domain order");
        }
        p.groupTrace=0; p.HandleWorldPacket(Frame(0),peer); Check(p.groupTrace==2345678,"unmatched order");
        p.groupTrace=0; byte[] batch=Batch(); p.profileEnabled=true; p.HandleWorldPacket(batch,peer);
        Check(p.down==3 && p.up==0 && p.mask==135 && p.snapshots==135 && p.shape==5 && p.whole==2 && p.profiled==3 && p.groupTrace==0,"down batch");
        p.mask=0; p.profileEnabled=false; p.HandleStateCoalescedBatch(batch,peer,false);
        Check(p.down==3 && p.up==3 && p.mask==135 && p.shape==10 && p.whole==4 && p.profiled==3,"up batch");
        batch[8+4*10+2+4]=StateFrameCoalesceWire.Message; p.HandleWorldPacket(batch,peer);
        Check(p.sessionAdmission.Count==1 && p.invalidOuter==1 && p.shape==10 && p.down==3 && p.snapshots==135,"reject whole batch before children");
        for(int i=0;i<8192;i++) p.HandleWorldPacket(a.Expected,peer);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++) p.HandleWorldPacket(a.Expected,peer);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(a.Spawns==108193 && b.Spawns==1 && bytes==0,"hot spawn");
        Console.WriteLine("P3B06: checks="+checks+"; domain groups=8; ordered valid children=1,3,5; 100000 bound spawn dispatches="+bytes+" B");
    }
    public static int Main() { try { Run(); return 0; } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; } }
}}
'@
$mesh = (& (Join-Path $PSScriptRoot '../contracts/test_packet_combat.ps1') -MeshProjection WireAndCodec) -join [Environment]::NewLine
$slice=Pick (Unit 'src/Networking/EtgMultiplayerPacketSlice.cs') StructDeclaration PacketSlice
$fixture += [Environment]::NewLine + "namespace EtgMultiplayer { using System; using System.Collections.Generic; $slice $mesh }"
$fixture = $fixture.Replace('WIRE_DECL',(Pick $wire ClassDeclaration StateFrameCoalesceWire))
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('etg-p3b06-'+[Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $tmp) { throw 'Scratch collision' }
$null = New-Item -ItemType Directory -Path $tmp
$cs = Join-Path $tmp 'Probe.cs'; $exe = Join-Path $tmp 'Probe.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
try {
    $env:TEMP=$tmp; $env:TMP=$tmp
    function RunCase($body,$expected) {
        [IO.File]::WriteAllText($cs,$fixture.Replace('METHODS',$body))
        & $csc /nologo /noconfig /langversion:5 /target:exe /platform:x64 /optimize+ /warn:0 /reference:System.dll "/out:$exe" $routes $ingressStateFile $cs
        if ($LASTEXITCODE -ne 0) { throw "Framework64 C#5 compilation exit $LASTEXITCODE" }
        $line=(& $exe 2>&1 | Out-String).Trim(); $rc=$LASTEXITCODE
        if ($expected) {
            if ($rc -ne 1 -or $line -cne $expected) { throw "Wrong negative rejection: expected '$expected', got '$line' ($rc)" }
            "NEGATIVE $expected"
        } elseif ($rc -ne 0) { throw "Fixture exit $rc : $line" } else { $line }
    }
    RunCase $members ''
    foreach ($bad in @(
        @('else routes.SpawnEnemy(data);','else { routes.SpawnEnemy(data); routes.SpawnEnemy(data); }','bound spawn'),
        @('if (type == MsgEnemySpawn)','if (type == MsgEnemySpawn && IsClient)','wrong role consumed'),
        @('if (TryDownBossEffects(type, data)) return;','if (TryDownPlayerPresentation(type, data)) return;','domain order'),
        @('if (validated && !valid) continue;','if (false) continue;','down batch'),
        @('i = 0; i < count; i++','i = count - 1; i >= 0; i--','down batch')
    )) {
        $changed=$members.Replace($bad[0],$bad[1]); if ($changed -ceq $members) { throw "Missing mutation anchor: $($bad[0])" }
        RunCase $changed $bad[2]
    }
    'P3B06 PASS; 5/5 mutation controls; offline only'
} finally {
    $env:TEMP=$oldTemp; $env:TMP=$oldTmp
    foreach ($path in $cs,$exe) { if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) } }
    [IO.Directory]::Delete($tmp,$false)
}
