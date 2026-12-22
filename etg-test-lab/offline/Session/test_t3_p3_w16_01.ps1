#requires -Version 7
# Compile the extracted service, real adapters/state and the real packet producer in memory.
# Transport sends, logging, link notifications and the cleanup callbacks are fixture endpoints.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$flow = 'EtgMultiplayer.ParticipantIdentityFlow'

function Member-Source([string]$id) {
    (Get-TestMember -Index $index -Id $id).Source
}
function Method-Source([string]$owner, [string]$name) {
    (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Source
}

$hostParts = @(
    foreach ($name in 'sessionAuthority','IdentityAnnouncementSize','identityAdmission','participantId',
        'originBindings','localIncarnationId','connectionNonce','ProtocolRevision',
        'retiredProjectileOrigins','retiredProjectileOrder','retiredProjectileWire','retiredProjectileEpoch') {
        Member-Source "F:$plugin.$name"
    }
    foreach ($name in 'sessionStarted','hosting','mySlot','sessionEpoch','identityAnnouncementWire',
        'identityAnnouncements','retiredIdentityBindings','identityAnnouncementSequenceCore','identityRosterCore') {
        Member-Source "P:$plugin.$name"
    }
    foreach ($name in 'ResetIdentityAnnouncements','EnsureIdentityAnnouncementNamespace','IsCompleteIdentityPacket',
        'RemoteIdentityAdmitted','RetireRemoteIdentity','HandleIdentityAnnouncement','ReadParticipantId','BuildIdentityPacket') {
        Method-Source $plugin $name
    }
    Member-Source "T:$plugin.IdentityAnnouncementAccess"
)
$port = (Get-TestMember -Index $index -Id "T:$plugin.ParticipantIdentityPort").Node
$portMembers = foreach ($name in 'owner','ParticipantIdentityPort','MaxPeers','MaxLobbyCharacterIdentity','IsClient','mySlot',
    'hosting','participantId','localIncarnationId','wireSessionId','connectionNonce','localOriginBinding','originBindings',
    'IdentityAnnouncementSize','PacketSize','MsgIdentity','sessionStarted','sessionEpoch','identityAnnouncementSequenceCore',
    'lastRosterRevision','rosterRevision','EnsureIdentityAnnouncementNamespace','FindPeerBySlot','BuildPacket') {
    $match = @($port.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($match.Count -ne 1) { throw "Expected one ParticipantIdentityPort member: $name" }
    $match[0].ToString()
}
$hostParts += "internal struct ParticipantIdentityPort { $($portMembers -join [char]10) }"
$producer = @(
    Member-Source "T:$flow.IdentityWireBits"
    Member-Source "F:$flow.ProtocolRevision"
    foreach ($name in 'ReadParticipantId','DeriveGuid','EnsureLocalIncarnation','LocalOriginBinding','BuildIdentityPacket') {
        Method-Source $flow $name
    }
)
$domain = [IO.File]::ReadAllText((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.IdentityAnnouncementAdmission').Path)
$models = @(
    foreach ($name in 'IdentityAnnouncementWire','SessionAuthorityCore','RosterAnnouncementLedgerCore','IdentityRosterCore','OriginBindingTable') {
        Member-Source "T:EtgMultiplayer.$name"
    }
    "internal static class AuthoredAudioDeliverySender { $(Member-Source 'F:EtgMultiplayer.AuthoredAudioDeliverySender.Capacity') }"
    "public static class WireProtocol { $(Member-Source 'F:EtgMultiplayer.WireProtocol.Magic') $(Member-Source 'F:EtgMultiplayer.WireProtocol.Revision') }"
    "public static class EnvelopeCodec { $(Method-Source 'EtgMultiplayer.EnvelopeCodec' 'ReadGuid') }"
    "internal sealed class ParticipantIdentityFlow { $($producer -join [char]10) }"
)
$fixture = @'
namespace UnityEngine { internal struct Vector3 { internal static Vector3 zero { get { return new Vector3(); } } } }
namespace EtgMultiplayer {
    public struct PeerHandle : IEquatable<PeerHandle> {
        internal int id;
        public bool Equals(PeerHandle p) { return p.id == id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }
    public partial class EtgMultiplayerPlugin {
        internal const int MaxPeers = 3;
        private const int PacketSize = 24;
        private const uint Magic = 0x4D475445;
        private const byte MsgIdentity = 6, MaxLobbyCharacterIdentity = 254;
        private const float PeerTimeout = 8f;
        internal sealed class Peer {
            public PeerHandle handle;
            public bool contentVerified, recoveryRequired, transportRecoveryPending, hasIdentity;
            public int assignedSlot;
            public uint originBinding;
            public Guid participantId, incarnationId;
            public byte charIdentity, claimedSlot;
            public float lastRx;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly RosterAnnouncementLedgerCore rosterAnnouncements = new RosterAnnouncementLedgerCore();
        private Guid wireSessionId;
        private bool IsClient;
        private PeerHandle manualPeer;
        private uint localOriginBinding = 80, lastRosterEpoch, lastRosterRevision = 23;
        private uint rosterRevision { get { return rosterAnnouncements.Revision; } }
        private enum LinkState { Connected }
        private sealed class Link {
            internal int rx, connected;
            internal void ResetSinceLastRx() { rx++; }
            internal void SetLinkWithError(LinkState value, string error) { if (value != LinkState.Connected || error != "") throw new Exception("link"); connected++; }
        }
        private readonly Link connectionState = new Link();
        private int sends, clears, retireAnswers, readyResets, lastTarget;
        private byte[] sent;
        private Action onRemove, onLog;
        private void RemoveRemotePlayer(int slot) {
            Peer p; remotePlayers.TryGetValue(slot, out p); RetireRemoteIdentity(slot,p); remotePlayers.Remove(slot);
            if (onRemove != null) onRemove();
        }
        private void ClearActiveItemSlotReceipts(int slot) { clears++; }
        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation) { retireAnswers++; }
        private void ResetLobbyReadiness() { readyResets++; }
        private void LogBoth(string text) { if (onLog != null) onLog(); }
        private void SendTo(byte[] data, PeerHandle target) { sends++; lastTarget = target.id; sent = data; }
        private Peer FindPeerBySlot(int slot) { foreach (Peer p in peers.Values) if (p.assignedSlot == slot) return p; return null; }
        private static byte[] BuildPacket(byte type, byte slot, Vector3 v, byte character) {
            byte[] b = new byte[PacketSize]; BitConverter.GetBytes(Magic).CopyTo(b,0); b[4]=type; b[5]=slot; b[6]=character; return b;
        }
        __HOST_PARTS__
        private Peer Connect(int handle, int slot, Guid id, uint binding) {
            var p = new Peer { handle=new PeerHandle {id=handle}, assignedSlot=slot, participantId=id,
                incarnationId=Guid.NewGuid(), originBinding=binding, contentVerified=true, lastRx=4 };
            peers[p.handle]=p; return p;
        }
        private static byte[] P(Guid wire,uint epoch,byte slot,Guid id,uint binding,uint sequence,uint roster) {
            byte[] b=new byte[56]; BitConverter.GetBytes(Magic).CopyTo(b,0); b[4]=MsgIdentity; b[5]=slot; b[6]=7; b[7]=ProtocolRevision;
            id.ToByteArray().CopyTo(b,8); BitConverter.GetBytes(binding).CopyTo(b,24); wire.ToByteArray().CopyTo(b,28);
            BitConverter.GetBytes(epoch).CopyTo(b,44); BitConverter.GetBytes(sequence).CopyTo(b,48); BitConverter.GetBytes(roster).CopyTo(b,52); return b;
        }
        private static int checks;
        private static void Check(bool v,string reason) { if (!v) throw new Exception(reason); checks++; }
        public static int Verify() {
            Guid wire=Guid.NewGuid(), id=Guid.NewGuid(), other=Guid.NewGuid();
            var h=new EtgMultiplayerPlugin {wireSessionId=wire,participantId=other};
            h.sessionAuthority.OpenHostLobby();
            var source=h.Connect(10,2,id,35); var eligible=h.Connect(11,1,other,36); h.Connect(12,3,other,37).lastRx=8;
            var packet=P(wire,0,1,id,35,1,99);
            Check(IsCompleteIdentityPacket(packet) && !IsCompleteIdentityPacket(null) && !IsCompleteIdentityPacket(new byte[55]),"exact packet");
            foreach (int offset in new int[]{0,4,5,6,7}) {
                byte[] bad=(byte[])packet.Clone(); bad[offset]=(byte)(offset==6?255:0xff^bad[offset]); Check(!IsCompleteIdentityPacket(bad),"header "+offset);
            }
            foreach (int offset in new int[]{8,24,28,48}) {
                byte[] bad=(byte[])packet.Clone(); Array.Clear(bad,offset,(offset==8 || offset==28)?16:4); Check(!IsCompleteIdentityPacket(bad),"zero field "+offset);
            }
            h.HandleIdentityAnnouncement(packet,source.handle);
            Peer hp=h.remotePlayers[2]; var hc=h.identityAnnouncements[2];
            Check(h.RemoteIdentityAdmitted(2,35,hp) && hc.source==source && hc.player==hp && hc.slot==2 && h.identityAnnouncements[1]==null,"connection slot and actual peer references");
            Check(h.sends==1 && h.lastTarget==eligible.handle.id && h.sent[5]==2 && BitConverter.ToUInt32(h.sent,48)==1 && h.retireAnswers==1,"host relay and target filtering");
            Check(h.sent.Length==56 && h.sent[7]==255 && IsCompleteIdentityPacket(h.sent)
                && ReadParticipantId(h.sent,28)==wire && BitConverter.ToUInt32(h.sent,24)==35,"real relay layout and wire");
            Check(source.lastRx==0 && h.connectionState.rx==1 && h.connectionState.connected==1,"accepted connection");
            h.HandleIdentityAnnouncement(packet,source.handle); Check(h.identityAnnouncements[2]==hc && h.sends==1,"duplicate");
            source.transportRecoveryPending=true; Check(!h.RemoteIdentityAdmitted(2,35,hp),"recovering source"); source.transportRecoveryPending=false;
            var replacement=h.Connect(10,2,id,35); Check(!h.RemoteIdentityAdmitted(2,35,hp),"same handle not same source"); h.peers[source.handle]=source;
            packet=P(wire,0,1,id,35,2,99); packet[6]=8; h.onLog=delegate { h.peers[source.handle]=replacement; };
            h.HandleIdentityAnnouncement(packet,source.handle); Check(h.readyResets==1 && h.sends==1,"lobby change and post-log revalidation"); h.peers[source.handle]=source;
            var c=new EtgMultiplayerPlugin {wireSessionId=wire,participantId=other,IsClient=true};
            c.sessionAuthority.AssignSlot(1); c.sessionAuthority.AcceptClientEpoch(9);
            var host=c.Connect(64,0,other,11); c.manualPeer=host.handle;
            Check(c.EnsureIdentityAnnouncementNamespace(),"client namespace");
            c.lastRosterEpoch=9; c.identityRosterCore.SetMask(7); c.rosterAnnouncements.AcceptRoster();
            packet=P(wire,9,2,id,35,uint.MaxValue,23);
            c.HandleIdentityAnnouncement(packet,host.handle); var cc=c.identityAnnouncements[2]; Peer cp=c.remotePlayers[2];
            Check(c.RemoteIdentityAdmitted(2,35,cp) && cp!=hp && cc!=hc && c.sends==0,"same wire and slot isolated by instance");
            c.HandleIdentityAnnouncement(P(wire,9,2,id,35,1,22),host.handle); Check(c.identityAnnouncements[2]==cc,"stale roster");
            c.HandleIdentityAnnouncement(P(wire,8,2,id,35,1,23),host.handle); Check(c.identityAnnouncements[2]==cc,"stale packet epoch");
            c.HandleIdentityAnnouncement(P(other,9,2,id,35,1,23),host.handle); Check(c.identityAnnouncements[2]==cc && c.identityAnnouncementWire==wire,"foreign wire");
            c.HandleIdentityAnnouncement(P(wire,9,1,id,35,1,23),host.handle); Check(c.identityAnnouncements[1]==null,"own seat rejected");
            c.identityRosterCore.SetMask(3); Check(!c.RemoteIdentityAdmitted(2,35,cp),"absent roster seat"); c.identityRosterCore.SetMask(7);
            c.lastRosterEpoch=8; Check(!c.RemoteIdentityAdmitted(2,35,cp),"stale applied roster epoch"); c.lastRosterEpoch=9;
            c.HandleIdentityAnnouncement(P(wire,9,2,id,35,1,23),host.handle);
            Check(c.identityAnnouncements[2]!=cc && c.identityAnnouncements[2].sequence==1 && c.remotePlayers[2]==cp,"wrap and reuse same player");
            c.RetireRemoteIdentity(2,hp); Check(c.RemoteIdentityAdmitted(2,35,cp),"unrelated peer cannot retire");
            c.RetireRemoteIdentity(2,cp); cc=c.identityAnnouncements[2]; Check(!c.RemoteIdentityAdmitted(2,35,cp) && c.retiredIdentityBindings[2]==35,"retired");
            c.HandleIdentityAnnouncement(P(wire,9,2,id,35,2,23),host.handle); Check(c.identityAnnouncements[2]==cc,"retired binding rejected");
            c.HandleIdentityAnnouncement(P(wire,9,2,id,34,20,23),host.handle); Check(c.identityAnnouncements[2]==cc,"lower binding rejected");
            c.onRemove=delegate { c.lastRosterRevision++; };
            c.HandleIdentityAnnouncement(P(wire,9,2,other,36,1,23),host.handle); Check(c.identityAnnouncements[2]==cc && !c.remotePlayers.ContainsKey(2),"roster changed inside removal");
            c.onRemove=null; c.HandleIdentityAnnouncement(P(wire,9,2,other,36,1,24),host.handle);
            Check(c.RemoteIdentityAdmitted(2,36,c.remotePlayers[2]) && c.remotePlayers[2]!=cp && c.clears==1,"new binding and participant");
            var seq=c.identityAnnouncementSequenceCore;
            seq.GetType().GetField("lastIdentityAnnouncementSequence",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(seq,uint.MaxValue-1);
            Check(BitConverter.ToUInt32(c.BuildIdentityPacket(1,7,other),48)==uint.MaxValue && BitConverter.ToUInt32(c.BuildIdentityPacket(1,7,other),48)==1,"outgoing sequence skips zero");
            var rows=c.identityAnnouncements; var retired=c.retiredIdentityBindings; var roster=c.identityRosterCore; var lease=roster.BeginLease();
            Check(c.EnsureIdentityAnnouncementNamespace() && roster.IsCurrent(lease) && retired[2]==35,"same namespace retains state");
            c.wireSessionId=Guid.Empty; Check(!c.EnsureIdentityAnnouncementNamespace() && rows[2]!=null && retired[2]==35,"empty wire does not reset");
            c.wireSessionId=Guid.NewGuid(); Check(c.EnsureIdentityAnnouncementNamespace() && rows==c.identityAnnouncements && rows[2]==null && retired==c.retiredIdentityBindings && retired[2]==0,"changed namespace clears in place");
            Check(c.identityRosterCore==roster && !roster.Contains(2) && !roster.IsCurrent(lease) && !c.rosterAnnouncements.HasReceivedRoster && c.identityAnnouncementSequenceCore==seq && seq.AdvanceForPacket()==1,"same roster/sequence owners reset");
            c.ResetIdentityAnnouncements(); Check(c.identityAnnouncementWire==Guid.Empty && seq.AdvanceForPacket()==1 && h.identityAnnouncementWire==wire && h.RemoteIdentityAdmitted(2,35,hp),"explicit reset is per instance");
            return checks;
        }
    }
}
'@
$units = @('using System.Runtime.InteropServices; using System.Text; using UnityEngine;', $domain,
    "namespace EtgMultiplayer { $($models -join [char]10) }",
    $fixture.Replace('__HOST_PARTS__',($hostParts -join [char]10)))
Add-Type -TypeDefinition ($units -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/checked+','/warn:0'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"PASS T3-P3-W16-01 $n C#5 checks; production admission, adapters, packet builder and state (no transport or game)"
