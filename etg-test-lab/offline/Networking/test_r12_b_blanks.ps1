#requires -Version 7.0
# Offline C# 5: project the two actual Hello gates through identity validation
# (before seat selection) and SlotAssign. Reuse R7/R9 C# stubs as text only.
# No native database, transport, game, Harmony, or live lobby.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain([string]$path) {
    for ($p=Get-Item -LiteralPath $path -Force; $null -ne $p;) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if ($p.PSIsContainer) { $p=$p.Parent } else { $p=$p.Directory }
    }
}
Plain $PSCommandPath
Plain (Join-Path $repo 'src')
Plain (Join-Path $repo '.git')
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$byLeaf = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $repo 'src')) {
    if ($byLeaf.ContainsKey($file.Name)) { throw "Ambiguous source: $($file.Name)" }
    $byLeaf[$file.Name] = $file.FullName
}
function Source([string]$name) {
    $leaf = if ($name -eq 'PoseBufferSlot') { 'PoseBufferSlot.cs' } else { "EtgMultiplayer$name.cs" }
    if (!$byLeaf.ContainsKey($leaf)) { throw "Missing source: $leaf" }
    (Get-TestInputPlainItem $byLeaf[$leaf]).FullName
}
$cache=@{}
foreach ($stub in 'test_r7_blanks_sync','test_r9_b_session') {
    $domain = if ($stub -eq 'test_r7_blanks_sync') { 'Networking' } else { 'Session' }
    $path=Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../../offline/$domain"))) "$stub.ps1"
    Plain $path
    $cache[$stub]=[IO.File]::ReadAllText($path)
}
$env:GIT_NO_LAZY_FETCH='1'
foreach ($name in 'Identity','Session','World','Blanks') {
    $lines = git --no-optional-locks --no-lazy-fetch --no-replace-objects -c protocol.allow=never -C $repo show --no-ext-diff --no-textconv "6c75d684:src/EtgMultiplayer$name.cs"
    if ($LASTEXITCODE) { throw "Missing 6c75d684:$name" }
    $cache["Old$name"] = $lines -join [Environment]::NewLine
}
function Part($name,$start,$stop) {
    if (!$cache.ContainsKey($name)) { $cache[$name]=[IO.File]::ReadAllText((Source $name)) }
    $s=$cache[$name]
    $a=$s.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0 -or $a -ne $s.LastIndexOf($start,[StringComparison]::Ordinal)) { throw "Missing/ambiguous: $start" }
    $b=$s.IndexOf($stop,$a+$start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing: $stop" }
    return $s.Substring($a,$b-$a)
}
function Member($name,$signature) {
    if (!$cache.ContainsKey($name)) { $cache[$name]=[IO.File]::ReadAllText((Source $name)) }
    $found=[regex]::Matches($cache[$name],'(?ms)^        '+[regex]::Escape($signature)+'.*?^        \}\r?$')
    if ($found.Count -ne 1) { throw "Missing/ambiguous: $signature" }
    return $found[0].Value+[Environment]::NewLine
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Exact-R12Member([string]$file,[string]$type,[string]$name,[switch]$Syntax) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Source $file))).GetRoot()
    $members = @($tree.Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type } | ForEach-Object Members |
        Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($members.Count -ne 1) { throw "Expected one $file/$type/$name" }
    if ($Syntax) { return $members[0] }
    $members[0].ToString() + [Environment]::NewLine
}
$inputs='Blanks','Protocol','PacketInput','PacketSlice','ReliableStream','EffectProfiles','ProjectileWire','TeamEntryWire',
    'CompatCatalogHello','CompatWireMap','CompatPickups','CompatDiscovery' | ForEach-Object {Source $_}
$inputs += Source PoseBufferSlot
$inputs += Source EffectAttributionState
$inputs += Source EnvironmentAttributionCore
foreach ($name in 'WireSessionAdmissionIdentityCore','RunIdentityHelloStateCore','SessionAdmissionTransitionsCore','EnemyReplicaRecoveryCore') { $inputs += Source $name }
$r7='test_r7_blanks_sync'
$r9='test_r9_b_session'
$gates = & (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../offline/Networking'))) "$r7.ps1") -ProjectPacketGates
$cs='using System.Text;using System.Runtime.InteropServices;'+(Part $r7 'using System;' 'private class Mapping')
$cs+=(Part $r7 'private Dictionary<int, TableFlipOrigin>' 'private uint BindPeerOrigin(')
$cs+=(Part $r7 'private bool IsCoopDown(' 'private void SendWorldPacket(')
$cs+=(Part $r7 'private static int checks;' 'private byte[] Packet(')
$oldEnv = Part $r7 'private sealed class EnvironmentFixture' 'private readonly EnvironmentFixture environmentState'
$envCore = 'private sealed class EnvironmentFixture { internal readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore(); internal bool replayingTableFlip {get{return replayQueue.ReplayingTableFlip;}} } ' +
    'internal sealed class EnvironmentReplayQueueCore { ' +
    (Part EnvironmentState 'private bool replayingTableFlip;' 'private FlippableCover playerTableFlipSource;') +
    (Part EnvironmentState 'internal bool ReplayingTableFlip {' 'internal FlippableCover PlayerTableFlipSource {') +
    (Part EnvironmentState 'internal void BeginTableReplay()' 'internal void BeginTrapReplay()') + '} ' +
    (Part FreezeHits 'internal sealed class FreezeHitAttributionSlotCore' 'public partial class EtgMultiplayerPlugin')
$cs=$cs.Replace('private int applyingFreezeHitSlot = -1;', 'private readonly FreezeHitAttributionSlotCore freezeHitAttribution = new FreezeHitAttributionSlotCore();').
    Replace($oldEnv,$envCore).
    Replace('participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid();', 'participantId = Guid.NewGuid();').Replace('__ORIGIN__',(Part TableRage 'public struct TableFlipOrigin' 'public struct TableRageScopeState')).
    Replace('__FLIP__',(Part EnvironmentReplayViews 'private bool IsRemoteBlankTable(' 'private FlippableCover FindTable(')).
    Replace('__EFFECT_SCOPE__',(Part Combat 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope(')).
    Replace('__WHOLE__',$gates.Whole).Replace('__RANGE__',$gates.Range).
    Replace('__PACKET_MEMBERS__',$gates.Members).
    Replace('byte revision = data[offset + 7];','byte revision = data[offset + 7], count = data[offset + 6];').
    Replace('public struct Vector3 {}','public struct Vector3 { public float x,y,z; public static Vector3 zero; }').
    Replace('public static float unscaledTime;','public static float unscaledTime, realtimeSinceStartup;').
    Replace('public static int Min','public static float Min(float a,float b){return Math.Min(a,b);} public static int Min').
    Replace('class PassiveItem { public int PickupObjectId;','class PassiveItem : PickupObject {').
    Replace('class SilencerItem {','class SilencerItem : PickupObject {').
    Replace('static class PickupObjectDatabase {','class PickupObjectDatabase { public static PickupObjectDatabase Instance=new PickupObjectDatabase(); public List<PickupObject> Objects=new List<PickupObject>{new Gun()};').
    Replace('private class Peer {','internal class Peer {').
    Replace('public int assignedSlot;', 'public int assignedSlot; public Guid participantId,incarnationId; public bool checkpointDeflate,playerShotShell,stablePoof,recoveryRequired,hostResumeRequired,associatedMeshes;').
    Replace('private void LogBoth(string msg) {}','string logged; private void LogBoth(string msg){logged=msg;}')
$cs+=Part $r9 'private readonly OriginBindingTable originBindings' 'private void EnsureWireSession('
if (!$cs.Contains('SessionAdmissionTransitionsCore sessionAdmission')) { $cs += 'readonly SessionAdmissionTransitionsCore sessionAdmission=new SessionAdmissionTransitionsCore();' }
if (!$cs.Contains('EnemyReplicaRecoveryCore enemyReplicaRecovery')) { $cs += 'readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();' }
$cs+=Part $r9 'private bool TryCoalesceWorldSend(' 'private const uint Old ='
$cs=$cs.Replace('__ASSIGN__',(Part Session 'bool firstSlotAssignment = mySlot == 0;' 'if (data[6] == 2 && (!sessionStarted'))
foreach ($name in 'AcceptWireSession','wireAdmission','wireSessionId','wireSessionHolders','pickupWireMap','identityTailState',
    'contentFingerprint','contentGateReadyLogged','contentManifestHeldBack','contentManifestMatches',
    'BuildSlotAssignment','TickParticipantHello','HandleParticipantHello','LocalContentFingerprint','LocalOriginBinding','BindPeerOrigin') {
    $cs += Exact-R12Member SessionAuthorityAccess EtgMultiplayerPlugin $name
}
$cs += Exact-R12Member PlayerMeshes EtgMultiplayerPlugin PlayerMeshIdCursorCore
$cs += Exact-R12Member PlayerMeshes EtgMultiplayerPlugin playerMeshIdCursor
$cs += Exact-R12Member ModNetworkHeartbeat EtgMultiplayerPlugin boundPort
$port = Exact-R12Member SessionAuthorityAccess EtgMultiplayerPlugin ParticipantIdentityPort -Syntax
$cs += 'internal struct ParticipantIdentityPort {' + [Environment]::NewLine
foreach ($name in 'owner','ParticipantIdentityPort','participantId','localIncarnationId','wireSessionId','admissionAttemptId','connectionProcessId',
    'connectionNonce','localOriginBinding','contentFingerprint','wireSessionHolders','contentManifestHeldBack','contentManifestDeferred',
    'contentManifestMatches','IsClient','hosting','TransportReady','contentGateReadyLogged','teamEntryCommitted','sinceLastRx','connectionRetryTimer',
    'PeerTimeout','boundPort','connectionRetryCount','PacketSize','mySlot','MsgSlotAssign','MsgReject','RejectReasonProtocol','RejectReasonContentManifest',
    'manualPeer','link','wireAdmission','originBindings','runIdentityHello','pickupWireMap','identityTailState','stockShadowGuns','ResetGoopWireSession',
    'ClearGoopState','ClearSlotVitalsEquipment','LogBoth','BuildPacket','PeerSendable','SendTo') {
    $node = @($port.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($node.Count -ne 1) { throw "Expected one ParticipantIdentityPort.$name" }
    $cs += $node[0].ToString() + [Environment]::NewLine
}
$cs += 'internal string RetryTarget {get{return manualPeer.ToString();}} internal void ObservePreSeat(){owner.passedGate++;} }' + [Environment]::NewLine
$cs+=Part World 'private readonly byte[][] envelopeBorrowBuffers' '// Lifecycle bounds for the enemy caches'
$cs += Part BossFlagProgress 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress'
$cs += Part World 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided'
$cs+=Member World 'private byte[] WrapWithScope('
$cs+=Member World 'private byte[] WrapWorldPacket('
$cs+=Member World 'private SendResult SendWrappedPoseForOrigin('
$cs+=Member World 'private bool IsWorldSessionEnvelopeReady('
$cs+=Member World 'private ushort CurrentWorldFloor('
$cs+=Member World 'private void SendWorldPacket('
$cs += [IO.File]::ReadAllText("$PSScriptRoot/fixtures/WorldUnrelatedDelivery.cs.inc")
$cs+=Part World 'private void DispatchWorldEnvelope(' '// HandleWorldPacket itself has Harmony prefixes.'
$cs+=Part OldIdentity '[StructLayout(LayoutKind.Explicit)]' '// 15: enemy snapshots'
$cs+=Part OldIdentity 'private bool contentFingerprintReady;' 'private uint contentFingerprint;'
$cs+=Part OldIdentity 'private string contentFingerprintDetail =' 'private bool contentGateReadyLogged;'
$cs+=Part Session 'private void StampSessionOffer(' 'private void HandlePacket(byte[] data, PeerHandle from)'
$cs+=Part Session 'private const byte MsgReject =' '// 0..10 are stock'
$cs+=Member Mod 'private static byte[] BuildPacket('
$cs+=Member Mod 'private static void WritePacketHeader('
foreach($prefix in 'Old') {
    $side=Member "${prefix}Identity" 'private uint LocalContentFingerprint('
    $side+=Member OldIdentity 'private void NoteContentDeferral('
    $timer=[regex]::Matches($cache.OldIdentity,'(?m)^\s*private float contentDeferralLogTimer;[ \t]*\r?$')
    if ($timer.Count -ne 1) { throw 'Missing/ambiguous historical deferral timer' }
    $side+=$timer[0].Value+[Environment]::NewLine
    $side+=Member "${prefix}Identity" 'private void TickParticipantHello('
    $side+=Member "${prefix}Identity" 'private byte[] BuildSlotAssignment('
    $side+=Part "${prefix}Identity" 'private void HandleParticipantHello(' 'if (lobbyRemovedIdentities.Contains(identity)'
    $side+='passedGate++; }'
    if($prefix) {
        $side=$side.Replace('protocolMismatchRejects++','oldProtocolMismatchRejects++').Replace('contentManifestRejections++','oldContentManifestRejections++')
        $side+='void OldSlot(byte[] data) { byte type=data[4];'
        $side+=Part OldSession 'if (type == MsgSlotAssign && (LocalContentFingerprint()' 'if (type == MsgIdentity)'
        $side+='oldAdmitted=true;}'
        $side+=Member OldWorld 'private byte[] WrapWorldPacket('
        $side+=Member OldWorld 'private void SendWorldPacket('
        $side+=Member OldBlanks 'private void SendBlankAck('
        $side=$side.Replace('worldPacketsDroppedNoSession++','oldWorldPacketsDroppedNoSession++')
        foreach($method in 'LocalContentFingerprint','TickParticipantHello','BuildSlotAssignment','HandleParticipantHello','WrapWorldPacket','SendWorldPacket','SendBlankAck') {
            $side=$side.Replace($method+'(', 'Old'+$method+'(')
        }
    }
    $cs+=$side
}
$cs+=@'


        readonly RunIdentityHelloStateCore runIdentityHello=new RunIdentityHelloStateCore();
        internal Guid GameplayRunId(){throw new NotSupportedException();}
        EtgMultiplayerPlugin(){wireAdmission.BeginHost(Guid.NewGuid());}
        long oldProtocolMismatchRejects, oldContentManifestRejections, oldWorldPacketsDroppedNoSession;
        const byte MsgSlotAssign=3;

        LinkState link;
        float helloTimer, sinceLastRx, connectionRetryTimer;
        int connectionRetryCount, passedGate;
        bool teamEntryCommitted, oldAdmitted, TransportReady=true;
        Guid admissionAttemptId=Guid.NewGuid(), connectionProcessId=Guid.NewGuid();
        static Gun[] stockShadowGuns;

        bool PeerSendable(PeerHandle h){return h.IsValid;}
        void RetireBigShotgunRequests(){}
        void ClearPendingGoopBaselineRefusal(){}
        void ClearSlotVitalsEquipment(int slot){}
        Guid EnsureLocalIncarnation() {
            if(localIncarnationId==Guid.Empty) localIncarnationId=Guid.NewGuid();
            return localIncarnationId;
        }
        void EnsureWireSession(){if(wireSessionId==Guid.Empty) throw new Exception("missing wire");}
        static EtgMultiplayerPlugin Client() {
            EtgMultiplayerPlugin c=Scene(1);
            c.mySlot=0; c.localOriginBinding=0; c.wireAdmission.Leave();
            return c;
        }
        void Gate(byte[] hello, bool old, int reason, bool online=false) {
            int count=passedGate,n=sent.Count;
            if(old) OldHandleParticipantHello(hello,manualPeer);
            else if(online) HandleSessionHello(hello,manualPeer);
            else HandleParticipantHello(hello,manualPeer);
            if(reason==0) Check(passedGate==count+1 && sent.Count==n,"matching Hello refused");
            else Check(passedGate==count && sent.Count==n+1 && sent[n][4]==MsgReject && sent[n][6]==reason,
                "crossed Hello gate or wrong rejection: "+reason);
        }
        static void Matrix() {
            EtgMultiplayerPlugin h=Scene(0), c=Client(), oh=Scene(0), oc=Client();
            oc.participantId=c.participantId;
            c.TickParticipantHello(0); oc.OldTickParticipantHello(0);
            byte[] now=c.sent[0], old=oc.sent[0];
            // Share the fixture compatibility: prove the Blank offer/layout, not a version mismatch.
            Check(now.Length==80 && old.Length==80 && now[4]==MsgHello && now[6]==255
                && BitConverter.ToInt32(now,60)==WireProtocol.CompatibilityRevision
                && BitConverter.ToInt32(old,60)==WireProtocol.CompatibilityRevision,"Hello shape");
            Check(c.contentFingerprint==oc.contentFingerprint && c.pickupWireMap.CatalogStamp==oc.pickupWireMap.CatalogStamp,
                "content/catalog changed");
            h.Gate(now,false,0); oh.Gate(old,true,0);
            oh.Gate(now,true,RejectReasonContentManifest);
            h.Gate(old,false,RejectReasonProtocol);
            Check((now[7]&15)==15 && old[7]==7
                && ((c.pickupWireMap.LayoutStamp^oc.pickupWireMap.LayoutStamp)&1UL)==1UL,
                "missing explicit offer or symmetric layout");
            byte[] changed=(byte[])now.Clone(); changed[7]&=0xf7; h.Gate(changed,false,RejectReasonProtocol);
            changed=(byte[])old.Clone(); changed[7]|=8; h.Gate(changed,false,RejectReasonContentManifest);
            changed=(byte[])now.Clone(); changed[7]=8; h.Gate(changed,false,0);
            foreach(int at in new int[]{6,60,40,64,72}) {
                changed=(byte[])now.Clone(); changed[at]^=1;
                h.Gate(changed,false,at==6||at==60?RejectReasonProtocol:RejectReasonContentManifest);
            }
            h.Gate(new byte[40],false,RejectReasonProtocol);
            // The raw builder cases above isolate Blank's own gate. Now exercise
            // the additional online offer stamp from TrySendTo and the receive wrapper.
            h.Gate(now,false,RejectReasonProtocol,true);
            c.StampSessionOffer(now);
            Check((now[7]&31)==31 && CompatCatalogHello.Matches(now,ContentManifest.HelloSize,
                c.pickupWireMap.CatalogStamp,c.pickupWireMap.LayoutStamp^BoundSessionLayoutMask),"online Hello layout");
            h.Gate(now,false,0,true); oh.Gate(now,true,RejectReasonContentManifest);
            h.Gate(old,false,RejectReasonProtocol,true);
            Peer p=h.Join(1), op=oh.Join(1);
            p.participantId=op.participantId=c.participantId;
            p.originBinding=op.originBinding=0;
            h.LocalOriginBinding(); oh.LocalOriginBinding();
            byte[] slot=h.BuildSlotAssignment(p), oldSlot=oh.OldBuildSlotAssignment(op);
            Check(!c.TryAdmitSlotAssignment(slot) && c.assignedAdmissionAttempt==Guid.Empty,"unstamped assignment admitted");
            h.StampSessionOffer(slot);
            Check(slot.Length==68 && TeamEntryWire.Valid(slot,255) && TeamEntryWire.Valid(oldSlot,255)
                && BitConverter.ToInt32(slot,48)==WireProtocol.CompatibilityRevision
                && BitConverter.ToInt32(oldSlot,48)==WireProtocol.CompatibilityRevision,"assignment shape");
            Check(!c.TryAdmitSlotAssignment(oldSlot) && c.assignedAdmissionAttempt==Guid.Empty,
                "legacy assignment pinned a new client");
            oc.OldSlot(slot); Check(!oc.oldAdmitted,"new assignment entered old client");
            oc.OldSlot(oldSlot); Check(oc.oldAdmitted,"old/old assignment refused");
            Check(c.TryAdmitSlotAssignment(slot),"matching assignment rejected");
            c.mySlot=slot[5]; c.Assign(c.ReadParticipantId(slot,24),BitConverter.ToUInt32(slot,40));
            Check(c.localOriginBinding==p.originBinding && p.originBinding!=h.LocalOriginBinding(),"binding setup");
            c.BeginBlankRequest(new Vector2(),10,1,false,true,true);
            // Bypass admission only as a negative control: use the real old sender
            // in the SAME wire/slot/epoch/floor. Host binding must stay invalid.
            foreach(byte status in new byte[]{BlankAckAccepted,BlankAckExecuted}) {
                h.OldSendBlankAck(1,1,status,0,p.handle);
                byte[] wrong=h.Ack(status);
                Shape(wrong,h.LocalOriginBinding(),status,0);
                c.Receive(wrong,c.manualPeer);
                Check(c.blankPendingRequests.Count==1 && c.blankAcksReceived==0,"host binding accepted");
            }
            Time.unscaledTime=.4f; c.TickBlankRequests();
            Check(c.blankRequestRetries==1,"old ACK suppressed retry");
            byte[] request=c.sent[c.sent.Count-1];
            h.Receive(request,p.handle); h.TickDeferredBlanks();
            Shape(h.Ack(1),p.originBinding,1,0);
            h.Receive(request,p.handle); h.TickDeferredBlanks();
            Check(h.blankExecutions==1 && h.blankRequestsDuplicate==1,"duplicate execution");
            byte[] right=h.Ack(2); Shape(right,p.originBinding,2,0);
            c.Receive(right,c.manualPeer);
            Time.unscaledTime=4; c.TickBlankRequests();
            Check(c.blankPendingRequests.Count==0 && c.blankExecutedAcks==1 && c.blankRequestFailures==0
                && c.blankRequestRetries==1,"false timeout after execution");
            c.BeginBlankRequest(new Vector2(),10,1,false,true,true);
            Time.unscaledTime=8; c.TickBlankRequests();
            Check(c.blankRequestFailures==1 && c.logged.Contains("outcome unknown"),"asserted non-execution on ACK loss");
            c.BeginBlankRequest(new Vector2(),10,1,false,true,true);
            PendingBlankRequest req=c.blankPendingRequests[3];
            h.OldSendBlankAck(1,3,2,0,p.handle);
            byte[] stale=h.Ack(2);
            // Reuse decoded handshake inputs and a live pending entry. Exclude cold
            // packet creation and native I/O, not the send/receive codec.
            h.sink=c; c.countRetries=true; Time.unscaledTime=9;
            long delta=-1;
            for(int pass=0;pass<2;pass++) {
                int n=pass==0?1024:10000, before=h.passedGate, retries=c.retries;
                long acks=c.blankAcksReceived;
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<n;i++) {
                    h.HandleSessionHello(now,p.handle);
                    if(!c.TryAdmitSlotAssignment(slot)) throw new Exception("repeat admission");
                    req.nextRetryAt=9; c.blankPendingRequests[3]=req;
                    c.Receive(stale,c.manualPeer); c.TickBlankRequests();
                    h.SendBlankAck(1,3,(i&1)==0?BlankAckAccepted:BlankAckExecuted,0,p.handle);
                    if(c.blankPendingRequests.Count!=0) throw new Exception("ACK missed");
                }
                delta=GC.GetAllocatedBytesForCurrentThread()-start;
                Check(h.passedGate-before==n && c.retries-retries==n && c.blankAcksReceived-acks==n,"warm path skipped");
            }
            Check(delta==0,"warm bytes: "+delta);
            Console.WriteLine("R12_B_BLANKS checks={0} failures=0 old=6c75d684 mixedRejected=2/2 warm=10000 allocatedBytes={1} wire=255 sharedFixtureCompat={2} native=false network=false",checks,delta,WireProtocol.CompatibilityRevision);
        }
        static int Main() {
            try { Matrix(); return 0; }
            catch(Exception e) { Console.Error.WriteLine("R12_B_BLANKS failures=1 "+e); return 1; }
        }
    }
}
public class PickupObject {
    public int PickupObjectId;
    public EncounterTrackable encounterTrackable;
    public T GetComponent<T>() where T:class { return null; }
}
public class EncounterTrackable {public string EncounterGuid;}
public class Gun:PickupObject {}
public class AmmoPickup:PickupObject {}
public class CurrencyPickup:PickupObject {public bool IsMetaCurrency;}
public class KeyBulletPickup:PickupObject {}
public class HealthPickup:PickupObject {}
public class NPCCellKeyItem:PickupObject {}
public class PlayerItem:PickupObject {}
public class EnemyDatabaseEntry {public string myGuid="same-enemy";}
public class EnemyDatabase {
    public static EnemyDatabase Instance=new EnemyDatabase();
    public EnemyDatabaseEntry[] Entries={ new EnemyDatabaseEntry() };
}
'@
$cs += 'namespace EtgMultiplayer { static class Foyer { public static bool DoMainMenu=true; }
    internal sealed partial class CompatPickupWireMap {' + [Environment]::NewLine
$cs += Exact-R12Member Identity CompatPickupWireMap BindBlankAckLayout
$cs += '} internal sealed class ParticipantIdentityFlow {' + [Environment]::NewLine
foreach ($name in 'IdentityWireBits','MsgHello','HelloRequesterBoundBlankAck','ProtocolRevision','IdentityTailState',
    'DeriveGuid','BeginWireSession','EnsureWireSession','AcceptWireSession','EnsureLocalIncarnation','LocalOriginBinding','BindPeerOrigin',
    'ReadParticipantId','TickParticipantHello','NoteContentDeferral','LocalContentFingerprint','BuildSlotAssignment') {
    $cs += Exact-R12Member Identity ParticipantIdentityFlow $name
}
$gate = Exact-R12Member Identity ParticipantIdentityFlow HandleParticipantHello -Syntax
$stop = @($gate.Body.Statements | Where-Object { $_.ToString().StartsWith('if (port.lobbyRemovedIdentities.Contains(identity)',[StringComparison]::Ordinal) })
if ($stop.Count -ne 1) { throw 'Expected one current pre-seat boundary' }
$cs += 'internal static void HandleParticipantHello(EtgMultiplayerPlugin.ParticipantIdentityPort port, byte[] packet, PeerHandle endpoint){' + [Environment]::NewLine
$cs += ($gate.Body.Statements | Where-Object SpanStart -lt $stop[0].SpanStart | ForEach-Object ToString) -join [Environment]::NewLine
$cs += [Environment]::NewLine + 'port.ObservePreSeat();}' + [Environment]::NewLine
$cs += '} }' + [Environment]::NewLine
$inputs += Source ConnectionStateCore
$cs += 'namespace EtgMultiplayer {' + [Environment]::NewLine
$cs+=Part CompatShadowGuns 'internal sealed partial class CompatPickupWireMap' 'public partial class EtgMultiplayerPlugin'
$manifest=[IO.File]::ReadAllText((Source ProjectileDescriptor))
$cs+=$manifest.Substring($manifest.IndexOf('public static class ContentManifest',[StringComparison]::Ordinal))
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
Plain $tempRoot
if ($tempRoot -notmatch '^[A-Za-z]:\\' -or $tempRoot.TrimEnd('\').StartsWith($repo.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or
    $tempRoot.TrimEnd('\').Equals($repo.TrimEnd('\'),[StringComparison]::OrdinalIgnoreCase)) { throw 'R12B needs a local TEMP outside the repo' }
$dir = Join-Path $tempRoot ('etgm-r12b-'+[Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $dir) { throw 'TEMP collision' }
$fixture=Join-Path $dir 'Blank.cs'
$exe=Join-Path $dir 'Blank.exe'
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=New-Item -ItemType Directory -Path $dir
$birth=$created.CreationTimeUtc
$owner=(Get-Acl -LiteralPath $dir).GetOwner([Security.Principal.SecurityIdentifier]).Value
try {
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    [IO.File]::WriteAllText($fixture,$cs)
    Plain $fixture
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 '/nowarn:0649,0414,0169' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $fixture @inputs
    if ($LASTEXITCODE) { throw "R12B compile failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "R12B regression failed: $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $dir
    $folder=Get-Item -LiteralPath $dir
    if ($folder.CreationTimeUtc -ne $birth -or
        (Get-Acl -LiteralPath $dir).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'R12B TEMP identity changed' }
    foreach ($path in $exe,$fixture) {
        if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($dir,$false)
}
