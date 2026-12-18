#requires -Version 7.0
# W19-04. Actual flow, host adapters, and in-memory wire/delivery units.
# Native engine, session identity, clock and physical send are local fixtures.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
function Parse([string]$body,[string]$label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($body,$options,$label)
    $fail = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($fail.Count) { throw ($fail -join [Environment]::NewLine) }
    return $tree
}
$flow = 'src/Networking/EtgMultiplayerProjectileReflectionTransport.cs'
$hostPath = 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerChainLightningDamage.cs'
$files = @(
    $flow,$hostPath,'src/Networking/EtgMultiplayerProtocol.cs','src/Networking/EtgMultiplayerReliableStream.cs',
    'src/Networking/EtgMultiplayerProjectileReflectionTransportWire.cs'
    foreach ($n in 'Handoff','Observation','State','ReplicaState','Delivery','Messages') {
        "src/Gameplay/Combat/EtgMultiplayerProjectileReflection$n.cs"
    }
)
foreach ($file in $files) {
    $tree = Parse ([IO.File]::ReadAllText((Join-Path $root $file))) $file
    $trees.Add($tree)
    if ($file -ceq $flow) {
        $ns = $tree.GetRoot().Members[0]
        $domain = @($ns.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReflectionTransportFlow' })
        if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $domain.Count -ne 1 -or
            $domain[0].Modifiers.ToString() -cne 'internal static' -or
            'EtgMultiplayerPlugin' -cin $ns.Members.Identifier.ValueText) { throw 'Flow owner' }
    }
}
$transportPath = 'src/Networking/EtgMultiplayerTransport.cs'
$transport = Parse ([IO.File]::ReadAllText((Join-Path $root $transportPath))) $transportPath
$types = foreach ($name in 'PeerHandle','SendResult') {
    $node = @($transport.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($node.Count -ne 1) { throw "Missing/ambiguous transport declaration: $name" }
    $node[0].ToString()
}
$trees.Add((Parse ('using System; using System.Net; namespace EtgMultiplayer { ' + ($types -join [Environment]::NewLine) + ' }') 'port-types.cs'))
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public struct Vector2 { }
    public class Transform { public Transform parent; public T GetComponent<T>() where T : class { return null; } }
}
namespace HarmonyLib
{
    // Signatures only. The unrelated chain-lightning hooks are compiled but never installed.
    public class Harmony { public void Patch(MethodInfo original, HarmonyMethod transpiler) { throw new NotSupportedException(); } }
    public class HarmonyMethod { public HarmonyMethod(Type t, string name) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type t,string name) { throw new NotSupportedException(); }
        public static MethodInfo Method(Type t,string name,Type[] args = null) { throw new NotSupportedException(); }
        public static MethodInfo PropertyGetter(Type t,string name) { throw new NotSupportedException(); }
    }
    public class CodeInstruction
    {
        public OpCode opcode; public object operand;
        public List<int> labels = new List<int>(), blocks = new List<int>();
        public CodeInstruction(OpCode op,object arg = null) { opcode=op; operand=arg; }
        public bool Calls(MethodInfo m) { throw new NotSupportedException(); }
    }
}
namespace EtgMultiplayer
{
    public class AIActor { public Transform transform; public bool HasBeenEngaged; }
    public class ChainLightningModifier { public Projectile projectile; }
    public class Projectile { public object Owner; }
    public class PlayerController { }
    public class GameManager { public static bool HasInstance; public static GameManager Instance; public PlayerController PrimaryPlayer; }
    public enum DamageCategory { Normal }
    public enum CoreDamageTypes { None }
    public class PixelCollider { }
    public class HealthHaver
    {
        public void ApplyDamage(float a, Vector2 b, string c, CoreDamageTypes d, DamageCategory e, bool f, PixelCollider g, bool h)
        { throw new NotSupportedException(); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkEnemyReplica { internal bool engaged; }
        private bool BeforeEnemyDamage(HealthHaver h,float a,Vector2 b,string c,CoreDamageTypes d,DamageCategory e,
            bool f,PixelCollider g,bool i,byte kind,ref object observation) { throw new NotSupportedException(); }
        private int BeginEffectAttributionScope(int slot) { throw new NotSupportedException(); }
        private void EndEffectAttributionScope(int prev) { throw new NotSupportedException(); }

        private static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        private bool IsClient, hosting, sessionStarted = true, TransportReady = true, localSessionLeftNatively,
            gameOverRequested, settlementFinalized, ClientRecoveryBlocked;
        private int myFloor=7, hostFloorCounter=7, mySlot;
        private uint sessionEpoch=9, currentEnvelopeBinding, binding;
        private Guid wireSessionId, participantId=Guid.NewGuid(), branch=Guid.NewGuid(), incarnation=Guid.NewGuid();
        private object projectileReflectionLifetime = new object();
        private sealed class Readiness { internal bool AllowGameplayRequest() { return true; } }
        private readonly Readiness recoveryReadiness = new Readiness();
        private static bool IsFinite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
        private uint LocalOriginBinding() { return binding; }
        private Guid CurrentBranchId() { return branch; }
        private Guid EnsureLocalIncarnation() { return incarnation; }
        private sealed class PendingReflectionLeaseQuery { }
        private sealed class Peer
        {
            internal PeerHandle handle;
            internal Guid participantId, incarnationId;
            internal uint originBinding, connectionGeneration;
            internal int assignedSlot, loadedFloor;
            internal float lastRx;
            internal bool recoveryRequired, transportRecoveryPending, contentVerified;
            internal Peer Replacement() { return (Peer)MemberwiseClone(); }
        }
        private PeerHandle manualPeer;
        private readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        private bool RemoteIdentityAdmitted(int slot,uint b,Peer peer)
        { return slot == 0 && b != 0 && b == peer.originBinding; }

        private Func<byte[],PeerHandle,SendResult> send;
        private SendResult TrySendWorldPacketToPeer(byte[] bytes, PeerHandle key) { return send(bytes,key); }
        private Action<ReflectionTransportPeer,ProjectileReflectionMessageDelivery> onRelease;
        partial void ReleaseLeaseChannel(ReflectionTransportPeer p,ProjectileReflectionMessageDelivery d)
        { if (onRelease != null) onRelease(p,d); }
        private readonly List<string> events = new List<string>();
        private void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer peer) { events.Add("pending"); }
        private bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer peer,ProjectileReflectionReplicaState s)
        { events.Add("snapshot"); return false; }
        private bool HandleProjectileReflectionLeaseLookup(ReflectionTransportPeer peer,ProjectileReflectionMessage m)
        { events.Add("lookup"); return false; }
        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer,float now) { events.Add("queries"); }
        private void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery d,Dictionary<uint,ulong> seen)
        { events.Add("publish"); }

        private static int checks;
        private static void Check(bool condition, string label)
        { if (!condition) throw new InvalidOperationException("W19-04: " + label); checks++; }

        private sealed class Pair
        {
            internal readonly EtgMultiplayerPlugin H = new EtgMultiplayerPlugin(), C = new EtgMultiplayerPlugin();
            internal readonly PeerHandle Host = new PeerHandle { id=1 }, Client = new PeerHandle { id=2 };
            private readonly Queue<byte[]> hToC = new Queue<byte[]>(), cToH = new Queue<byte[]>();
            internal byte[] hello, offer, accept;
            internal bool blockClientData;
            internal readonly List<ulong> attempted = new List<ulong>();

            internal Pair()
            {
                Time.unscaledTime=0; Time.frameCount=10;
                H.hosting=true; C.IsClient=true; C.mySlot=1; C.manualPeer=Host;
                H.wireSessionId=C.wireSessionId=Guid.NewGuid(); H.binding=11; C.binding=22;
                H.peers[Client]=new Peer { handle=Client, assignedSlot=1, loadedFloor=7, contentVerified=true,
                    participantId=C.participantId, originBinding=C.binding, incarnationId=C.incarnation, connectionGeneration=4 };
                C.peers[Host]=new Peer { handle=Host, assignedSlot=0, participantId=H.participantId,
                    connectionGeneration=6 };
                C.remotePlayers[0]=new Peer { handle=Host, assignedSlot=0, participantId=H.participantId, originBinding=H.binding };
                H.send=delegate(byte[] packet,PeerHandle target) {
                    if (!target.Equals(Client)) throw new Exception("wrong host send target");
                    if (packet[6]==ProjectileReflectionTransportWire.Offer) offer=packet;
                    hToC.Enqueue(packet); return SendResult.Sent;
                };
                C.send=delegate(byte[] packet,PeerHandle target) {
                    if (!target.Equals(Host)) throw new Exception("wrong client send target");
                    if (packet[6]==ProjectileReflectionTransportWire.Hello) hello=packet;
                    if (packet[6]==ProjectileReflectionTransportWire.Accept) accept=packet;
                    if (packet[6]==ProjectileReflectionTransportWire.Delivery && packet[11]==ProjectileReflectionDeliveryWire.Data)
                    {
                        ProjectileReflectionTransportWire.Frame frame;
                        ProjectileReflectionDeliveryWire.RouteFields fields; ulong seq; uint hash;
                        if (!ProjectileReflectionTransportWire.TryRead(packet,out frame) ||
                            !ProjectileReflectionDeliveryWire.TryReadHeader(frame.Packet,0,frame.Packet.Length,out fields,out seq,out hash))
                            throw new Exception("invalid product delivery");
                        attempted.Add(seq);
                        if (blockClientData) return SendResult.WouldBlock;
                    }
                    cToH.Enqueue(packet); return SendResult.Sent;
                };
                C.retryProjectileReflectionGrants=delegate { C.events.Add("grants"); };
                C.retryProjectileReflectionReports=delegate { C.events.Add("reports"); };
                Tick(H); Tick(C); Pump();
                Check(hello != null && hello.Length==40 && offer != null && offer.Length==148 && accept != null &&
                    accept.Length==148 && hello[4]==0xC1 && hello[7]==255,"handshake wire sizes and opcode");
                Check(H.reflectionTransportPeers[Client].ready && C.reflectionTransportPeers[Host].ready &&
                    H.reflectionTransportPeers[Client].delivery.Route.Same(C.reflectionTransportPeers[Host].delivery.Route.Reverse()),
                    "separate endpoints, same reverse route");
                H.events.Clear(); C.events.Clear();
            }
            internal static void Tick(EtgMultiplayerPlugin p) { Instance=p; p.TickProjectileReflectionTransport(); }
            internal void Pump()
            {
                int pending=0;
                while (hToC.Count+cToH.Count != 0)
                {
                    if (++pending>100) throw new Exception("synthetic transport did not quiesce");
                    if (hToC.Count!=0) { Instance=C; C.currentEnvelopeBinding=H.binding; C.HandleProjectileReflectionTransport(hToC.Dequeue(),Host); }
                    if (cToH.Count!=0) { Instance=H; H.currentEnvelopeBinding=C.binding; H.HandleProjectileReflectionTransport(cToH.Dequeue(),Client); }
                }
            }
            internal void NextFrame() { Time.frameCount++; Time.unscaledTime+=0.01f; }
            internal ProjectileReflectionDeliveryRoute Route { get { return H.reflectionTransportPeers[Client].delivery.Route; } }
            internal void StageToClient(params ProjectileReflectionMessage[] messages)
            {
                Instance=H;
                foreach (ProjectileReflectionMessage m in messages) Check(H.QueueProjectileReflectionMessage(Client,m),"enqueue to client");
                int first=H.FlushReflectionTransportBatch(Client,16);
                Check(first==Math.Min(8,messages.Length),"per-render-frame send budget");
                Pump();
                if (messages.Length>8)
                {
                    Instance=H;
                    Check(H.FlushReflectionTransportBatch(Client,16)==0,"same-frame cap includes previous flush");
                    NextFrame(); Check(H.FlushReflectionTransportBatch(Client,16)==messages.Length-8,"next frame drains overflow");
                    Pump();
                }
            }
        }
        private static ProjectileReflectionMessage Grant(ProjectileReflectionDeliveryRoute route)
        {
            ProjectileReflectionLease lease=new ProjectileReflectionLease(route.WireSession,route.Branch,route.AuthorityIncarnation,
                route.Floor,91,1);
            byte[] invocation=ProjectileReflectionObservationCodec.EncodeInvocation(lease,new ProjectileReflectionInvocation {
                NewOwner=new ProjectileReflectionActor(ProjectileReflectionActorKind.Player,0,route.Remote), MinimumSpeed=15, Scale=1, Damage=1 });
            var request=new ProjectileReflectionRequest(lease,route.Remote,1,1,ProjectileReflectionObservationCodec.Hash(invocation));
            byte[] capture = { 3, 7 };
            return ProjectileReflectionMessageCodec.Create(ProjectileReflectionMessageKind.Grant,request,route.Local,
                ProjectileReflectionObservationCodec.Hash(capture),0,TxnState.Unknown,invocation,capture);
        }
        private static ProjectileReflectionMessage Reply(uint id)
        {
            return ProjectileReflectionMessageCodec.CreateLeaseReply(ProjectileReflectionMessageCodec.CreateLeaseQuery(id,id).Lookup,
                ProjectileReflectionLeaseStatus.Unavailable,default(ProjectileReflectionLease),default(ProjectileReflectionParticipant));
        }

        private static void RebindAndRetire()
        {
            Pair t=new Pair(); var h=t.H; Instance=h;
            var prior=h.reflectionTransportPeers[t.Client]; var oldChannel=prior.delivery;
            Check(ReferenceEquals(prior,h.GetReflectionTransportPeer(t.Client)),"same native identity reuses peer");
            int releases=0; long before=h.reflectionTransportRetired;
            prior.publishedReflections.Add(1,2); prior.grantRetries.Enqueue(default(ProjectileReflectionLease));
            prior.leaseQueries.Add(1,new PendingReflectionLeaseQuery()); prior.pendingReflections.Add(1,null);
            h.onRelease=delegate(ReflectionTransportPeer p,ProjectileReflectionMessageDelivery ch) {
                if (!ReferenceEquals(p,prior)) return;
                Check(ReferenceEquals(ch,oldChannel) && p.closed && !p.ready && !ch.Closed,"close flag before release before channel close");
                Check(ReferenceEquals(h.reflectionTransportPeers[t.Client],prior) && h.reflectionTransportRetired==before &&
                    prior.leaseQueries.Count==1,"retirement and cleanup follow release");
                h.CloseReflectionTransportPeer(p);
                releases++;
            };
            // Same handle, IDs and generations; replacement inside a synchronous native send.
            h.send=delegate(byte[] bytes,PeerHandle handle) {
                h.peers[handle]=h.peers[handle].Replacement(); return SendResult.Sent;
            };
            Check(!h.SendReflectionTransportPacket(prior,t.offer),"post-send identity recheck rejects retired connection");
            Check(!h.ReflectionTransportPeerCurrent(prior),"identity replacement rejects cached peer");
            var next=h.GetReflectionTransportPeer(t.Client);
            Check(next!=null && !ReferenceEquals(next,prior) && !next.ready && h.ReflectionTransportPeerCurrent(next) &&
                ReferenceEquals(next.connection,h.peers[t.Client]),"replacement bound after old peer closed");
            Check(releases==1 && h.reflectionTransportRetired==before+1 && oldChannel.Closed &&
                prior.publishedReflections.Count==0 && prior.leaseQueries.Count==0 && prior.grantRetries.Count==0 &&
                prior.pendingReflections.Count==0,"retired peer cleared all four collections");
            h.CloseReflectionTransportPeer(prior);
            Check(ReferenceEquals(next,h.reflectionTransportPeers[t.Client]) && h.reflectionTransportRetired==before+1,
                "late close does not evict replacement");

            // Lease release may itself replace the table entry. Closing the old peer must
            // not delete that new owner when control returns from the callback.
            var injected=new ReflectionTransportPeer {handle=t.Client};
            h.onRelease=delegate(ReflectionTransportPeer p,ProjectileReflectionMessageDelivery d) { h.reflectionTransportPeers[t.Client]=injected; };
            h.CloseReflectionTransportPeer(next);
            Check(ReferenceEquals(h.reflectionTransportPeers[t.Client],injected) && next.closed && h.reflectionTransportRetired==before+2,
                "conditional table removal honors new owner during release");
            h.onRelease=null; h.ClearProjectileReflectionTransport(); long retired=h.reflectionTransportRetired;
            h.ClearProjectileReflectionTransport();
            Check(h.reflectionTransportPeers.Count==0 && h.reflectionTransportScope==null && h.reflectionTransportRetired==retired,
                "idempotent final clear");
        }

        private static void ClosedScope()
        {
            Pair t=new Pair(); var c=t.C; Instance=c;
            var peer=c.reflectionTransportPeers[t.Host]; var scope=c.reflectionTransportScope;
            ulong generation=peer.clientGeneration; long prior=c.reflectionTransportRetired;
            var message=ProjectileReflectionMessageCodec.CreateLeaseQuery(1,8);
            c.ClientRecoveryBlocked=true;
            Check(!c.ReflectionTransportScopeCurrent(scope) && !c.ReflectionTransportPeerCurrent(peer),"closed scope blocks bound owner");
            Check(!c.QueueProjectileReflectionMessage(t.Host,message) && c.FlushReflectionTransportBatch(t.Host)==0 &&
                !c.SendReflectionTransportPacket(peer,t.hello),"no enqueue, flush or raw send on closed scope");
            Pair.Tick(c); c.ClearProjectileReflectionTransport();
            Check(c.reflectionTransportScope==null && c.reflectionTransportPeers.Count==0 &&
                c.reflectionTransportRetired==prior+1 && c.reflectionTransportNextClient==generation && peer.delivery.Closed,
                "closed scope not recreated and generation not rewound");
            c.ClientRecoveryBlocked=false; t.NextFrame(); Pair.Tick(c); t.Pump(); Instance=c;
            var fresh=c.GetReflectionTransportPeer(t.Host);
            Check(fresh.ready && fresh.clientGeneration==generation+1 && !ReferenceEquals(c.reflectionTransportScope,scope) &&
                !c.ReflectionTransportPeerCurrent(peer),"recovery starts new handshake without reviving prior owner");
            c.currentEnvelopeBinding=t.H.binding+1; long rejects=c.reflectionTransportRejected;
            c.HandleProjectileReflectionTransport(t.offer,t.Host);
            Check(c.reflectionTransportRejected==rejects+1 && ReferenceEquals(fresh,c.reflectionTransportPeers[t.Host]) && fresh.ready,
                "wrong current binding rejected without replacing ready channel");
            c.remotePlayers[0]=c.remotePlayers[0].Replacement();
            Check(!c.ReflectionTransportPeerCurrent(fresh),"replacement identity record also invalidates client peer");
        }

        private static void WouldBlockOrder()
        {
            Pair t=new Pair(); var c=t.C; Instance=c; var sender=c.reflectionTransportPeers[t.Host];
            for (uint id=1;id<=3;id++) Check(c.QueueProjectileReflectionMessage(t.Host,
                ProjectileReflectionMessageCodec.CreateLeaseQuery(id,10+id)),"ordered lease query enqueue");
            t.blockClientData=true;
            Check(c.FlushReflectionTransportBatch(t.Host,2)==2 && c.FlushReflectionTransportBatch(t.Host,8)==1 &&
                c.FlushReflectionTransportBatch(t.Host,8)==0,"blocked attempts charged once per item per frame");
            Check(string.Join(",",t.attempted)=="1,2,3" && sender.delivery.OutboxCount==3 &&
                t.H.reflectionTransportPeers[t.Client].delivery.InboxCount==0,"blocked queue preserved without delivery");
            var callback=sender.cachedSendCallback; t.NextFrame(); t.blockClientData=false;
            Check(c.FlushReflectionTransportBatch(t.Host,8)==3 && ReferenceEquals(callback,sender.cachedSendCallback) &&
                string.Join(",",t.attempted)=="1,2,3,1,2,3","retry sends same sequences in FIFO order");
            t.Pump(); Instance=t.H;
            Check(sender.delivery.OutboxCount==0,"storage ACK clears real sender outbox");
            for (uint id=1;id<=3;id++)
            {
                ReflectionTransportInbound inb;
                Check(t.H.PeekProjectileReflectionMessage(t.Client,out inb) && inb.sequence==id &&
                    inb.message.Lookup.ProjectileId==id && inb.message.Lookup.Nonce==10+id,"retry delivered original FIFO payload");
                Check(t.H.ConsumeProjectileReflectionMessage(inb) && !t.H.ConsumeProjectileReflectionMessage(inb),
                    "inbox token consumed exactly once");
            }
        }

        private static long WarmFlushBytes()
        {
            // No calls into the mock sender during the measured frame: the queued item
            // was already attempted and must neither allocate a callback nor retry.
            Pair t=new Pair(); var c=t.C; Instance=c; t.blockClientData=true;
            Check(c.QueueProjectileReflectionMessage(t.Host,ProjectileReflectionMessageCodec.CreateLeaseQuery(8,7)) &&
                c.FlushReflectionTransportBatch(t.Host,1)==1,"set up blocked warm path");
            var count=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
            int attempts=0;
            for (int i=0;i<8192;i++) attempts+=c.FlushReflectionTransportBatch(t.Host,1);
            long before=count();
            for (int i=0;i<32768;i++) attempts+=c.FlushReflectionTransportBatch(t.Host,1);
            long bytes=count()-before;
            Check(attempts==0 && t.attempted.Count==1 && bytes==0,"warm blocked flush: attempts="+attempts+" bytes="+bytes);
            return bytes;
        }

        private static void NestedBudget()
        {
            Pair t=new Pair(); var c=t.C; var link=c.reflectionTransportPeers[t.Host];
            var messages=new ProjectileReflectionMessage[9]; messages[0]=Grant(t.Route);
            for (uint i=1;i<=8;i++) messages[i]=Reply(i);
            t.StageToClient(messages);
            Check(link.delivery.InboxCount==9,"nine real inbound messages staged before tick");
            var seen=new List<uint>(); bool inGrant=false, probingOrdinary=false; int grants=0, nestedRows=0;
            ReflectionTransportTickBudget shared=null;
            c.inboundProjectileReflectionGrant=delegate(ReflectionTransportPeer p,ProjectileReflectionMessage m) {
                if (m.Kind==ProjectileReflectionMessageKind.Grant)
                {
                    Check(!inGrant && link.delivery.InboxCount==8 && c.reflectionTransportGrantDispatch,"grant dequeued before reentry");
                    grants++; inGrant=true; shared=c.reflectionTransportTickBudgets[t.Host];
                    Check(shared.consumed==1,"outer grant charged before callback");
                    c.TickProjectileReflectionTransport(); inGrant=false;
                    Check(shared.consumed==8 && c.reflectionTransportGrantDispatch && link.delivery.InboxCount==1,
                        "nested grant uses root budget and restores dispatch");
                    return true;
                }
                Check(m.Kind==ProjectileReflectionMessageKind.LeaseReply,"expected lease reply");
                bool inside=inGrant; if (inside) nestedRows++;
                seen.Add(m.Lookup.ProjectileId);
                Check(!c.reflectionTransportGrantDispatch && (!inside || ReferenceEquals(shared,c.reflectionTransportTickBudgets[t.Host])),
                    "ordinary callback sees no grant permission and retains budget");
                if (!probingOrdinary)
                {
                    probingOrdinary=true; int count=seen.Count, pending=link.delivery.InboxCount, depth=c.reflectionTransportTicks.Count;
                    c.TickProjectileReflectionTransport(); probingOrdinary=false;
                    Check(seen.Count==count && pending==link.delivery.InboxCount && depth==c.reflectionTransportTicks.Count,
                        "ordinary callback reentry cannot run transport");
                }
                return true;
            };
            Pair.Tick(c);
            Check(grants==1 && nestedRows==7 && string.Join(",",seen)=="1,2,3,4,5,6,7" && link.delivery.InboxCount==1,
                "one grant plus seven replies is the whole tick budget");
            Check(string.Join(",",c.events)=="pending,grants,queries,reports,publish","root-only retry/publication order");
            var kept=c.reflectionTransportTickBudgets;
            Check(!c.reflectionTransportBusy && !c.reflectionTransportGrantDispatch && kept.Count==0 &&
                c.reflectionTransportTicks.Count==2 && c.reflectionTransportBudgetPool.Count==1,"stack and pooled budget reused");
            t.NextFrame(); Pair.Tick(c);
            Check(link.delivery.InboxCount==0 && string.Join(",",seen)=="1,2,3,4,5,6,7,8" &&
                ReferenceEquals(kept,c.reflectionTransportTickBudgets),"next root consumes queued ninth message");
        }

        private static void TerminalAndRetry()
        {
            Pair t=new Pair(); var c=t.C;
            t.StageToClient(Grant(t.Route));
            Pair.Tick(c);
            Check(c.reflectionTransportPeers[t.Host].delivery.InboxCount==1,"no installed consumer leaves terminal head");
            c.inboundProjectileReflectionAuthority=delegate { throw new InvalidOperationException("business fixture"); };
            bool threw=false;
            try { Pair.Tick(c); } catch (InvalidOperationException ex) { if (ex.Message!="business fixture") throw; threw=true; }
            Check(threw && !c.reflectionTransportBusy && !c.reflectionTransportGrantDispatch && c.reflectionTransportTickBudgets.Count==0 &&
                c.reflectionTransportPeers[t.Host].delivery.InboxCount==0,"throwing grant stays terminal; stack unwinds");
            Instance=c;
            c.QueueProjectileReflectionMessage(t.Host,ProjectileReflectionMessageCodec.CreateLeaseQuery(44,77));
            c.FlushReflectionTransportBatch(t.Host); t.Pump();
            Instance=t.H; ReflectionTransportInbound first;
            Check(t.H.PeekProjectileReflectionMessage(t.Client,out first),"peek refused lease query");
            Pair.Tick(t.H); ReflectionTransportInbound again;
            Check(t.H.PeekProjectileReflectionMessage(t.Client,out again) && again.sequence==first.sequence &&
                ReferenceEquals(first.channel,again.channel),"refused lease query stays at queue head");
            t.H.ClearProjectileReflectionTransport();
            Check(!t.H.ConsumeProjectileReflectionMessage(first),"token refused after channel retirement");
        }

        private static void Arbitration()
        {
            Pair t=new Pair(); var r=t.Route; var message=Grant(r); var req=message.Request;
            var authority=new ProjectileReflectionHandoff(req.ExpectedLease,r.Local);
            var endpoint=new ProjectileReflectionEndpoint(req.ExpectedLease,r.Local,r.Local);
            ProjectileReflectionGrant grant; int reads=0;
            Func<uint> capture=delegate { reads++; return 7u; };
            Check(!ArbitrateProjectileReflectionRequest(authority,endpoint,req,r.Remote,capture,true,out grant)
                && grant==null && reads==0 && endpoint.CanSimulate,"caller pending cannot capture or transfer");
            Check(ArbitrateProjectileReflectionRequest(authority,endpoint,req,r.Remote,capture,false,out grant) &&
                reads==1 && grant!=null && grant.PreviousHolder.Equals(r.Local) && !endpoint.CanSimulate,
                "arbitration keeps old holder identity and captures once");
        }

        public static int RunW1904()
        {
            Type plugin=typeof(EtgMultiplayerPlugin);
            Type peer=plugin.GetNestedType("ReflectionTransportPeer",BindingFlags.NonPublic);
            Type scope=plugin.GetNestedType("ReflectionTransportScope",BindingFlags.NonPublic);
            Type budget=plugin.GetNestedType("ReflectionTransportTickBudget",BindingFlags.NonPublic);
            Check(scope!=null && scope.IsNestedPrivate && budget!=null && budget.IsNestedPrivate &&
                plugin.GetMethod("ReflectionTransportScopeCurrent",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly,
                    null,new Type[] {scope},null)!=null,"private scope, tick budget and exact forwarding signature");
            Check(peer!=null && peer.IsNestedPrivate &&
                plugin.GetMethod("SendReflectionTransportPacket",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly,
                    null,new Type[] {peer,typeof(byte[])},null)!=null &&
                plugin.GetMethod("TickProjectileReflectionTransport",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly,
                    null,Type.EmptyTypes,null)!=null,"real-play declared method and private nested peer anchors");
            Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410,"wire and compatibility revisions");
            RebindAndRetire(); ClosedScope(); WouldBlockOrder(); WarmFlushBytes(); NestedBudget(); TerminalAndRetry(); Arbitration();
            return checks;
        }
    }
}
'@
$trees.Add((Parse $fixture 'w19-04-fixture.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
foreach ($name in 'mscorlib','System','System.Core') {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework "$name.dll")))
}
$settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1904Reflection', $trees, $refs, $settings)
$memory = [IO.MemoryStream]::new()
try {
    $emit = $compiler.Emit($memory)
    if (!$emit.Success) {
        throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine)
    }
    $assembly = [Reflection.Assembly]::Load($memory.ToArray())
    $count = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('RunW1904').Invoke($null,@())
    "PASS W19-04: runtime checks=$count; full production units=$($files.Count); C# 5, Framework references, CoreCLR memory run; wire 0xC1/255/410; Hello 40 B, Offer/Accept 148 B; 32,768 warm blocked flushes: 0 B; no sockets, Unity, or Harmony execution."
} finally { $memory.Dispose() }
