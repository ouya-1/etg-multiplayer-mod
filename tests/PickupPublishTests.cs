using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PeerHandle = System.Int32;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
}

public class PickupObject { }
public class MetronomeItem : PickupObject
{
    public virtual void MidGameSerialize(List<object> data) { }
    public virtual void MidGameDeserialize(List<object> data) { }
}
public class Gun : PickupObject { }
public static class PickupObjectDatabase
{
    // The published definition and its two merged templates are three distinct stock guns.
    private static readonly Gun main = new Gun(), first = new Gun(), second = new Gun();
    public static PickupObject GetById(int id) { return id == 38 ? main : id == 13 ? first : id == 42 ? second : null; }
}
public class DebrisObject { }
public class RewardPedestal { }

namespace EtgMultiplayer
{
    internal sealed partial class CompatPickupWireMap
    {
        // Only stock guns are published here. External directory behavior has a separate fixture.
        internal ulong CatalogStamp { get { return 0; } }
        internal int ToWirePickupId(int id, bool gunOnly = false) { return id == 38 || id == 13 || id == 42 ? id : -1; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class RainbowLootGroup { }
        private static EtgMultiplayerPlugin Instance;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private sealed class Peer
        {
            public PeerHandle handle;
            public Guid participantId;
            public int assignedSlot;
            public float lastRx;
        }

        private sealed class Delivery
        {
            public PeerHandle target;
            public byte[] packet;
            public int buildsAtSend, encodesAtSend;
        }

        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<Delivery> sent = new List<Delivery>();
        private static int publishBuildCalls, publishEncodeCalls, checks, failures;
        private static readonly Guid HostOwner = new Guid("00000000-0000-0000-0000-000000000001");
        private static readonly Guid RemoteOwner = new Guid("00000000-0000-0000-0000-000000000002");
        private static readonly Guid OtherOwner = new Guid("00000000-0000-0000-0000-000000000003");

        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sent.Add(new Delivery { target = target, packet = packet,
                buildsAtSend = publishBuildCalls, encodesAtSend = publishEncodeCalls });
        }

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }

        private static EtgMultiplayerPlugin Endpoint()
        {
            publishBuildCalls = publishEncodeCalls = 0;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }

        private void AddPeer(int handle, Guid owner, int slot, float silence)
        {
            peers.Add(handle, new Peer { handle = handle, participantId = owner,
                assignedSlot = slot, lastRx = silence });
        }

        private static NetPickup Definition(Guid owner, byte variant)
        {
            PickupState state = new PickupState { pickupId = 38, kind = 1, flags = 27,
                ammo = 87, clip = 6, timeCooldown = 1.25f, damageCooldown = 2.5f,
                roomCooldown = 3, uses = 4 };
            state.mergedGunIds.Add(13);
            state.mergedGunIds.Add(42);
            state.extra.Add(123456);
            state.extra.Add(3.5f);
            state.extra.Add(true);
            state.extra.Add("拾取 definition");
            state.extra.Add(null);
            return new NetPickup { netId = 9123, state = state,
                position = new Vector2(12.5f, -4.25f), owner = owner, pedestalVariant = variant };
        }

        private static void CheckPacket(byte[] packet, NetPickup expected, string label)
        {
            Check(BitConverter.ToUInt32(packet, 0) == 0x4D475445 && packet[4] == 0x51
                && packet[7] == ProtocolRevision && BitConverter.ToInt32(packet, 8) == expected.netId,
                label + " magic type revision and net id");
            Check(BitConverter.ToSingle(packet, 12) == expected.position.x
                && BitConverter.ToSingle(packet, 16) == expected.position.y
                && BitConverter.ToUInt16(packet, 20) == packet.Length - 40
                && packet[22] == 0 && packet[23] == expected.pedestalVariant,
                label + " position length slot and pedestal byte 23");
            using (BinaryReader reader = new BinaryReader(new MemoryStream(packet), Encoding.UTF8))
            {
                reader.BaseStream.Position = 24;
                Check(new Guid(reader.ReadBytes(16)) == expected.owner, label + " owner");
                PickupState state = expected.state;
                int pickupId = reader.ReadUInt16();
                byte kind = reader.ReadByte(), flags = reader.ReadByte();
                int ammo = reader.ReadInt32(), clip = reader.ReadInt32();
                float timeCooldown = reader.ReadSingle(), damageCooldown = reader.ReadSingle();
                int roomCooldown = reader.ReadInt32(), uses = reader.ReadInt32();
                Check(pickupId == state.pickupId && kind == state.kind && flags == state.flags
                    && ammo == state.ammo && clip == state.clip && timeCooldown == state.timeCooldown
                    && damageCooldown == state.damageCooldown && roomCooldown == state.roomCooldown
                    && uses == state.uses, label + " full scalar pickup state");
                int mergedCount = reader.ReadByte(), firstMerged = reader.ReadUInt16(), secondMerged = reader.ReadUInt16();
                Check(mergedCount == 2 && firstMerged == 13 && secondMerged == 42, label + " merged guns");
                int extraCount = reader.ReadUInt16();
                byte integerTag = reader.ReadByte();
                int integerValue = reader.ReadInt32();
                byte floatTag = reader.ReadByte();
                float floatValue = reader.ReadSingle();
                byte boolTag = reader.ReadByte();
                bool boolValue = reader.ReadBoolean();
                byte textTag = reader.ReadByte();
                int textLength = reader.ReadUInt16();
                string textValue = Encoding.UTF8.GetString(reader.ReadBytes(textLength));
                byte nullTag = reader.ReadByte();
                Check(extraCount == 5 && integerTag == 1 && integerValue == 123456
                    && floatTag == 2 && floatValue == 3.5f && boolTag == 3 && boolValue
                    && textTag == 4 && textValue == "拾取 definition" && nullTag == 5
                    && reader.BaseStream.Position == packet.Length, label + " typed extras and payload end");
            }
        }

        private static void NoRecipients()
        {
            EtgMultiplayerPlugin empty = Endpoint();
            empty.PublishPickupDefinition(Definition(Guid.Empty, 0));
            Check(empty.sent.Count == 0, "no peers sends nothing");
            Check(publishBuildCalls == 0 && publishEncodeCalls == 0, "no peers skips build and encoding");

            EtgMultiplayerPlugin hostPrivate = Endpoint();
            hostPrivate.AddPeer(10, RemoteOwner, 1, 0f);
            hostPrivate.AddPeer(20, OtherOwner, 2, 0f);
            hostPrivate.PublishPickupDefinition(Definition(HostOwner, 0));
            Check(hostPrivate.sent.Count == 0, "host private share has no remote recipient");
            Check(publishBuildCalls == 0 && publishEncodeCalls == 0, "host private share skips build and encoding");

            EtgMultiplayerPlugin offline = Endpoint();
            offline.AddPeer(20, OtherOwner, 2, 0f);
            offline.PublishPickupDefinition(Definition(RemoteOwner, 0));
            Check(offline.sent.Count == 0, "offline private owner receives no packet");
            Check(publishBuildCalls == 0 && publishEncodeCalls == 0, "offline private owner skips build and encoding");

            EtgMultiplayerPlugin expired = Endpoint();
            expired.AddPeer(10, RemoteOwner, 1, PeerTimeout);
            expired.AddPeer(20, OtherOwner, 2, 0f);
            expired.PublishPickupDefinition(Definition(RemoteOwner, 0));
            Check(expired.sent.Count == 0, "owner at exact timeout is excluded");
            Check(publishBuildCalls == 0 && publishEncodeCalls == 0, "timed out owner skips build and encoding");

            EtgMultiplayerPlugin unseated = Endpoint();
            unseated.AddPeer(10, RemoteOwner, 0, 0f);
            unseated.PublishPickupDefinition(Definition(Guid.Empty, 0));
            Check(unseated.sent.Count == 0, "slot zero unseated peer is excluded");
            Check(publishBuildCalls == 0 && publishEncodeCalls == 0, "unseated peer skips build and encoding");
        }

        private static void PrivateAndPublicRecipients()
        {
            EtgMultiplayerPlugin privateHost = Endpoint();
            privateHost.AddPeer(20, OtherOwner, 2, 0f);
            privateHost.AddPeer(10, RemoteOwner, 1, 0f);
            privateHost.AddPeer(30, RemoteOwner, 0, 0f);
            privateHost.AddPeer(40, RemoteOwner, 3, PeerTimeout);
            NetPickup personal = Definition(RemoteOwner, 0);
            privateHost.PublishPickupDefinition(personal);
            Check(privateHost.sent.Count == 1 && privateHost.sent[0].target == 10,
                "private definition sends only to seated live owner");
            Check(publishBuildCalls == 1 && publishEncodeCalls == 1,
                "private recipient builds and encodes exactly once");
            if (privateHost.sent.Count > 0) CheckPacket(privateHost.sent[0].packet, personal, "private packet");

            EtgMultiplayerPlugin publicHost = Endpoint();
            publicHost.AddPeer(40, RemoteOwner, 0, 0f);
            publicHost.AddPeer(50, OtherOwner, 2, PeerTimeout);
            publicHost.AddPeer(10, RemoteOwner, 1, 0f);
            publicHost.AddPeer(20, OtherOwner, 2, PeerTimeout - 0.001f);
            publicHost.AddPeer(30, HostOwner, 3, 1f);
            publicHost.AddPeer(60, OtherOwner, 3, PeerTimeout + 1f);
            publicHost.AddPeer(70, OtherOwner, -1, 0f);
            NetPickup shared = Definition(Guid.Empty, 2);
            publicHost.PublishPickupDefinition(shared);
            HashSet<int> targets = new HashSet<int>();
            foreach (Delivery delivery in publicHost.sent) targets.Add(delivery.target);
            Check(publicHost.sent.Count == 3 && targets.SetEquals(new int[] { 10, 20, 30 }),
                "public definition includes all live seats and excludes unseated and expired peers");
            Check(publishBuildCalls == 1 && publishEncodeCalls == 1,
                "multiple public recipients build and encode exactly once");
            bool sameReference = publicHost.sent.Count == 3;
            foreach (Delivery delivery in publicHost.sent)
                sameReference = sameReference && Object.ReferenceEquals(publicHost.sent[0].packet, delivery.packet)
                    && delivery.buildsAtSend == 1 && delivery.encodesAtSend == 1;
            Check(sameReference, "all recipients in one call reuse the same completed packet reference");
            if (publicHost.sent.Count > 0) CheckPacket(publicHost.sent[0].packet, shared, "public pedestal packet");
        }

        private static void ReconnectAndRepeatedCalls()
        {
            EtgMultiplayerPlugin host = Endpoint();
            host.AddPeer(20, OtherOwner, 2, 0f);
            NetPickup personal = Definition(RemoteOwner, 1);
            host.PublishPickupDefinition(personal);
            Check(host.sent.Count == 0 && publishBuildCalls == 0 && publishEncodeCalls == 0,
                "absent owner is not encoded before reconnect");
            int buildsBefore = publishBuildCalls, encodesBefore = publishEncodeCalls;
            host.AddPeer(10, RemoteOwner, 1, 0f);
            host.PublishPickupDefinition(personal);
            Check(host.sent.Count == 1 && host.sent[0].target == 10
                && publishBuildCalls == buildsBefore + 1 && publishEncodeCalls == encodesBefore + 1,
                "owner reconnect next call publishes previously unsent definition");
            buildsBefore = publishBuildCalls;
            encodesBefore = publishEncodeCalls;
            host.peers[10].lastRx = PeerTimeout;
            host.PublishPickupDefinition(personal);
            Check(host.sent.Count == 1 && publishBuildCalls == buildsBefore && publishEncodeCalls == encodesBefore,
                "owner timeout after successful send does not build another packet");
            buildsBefore = publishBuildCalls;
            encodesBefore = publishEncodeCalls;
            host.peers.Remove(10);
            host.AddPeer(11, RemoteOwner, 3, 0f);
            host.PublishPickupDefinition(personal);
            Check(host.sent.Count == 2 && host.sent[1].target == 11
                && publishBuildCalls == buildsBefore + 1 && publishEncodeCalls == encodesBefore + 1,
                "reconnected owner receives definition on new handle and seat");

            EtgMultiplayerPlugin repeated = Endpoint();
            repeated.AddPeer(10, RemoteOwner, 1, 0f);
            repeated.AddPeer(20, OtherOwner, 2, 0f);
            NetPickup shared = Definition(Guid.Empty, 0);
            repeated.PublishPickupDefinition(shared);
            repeated.PublishPickupDefinition(shared);
            Check(repeated.sent.Count == 4 && publishBuildCalls == 2 && publishEncodeCalls == 2,
                "unchanged definition is sent again on next periodic publish call");
            if (repeated.sent.Count == 4)
            {
                Check(!Object.ReferenceEquals(repeated.sent[0].packet, repeated.sent[2].packet)
                    && Object.ReferenceEquals(repeated.sent[2].packet, repeated.sent[3].packet),
                    "packet reuse is limited to one call with no cross call cache");
                CheckPacket(repeated.sent[2].packet, shared, "repeated unchanged packet");
            }
            byte[] earlier = repeated.sent.Count > 0 ? repeated.sent[0].packet : null;
            shared.netId = 9124;
            shared.state.ammo = 19;
            shared.state.clip = 2;
            shared.position = new Vector2(-17.5f, 25f);
            shared.owner = RemoteOwner;
            shared.pedestalVariant = 1;
            repeated.PublishPickupDefinition(shared);
            Check(repeated.sent.Count == 5 && repeated.sent[4].target == 10
                && publishBuildCalls == 3 && publishEncodeCalls == 3,
                "changed definition builds a new packet and applies current owner filtering");
            if (repeated.sent.Count == 5)
            {
                Check(!Object.ReferenceEquals(earlier, repeated.sent[4].packet)
                    && BitConverter.ToInt32(earlier, 8) == 9123 && earlier[23] == 0
                    && BitConverter.ToInt32(earlier, 44) == 87,
                    "later changes do not mutate a packet retained by earlier send");
                CheckPacket(repeated.sent[4].packet, shared, "changed packet");
            }
        }

        private static void InvalidStateBoundary()
        {
            EtgMultiplayerPlugin empty = Endpoint();
            NetPickup invalid = Definition(Guid.Empty, 0);
            invalid.state.kind = 0;
            bool threw = false;
            try { empty.PublishPickupDefinition(invalid); }
            catch (InvalidDataException) { threw = true; }
            Check(!threw && empty.sent.Count == 0 && publishBuildCalls == 0 && publishEncodeCalls == 0,
                "invalid state with no peers is not built encoded or thrown");

            EtgMultiplayerPlugin filtered = Endpoint();
            filtered.AddPeer(20, OtherOwner, 2, 0f);
            filtered.AddPeer(10, RemoteOwner, 1, PeerTimeout);
            invalid.owner = RemoteOwner;
            threw = false;
            try { filtered.PublishPickupDefinition(invalid); }
            catch (InvalidDataException) { threw = true; }
            Check(!threw && filtered.sent.Count == 0 && publishBuildCalls == 0 && publishEncodeCalls == 0,
                "invalid private state with no eligible recipient is not encoded or thrown");
            int buildsBefore = publishBuildCalls, encodesBefore = publishEncodeCalls;
            filtered.peers[10].lastRx = 0f;
            threw = false;
            try { filtered.PublishPickupDefinition(invalid); }
            catch (InvalidDataException) { threw = true; }
            Check(threw && publishBuildCalls == buildsBefore + 1 && publishEncodeCalls == encodesBefore + 1
                && filtered.sent.Count == 0,
                "eligible owner propagates real encoder exception before first send");

            EtgMultiplayerPlugin publicHost = Endpoint();
            publicHost.AddPeer(10, RemoteOwner, 1, 0f);
            publicHost.AddPeer(20, OtherOwner, 2, 0f);
            invalid.owner = Guid.Empty;
            threw = false;
            try { publicHost.PublishPickupDefinition(invalid); }
            catch (InvalidDataException) { threw = true; }
            Check(threw && publishBuildCalls == 1 && publishEncodeCalls == 1 && publicHost.sent.Count == 0,
                "multiple eligible peers still receive zero packets when encoding throws");
            invalid.state.kind = 1;
            publicHost.PublishPickupDefinition(invalid);
            Check(publicHost.sent.Count == 2 && publishBuildCalls == 2 && publishEncodeCalls == 2,
                "corrected state can publish on the next call after encoder exception");
        }

        public static int RunPickupPublishTests()
        {
            NoRecipients();
            PrivateAndPublicRecipients();
            ReconnectAndRepeatedCalls();
            InvalidStateBoundary();
            Console.WriteLine("PICKUP_PUBLISH checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class PickupPublishTests
{
    public static int Main()
    {
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunPickupPublishTests(); }
        catch (Exception error) { Console.WriteLine("ERROR " + error); return 2; }
    }
}
