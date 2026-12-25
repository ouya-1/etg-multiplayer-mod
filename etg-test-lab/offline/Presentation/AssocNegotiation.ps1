# Exact negotiation decisions from live sources for the isolated handoff projection.
# Trial readiness is explicitly enabled in this projection only; product gate remains untouched.
$team = Get-Members 'EtgMultiplayerTeamEntryWire.cs' @('AssociationBit','AssociationTransportReady','AssignmentSize','CatalogOffset','Valid','CompatibilityOffset') 'TeamEntryWire'
if ($env:ETGM_ASSOC_CANDIDATE_READY -eq '1') { $team = ($team -join "`n").Replace('AssociationTransportReady = false','AssociationTransportReady = true') }
'private static class TeamEntryWire {' + ($team -join "`n") + '}'
Get-Members 'EtgMultiplayerWorld.cs' @('NegotiatedTrailSource')
# Separate session-port class avoids sharing the real plugin's unrelated Unity/session state.
'private sealed class NegotiationPort {'
Get-Members 'EtgMultiplayerSession.cs' @('StampSessionOffer','TryAdmitSlotAssignment','associatedMeshOfferAttempt','HelloBoundVisualPages','BoundSessionLayoutMask','retiredAssignmentWires','AdmittedMeshAssignment','disabledMeshAssignmentWire','disabledMeshAssignmentBinding')
$hostSource=Get-SourceText 'EtgMultiplayerIdentity.cs'
$hostExpr=[regex]::Match($hostSource,'peer\.associatedMeshes\s*=\s*TeamEntryWire\.AssociationTransportReady\s*&&\s*\(packet\[7\]\s*&\s*TeamEntryWire\.AssociationBit\)\s*!=\s*0;')
$clientSource=Get-SourceText 'EtgMultiplayerSession.cs'
$clientExpr=[regex]::Match($clientSource,'connection\.associatedMeshes\s*=\s*AdmittedMeshAssignment\(data\);\s*if\s*\(connection\.associatedMeshes\)\s*playerMeshIdCursor\.NonWrapping\s*=\s*true;')
if (!$hostExpr.Success -or !$clientExpr.Success) { throw 'Negotiation product entry decisions not found' }
'private void HostCapability(byte[] packet,Peer peer){'+$hostExpr.Value+'}'
'private void ClientCapability(byte[] data,Peer connection){'+$clientExpr.Value+'}'
$builder=Get-Members 'EtgMultiplayerIdentity.cs' @('BuildSlotAssignment','ApplyMeshRosterPolicy') 'ParticipantIdentityFlow'
$builder.Replace('EtgMultiplayerPlugin.ParticipantIdentityPort','HostPort').Replace('EtgMultiplayerPlugin.Peer','HostPeer')
@'
private const byte MsgHello=9,MsgSlotAssign=3;
internal sealed class HostPeer {public Guid marker77Wire;public uint marker77Binding,marker77Generation,connectionGeneration;public PeerHandle marker77Handle;public PeerHandle handle;public bool associatedMeshes,hostResumeRequired,recoveryRequired,checkpointDeflate,playerShotShell,stablePoof;public int assignedSlot=1;public Guid participantId;}
internal sealed class HostPort {public Guid hostMeshLegacyWire; public Dictionary<PeerHandle,HostPeer> peers=new Dictionary<PeerHandle,HostPeer>();public List<byte[]> revoked=new List<byte[]>();public void SendTo(byte[] d,PeerHandle h){revoked.Add(d);} public CompatPickupWireMap pickupWireMap;public Guid wireSessionId=Guid.NewGuid();public bool teamEntryCommitted;public int PacketSize=24;public byte MsgSlotAssign=3;public byte[] BuildPacket(byte opcode,byte slot,Vector3 v,byte mode){var b=new byte[24];BitConverter.GetBytes(WireProtocol.Magic).CopyTo(b,0);b[4]=opcode;b[5]=slot;b[6]=mode;return b;}}
private static void EnsureWireSession(HostPort port){if(port.wireSessionId==Guid.Empty)throw new Exception("wire session");}
private static uint BindPeerOrigin(HostPort port,HostPeer peer){return 1;}
private static class IdentityWireBits {public static void Write(byte[] p,int at,uint n){BitConverter.GetBytes(n).CopyTo(p,at);}public static void Write(byte[] p,int at,int n){BitConverter.GetBytes(n).CopyTo(p,at);}}
private static class Foyer {internal static bool DoMainMenu=false;}
private Guid admissionAttemptId=Guid.NewGuid(),participantId=Guid.NewGuid(),wireSessionId=Guid.Empty;
private uint localOriginBinding=0;
private byte mySlot=0;
private readonly PlayerMeshIdCursorCore playerMeshIdCursor=new PlayerMeshIdCursorCore();
private readonly CompatPickupWireMap pickupWireMap;
internal NegotiationPort(CompatPickupWireMap map){pickupWireMap=map;}
private static Guid ReadParticipantId(byte[] b,int at){var g=new byte[16];Array.Copy(b,at,g,0,16);return new Guid(g);}
private uint LocalContentFingerprint(){return 1;}
private void RetireBigShotgunRequests(){}
private void ClearPendingGoopBaselineRefusal(){}
private static void Must(bool b,string msg){if(!b)throw new Exception(msg);}
internal void ConfirmRosterLimit(){
    var port=new HostPort{pickupWireMap=pickupWireMap};var member=new HostPeer{associatedMeshes=true,participantId=participantId};
    var hello=new byte[80];hello[4]=MsgHello;StampSessionOffer(hello);
    var r=new RosterCapture();r.Seats(port.wireSessionId);var all=r.Published(true);var mixed=r.Published(false);
    Must(all.Length==40&&all[6]==7&&System.Convert.ToBase64String(all)==System.Convert.ToBase64String(mixed),"P11 roster changed with other peer capability");
    var on=BuildSlotAssignment(port,member);StampSessionOffer(on);var observed=new Peer();
    Must(TryAdmitSlotAssignment(on),"P11 first per-peer assignment");ClientCapability(on,observed);
    wireSessionId=port.wireSessionId;localOriginBinding=BitConverter.ToUInt32(on,40);mySlot=on[5];
    // The strongest revocation available without an additional fence: a new base
    // assignment from the same Host. An already-sent honest replay arrives later.
    member.associatedMeshes=false;var off=BuildSlotAssignment(port,member);StampSessionOffer(off);
    Must(on.Length==69&&off.Length==68&&TryAdmitSlotAssignment(off),"P11 baseline assignment");ClientCapability(off,observed);
    Must(!observed.associatedMeshes&&TryAdmitSlotAssignment(on),"P11 equal-binding replay ceased to be admissible");ClientCapability(on,observed);
    Must(!observed.associatedMeshes,"P12 late 69 reopened the same binding");
    BitConverter.GetBytes(localOriginBinding+1).CopyTo(on,40);
    Must(TryAdmitSlotAssignment(on),"P12 newer binding refused");ClientCapability(on,observed);
    Must(observed.associatedMeshes,"P12 genuinely new binding cannot negotiate");
    var modernA=new HostPeer{associatedMeshes=true,handle=new PeerHandle(1),participantId=Guid.NewGuid()};
    var modernB=new HostPeer{associatedMeshes=true,handle=new PeerHandle(2),assignedSlot=2,participantId=Guid.NewGuid()};
    var legacy=new HostPeer{associatedMeshes=false,handle=new PeerHandle(3),assignedSlot=3,participantId=Guid.NewGuid()};
    port.peers[modernA.handle]=modernA;ApplyMeshRosterPolicy(port,modernA);
    Must(BuildSlotAssignment(port,modernA).Length==69,"pure two-player host policy");
    port.peers[modernB.handle]=modernB;ApplyMeshRosterPolicy(port,modernB);
    Must(modernA.associatedMeshes&&BuildSlotAssignment(port,modernB).Length==69,"pure three-player host policy");
    port.peers[legacy.handle]=legacy;ApplyMeshRosterPolicy(port,legacy);
    Must(!modernA.associatedMeshes&&!modernB.associatedMeshes&&!legacy.associatedMeshes&&port.revoked.Count==2&&port.revoked[0].Length==68&&port.revoked[1].Length==68,"P12 legacy join must revoke both modern senders");
    port.peers.Remove(legacy.handle);modernA.associatedMeshes=true;ApplyMeshRosterPolicy(port,modernA);
    Must(!modernA.associatedMeshes&&port.hostMeshLegacyWire==port.wireSessionId,"P12 late modern hello reopened locally");
    var mixedPort=new HostPort{pickupWireMap=pickupWireMap};mixedPort.peers[legacy.handle]=legacy;ApplyMeshRosterPolicy(mixedPort,legacy);
    modernA.associatedMeshes=true;mixedPort.peers[modernA.handle]=modernA;ApplyMeshRosterPolicy(mixedPort,modernA);
    Must(!modernA.associatedMeshes&&BuildSlotAssignment(mixedPort,modernA).Length==68,"initial legacy member admitted 0x20");
    Console.WriteLine("P12 same wire/binding 69->68->late69 remains OFF; new binding can negotiate. Pure 2/3 69B; late old seat disables both; old-first and post-leave stay OFF. Revocation is not an in-flight 77 fence.");
}
private sealed class RosterCapture {
    private bool hosting=true, IsClient=false,sessionStarted=true;private const byte MsgRoster=7;
    private const int PacketSize=24,hostFloorCounter=1;
    private bool pendingStartSeen,hostFloorLoading;private object clientLoadingFloor;private float followLoadTimer=-1f;
    private sealed class GameManager{public static bool HasInstance;public static GameManager Instance;public bool IsLoadingLevel;}
    private static class Dungeonator{public static class Dungeon{public static bool IsGenerating;}}
    private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    private sealed class Peer{public int assignedSlot,loadedFloor=1;public float lastRx=0;public bool associatedMeshes;}
    private sealed class Reconnect{public byte Slot=0;}private readonly Reconnect reconnectWait=new Reconnect();
    private Guid wireSessionId;private uint rosterRevision=5,sessionEpoch=3;private byte[] captured;
    internal void Seats(Guid g){wireSessionId=g;peers[new PeerHandle(1)]=new Peer{assignedSlot=1,associatedMeshes=true};peers[new PeerHandle(2)]=new Peer{assignedSlot=2};}
    internal byte[] Published(bool modern){peers[new PeerHandle(2)].associatedMeshes=modern;BroadcastRoster();return captured;}
    private bool EnsureIdentityAnnouncementNamespace(){return true;}
    private void BroadcastPacket(byte[] p){captured=p;}
    private byte[] BuildPacket(byte a,byte b,Vector3 v,byte d){return new HostPort().BuildPacket(a,b,v,d);}
    private static class ProjectileWire{public static void WriteUInt16(byte[] p,int i,ushort v){BitConverter.GetBytes(v).CopyTo(p,i);}}
'@
Get-Members 'EtgMultiplayerSession.cs' @('SessionWireBits','BroadcastRoster','PeerTimeout','FloorLoadPeerTimeout','EffectivePeerTimeout')
@'
}
internal void Configure(Peer peer,bool capable,bool client){
    var hello=new byte[80];hello[4]=MsgHello;
    if(capable) StampSessionOffer(hello);
    else { hello[7]=HelloBoundVisualPages;CompatCatalogHello.Write(hello,64,pickupWireMap.CatalogStamp,pickupWireMap.LayoutStamp^BoundSessionLayoutMask); }
    Must(((hello[7]&TeamEntryWire.AssociationBit)!=0)==capable,"HELLO negotiated bit");
    var server=new Peer();HostCapability(hello,server);
    Must(server.associatedMeshes==capable,"host admitted capability");
    var data=BuildSlotAssignment(new HostPort{pickupWireMap=pickupWireMap},new HostPeer{associatedMeshes=server.associatedMeshes,participantId=participantId});
    Must(data.Length==(capable?69:68)&&TeamEntryWire.Valid(data,ProtocolRevision),"actual slot assignment layout");
    // Actual offer/catalog stamping used for the assignment.
    StampSessionOffer(data);
    if(capable){var stale=new NegotiationPort(pickupWireMap);Array.Copy(stale.participantId.ToByteArray(),0,data,8,16);Must(!stale.TryAdmitSlotAssignment(data),"unsolicited associated confirmation");participantId.ToByteArray().CopyTo(data,8);}
    Must(TryAdmitSlotAssignment(data),"admitted slot assignment");
    if(client)ClientCapability(data,peer);else HostCapability(hello,peer);
    Must(peer.associatedMeshes==capable,"negotiated peer capability");
}
}
private void ConfigureAssociation(Peer peer,bool capable){new NegotiationPort(pickupWireMap).Configure(peer,capable,IsClient);}
private bool AcceptAssociatedSource(PeerHandle source){return NegotiatedTrailSource(source);}
private void TestNegotiation(){ConfigureAssociation(new Peer(),true);ConfigureAssociation(new Peer(),false);}
private void TestP11SessionProof(){new NegotiationPort(pickupWireMap).ConfirmRosterLimit();}
'@
