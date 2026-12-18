using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public static class Time
    {
        public static float realtimeSinceStartup;
        public static int frameCount;
        public static float unscaledTime { get { return realtimeSinceStartup; } }
    }
}
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
    }
    public struct PeerHandle { public int id; }
    public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = AudioFixtureProtocol.Revision;
        // These transport cases do not create reinforcement VFX instances.
        private int ReinforcementAudioDisposition(AuthoredAudioDeliveryWire.Frame frame) { return 0; }
        public readonly List<string> fixtureLogs = new List<string>();
        private void LogBoth(string message) { fixtureLogs.Add(message); }
        private const float PeerTimeout = 30;
        private PeerHandle manualPeer = new PeerHandle { id = 1 };
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public float lastRx;
            public bool recoveryRequired, hasPos;
            public uint originBinding;
            public ushort floor;
            public float poseUpdatedAt;
            public RoomFootprint roomFootprint;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        { return player.originBinding == binding && binding != 0; }
        public void FixtureListener(int slot, int xPixels, int yPixels, float sampledAt, bool footprint = true,
            ushort floor = 2, uint binding = 1)
        {
            peers[new PeerHandle { id = slot }].originBinding = 1;
            remotePlayers[slot] = new Peer { originBinding = binding, hasPos = true, floor = floor,
                poseUpdatedAt = sampledAt, roomFootprint = new RoomFootprint { Present = footprint,
                    MinX = xPixels - 7, MaxX = xPixels + 6, MinY = yPixels, MaxY = yPixels + 3 } };
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly List<byte[]> fixtureSent = new List<byte[]>();
        public SendResult fixtureSendResult = SendResult.Sent;
        public Action fixtureDuringSend;
        public Func<byte[], PeerHandle, byte[]> fixtureDatagram;
        public Func<byte[], PeerHandle, SendResult> fixtureAudioSend;
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            if (fixtureAudioSend != null) return fixtureAudioSend(packet, peer);
            fixtureSent.Add(fixtureDatagram == null ? (byte[])packet.Clone() : fixtureDatagram(packet, peer));
            if (fixtureDuringSend != null) fixtureDuringSend();
            return fixtureSendResult;
        }
        public void FixturePeer(int id, bool replace)
        {
            var key = new PeerHandle { id = id };
            if (replace || !peers.ContainsKey(key))
                peers[key] = new Peer { handle = key, assignedSlot = id };
        }
        public void FixtureDropPeer(int id) { peers.Remove(new PeerHandle { id = id }); }
        public object FixtureConnection(int id) { return peers[new PeerHandle { id = id }]; }
    }
}
public static partial class AudioCaptureTests
{
    private static object Member(object target, string name)
    {
        var t = target.GetType();
        var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        return p != null ? p.GetValue(target, null) :
            t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target);
    }
    private static void Pump(EtgMultiplayer.EtgMultiplayerPlugin p, float now)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = p;
        if (UnityEngine.Time.realtimeSinceStartup != now) UnityEngine.Time.frameCount++;
        UnityEngine.Time.realtimeSinceStartup = now;
        Invoke(p, "TickAuthoredAudioTransport");
    }
    private static AIActor AudioOwner(EtgMultiplayer.EtgMultiplayerPlugin p)
    {
        var a = new AIActor();
        p.FixtureEnemy(10, a, 2);
        return a;
    }
    private static void Feed(EtgMultiplayer.EtgMultiplayerPlugin client, byte[] packet)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = client;
        Invoke(client, "HandleAuthoredAudioDelivery", packet);
    }
    private static void Ack(EtgMultiplayer.EtgMultiplayerPlugin host, byte[] packet, int peer)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = host;
        Invoke(host, "HandleAuthoredAudioDeliveryAck", packet, host.FixtureConnection(peer));
    }
    private static EtgMultiplayer.EtgMultiplayerPlugin Client()
    {
        var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false); return p;
    }
    private static int Inbox(EtgMultiplayer.EtgMultiplayerPlugin p)
    { return (int)Member(Get(p, "authoredAudioInbox"), "Count"); }
    private static int Outbox(EtgMultiplayer.EtgMultiplayerPlugin p, int peer)
    {
        var map = (IDictionary)Get(p, "authoredAudioPeers");
        return (int)Member(Member(map[new EtgMultiplayer.PeerHandle { id = peer }], "sender"), "Count");
    }
    private static object Sender(EtgMultiplayer.EtgMultiplayerPlugin p)
    {
        var map = (IDictionary)Get(p, "authoredAudioPeers");
        return Member(map[new EtgMultiplayer.PeerHandle { id = 1 }], "sender");
    }
    private static void CoreSet(object target, string name, object value)
    { target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value); }
    private static object CoreCall(object target, string name, params object[] args)
    {
        return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    }
    private static byte[] Changed(byte[] packet, int offset, byte[] value)
    {
        byte[] copy = (byte[])packet.Clone();
        Buffer.BlockCopy(value, 0, copy, offset, value.Length); return copy;
    }
    private static byte[] EventPacket(out EtgMultiplayer.EtgMultiplayerPlugin h,
        out EtgMultiplayer.EtgMultiplayerPlugin c)
    {
        h = New(); h.FixturePeer(1, false); c = Client(); Open(h, c);
        var a = AudioOwner(h); Play(a, 3); Pump(h, 1); return h.fixtureSent[0];
    }
    private static void Open(EtgMultiplayer.EtgMultiplayerPlugin host, EtgMultiplayer.EtgMultiplayerPlugin client)
    {
        Pump(host, 0); Require(host.fixtureSent.Count == 1);
        Feed(client, host.fixtureSent[0]); Require(client.fixtureSent.Count == 1);
        Ack(host, client.fixtureSent[0], 1);
        host.fixtureSent.Clear(); client.fixtureSent.Clear();
    }
    private static void RunTransportCases()
    {
        Test("batch-a2-transport-owner-lookup-stays-bounded-as-roster-grows", delegate {
            foreach (int extraEnemies in new[] { 0, 1024 })
            {
                EtgMultiplayer.EtgMultiplayerPlugin host, client;
                EventPacket(out host, out client);
                for (int index = 0; index < extraEnemies; index++)
                    host.FixtureEnemy(100 + index, new AIActor(), 2);
                object roster = Get(host, "enemyStates");
                int lookups = (int)Member(roster, "lookups");
                int enumerations = (int)Member(roster, "enumerations");
                Pump(host, 1.05f);
                Require((int)Member(roster, "lookups") - lookups == 1
                    && (int)Member(roster, "enumerations") == enumerations, "lifecycle-uses-one-roster-lookup");
                lookups = (int)Member(roster, "lookups");
                Pump(host, 1.25f);
                int sweepLookups = (int)Member(roster, "lookups") - lookups;
                Require(sweepLookups > 0 && sweepLookups <= 3
                    && (int)Member(roster, "enumerations") == enumerations, "lease-sweep-does-not-enumerate-roster");
            }
        });
        Test("batch-a2-transport-death-owner-still-requires-original-state-and-lease", delegate {
            var host = New();
            AIActor actor = AudioOwner(host);
            actor.healthHaver = new HealthHaver { currentDead = true };
            object owner = Invoke(host, "CaptureAuthoredAudioEnemyOwner", actor, 3);
            object state = Member(owner, "state");
            host.FixtureRemoveEnemy(10);
            Require((bool)Invoke(host, "AuthoredAudioEnemyOwnerCurrent", owner, actor, 3), "death-frame-keeps-owner");
            host.FixtureEnemy(10, actor, 2);
            Require(!(bool)Invoke(host, "AuthoredAudioEnemyOwnerCurrent", owner, actor, 3), "replacement-retires-old-owner");
            host.FixtureRemoveEnemy(10);
            state.GetType().GetField("authoredAudioLease").SetValue(state, new object());
            Require(!(bool)Invoke(host, "AuthoredAudioEnemyOwnerCurrent", owner, actor, 3), "renewed-lease-retires-death-owner");
        });
        Test("batch-a2-transport-end-does-not-wait-for-identity-sweep", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin host, client;
            byte[] packet = EventPacket(out host, out client);
            Feed(client, packet);
            Ack(host, client.fixtureSent[0], 1);
            host.fixtureSent.Clear();
            host.FixtureRemoveEnemy(10);
            Pump(host, 1.05f);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame end;
            Require(host.fixtureSent.Count == 1
                && EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(host.fixtureSent[0], packet[7], out end)
                && end.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End
                && end.EmitterLease == BitConverter.ToUInt64(packet, 48), "end-sent-during-throttle-window");
            var owners = (IDictionary)Get(host, "authoredAudioOwnerIds");
            Require(owners.Count == 1 && ((IDictionary)Get(host, "authoredAudioEmitterIds")).Count == 0,
                "end-removes-emitter-while-owners-await-sweep");
            Pump(host, 1.25f);
            Require(owners.Count == 0, "next-sweep-removes-retired-owner");
        });
        Test("delivery-live-hook-drains-to-peer-outbox-not-native-playback", delegate {
            var h = New(); h.FixturePeer(1, false); var a = AudioOwner(h); Play(a, 3);
            Pump(h, 0);
            Require((int)Member(Get(h, "authoredAudioJournal"), "Count") == 0);
            Require(Outbox(h, 1) == 1 && h.fixtureSent.Count == 1 && AkSoundEngine.calls == 1);
        });
        Test("delivery-open-loss-retries-same-stream", delegate {
            var h = New(); h.FixturePeer(1, false); Pump(h, 0); var first = h.fixtureSent[0];
            Pump(h, .1f); Require(h.fixtureSent.Count == 1);
            Pump(h, .3f); Require(h.fixtureSent.Count == 2);
            Require(Convert.ToBase64String(first) == Convert.ToBase64String(h.fixtureSent[1]));
        });
        Test("delivery-event-loss-and-ack-loss-retain-identical-record", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h); Play(a, 3); Pump(h, 1); var packet = h.fixtureSent[0];
            Pump(h, 1.3f); Require(Outbox(h, 1) == 1 && h.fixtureSent.Count == 2);
            Feed(c, packet); Feed(c, h.fixtureSent[1]); Require(Inbox(c) == 1);
            Ack(h, c.fixtureSent[c.fixtureSent.Count - 1], 1);
            Require(Outbox(h, 1) == 0 && AkSoundEngine.calls == 1);
        });
        Test("delivery-reorder-refuses-hole-and-retries", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h); Play(a, 3); Play(a, 3); Pump(h, 1);
            Feed(c, h.fixtureSent[1]); Require(Inbox(c) == 0);
            Feed(c, h.fixtureSent[0]); Feed(c, h.fixtureSent[1]); Require(Inbox(c) == 2);
        });
        Test("delivery-conflicting-duplicate-does-not-ack", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h); Play(a, 3); Pump(h, 1); var packet = h.fixtureSent[0];
            Feed(c, packet); int n = c.fixtureSent.Count;
            var bad = (byte[])packet.Clone(); bad[bad.Length - 2] ^= 1; Feed(c, bad);
            Require(c.fixtureSent.Count == n && Inbox(c) == 1);
            Require((bool)Member(Get(c, "authoredAudioInbox"), "NeedsBaseline"));
        });
        Test("delivery-sdk-failure-cannot-be-acknowledged", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h); Play(a, 3); h.fixtureSendResult = EtgMultiplayer.SendResult.WouldBlock;
            Pump(h, 1); Feed(c, h.fixtureSent[0]); Ack(h, c.fixtureSent[0], 1);
            Require(Outbox(h, 1) == 1);
            h.fixtureSendResult = EtgMultiplayer.SendResult.Sent; Pump(h, 1.3f);
            Feed(c, h.fixtureSent[1]); Ack(h, c.fixtureSent[1], 1); Require(Outbox(h, 1) == 0);
        });
        Test("delivery-foreign-stream-and-future-ack-refused", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h); Play(a, 3); Pump(h, 1); Feed(c, h.fixtureSent[0]);
            var bad = (byte[])c.fixtureSent[0].Clone(); bad[16] ^= 32; Ack(h, bad, 1);
            bad = (byte[])c.fixtureSent[0].Clone(); bad[24] = 99; Ack(h, bad, 1);
            Require(Outbox(h, 1) == 1);
        });
        Test("delivery-two-peers-handoff-is-atomic-on-saturation", delegate {
            var h = New(); h.FixturePeer(1, false); h.FixturePeer(2, false); var a = AudioOwner(h);
            for (int i = 0; i < 80; i++) Play(a, 3);
            Pump(h, 0); Pump(h, .01f); Pump(h, .02f);
            Require(Outbox(h, 1) == 64 && Outbox(h, 2) == 64);
            Require((int)Member(Get(h, "authoredAudioJournal"), "Count") == 16);
        });
        Test("delivery-owner-or-emitter-reuse-drops-stale-journal", delegate {
            for (int mode = 0; mode < 2; mode++) {
                var h = New(); h.FixturePeer(1, false); var a = AudioOwner(h); Play(a, 3);
                if (mode == 0) h.FixtureRemoveEnemy(10); else a.emitter.FixtureSignal("OnTransformParentChanged");
                Pump(h, 0); Require(Outbox(h, 1) == 0);
                Require((int)Member(Get(h, "authoredAudioJournal"), "Count") == 0);
            }
        });
        Test("delivery-peer-replacement-requires-new-open", delegate {
            var h = New(); h.FixturePeer(1, false); Pump(h, 0); var old = h.fixtureSent[0];
            h.FixturePeer(1, true); Pump(h, 1); var fresh = h.fixtureSent[1];
            Require(BitConverter.ToUInt64(fresh, 16) > BitConverter.ToUInt64(old, 16));
            var c = Client(); Feed(c, fresh); int n = c.fixtureSent.Count; Feed(c, old);
            Require(c.fixtureSent.Count == n);
        });
        Test("delivery-floor-scope-invalidates-pending-transport", delegate {
            var h = New(); h.FixturePeer(1, false); var a = AudioOwner(h); Play(a, 3); Pump(h, 0);
            Set(h, "hostFloorCounter", 3); Pump(h, 1);
            Require(Outbox(h, 1) == 0 && (int)Member(Get(h, "authoredAudioJournal"), "Count") == 0);
        });
        Test("delivery-protocol-and-reserved-framing-refused", delegate {
            var h = New(); h.FixturePeer(1, false); Pump(h, 0); var c = Client();
            foreach (int at in new int[] { 0, 4, 5, 6, 7, 9, 15 }) {
                var bad = (byte[])h.fixtureSent[0].Clone(); bad[at] ^= 1; Feed(c, bad);
                Require(c.fixtureSent.Count == 0);
            }
        });
        Test("delivery-no-peer-is-explicit-baseline-debt", delegate {
            var h = New(); var a = AudioOwner(h); Play(a, 3); Pump(h, 0);
            Require((bool)Get(h, "authoredAudioDeliveryNeedsBaseline"));
            Require((int)Member(Get(h, "authoredAudioJournal"), "Count") == 0);
        });
        Test("delivery-position-is-admission-snapshot", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h);
            a.emitter.transform.position = new UnityEngine.Vector3 { x = 1.25f, y = -2, z = 3 };
            AkSoundEngine.during = delegate {
                a.emitter.transform.position = new UnityEngine.Vector3 { x = 99, y = 88, z = 77 };
            };
            Play(a, 3); Pump(h, 1); byte[] packet = h.fixtureSent[0];
            Require(BitConverter.ToSingle(packet, 68) == 1.25f && BitConverter.ToSingle(packet, 72) == -2
                && BitConverter.ToSingle(packet, 76) == 3);
        });
        Test("delivery-native-reentrancy-cannot-handoff-unfinished-prefix", delegate {
            for (int mode = 0; mode < 2; mode++) {
                var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
                var a = AudioOwner(h);
                AkSoundEngine.during = delegate {
                    AkSoundEngine.during = null; Play(a, 3); Pump(h, 1);
                    Require(Outbox(h, 1) == 0 && h.fixtureSent.Count == 0);
                };
                Play(mode == 0 ? a : new AIActor(), 3); Pump(h, 2);
                int expected = mode == 0 ? 2 : 1;
                Require(Outbox(h, 1) == expected && h.fixtureSent.Count == expected);
                if (mode == 0)
                    Require(BitConverter.ToUInt64(h.fixtureSent[0], 32) < BitConverter.ToUInt64(h.fixtureSent[1], 32));
            }
        });
        Test("delivery-handoff-and-send-budgets-are-independent", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c); var a = AudioOwner(h);
            for (int i = 0; i < 40; i++) Play(a, 3);
            Pump(h, 1);
            Require(Outbox(h, 1) == 32 && h.fixtureSent.Count == 8);
            Require((int)Member(Get(h, "authoredAudioJournal"), "Count") == 8);
            Pump(h, 1); Require(Outbox(h, 1) == 40 && h.fixtureSent.Count == 16);
        });
        Test("delivery-inbox-full-keeps-duplicates-and-refuses-new-admission", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] packet = EventPacket(out h, out c);
            for (ulong i = 1; i <= 1024; i++) Feed(c, Changed(packet, 24, BitConverter.GetBytes(i)));
            Require(Inbox(c) == 1024 && c.fixtureSent.Count == 1024);
            UnityEngine.Time.frameCount++;
            Feed(c, packet); Require(Inbox(c) == 1024 && c.fixtureSent.Count == 1025);
            Feed(c, Changed(packet, 24, BitConverter.GetBytes(1025UL)));
            Require(Inbox(c) == 1024 && c.fixtureSent.Count == 1025);
        });
        Test("delivery-repeat-open-does-not-discard-stored-events", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Pump(h, 0); byte[] open = h.fixtureSent[0];
            Feed(c, open); Ack(h, c.fixtureSent[0], 1); h.fixtureSent.Clear(); c.fixtureSent.Clear();
            var a = AudioOwner(h); Play(a, 3); Pump(h, 1); byte[] packet = h.fixtureSent[0]; Feed(c, packet);
            Feed(c, open); Require(Inbox(c) == 1);
            Feed(c, Changed(open, 16, BitConverter.GetBytes(BitConverter.ToUInt64(open, 16) + 1)));
            Require(Inbox(c) == 0 && (bool)Member(Get(c, "authoredAudioInbox"), "NeedsBaseline"));
            int n = c.fixtureSent.Count; Feed(c, packet); Require(Inbox(c) == 0 && c.fixtureSent.Count == n);
        });
        Test("delivery-received-and-sent-packets-have-independent-storage", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] packet = EventPacket(out h, out c);
            byte[] original = (byte[])packet.Clone(); Feed(c, packet); packet[packet.Length - 2] ^= 1;
            Pump(h, 1.3f);
            Require(Convert.ToBase64String(original) == Convert.ToBase64String(h.fixtureSent[1]));
            int n = c.fixtureSent.Count; Feed(c, packet); Require(c.fixtureSent.Count == n);
            Feed(c, original); Require(c.fixtureSent.Count == n + 1 && Inbox(c) == 1);
        });
        Test("delivery-old-connection-object-cannot-ack-current-sender", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] packet = EventPacket(out h, out c);
            Feed(c, packet); object old = h.FixtureConnection(1); h.FixturePeer(1, true);
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = h;
            Invoke(h, "HandleAuthoredAudioDeliveryAck", c.fixtureSent[0], old);
            Require(Outbox(h, 1) == 1);
        });
        Test("delivery-expired-peer-retirement-latches-baseline-debt", delegate {
            var h = New(); h.FixturePeer(1, false); var a = AudioOwner(h); Play(a, 3); Pump(h, 0);
            object connection = h.FixtureConnection(1);
            connection.GetType().GetField("lastRx").SetValue(connection, 31f); Pump(h, 1);
            Require(((IDictionary)Get(h, "authoredAudioPeers")).Count == 0);
            Require((bool)Get(h, "authoredAudioDeliveryNeedsBaseline"));
        });
        foreach (string fault in new[] { "wire", "epoch", "capture", "role" })
        {
            string change = fault;
            Test("delivery-scope-fences-pending-" + change, delegate {
                var h = New(); h.FixturePeer(1, false); var a = AudioOwner(h); Play(a, 3); Pump(h, 0);
                if (change == "wire") Set(h, "wireSessionId", Guid.NewGuid());
                if (change == "epoch") Set(h, "sessionEpoch", 98u);
                if (change == "capture") Invoke(h, "ClearAuthoredAudioCapture");
                if (change == "role") { Set(h, "IsClient", true); Set(h, "hosting", false); }
                Pump(h, 1);
                Require(change == "role" ? ((IDictionary)Get(h, "authoredAudioPeers")).Count == 0 : Outbox(h, 1) == 0);
                if (change == "wire" || change == "epoch") {
                    EtgMultiplayer.EtgMultiplayerPlugin host, client;
                    byte[] packet = EventPacket(out host, out client);
                    Feed(client, packet); Require(Inbox(client) == 1);
                    int acknowledgements = client.fixtureSent.Count;
                    if (change == "wire") Set(client, "wireSessionId", Guid.NewGuid());
                    else Set(client, "sessionEpoch", 98u);
                    Feed(client, packet);
                    Require(Inbox(client) == 0 && client.fixtureSent.Count == acknowledgements);
                }
            });
        }
        foreach (EtgMultiplayer.SendResult result in Enum.GetValues(typeof(EtgMultiplayer.SendResult)))
        {
            if (result == EtgMultiplayer.SendResult.Sent) continue;
            EtgMultiplayer.SendResult failure = result;
            Test("delivery-open-sdk-refusal-" + failure, delegate {
                var h = New(); h.FixturePeer(1, false); var c = Client(); h.fixtureSendResult = failure;
                Pump(h, 0); Feed(c, h.fixtureSent[0]); Ack(h, c.fixtureSent[0], 1);
                var a = AudioOwner(h); Play(a, 3); Pump(h, .3f);
                Require(h.fixtureSent.Count == 2 && h.fixtureSent[1][8] == 0 && Outbox(h, 1) == 1);
            });
        }
        foreach (ulong start in new[] { 16777217UL, 9007199254740993UL, ulong.MaxValue - 1 })
        {
            ulong sequence = start;
            Test("delivery-sequence-exact-ulong-" + sequence, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] packet = EventPacket(out h, out c);
                Feed(c, packet); Ack(h, c.fixtureSent[0], 1); object sender = Sender(h);
                CoreSet(sender, "nextSequence", sequence);
                CoreSet(Get(c, "authoredAudioInbox"), "nextSequence", sequence);
                byte[] high = Changed(packet, 24, BitConverter.GetBytes(sequence));
                Require((bool)CoreCall(sender, "Enqueue", high));
                object[] sent = new object[] { 2f, 0UL, null };
                Require((bool)CoreCall(sender, "TrySend", sent) && (ulong)sent[1] == sequence);
                Require(BitConverter.ToUInt64((byte[])sent[2], 24) == sequence);
                CoreCall(sender, "Sent", sequence, 2f, true); Feed(c, (byte[])sent[2]);
                Require(BitConverter.ToUInt64(c.fixtureSent[c.fixtureSent.Count - 1], 24) == sequence);
                Ack(h, c.fixtureSent[c.fixtureSent.Count - 1], 1); Require(Outbox(h, 1) == 0);
                if (sequence == ulong.MaxValue - 1)
                    Require(!(bool)CoreCall(sender, "Enqueue", Changed(high, 24, BitConverter.GetBytes(ulong.MaxValue))));
            });
        }
        Test("delivery-clock-rewind-retries-but-nonfinite-clock-does-not-send", delegate {
            var h = New(); h.FixturePeer(1, false); Pump(h, 10);
            Pump(h, float.NaN); Pump(h, float.PositiveInfinity); Pump(h, float.NegativeInfinity);
            Require(h.fixtureSent.Count == 1);
            Pump(h, 9); Require(h.fixtureSent.Count == 2);
        });
        var corruptions = new Dictionary<string, Action<byte[]>> {
            { "zero-stream", p => Buffer.BlockCopy(new byte[8], 0, p, 16, 8) },
            { "zero-sequence", p => Buffer.BlockCopy(new byte[8], 0, p, 24, 8) },
            { "max-sequence", p => Buffer.BlockCopy(BitConverter.GetBytes(ulong.MaxValue), 0, p, 24, 8) },
            { "zero-capture", p => Buffer.BlockCopy(new byte[8], 0, p, 32, 8) },
            { "zero-owner-lease", p => Buffer.BlockCopy(new byte[8], 0, p, 40, 8) },
            { "zero-emitter-lease", p => Buffer.BlockCopy(new byte[8], 0, p, 48, 8) },
            { "site-zero", p => p[58] = 0 }, { "site-five", p => p[58] = 5 },
            { "reserved-event", p => p[59] = 1 }, { "empty-guid", p => { p[64] = 0; p[65] = 0; } },
            { "long-name", p => { p[66] = 1; p[67] = 1; } },
            { "nul-guid", p => { p[80] = 0; p[81] = 0; } },
            { "unpaired-surrogate", p => { p[80] = 0; p[81] = 0xD8; } },
            { "nan-x", p => Buffer.BlockCopy(BitConverter.GetBytes(float.NaN), 0, p, 68, 4) },
            { "infinite-y", p => Buffer.BlockCopy(BitConverter.GetBytes(float.PositiveInfinity), 0, p, 72, 4) },
            { "infinite-z", p => Buffer.BlockCopy(BitConverter.GetBytes(float.NegativeInfinity), 0, p, 76, 4) }
        };
        foreach (KeyValuePair<string, Action<byte[]>> corruption in corruptions)
        {
            string name = corruption.Key; Action<byte[]> corrupt = corruption.Value;
            Test("delivery-wire-refuses-" + name, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] packet = EventPacket(out h, out c);
                byte[] bad = (byte[])packet.Clone(); corrupt(bad); Feed(c, bad);
                Require(Inbox(c) == 0 && c.fixtureSent.Count == 0);
                Feed(c, packet); Require(Inbox(c) == 1 && c.fixtureSent.Count == 1);
            });
        }
        Test("delivery-wire-rejects-truncation-and-trailing-data", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] packet = EventPacket(out h, out c);
            for (int i = 0; i < packet.Length; i++) {
                byte[] shortPacket = new byte[i]; Buffer.BlockCopy(packet, 0, shortPacket, 0, i); Feed(c, shortPacket);
            }
            byte[] extra = new byte[packet.Length + 1]; Buffer.BlockCopy(packet, 0, extra, 0, packet.Length); Feed(c, extra);
            Require(Inbox(c) == 0 && c.fixtureSent.Count == 0);
            Feed(c, packet); Require(Inbox(c) == 1);
        });
        Test("delivery-maximum-utf16-name-and-surrogate-pair-control", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c); var a = AudioOwner(h);
            string name = new string('a', 254) + "\uD834\uDD1E";
            Post(name, a.emitter, a, 3); Pump(h, 1); Feed(c, h.fixtureSent[0]);
            Require(Inbox(c) == 1 && BitConverter.ToUInt16(h.fixtureSent[0], 66) == 256);
        });
    }
}
