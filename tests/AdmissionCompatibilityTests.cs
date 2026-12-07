using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
}
namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public bool IsValid { get { return id != 0; } } }
    public static class Foyer { public static bool DoMainMenu = true; }
    public static class Mathf { public static float Min(float a, float b) { return Math.Min(a,b); } }
    public class EncounterTrackable { public string EncounterGuid; }
    public class PickupObject { public int PickupObjectId; public EncounterTrackable encounterTrackable; public T GetComponent<T>() where T:class { return null; } }
    public class Gun : PickupObject { }
    public class PassiveItem : PickupObject { }
    public class PlayerItem : PickupObject { }
    public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
    public class HealthPickup : PickupObject { }
    public class AmmoPickup : PickupObject { }
    public class KeyBulletPickup : PickupObject { }
    public class SilencerItem : PickupObject { }
    public class NPCCellKeyItem : PickupObject { }
    public class EnemyDatabaseEntry { public string myGuid; }
    public class EnemyDatabase { public List<EnemyDatabaseEntry> Entries = new List<EnemyDatabaseEntry>(); }
    public class PickupObjectDatabase { public List<PickupObject> Objects = new List<PickupObject>(); }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const byte MsgHello = 9, MsgReject = 8, MsgSlotAssign = 3;
        private const byte RejectReasonProtocol = 4, RejectReasonContentManifest = 2;
        private const int PacketSize = 24;
        private byte mySlot;
        private bool IsClient, hosting = true, teamEntryCommitted;
        private Guid participantId = Guid.NewGuid(), connectionProcessId = Guid.NewGuid(), admissionAttemptId = Guid.NewGuid();
        private Guid wireSessionId = Guid.NewGuid();
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private bool contentGateReadyLogged;
        private long protocolMismatchRejects, contentManifestDeferred, contentManifestRejections, contentManifestMatches;
        private static string stockSlots;
        private readonly EnemyDatabase enemyDb = new EnemyDatabase();
        private readonly PickupObjectDatabase pickupDb = new PickupObjectDatabase();
        private readonly CompatPickupCatalog registrations = new CompatPickupCatalog();
        private readonly HashSet<int> shadowDeclarations = new HashSet<int>();
        private readonly Gun[] stockShadowGuns = new Gun[824];
        private CompatPickupCatalog installedPickups;
        private CompatPickupWireMap pickupWireMap;
        private bool contentFingerprintReady, contentHelloHeld;
        private uint contentFingerprint;
        private string contentFingerprintDetail, contentFingerprintError;
        private long contentManifestHeldBack;
        private float sinceLastRx, connectionRetryTimer, helloTimer;
        private int connectionRetryCount;
        private enum LinkState { Connecting, Connected }
        private LinkState link;
        private string linkError = "";
        private bool TransportReady = true;
        private bool PeerSendable(PeerHandle peer) { return peer.IsValid; }
        // Each instance owns its native database boundary and registrations, like a separate install.
        private EtgMultiplayerPlugin() {
            enemyDb.Entries.Add(new EnemyDatabaseEntry { myGuid="enemy-a" });
            for(int i=0;i<stockSlots.Length;i++) {
                char c=stockSlots[i]; PickupObject item = c=='G' ? (PickupObject)new Gun() : c=='-' ? null : new PickupObject();
                if(item!=null) item.PickupObjectId=i;
                stockShadowGuns[i]=item as Gun; pickupDb.Objects.Add(item);
            }
        }
        private readonly List<byte[]> sent = new List<byte[]>();
        private static int nextAddress = 100;
        private readonly PeerHandle address = new PeerHandle { id = ++nextAddress };
        private readonly List<PeerHandle> destinations = new List<PeerHandle>(), sources = new List<PeerHandle>();
        private sealed class Peer
        {
            public int assignedSlot, drillRoomReplayCursor, drillRoomAcknowledgedCursor, loadedFloor;
            public bool hostResumeRequired, recoveryRequired, contentVerified, drillRoomReplayStarted, checkpointDeflate, playerShotShell, stablePoof;
            public Guid participantId, processIdentity, admissionAttempt, incarnationId;
            public uint originBinding;
            public PeerHandle handle;
            public float drillRoomRetryAt, lastRx;
            public uint drillRoomReplayCut;
            public object hostResumeSender;
        }
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        private enum TransportKind { Udp, Steam }
        private TransportKind activeTransportKind;
        private bool steamAllowed = true, sessionStarted, lobbyReturning, lobbyGameplayBegun;
        private int lobbyStage, lobbyLoadMembers, rosterRevision;
        private long sessionFullRejections, steamUnexpectedPeers;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly HashSet<Guid> lobbyRemovedIdentities = new HashSet<Guid>();
        private readonly HashSet<ulong> lobbyRemovedSteamIds = new HashSet<ulong>();
        private ulong SteamIdOfPeer(PeerHandle handle) { return (ulong)handle.id; }
        private bool BindSteamParticipant(PeerHandle handle, Guid identity, int slot) { return steamAllowed; }
        private void QueueLobbyRemoval(Guid identity, Guid attempt, PeerHandle handle, int slot, bool immediate) { }
        private void CaptureDrillParticipantPosition(Peer peer) { }
        private void RemoveRemotePlayer(int slot) { }
        private void ClearLobbyHoldAndResend(int slot) { }
        private bool LobbySeatHeld(int slot) { return false; }
        private void BroadcastRoster() { }
        private sealed class PlayerShotProductionTarget { }
        private readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[3];
        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer) { return null; }
        private bool SamePlayerShotTarget(PlayerShotProductionTarget a, PlayerShotProductionTarget b) { return a == b; }
        private int srcMismatch, srcMismatchChunk, blankTransactionCounter, clientReadyAdvertisedFloor;
        private byte lastSentIdentity, clientFloorWaitSlot;
        private const byte MsgGoopChunk = 0xa0;
        private static byte InnerTypeOf(byte[] data) { return data[4]; }
        private bool clientTeamEntryGranted, clientRecoveryRequired, clientHostResumeRequired;
        private uint sessionEpoch, clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch, localOriginBinding, clientReadyAdvertisedEpoch;
        private Guid clientFloorWaitWire;
        private object clientFloorWait, pendingClientJournal;
        private Guid localIncarnationId;
        private int connectionNonce;
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private readonly Dictionary<int,object> vitalsEquipment = new Dictionary<int,object>();
        private void ResetRatMazeRecoveryBaseline() { }
        private void RotateLocalIncarnation(string reason) { }
        private void ClearStatusCrystals() { }
        private void ResetRemotePoseState(string reason) { }
        private void BeginRecoveryBarrier(string reason, int floor) { }
        private void LogBoth(string text) { }
        private void NoteContentDeferral(string side) { }
        private void SendTo(byte[] data, PeerHandle endpoint) { sent.Add(data); sources.Add(address); destinations.Add(endpoint); }
        private void EnsureWireSession() { }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine("CHECK|" + name + "|" + (ok ? "PASS" : "FAIL"));
            if (!ok) failures++;
        }
        private static byte[] Hello(uint content, int compatibility, int size, byte revision)
        {
            byte[] data = new byte[size];
            Array.Copy(BitConverter.GetBytes(Magic), data, 4);
            data[4] = MsgHello; data[6] = revision;
            if (size >= 44) Array.Copy(BitConverter.GetBytes(content), 0, data, 40, 4);
            if (size >= 64) Array.Copy(BitConverter.GetBytes(compatibility), 0, data, 60, 4);
            return data;
        }
        private static EtgMultiplayerPlugin Host(byte[] packet)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.HandleParticipantHello(packet, new PeerHandle());
            return host;
        }
        // Use actual b026502d and candidate Hello writers, admission, and assignment readers in both roles.
        private static void CheckpointHandshake()
        {
            PeerHandle endpoint = new PeerHandle { id = 21 }, other = new PeerHandle { id = 22 };
            foreach (bool oldHost in new[] { false, true })
                foreach (bool oldClient in new[] { false, true })
                {
                    string pair = (oldHost ? "old" : "new") + " host / " + (oldClient ? "old" : "new") + " client";
                    EtgMultiplayerPlugin host = new EtgMultiplayerPlugin(), client = new EtgMultiplayerPlugin { IsClient = true };
                    if (oldClient) client.Build380Hello(); else client.TickParticipantHello(1f);
                    byte[] hello = client.sent[0];
                    Check(hello.Length == (oldClient ? 64 : 80) && hello[7] == (oldClient ? 0 : (1 | 2 | 4)) && (oldClient ? Raw380HelloIngress(hello) : HelloIngress(hello)), pair + " advertises own capabilities");
                    if (oldHost) host.Handle380Hello(hello, endpoint); else host.HandleParticipantHello(hello, endpoint);
                    if (!oldHost) host.LocalContentFingerprint(); // Cold host may have refused the version before discovering its tables.
                    int hostVersion = oldHost ? Raw380Protocol.CompatibilityRevision : WireProtocol.CompatibilityRevision;
                    int clientVersion = oldClient ? Raw380Protocol.CompatibilityRevision : WireProtocol.CompatibilityRevision;
                    if (hostVersion != clientVersion)
                    {
                        Check(host.sent.Count == 1 && host.sent[0][4] == MsgReject && host.sent[0][6] == RejectReasonProtocol
                            && host.peers.Count == 0 && host.participants.Count == 0, pair + " refuses foreign hello before seat allocation");
                        // Also exercise a validly shaped assignment from the foreign host, independent of the Hello gate.
                        Peer target = new Peer { participantId = client.participantId, assignedSlot = 1 };
                        byte[] foreignReply = oldHost ? host.Build380Assignment(target) : host.BuildSlotAssignment(target);
                        if (oldClient) client.Receive380Assignment(foreignReply, client.manualPeer);
                        else client.ReceiveAssignment(foreignReply, client.manualPeer);
                        Check(client.mySlot == 0 && client.peers.Count == 0, pair + " refuses foreign host assignment");
                        continue;
                    }
                    bool selected = !oldHost && !oldClient;
                    Peer seat = host.peers[endpoint]; byte[] assignment = host.sent[0];
                    Check(seat.participantId == client.participantId && seat.checkpointDeflate == selected && seat.playerShotShell == selected && seat.stablePoof == selected,
                        pair + " host selection");
                    Check(assignment.Length == (oldHost ? 52 : 68) && assignment[45] == (selected ? 1 : 0) && assignment[46] == (selected ? 1 : 0) && assignment[47] == (selected ? 1 : 0),
                        pair + " assignment echoes selection");
                    // A capable client must clear an earlier selection on an old host's ordinary 380 reply.
                    if (!oldClient) client.peers[client.manualPeer] = new Peer { checkpointDeflate = !selected, playerShotShell = !selected, stablePoof = !selected };
                    if (oldClient) client.Receive380Assignment(assignment, client.manualPeer);
                    else client.ReceiveAssignment(assignment, client.manualPeer);
                    Peer applied;
                    Check(client.mySlot == seat.assignedSlot && client.mySlot != 0 && client.peers.TryGetValue(client.manualPeer, out applied) && applied.checkpointDeflate == selected && applied.playerShotShell == selected && applied.stablePoof == selected,
                        pair + " client accepts and records selection");
                }

            EtgMultiplayerPlugin h = new EtgMultiplayerPlugin(), c = new EtgMultiplayerPlugin { IsClient = true };
            c.TickParticipantHello(1f); byte[] current = c.sent[0]; current[7] |= 0x80;
            h.HandleParticipantHello(current, endpoint); Peer retained = h.peers[endpoint]; byte[] accepted = h.sent[0];
            Check(retained.checkpointDeflate && accepted[45] == 1, "host selects only known capability bits");
            EtgMultiplayerPlugin rawOnly = new EtgMultiplayerPlugin { IsClient = true };
            rawOnly.TickParticipantHello(1f); rawOnly.sent[0][7] = 0; // Same generation, no optional capability offered.
            PeerHandle rawEndpoint = new PeerHandle { id = 23 };
            h.HandleParticipantHello(rawOnly.sent[0], rawEndpoint);
            Check(h.peers[rawEndpoint].assignedSlot != retained.assignedSlot && !h.peers[rawEndpoint].checkpointDeflate
                && h.sent[h.sent.Count - 1][45] == 0 && retained.checkpointDeflate && h.BuildSlotAssignment(retained)[45] == 1,
                "one host keeps capable and raw-only seats independent");
            object sender = retained.hostResumeSender = new object();
            h.HandleParticipantHello(current, endpoint);
            Check(retained.hostResumeSender == sender, "repeated capable hello preserves transfer cursor");
            byte[] raw = (byte[])current.Clone(); raw[7] = 0x80;
            byte[] stale = (byte[])raw.Clone(); Guid.NewGuid().ToByteArray().CopyTo(stale, 24);
            int replies = h.sent.Count;
            h.HandleParticipantHello(stale, endpoint); h.HandleParticipantHello(raw, other);
            Check(h.sent.Count == replies && !h.peers.ContainsKey(other) && retained.checkpointDeflate && retained.hostResumeSender == sender,
                "stale process and unaccepted endpoint cannot change live selection or sender");
            h.activeTransportKind = TransportKind.Steam; h.steamAllowed = false;
            h.HandleParticipantHello(raw, endpoint);
            Check(h.sent[h.sent.Count - 1][4] == MsgReject && retained.checkpointDeflate && retained.hostResumeSender == sender,
                "Steam admission refusal preserves selection and sender");
            h.activeTransportKind = TransportKind.Udp;
            retained.lastRx = PeerTimeout; retained.hostResumeRequired = true;
            h.HandleParticipantHello(raw, other); byte[] downgraded = h.sent[h.sent.Count - 1];
            Check(h.peers[other] == retained && !h.peers.ContainsKey(endpoint) && !retained.checkpointDeflate
                && retained.hostResumeSender == null && downgraded[45] == 0 && downgraded[6] == 2,
                "retained seat drops old transfer and echoes raw for unknown-only offer");
            retained.hostResumeSender = new object(); h.HandleParticipantHello(current, other);
            Check(retained.checkpointDeflate && retained.hostResumeSender == null && h.sent[h.sent.Count - 1][45] == 1,
                "return to deflate discards raw sender");

            c.ReceiveAssignment(accepted, c.manualPeer); Peer connection = c.peers[c.manualPeer];
            c.ReceiveAssignment(downgraded, other);
            Check(!c.peers.ContainsKey(other) && connection.checkpointDeflate, "other source cannot change selected connection");
            byte[] foreign = (byte[])downgraded.Clone(); Guid.NewGuid().ToByteArray().CopyTo(foreign, 8);
            c.ReceiveAssignment(foreign, c.manualPeer);
            Check(connection.checkpointDeflate, "foreign assignment identity preserves selection");
            byte[] invalid = (byte[])downgraded.Clone(); invalid[5] = 0; c.ReceiveAssignment(invalid, c.manualPeer);
            Check(connection.checkpointDeflate, "invalid assignment slot preserves selection");
            invalid = (byte[])downgraded.Clone(); invalid[48] ^= 1; c.ReceiveAssignment(invalid, c.manualPeer);
            Check(connection.checkpointDeflate, "foreign assignment compatibility preserves selection");
        }
        // Neither gun set is a permutation of the other: B's first gun occupies A's passive slot.
        private static readonly int[][] slots = { new[]{824,900,930}, new[]{930,885,900} };
        private static readonly string[] keys = {"fixture:alpha", "fixture:beta", "fixture:charm"};
        private static EtgMultiplayerPlugin Install(int layout, string difference = null)
        {
            var p = new EtgMultiplayerPlugin();
            if(layout < 0) return p;
            int[] ids = slots[layout];
            while(p.pickupDb.Objects.Count<=930) p.pickupDb.Objects.Add(null);
            for(int i=0;i<3;i++) {
                int id = ids[i]; PickupObject obj = i < 2 ? (PickupObject)new Gun() :
                    difference == "active" ? (PickupObject)new PlayerItem() : difference == "health" ? (PickupObject)new HealthPickup() :
                    difference == "ammo" ? (PickupObject)new AmmoPickup() : new PassiveItem();
                obj.PickupObjectId=id; p.pickupDb.Objects[id]=obj;
                if(!p.registrations.Register(i==2 && difference=="key" ? "fixture:other" : keys[i],id)) throw new Exception("fixture registration");
            }
            p.shadowDeclarations.Add(ids[difference=="shadow" ? 1 : 0]);
            if(difference=="enemy") p.enemyDb.Entries[0].myGuid="enemy-b";
            return p;
        }
        private static byte[] Offer(EtgMultiplayerPlugin client, EtgMultiplayerPlugin host)
        {
            client.IsClient=true; client.manualPeer=host.address; client.TickParticipantHello(1f);
            return client.sent[0];
        }
        private static bool HasTrailer(byte[] packet, int offset, CompatPickupWireMap map) {
            return packet.Length==offset+16 && BitConverter.ToUInt64(packet,offset)==map.CatalogStamp && BitConverter.ToUInt64(packet,offset+8)==map.LayoutStamp;
        }
        private static void SeatPair(int a, int b, string label)
        {
            var c=Install(a); var h=Install(b); byte[] offer=Offer(c,h);
            bool delivered=HelloIngress(offer) && c.destinations[0].Equals(h.address);
            if(delivered) h.HandleParticipantHello(offer,c.sources[0]);
            Peer seat=null; bool seated=h.peers.TryGetValue(c.address,out seat) && h.participants.ContainsKey(c.participantId);
            Check(delivered && offer[4]==MsgHello && BitConverter.ToInt32(offer,60)==386 && HasTrailer(offer,64,c.pickupWireMap),label+" Hello is C386 with both directory fields");
            Check(seated && h.participants[c.participantId]==seat && seat.assignedSlot==1 && seat.contentVerified && seat.handle.Equals(c.address)
                && seat.processIdentity==c.connectionProcessId && seat.admissionAttempt==c.admissionAttemptId,label+" host seats actual source and identities");
            byte[] receipt=h.sent.Count==1 ? h.sent[0] : new byte[0];
            bool assigned=seated && TeamEntryWire.Valid(receipt,ProtocolRevision) && h.destinations[0].Equals(c.address);
            if(assigned) c.ReceiveAssignment(receipt,h.sources[0]);
            Check(assigned && BitConverter.ToInt32(receipt,48)==386 && HasTrailer(receipt,52,h.pickupWireMap),label+" host returns both fields to Hello source");
            Guid who, incarnation; Peer bound;
            Check(assigned && c.mySlot==seat.assignedSlot && c.peers.TryGetValue(h.address,out bound) && bound.handle.Equals(h.address) && c.wireSessionId==h.wireSessionId
                && h.originBindings.TryResolve(c.localOriginBinding,out who,out incarnation) && who==c.participantId && incarnation==seat.incarnationId,label+" client consumes host session and real origin binding");
            if(a<0) { Check(!c.pickupWireMap.HasExternal && !h.pickupWireMap.HasExternal,label+" stock has no external declarations"); return; }
            bool refs=assigned; string key;
            for(int i=0;i<3;i++) {
                int send=slots[a][i], receive=slots[b][i]; int wire=c.pickupWireMap.ToWirePickupId(send,i<2);
                refs &= wire>=824 && h.pickupWireMap.FromWirePickupId(wire,i<2)==receive && c.installedPickups.TryGetKey(send,out key) && key==keys[i]
                    && h.installedPickups.TryGetKey(receive,out key) && key==keys[i];
            }
            refs &= h.pickupWireMap.ShadowGun(slots[b][0])==h.pickupDb.Objects[slots[b][0]] && h.pickupWireMap.ShadowGun(slots[b][1])==null;
            Check(refs,label+" named guns and passive resolve to original sources, not equal-number objects");
            Check(BitConverter.ToUInt32(offer,40)==h.LocalContentFingerprint() && c.pickupWireMap.CatalogStamp==h.pickupWireMap.CatalogStamp && c.pickupWireMap.LayoutStamp==h.pickupWireMap.LayoutStamp,label+" same stable manifest and directory across layouts");
        }
        private static void RejectPair(EtgMultiplayerPlugin c, EtgMultiplayerPlugin h, string label) {
            byte[] hello=Offer(c,h); if(HelloIngress(hello)) h.HandleParticipantHello(hello,c.sources[0]);
            Check(h.contentManifestRejections==1 && h.peers.Count==0 && h.participants.Count==0 && h.sent.Count==1 && h.sent[0][4]==MsgReject
                && h.sent[0][6]==RejectReasonContentManifest && h.destinations[0].Equals(c.address),label+" refused before seating");
        }
        private static void CatalogHandshake()
        {
            SeatPair(0,1,"A to B"); SeatPair(1,0,"B to A"); SeatPair(-1,-1,"complete stock");
            // Equal local slots isolate the reason: a broken kind/policy gate cannot pass on raw-ID skew alone.
            foreach(string mismatch in new[]{"key","active","shadow","enemy"}) RejectPair(Install(0),Install(0,mismatch),mismatch);
            RejectPair(Install(0,"health"),Install(0,"ammo"),"same-key health vs ammo");
            var sa=Install(-1); var sb=Install(-1); sa.pickupDb.Objects[73]=new PlayerItem{PickupObjectId=73}; sb.pickupDb.Objects[73]=new PassiveItem{PickupObjectId=73};
            RejectPair(sa,sb,"stock active vs passive"); RejectPair(Install(-1),Install(0),"stock client mod host"); RejectPair(Install(0),Install(-1),"mod client stock host");
            var c=Install(0); var h=Install(0); byte[] offer=Offer(c,h); h.HandleParticipantHello(offer,c.sources[0]); byte[] receipt=h.sent[0];
            foreach(int index in new[]{64,72}) {
                var wrong=Install(0); byte[] bad=(byte[])offer.Clone(); bad[index]^=1; wrong.HandleParticipantHello(bad,c.sources[0]);
                Check(wrong.peers.Count==0 && wrong.contentManifestRejections==1,"wrong offer before seat "+index);
            }
            foreach(int index in new[]{52,60}) {
                byte[] bad=(byte[])receipt.Clone(); bad[index]^=1; c.ReceiveAssignment(bad,h.sources[0]);
                Check(c.mySlot==0 && c.peers.Count==0 && c.localOriginBinding==0,"wrong receipt before binding "+index);
            }
            var fresh=Install(0); fresh.IsClient=true; fresh.manualPeer=h.address; fresh.participantId=c.participantId;
            foreach(int size in new[]{52,67}) fresh.ReceiveAssignment(Copy(receipt,0,size),h.sources[0]);
            Check(fresh.mySlot==0 && fresh.peers.Count==0 && fresh.localOriginBinding==0,"stripped and partial receipts cannot downgrade");
            Check(!HelloIngress(Copy(offer,0,79)) && !TeamEntryWire.Valid(Copy(receipt,0,67),ProtocolRevision),"partial trailers refused");
            fresh.ReceiveAssignment(receipt,c.address);
            Check(fresh.srcMismatch==1 && fresh.mySlot==0 && fresh.peers.Count==0 && fresh.localOriginBinding==0,"misdelivered assignment cannot establish connection");
            byte[] foreign=(byte[])receipt.Clone(); Guid.NewGuid().ToByteArray().CopyTo(foreign,8); fresh.ReceiveAssignment(foreign,h.sources[0]);
            Check(fresh.mySlot==0 && fresh.localOriginBinding==0 && fresh.wireSessionId!=h.wireSessionId,"foreign assignment cannot bind identity");
            var ep=c.address; var waiting=Install(0); waiting.LocalContentFingerprint();
            waiting.peers[ep]=new Peer(); waiting.RepeatAssignments();
            Check(waiting.sent.Count==0 && waiting.peers[ep].assignedSlot==0,"maintenance does not allocate seats");
            waiting.peers[ep].assignedSlot=1; waiting.RepeatAssignments(); Check(waiting.sent.Count==0,"maintenance does not confirm unverified seat");
            waiting.peers[ep].contentVerified=true; waiting.RepeatAssignments(); Check(waiting.sent.Count==1 && waiting.sent[0][4]==MsgSlotAssign,"maintenance repeats verified assignment");
        }
        private static void RequiredAssignmentFields()
        {
            var c=Install(0); var h=Install(0); byte[] hello=Offer(c,h);
            h.HandleParticipantHello(hello,c.sources[0]); c.ReceiveAssignment(h.sent[0],h.sources[0]);
            Peer hostSeat=h.peers[c.address], connection=c.peers[h.address];
            Check(c.mySlot==hostSeat.assignedSlot && c.mySlot!=0 && c.wireSessionId==h.wireSessionId && c.localOriginBinding==hostSeat.originBinding
                && c.localOriginBinding!=0 && !c.clientTeamEntryGranted,"complete assignment binds the seat before entry grant");
            h.teamEntryCommitted=true; h.RepeatAssignments(); byte[] grant=h.sent[1]; PeerHandle source=h.sources[1];
            foreach(int offset in new[]{8,24,40}) {
                string field=offset==8 ? "participant" : offset==24 ? "wire session" : "origin binding";
                byte[] incomplete=(byte[])grant.Clone(); Array.Clear(incomplete,offset,offset==40 ? 4 : 16);
                bool rejected=!TeamEntryWire.Valid(incomplete,ProtocolRevision);
                Check(rejected,"assignment validator requires "+field);
                // A baseline accepting this shape is evidence only about validation. Never deliver it to that state machine.
                if(!rejected) { Console.WriteLine("NOTRUN|bound state check for "+field+"; validator accepted incomplete receipt"); continue; }
                c.ReceiveAssignment(incomplete,source);
                Check(c.mySlot==hostSeat.assignedSlot && c.wireSessionId==h.wireSessionId && c.localOriginBinding==hostSeat.originBinding
                    && c.peers[h.address]==connection && !c.clientTeamEntryGranted,"rejected receipt preserves bound seat and entry state: "+field);
            }
            c.ReceiveAssignment(grant,source);
            Check(source.Equals(c.manualPeer) && h.destinations[1].Equals(c.address) && HasTrailer(grant,52,c.pickupWireMap)
                && c.clientTeamEntryGranted && c.mySlot==hostSeat.assignedSlot && c.localOriginBinding==hostSeat.originBinding && c.wireSessionId==h.wireSessionId,
                "complete grant from the same endpoint and directory updates the valid seat");
        }
        private static void HistoricalExtended383()
        {
            var oldC=Install(0); var oldH=Install(0); oldC.IsClient=true; oldC.manualPeer=oldH.address; oldC.TickPr09(1f);
            byte[] hello=oldC.sent[0];
            if(Pr09Ingress(hello)) oldH.HandlePr09(hello,oldC.sources[0]);
            byte[] reply=oldH.sent[0]; oldC.ReceivePr09(reply,oldH.sources[0]);
            Check(hello.Length==80 && reply.Length==68 && BitConverter.ToInt32(hello,60)==383 && BitConverter.ToInt32(reply,48)==383 && oldC.mySlot==1,"PR09 extended 383 admits its own real packets");
            var h=Install(0); if(HelloIngress(hello)) h.HandleParticipantHello(hello,oldC.sources[0]);
            Check(h.peers.Count==0 && h.participants.Count==0 && h.protocolMismatchRejects==1 && h.sent[0][6]==RejectReasonProtocol,"PR09 extended 383 refused by candidate host before seating");
            var c=Install(0); c.participantId=oldC.participantId; var legacyHost=Install(0); byte[] current=Offer(c,legacyHost);
            if(Pr09Ingress(current)) legacyHost.HandlePr09(current,c.sources[0]);
            Check(legacyHost.peers.Count==0 && legacyHost.participants.Count==0 && legacyHost.protocolMismatchRejects==1 && legacyHost.sent[0][6]==RejectReasonProtocol,"PR09 extended host refuses candidate on equally sized Hello");
            c.manualPeer=oldH.address; c.ReceiveAssignment(reply,oldH.sources[0]);
            Check(c.mySlot==0 && c.peers.Count==0 && c.localOriginBinding==0,"candidate client refuses real PR09 extended assignment");
            var target=Install(0); target.IsClient=true; target.manualPeer=h.address; h.LocalContentFingerprint();
            byte[] assignment=h.BuildSlotAssignment(new Peer{assignedSlot=1,participantId=target.participantId}); target.ReceivePr09(assignment,h.address);
            Check(target.peers.Count==0 && target.mySlot==0 && target.localOriginBinding==0,"PR09 client refuses real candidate extended assignment");
        }
        // Exercise stock-only peers with each historical writer, host, receipt reader and envelope.
        private static void HistoricalStock(bool fork)
        {
            var oldC=Install(-1); var oldH=Install(-1); oldC.IsClient=true; oldC.manualPeer=oldH.address;
            if(fork) oldC.TickFork384(1f); else oldC.TickPre383(1f);
            byte[] legacy=oldC.sent[0]; string label=fork ? "fcfd6d6c short 384" : "pre-catalog 383";
            if(fork && Fork384Ingress(legacy)) oldH.HandleFork384(legacy,oldC.sources[0]);
            if(!fork && Pre383Ingress(legacy)) oldH.HandlePre383(legacy,oldC.sources[0]);
            byte[] oldReceipt=oldH.sent[0];
            if(fork) oldC.ReceiveFork384(oldReceipt,oldH.sources[0]); else oldC.ReceivePre383(oldReceipt,oldH.sources[0]);
            Check(legacy.Length==64 && oldReceipt.Length==52 && BitConverter.ToInt32(legacy,60)==(fork?384:383) && oldC.mySlot==1 && oldC.wireSessionId==oldH.wireSessionId,label+" historical stock peers seat each other");
            var h=Install(-1); if(HelloIngress(legacy)) h.HandleParticipantHello(legacy,oldC.sources[0]);
            Check(h.peers.Count==0 && h.participants.Count==0 && h.sent.Count==1 && h.sent[0][4]==MsgReject && h.sent[0][6]==RejectReasonProtocol,label+" candidate host refuses historical stock offer");
            var c=Install(-1); c.participantId=oldC.participantId; byte[] current=Offer(c,oldH);
            int replies=oldH.sent.Count; if(fork && Fork384Ingress(current)) oldH.HandleFork384(current,c.sources[0]);
            if(!fork && Pre383Ingress(current)) oldH.HandlePre383(current,c.sources[0]);
            Check(oldH.sent.Count==replies && !oldH.peers.ContainsKey(c.address) && !(fork?Fork384Ingress(current):Pre383Ingress(current)),label+" historical host drops candidate stock offer at ingress");
            c.ReceiveAssignment(oldReceipt,oldH.sources[0]);
            Check(c.mySlot==0 && c.peers.Count==0 && c.localOriginBinding==0,label+" candidate client refuses historical stock assignment");
            var target=Install(-1); target.IsClient=true; target.manualPeer=h.address; h.LocalContentFingerprint();
            byte[] newReceipt=h.BuildSlotAssignment(new Peer{assignedSlot=1,participantId=target.participantId});
            if(fork) target.ReceiveFork384(newReceipt,h.address); else target.ReceivePre383(newReceipt,h.address);
            Check(target.mySlot==0 && target.peers.Count==0 && target.localOriginBinding==0,label+" historical client refuses candidate stock assignment");
        }
        public static int Main(string[] args)
        {
            stockSlots=args[0];
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { IsClient=true };
            sender.TickParticipantHello(1f);
            byte[] encoded = sender.sent[0];
            Check(encoded.Length == 80 && encoded[6] == ProtocolRevision, "hello size and existing byte");
            Check(BitConverter.ToInt32(encoded, 60) == WireProtocol.CompatibilityRevision, "hello compatibility suffix");
            Check(new Guid(Copy(encoded, 8, 16)) == sender.participantId && new Guid(Copy(encoded, 24, 16)) == sender.connectionProcessId
                && new Guid(Copy(encoded, 44, 16)) == sender.admissionAttemptId, "hello identity fields preserved");
            Check(HelloIngress(encoded), "new hello reaches current gate");
            Check(!LegacyHelloIngress(encoded), "new hello cannot reach old host gate");
            EtgMultiplayerPlugin same = Host(encoded);
            Check(same.contentManifestMatches == 1 && same.sent.Count == 1 && same.sent[0][4] == MsgSlotAssign, "same compatibility and content admit identity");
            foreach (int size in new[] { 40, 44, 60 })
            {
                byte[] old = Hello(0x12345678u, 255, size, ProtocolRevision);
                Check(HelloIngress(old), "legacy shape reaches refusal " + size);
                if (size == 60) Check(LegacyHelloIngress(old), "legacy hello input is valid for old host");
                EtgMultiplayerPlugin refused = Host(old);
                Check(refused.protocolMismatchRejects == 1 && refused.contentManifestMatches == 0
                    && refused.sent.Count == 1 && refused.sent[0][6] == RejectReasonProtocol, "legacy host refusal " + size);
            }
            foreach (int foreign in new[] { 0, WireProtocol.CompatibilityRevision - 2, WireProtocol.CompatibilityRevision - 1, WireProtocol.CompatibilityRevision + 1 })
            {
                byte[] incompatible=(byte[])encoded.Clone(); BitConverter.GetBytes(foreign).CopyTo(incompatible,60);
                EtgMultiplayerPlugin refused = Host(incompatible);
                Check(refused.protocolMismatchRejects == 1 && refused.contentManifestMatches == 0, "foreign compatibility refused " + foreign);
            }
            byte[] priorWire=(byte[])encoded.Clone(); priorWire[6]--; EtgMultiplayerPlugin prior=Host(priorWire);
            Check(prior.protocolMismatchRejects == 1 && prior.contentManifestMatches == 0, "old wire still refused");
            byte[] otherContent=(byte[])encoded.Clone(); otherContent[40]^=1; EtgMultiplayerPlugin content=Host(otherContent);
            Check(content.contentManifestRejections == 1 && content.contentManifestMatches == 0
                && content.sent[0][6] == RejectReasonContentManifest, "content refusal preserved");
            EtgMultiplayerPlugin deferred = new EtgMultiplayerPlugin(); deferred.enemyDb.Entries.Clear();
            deferred.HandleParticipantHello(encoded, new PeerHandle());
            Check(deferred.contentManifestDeferred == 1 && deferred.contentManifestMatches == 0 && deferred.sent.Count == 0, "content not ready defers");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(); client.IsClient = true;
            client.HandleParticipantHello(encoded, new PeerHandle());
            Check(client.contentManifestMatches == 0 && client.sent.Count == 0, "client role does not admit");
            Peer peer = new Peer { assignedSlot = 2, participantId = Guid.NewGuid() };
            byte[] assigned = sender.BuildSlotAssignment(peer);
            Check(assigned.Length == 68 && assigned[7] == ProtocolRevision && BitConverter.ToInt32(assigned, 48) == WireProtocol.CompatibilityRevision, "assignment suffix built by product");
            Check(TeamEntryWire.Valid(assigned, ProtocolRevision), "new assignment accepts same compatibility");
            Check(!LegacyAssignmentValid(assigned, ProtocolRevision), "old client rejects new assignment length");
            Check(new Guid(Copy(assigned, 8, 16)) == peer.participantId && new Guid(Copy(assigned, 24, 16)) == sender.wireSessionId
                && peer.originBinding != 0 && BitConverter.ToUInt32(assigned, 40) == peer.originBinding && assigned[44] == 0, "assignment ownership and wait preserved");
            sender.teamEntryCommitted = true; assigned = sender.BuildSlotAssignment(peer);
            Check(assigned[44] == 1 && TeamEntryWire.Valid(assigned, ProtocolRevision), "entry grant preserved");
            foreach (int foreign in new[] { 0, WireProtocol.CompatibilityRevision - 2, WireProtocol.CompatibilityRevision - 1, WireProtocol.CompatibilityRevision + 1 })
            {
                Array.Copy(BitConverter.GetBytes(foreign), 0, assigned, 48, 4);
                Check(!TeamEntryWire.Valid(assigned, ProtocolRevision), "assignment foreign compatibility " + foreign);
            }
            byte[] legacyAssignment = Copy(assigned, 0, 48);
            Check(LegacyAssignmentValid(legacyAssignment, ProtocolRevision), "legacy assignment input is valid for old client");
            Check(!TeamEntryWire.Valid(legacyAssignment, ProtocolRevision), "new client rejects legacy assignment");
            CatalogHandshake(); RequiredAssignmentFields();
            HistoricalExtended383(); HistoricalStock(false); HistoricalStock(true);
            CheckpointHandshake();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
        private static byte[] Copy(byte[] data, int offset, int count) { byte[] copy = new byte[count]; Array.Copy(data, offset, copy, 0, count); return copy; }
    }
}
