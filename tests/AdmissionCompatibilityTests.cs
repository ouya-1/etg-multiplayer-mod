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
    public struct PeerHandle { public int id; }
    public static class Foyer { public static bool DoMainMenu = true; }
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
        private PeerHandle manualPeer;
        private bool contentGateReadyLogged;
        private long protocolMismatchRejects, contentManifestDeferred, contentManifestRejections, contentManifestMatches;
        private uint localContent = 0x12345678u;
        private readonly List<byte[]> sent = new List<byte[]>();
        private sealed class Peer { public int assignedSlot; public bool hostResumeRequired, recoveryRequired; public Guid participantId = Guid.NewGuid(); }
        private uint LocalContentFingerprint() { return localContent; }
        private void LogBoth(string text) { }
        private void NoteContentDeferral(string side) { }
        private void SendTo(byte[] data, PeerHandle endpoint) { sent.Add(data); }
        private void EnsureWireSession() { }
        private uint BindPeerOrigin(Peer peer) { return 17u; }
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
        public static int Main()
        {
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            sender.BuildProjectedHello();
            byte[] encoded = sender.sent[0];
            Check(encoded.Length == 64 && encoded[6] == ProtocolRevision, "hello size and existing byte");
            Check(BitConverter.ToInt32(encoded, 60) == WireProtocol.CompatibilityRevision, "hello compatibility suffix");
            Check(new Guid(Copy(encoded, 8, 16)) == sender.participantId && new Guid(Copy(encoded, 24, 16)) == sender.connectionProcessId
                && new Guid(Copy(encoded, 44, 16)) == sender.admissionAttemptId, "hello identity fields preserved");
            Check(HelloIngress(encoded), "new hello reaches current gate");
            Check(!LegacyHelloIngress(encoded), "new hello cannot reach old host gate");
            EtgMultiplayerPlugin same = Host(encoded);
            Check(same.contentManifestMatches == 1 && same.sent.Count == 0, "same compatibility and content reach identity boundary");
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
                EtgMultiplayerPlugin refused = Host(Hello(0x12345678u, foreign, 64, ProtocolRevision));
                Check(refused.protocolMismatchRejects == 1 && refused.contentManifestMatches == 0, "foreign compatibility refused " + foreign);
            }
            EtgMultiplayerPlugin prior = Host(Hello(0x12345678u, WireProtocol.CompatibilityRevision, 64, (byte)(ProtocolRevision - 1)));
            Check(prior.protocolMismatchRejects == 1 && prior.contentManifestMatches == 0, "old wire still refused");
            EtgMultiplayerPlugin content = Host(Hello(7u, WireProtocol.CompatibilityRevision, 64, ProtocolRevision));
            Check(content.contentManifestRejections == 1 && content.contentManifestMatches == 0
                && content.sent[0][6] == RejectReasonContentManifest, "content refusal preserved");
            EtgMultiplayerPlugin deferred = new EtgMultiplayerPlugin(); deferred.localContent = 0;
            deferred.HandleParticipantHello(encoded, new PeerHandle());
            Check(deferred.contentManifestDeferred == 1 && deferred.contentManifestMatches == 0 && deferred.sent.Count == 0, "content not ready defers");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(); client.IsClient = true;
            client.HandleParticipantHello(encoded, new PeerHandle());
            Check(client.contentManifestMatches == 0 && client.sent.Count == 0, "client role does not admit");
            Peer peer = new Peer { assignedSlot = 2 };
            byte[] assigned = sender.BuildSlotAssignment(peer);
            Check(assigned.Length == 52 && assigned[7] == ProtocolRevision && BitConverter.ToInt32(assigned, 48) == WireProtocol.CompatibilityRevision, "assignment suffix built by product");
            Check(TeamEntryWire.Valid(assigned, ProtocolRevision), "new assignment accepts same compatibility");
            Check(!LegacyAssignmentValid(assigned, ProtocolRevision), "old client rejects new assignment length");
            Check(new Guid(Copy(assigned, 8, 16)) == peer.participantId && new Guid(Copy(assigned, 24, 16)) == sender.wireSessionId
                && BitConverter.ToUInt32(assigned, 40) == 17u && assigned[44] == 0, "assignment ownership and wait preserved");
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
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
        private static byte[] Copy(byte[] data, int offset, int count) { byte[] copy = new byte[count]; Array.Copy(data, offset, copy, 0, count); return copy; }
    }
}
