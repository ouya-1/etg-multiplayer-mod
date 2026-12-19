using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

// #899: complete product relay/inbox/playback path. Source input is a legal uplink wire
// boundary; no terminal frame is injected into the destination or relay sender.
public static partial class AudioCaptureTests
{
    private sealed class RelayEndFixture
    {
        internal EtgMultiplayer.EtgMultiplayerPlugin host, destination, third;
        internal object sourceConnection, destinationConnection, delivery, endpoint, lane;
        internal EtgMultiplayer.AuthoredAudioDeliverySender sender;
        internal ulong stream;
        internal byte[] firstAck;
        internal readonly List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> received =
            new List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame>();
        internal readonly List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> thirdReceived =
            new List<EtgMultiplayer.AuthoredAudioDeliveryWire.Frame>();
        internal readonly List<string> posted = new List<string>();
        internal readonly List<GameObject> postTargets = new List<GameObject>();
        internal readonly Dictionary<string, GameObject> objects = new Dictionary<string, GameObject>();
        internal readonly Dictionary<string, object> tracked = new Dictionary<string, object>();
        internal readonly Dictionary<string, EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> last =
            new Dictionary<string, EtgMultiplayer.AuthoredAudioDeliveryWire.Frame>();
        internal int pendingAtRetirement;
        internal bool retiredFramesWereEnd;
        internal float now = 1f;
    }

    private static object RelayEndDelivery(EtgMultiplayer.EtgMultiplayerPlugin host, int slot)
    {
        return ((IDictionary)Get(host, "authoredAudioPeers"))[new EtgMultiplayer.PeerHandle { id = slot }];
    }

    private static int RelayEndObjectCount(List<GameObject> values, GameObject target)
    {
        int count = 0;
        foreach (GameObject value in values) if (object.ReferenceEquals(value, target)) count++;
        return count;
    }

    private static RelayEndFixture RelayEndConnect(bool third)
    {
        RelayEndFixture f = new RelayEndFixture();
        f.host = New(); f.destination = Client(); if (third) f.third = Client();
        Set(f.destination, "wireSessionId", Get(f.host, "wireSessionId"));
        if (third) Set(f.third, "wireSessionId", Get(f.host, "wireSessionId"));
        GameManager.Instance = ResidualComponent<GameManager>();
        f.host.FixturePeer(1, false); f.host.FixturePeer(2, false);
        if (third) f.host.FixturePeer(3, false);
        f.sourceConnection = f.host.FixtureConnection(1);
        f.destinationConnection = f.host.FixtureConnection(2);
        Pump(f.host, 0);
        f.delivery = RelayEndDelivery(f.host, 2);
        f.sender = (EtgMultiplayer.AuthoredAudioDeliverySender)Member(f.delivery, "sender");
        f.stream = f.sender.Stream;
        foreach (byte[] packet in f.host.fixtureSent.ToArray())
        {
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = ResidualRead(packet);
            if (frame.Stream == ResidualPeerStream(f.host, 1))
            { Ack(f.host, ResidualAckPacket(frame.Stream), 1); continue; }
            EtgMultiplayer.EtgMultiplayerPlugin receiver = frame.Stream == f.stream ? f.destination : f.third;
            Feed(receiver, packet);
            Require(receiver.fixtureSent.Count == 1, "899-destination-open-ack");
            Ack(f.host, receiver.fixtureSent[0], frame.Stream == f.stream ? 2 : 3);
            receiver.fixtureSent.Clear();
        }
        f.host.fixtureSent.Clear();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = f.host;
        Invoke(f.host, "HandleAuthoredAudioUplink", ResidualOpenPacket(77UL), f.sourceConnection);
        Require(f.host.fixtureSent.Count == 1 && ResidualRead(f.host.fixtureSent[0]).Kind ==
            EtgMultiplayer.AuthoredAudioDeliveryWire.Ack && ResidualRead(f.host.fixtureSent[0]).Stream == 77UL,
            "899-source-open-ack");
        f.endpoint = ((IDictionary)Get(f.host, "authoredAudioUplinks"))[new EtgMultiplayer.PeerHandle { id = 1 }];
        f.lane = Member(f.endpoint, "lane");
        f.host.fixtureSent.Clear();
        AkSoundEngine.ResetPlaybackFixture();
        AkSoundEngine.during = delegate {
            if (!object.ReferenceEquals(EtgMultiplayer.EtgMultiplayerPlugin.Instance, f.destination)) return;
            f.posted.Add(AkSoundEngine.lastName); f.postTargets.Add(AkSoundEngine.lastEmitter);
        };
        return f;
    }

    private static void RelayEndUplink(RelayEndFixture f, byte[] packet)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = f.host;
        Invoke(f.host, "HandleAuthoredAudioUplink", packet, f.sourceConnection);
    }

    private static void RelayEndDrain(RelayEndFixture f)
    {
        foreach (byte[] packet in f.host.fixtureSent.ToArray())
        {
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = ResidualRead(packet);
            if (!EtgMultiplayer.AuthoredAudioDeliveryWire.IsDelivery(frame.Kind)) continue;
            bool primary = frame.Stream == f.stream;
            if (!primary && (f.third == null || frame.Stream != ResidualPeerStream(f.host, 3))) continue;
            EtgMultiplayer.EtgMultiplayerPlugin receiver = primary ? f.destination : f.third;
            Feed(receiver, packet);
            byte[] acceptedAck = null;
            foreach (byte[] reply in receiver.fixtureSent)
            {
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame ack = ResidualRead(reply);
                if (ack.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Ack
                    && ack.Stream == frame.Stream && ack.Sequence == frame.Sequence) acceptedAck = reply;
            }
            Require(acceptedAck != null, "899-actual-delivery-accepted-ack");
            Pump(receiver, f.now);
            Require(Inbox(receiver) == 0, "899-actual-delivery-consumed");
            if (primary)
            {
                f.received.Add(frame);
                if (frame.Sequence == 1UL) f.firstAck = acceptedAck;
                else Ack(f.host, acceptedAck, 2);
            }
            else { f.thirdReceived.Add(frame); Ack(f.host, acceptedAck, 3); }
            receiver.fixtureSent.Clear();
        }
        f.host.fixtureSent.Clear();
    }

    private static void RelayEndAdvance(RelayEndFixture f)
    {
        f.now += .001f;
        Pump(f.host, f.now); Pump(f.host, f.now);
        RelayEndDrain(f);
    }

    private static RelayEndFixture RelayEndPressure(bool duck, bool third, int tenures)
    {
        RelayEndFixture f = RelayEndConnect(third);
        for (ulong seq = 1; seq <= 64; seq++)
        {
            bool second = tenures == 2 && seq % 2 == 0;
            ushort gun = second ? (ushort)38 : (ushort)15;
            string guid = second ? "s1:g38:t2" : "s1:g15:t1";
            byte site = duck && seq == 1 ? (byte)6 : (byte)5;
            string name = site == 6 ? ResidualLower : "Play_WPN_relay_" + seq;
            RelayEndUplink(f, ResidualEncode(ResidualBuildFrame(EtgMultiplayer.AuthoredAudioDeliveryWire.Event,
                site, 1, gun, 77UL, seq, seq, second ? 201UL : 101UL, second ? 202UL : 102UL, guid, name)));
            RelayEndAdvance(f);
        }
        Require(f.received.Count == 64 && f.posted.Count == 64, "899-pressure-64-real-events");
        for (int i = 0; i < 64; i++)
        {
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame = f.received[i];
            bool second = tenures == 2 && i % 2 == 1;
            Require(frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event && frame.Sequence == (ulong)i + 1
                && frame.CaptureSequence == (ulong)i + 1 && frame.OwnerSlot == 1
                && frame.OwnerId == (second ? 38 : 15) && frame.Guid == (second ? "s1:g38:t2" : "s1:g15:t1"),
                "899-pressure-concrete-sequence-and-source");
            Require(f.posted[i] == (duck && i == 0 ? ResidualLower : "Play_WPN_relay_" + (i + 1)),
                "899-pressure-concrete-native-event");
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame previous;
            if (f.last.TryGetValue(frame.Guid, out previous))
                Require(frame.OwnerLease == previous.OwnerLease && frame.EmitterLease == previous.EmitterLease,
                    "899-pressure-same-tenure-relay-identity");
            f.last[frame.Guid] = frame;
        }
        Require(f.firstAck != null && f.sender.NextSequence == 65UL && f.sender.Count == 1
            && !f.sender.CanEnqueue, "899-pressure-real-ack-hole-span64");
        Require(((IDictionary)Member(f.sender, "pending")).Contains(1UL)
            && ResidualRead(f.firstAck).Sequence == 1UL
            && f.sender.NextSequence - ResidualRead(f.firstAck).Sequence == 64UL,
            "899-pressure-exact-window-span");
        Require(((ICollection)Member(f.delivery, "lifecycle")).Count == 0,
            "899-alive-relay-not-in-lifecycle");
        IDictionary playback = (IDictionary)Get(f.destination, "authoredAudioPlaybackEmitters");
        IDictionary tracked = (IDictionary)Member(f.delivery, "emitters");
        Require(playback.Count == tenures && tracked.Count == tenures, "899-pressure-actual-emitter-count");
        foreach (KeyValuePair<string, EtgMultiplayer.AuthoredAudioDeliveryWire.Frame> pair in f.last)
        {
            object emitter = playback[pair.Value.EmitterLease];
            GameObject target = (GameObject)Member(emitter, "gameObject");
            Require(target != null && (bool)Member(emitter, "registered")
                && (ulong)Member(emitter, "ownerLease") == pair.Value.OwnerLease
                && (string)Member(emitter, "guid") == pair.Key, "899-pressure-actual-playback-identity");
            Require(RelayEndObjectCount(AkSoundEngine.registered, target) == 1
                && RelayEndObjectCount(AkSoundEngine.stopped, target) == 0, "899-no-premature-native-end");
            f.objects.Add(pair.Key, target); f.tracked.Add(pair.Key, tracked[pair.Value.EmitterLease]);
        }
        if (duck) Require((bool)Member(playback[f.received[0].EmitterLease], "duckLowered")
            && object.ReferenceEquals(f.postTargets[0], GameManager.Instance.gameObject),
            "899-duck-lower-upgraded-same-emitter");
        if (third) Require(f.thirdReceived.Count == 64 && Outbox(f.host, 3) == 0,
            "899-third-destination-actually-acked");
        return f;
    }

    private static void RelayEndRetireSource(RelayEndFixture f)
    {
        f.host.FixtureDropPeer(1);
        RelayEndAdvance(f);
        // Save new-fix state, but judge it only AFTER the actual End target so original first
        // goes red at terminal delivery, not at an incidental pending-queue assertion.
        f.pendingAtRetirement = ((ICollection)Member(f.delivery, "lifecycle")).Count;
        f.retiredFramesWereEnd = true;
        foreach (object tracked in f.tracked.Values)
            f.retiredFramesWereEnd &= ((EtgMultiplayer.AuthoredAudioDeliveryWire.Frame)Member(tracked, "frame")).Kind
                == EtgMultiplayer.AuthoredAudioDeliveryWire.End;
        Require(!((IDictionary)Get(f.host, "peers")).Contains(new EtgMultiplayer.PeerHandle { id = 1 })
            && ((IDictionary)Get(f.host, "authoredAudioUplinks")).Count == 0
            && ((IDictionary)Get(f.host, "authoredAudioRelayLeases")).Count == 0
            && ((IDictionary)Member(f.lane, "emitters")).Count == 0
            && ((ICollection)Member(f.lane, "cleanup")).Count == 0,
            "899-source-real-endpoint-and-lane-release");
        Require(object.ReferenceEquals(f.host.FixtureConnection(2), f.destinationConnection)
            && (float)Member(f.destinationConnection, "lastRx") == 0f
            && object.ReferenceEquals(RelayEndDelivery(f.host, 2), f.delivery)
            && object.ReferenceEquals(Member(f.delivery, "sender"), f.sender)
            && f.sender.Stream == f.stream && f.sender.NextSequence == 65UL && f.sender.Count == 1,
            "899-destination-connection-and-original-stream-still-live");
        Require(f.received.Count == 64, "899-full-window-no-early-end-packet");
    }

    private static void RelayEndAssertEnds(RelayEndFixture f, int count, string tag)
    {
        Require(f.received.Count == 64 + count, tag);
        for (int i = 64; i < f.received.Count; i++)
        {
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame end = f.received[i];
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame last = f.last[end.Guid];
            Require(end.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End && end.Stream == f.stream
                && end.Sequence == (ulong)i + 1 && end.EmitterLease == last.EmitterLease
                && end.OwnerLease == last.OwnerLease && end.OwnerId == last.OwnerId && end.OwnerSlot == 1
                && end.Guid == last.Guid && end.CaptureSequence == last.CaptureSequence
                && end.Name == last.Name, "899-terminal-exact-source-metadata");
            GameObject target = f.objects[end.Guid];
            Require(target.destroyed && RelayEndObjectCount(AkSoundEngine.stopped, target) == 1
                && RelayEndObjectCount(AkSoundEngine.unregistered, target) == 1,
                "899-terminal-native-stop-unregister-destroy-once");
        }
        Require(((IDictionary)Get(f.destination, "authoredAudioPlaybackEmitters")).Count == 0
            && ((IDictionary)Member(f.delivery, "emitters")).Count == 0 && f.sender.Count == 0,
            "899-terminal-real-tables-and-outbox-empty");
        int posts = f.posted.Count;
        Ack(f.host, f.firstAck, 2); RelayEndAdvance(f); RelayEndAdvance(f);
        Require(f.received.Count == 64 + count && f.posted.Count == posts,
            "899-repeat-pump-and-ack-no-second-end-or-post");
        foreach (GameObject target in f.objects.Values)
            Require(RelayEndObjectCount(AkSoundEngine.stopped, target) == 1
                && RelayEndObjectCount(AkSoundEngine.unregistered, target) == 1,
                "899-repeat-native-cleanup-still-once");
    }

    private const string SpatialImpact = "Play_WPN_duelingpistol_impact_01";
    private static byte[] AudioDatagram(UdpClient from, UdpClient to, byte[] packet)
    {
        to.Client.ReceiveTimeout = 2000;
        from.Send(packet, packet.Length, (IPEndPoint)to.Client.LocalEndPoint);
        IPEndPoint sender = null;
        byte[] received = to.Receive(ref sender);
        Require(sender.Equals(from.Client.LocalEndPoint), "actual loopback sender");
        return received;
    }

    private static void RegisterRelayEndTests()
    {
        foreach (bool relay in new[] { false, true })
        {
            bool uplink = relay;
            Test("1913-moving-boundary-" + (uplink ? "relay" : "host"), delegate {
                var f = RelayEndConnect(false); Set(f.destination, "mySlot", (byte)2);
                var listener = new GameObject("receiving primary listener");
                listener.transform.position = new Vector3(961 / 16f, 0, 0);
                f.host.FixtureListener(2, (int)(16 * listener.transform.position.x), 0, f.now);
                // Two pixels of ordinary inward motion before the next 20 Hz pose reaches the host.
                // Only the receiver knows this transform; the gun remains at the origin.
                listener.transform.position = new Vector3(listener.transform.position.x - 2 / 16f, 0, 0);
                if (uplink)
                    RelayEndUplink(f, ResidualGunPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.Event,
                        1, 15, 77, 1, 1, 101, 102, "s1:g15:t1", SpatialImpact));
                else
                {
                    EtgMultiplayer.EtgMultiplayerPlugin.Instance = f.host;
                    AkSoundEngine.PostEvent(SpatialImpact, ResidualLocalGun(15).gun.gameObject);
                }
                f.now += .02f; RelayEndAdvance(f);
                Require(f.posted.Count == 1 && f.posted[0] == SpatialImpact, "in-range moving receiver got the event");
                Require(listener.transform.position.x - f.postTargets[0].transform.position.x == 959 / 16f,
                    "actual listener is inside 60 before the next pose");
            });
        }
        Test("1913-loopback-source-host-mixed-receivers-end", delegate {
            using (var hostSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            using (var sourceSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            using (var nearSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            using (var farSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                var f = ResidualLocalUplink(1, 15); var near = Client(); Set(near, "mySlot", (byte)2);
                var devices = new[] { hostSocket, sourceSocket, nearSocket, farSocket };
                var incoming = new int[4];
                f.host.fixtureDatagram = delegate(byte[] packet, EtgMultiplayer.PeerHandle peer) {
                    var frame = ResidualRead(packet);
                    if (EtgMultiplayer.AuthoredAudioDeliveryWire.IsDelivery(frame.Kind)) incoming[peer.id]++;
                    return AudioDatagram(hostSocket, devices[peer.id], packet);
                };
                f.source.fixtureDatagram = (packet, peer) => AudioDatagram(sourceSocket, hostSocket, packet);
                near.fixtureDatagram = (packet, peer) => AudioDatagram(nearSocket, hostSocket, packet);
                f.host.FixturePeer(2, false); f.host.FixturePeer(3, false);
                Pump(f.host, 0);
                foreach (byte[] open in f.host.fixtureSent)
                {
                    ulong stream = ResidualRead(open).Stream;
                    if (stream == ResidualPeerStream(f.host, 2)) { Feed(near, open); Ack(f.host, near.fixtureSent[0], 2); near.fixtureSent.Clear(); }
                    else Ack(f.host, ResidualAckPacket(stream), stream == ResidualPeerStream(f.host, 1) ? 1 : 3);
                }
                f.host.fixtureSent.Clear();
                f.host.FixtureListener(2, 32, 48, 1); f.host.FixtureListener(3, 2000, 48, 1);
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = f.source;
                f.local.gun.transform.position = new Vector3(2, 3, -400);
                AkSoundEngine.PostEvent(SpatialImpact, f.local.gun.gameObject);
                for (int step = 0; step < 2; step++)
                {
                    if (step == 1) { f.local.gun.CurrentOwner = null; f.host.FixtureListener(2, 2000, 48, 1); }
                    float now = 1f + step * .1f; Pump(f.source, now);
                    Require(f.source.fixtureSent.Count == 1, "one physical uplink");
                    ResidualUplinkExchange(f, now); Pump(f.host, now);
                    Console.WriteLine("1913-loopback {0}: received source={1} near={2} far={3}", step == 0 ? "impact" : "through End", incoming[1], incoming[2], incoming[3]);
                    Require(incoming[1] == 0 && incoming[3] == 0 && incoming[2] == step + 1
                        && f.host.fixtureSent.Count == 1, "actual destination of downlink");
                    var down = ResidualRead(f.host.fixtureSent[0]);
                    Require(down.Kind == (step == 0 ? EtgMultiplayer.AuthoredAudioDeliveryWire.Event : EtgMultiplayer.AuthoredAudioDeliveryWire.End)
                        && down.Site == 5 && down.Name == SpatialImpact && down.X == 2 && down.Y == 3 && down.Z == -400);
                    Feed(near, f.host.fixtureSent[0]); Ack(f.host, near.fixtureSent[0], 2); Pump(near, now);
                    if (step == 0) Require(AkSoundEngine.lastName == SpatialImpact && AkSoundEngine.lastEmitter.transform.position.z == -400);
                    near.fixtureSent.Clear(); f.host.fixtureSent.Clear();
                }
                Require(f.hostPosts.Count == 1 && f.hostPosts[0] == SpatialImpact
                    && ((IDictionary)Get(near, "authoredAudioPlaybackEmitters")).Count == 0);
            }
        });
        foreach (string mode in new[] { "outer-pixel", "boundary", "vertical-margin", "far-x", "far-y", "stale", "absent", "floor", "binding", "no-footprint" })
        {
            string sample = mode;
            Test("1913-host-impact-" + sample, delegate {
                var host = New(); host.FixturePeer(1, false);
                var client = Client(); Set(client, "mySlot", (byte)1); Open(host, client);
                var local = ResidualLocalGun(15);
                local.gun.transform.position = new Vector3(2, 3, -400);
                // 961 px is beyond the bank endpoint, but still inside the network uncertainty band.
                // On Y, 50 units project to 70.71 (within the band); 51 project to 72.12 (outside).
                bool vertical = sample == "vertical-margin" || sample == "far-y";
                int dx = vertical ? 0 : sample == "boundary" ? 960 : sample == "outer-pixel" ? 961 : 72 * 16;
                int dy = vertical ? (sample == "far-y" ? 51 : 50) * 16 : 0;
                if (sample != "absent") host.FixtureListener(1, 32 + dx, 48 + dy, sample == "stale" ? .749f : .75f,
                    sample != "no-footprint", (ushort)(sample == "floor" ? 3 : 2), (uint)(sample == "binding" ? 2 : 1));
                AkSoundEngine.ResetPlaybackFixture();
                AkSoundEngine.PostEvent(SpatialImpact, local.gun.gameObject);
                Pump(host, 1);
                bool far = sample == "far-x" || sample == "far-y";
                Require(host.fixtureSent.Count == (far ? 0 : 1) && Outbox(host, 1) == (far ? 0 : 1), "per-target delivery");
                Require(((IDictionary)Get(host, "authoredAudioGunEmitterIds")).Count == (far ? 0 : 1)
                    && ((IDictionary)Member(RelayEndDelivery(host, 1), "emitters")).Count == (far ? 0 : 1), "no phantom lease");
                if (!far)
                {
                    Feed(client, host.fixtureSent[0]); Ack(host, client.fixtureSent[0], 1); Pump(client, 1);
                    Require(Inbox(client) == 0 && AkSoundEngine.lastName == SpatialImpact && AkSoundEngine.positions.Count == 1
                        && AkSoundEngine.positions[0][0] == 2 && AkSoundEngine.positions[0][1] == 3
                        && AkSoundEngine.positions[0][2] == 3 && AkSoundEngine.lastEmitter != local.gun.gameObject, "received projected post");
                }
                Require(AkSoundEngine.calls == (far ? 1 : 2), "source post unchanged");
            });
        }
        Test("1913-relay-mixed-listeners-position-and-end", delegate {
            var f = RelayEndConnect(true); Set(f.destination, "mySlot", (byte)2); Set(f.third, "mySlot", (byte)3);
            f.host.FixtureListener(2, 0, 0, 1); f.host.FixtureListener(3, 0, 51 * 16, 1);
            var frame = ResidualBuildFrame(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 5, 1, 15,
                77, 1, 1, 101, 102, "s1:g15:t1", SpatialImpact);
            RelayEndUplink(f, ResidualEncode(frame)); RelayEndAdvance(f);
            Require(f.received.Count == 1 && f.thirdReceived.Count == 0 && f.posted.Count == 1 && f.posted[0] == SpatialImpact,
                "only near receiver hears the fixture post");
            Require(Outbox(f.host, 1) == 0 && ((IDictionary)Member(RelayEndDelivery(f.host, 3), "emitters")).Count == 0,
                "no return to source or lease for far peer");
            // The original listener moved away, and the peer which never had this lease moved in.
            f.host.FixtureListener(2, 2000, 0, 1); f.host.FixtureListener(3, 0, 0, 1);
            frame.Sequence++; frame.Kind = EtgMultiplayer.AuthoredAudioDeliveryWire.Position; frame.X = 7;
            RelayEndUplink(f, ResidualEncode(frame)); RelayEndAdvance(f);
            frame.Sequence++; frame.Kind = EtgMultiplayer.AuthoredAudioDeliveryWire.End;
            RelayEndUplink(f, ResidualEncode(frame)); RelayEndAdvance(f);
            Require(f.received.Count == 3 && f.received[1].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Position
                && f.received[2].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End && f.received[0].EmitterLease == f.received[2].EmitterLease
                && f.posted.Count == 1 && f.postTargets[0].destroyed && f.thirdReceived.Count == 0 && Outbox(f.host, 1) == 0,
                "existing lease retired without a second post or new lifetime on the untouched receiver");
        });
        Test("1913-relay-unknown-listener-and-exempt-events", delegate {
            var f = RelayEndConnect(true); Set(f.destination, "mySlot", (byte)2); Set(f.third, "mySlot", (byte)3);
            f.host.FixtureListener(2, 2000, 0, 1); // slot 3 has no pose
            var frame = ResidualBuildFrame(EtgMultiplayer.AuthoredAudioDeliveryWire.Event, 5, 1, 15,
                77, 1, 1, 101, 102, "s1:g15:t1", SpatialImpact);
            RelayEndUplink(f, ResidualEncode(frame)); RelayEndAdvance(f);
            Require(f.received.Count == 0 && f.thirdReceived.Count == 1 && f.thirdReceived[0].Name == SpatialImpact);
            foreach (string name in new[] { "Play_WPN_gun_shot_01", "Play_WPN_cerebralbore_loop_01", "Stop_WPN_Gun_Shot_01", ResidualLower, ResidualStop })
            {
                frame.Sequence++; frame.CaptureSequence++; frame.Name = name;
                frame.Site = (byte)(name == ResidualLower || name == ResidualStop ? 6 : 5);
                RelayEndUplink(f, ResidualEncode(frame)); RelayEndAdvance(f);
                Require(f.posted[f.posted.Count - 1] == name && f.thirdReceived[f.thirdReceived.Count - 1].Name == name,
                    "exempt event reached both receivers");
            }
            Require(Outbox(f.host, 1) == 0 && f.posted.Count == 5 && f.thirdReceived.Count == 6);
        });
        Test("899-relay-gun-end-after-ack-hole", delegate {
            RelayEndFixture f = RelayEndPressure(false, true, 1);
            RelayEndRetireSource(f);
            Require(f.thirdReceived.Count == 65 && f.thirdReceived[64].Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End
                && f.thirdReceived[64].EmitterLease == f.thirdReceived[63].EmitterLease
                && ((IDictionary)Get(f.third, "authoredAudioPlaybackEmitters")).Count == 0,
                "899-unfull-third-immediate-real-end");
            Ack(f.host, f.firstAck, 2); RelayEndAdvance(f);
            RelayEndAssertEnds(f, 1, "899-end-delivered-after-ack");
            Require(f.pendingAtRetirement == 1 && f.retiredFramesWereEnd,
                "899-full-retirement-preserved-end-in-existing-lifecycle");
        });
        Test("899-relay-duck-upgraded-end-after-ack-hole", delegate {
            RelayEndFixture f = RelayEndPressure(true, false, 1);
            RelayEndRetireSource(f);
            Ack(f.host, f.firstAck, 2); RelayEndAdvance(f);
            RelayEndAssertEnds(f, 1, "899-duck-end-delivered-after-ack");
            Require(f.posted.Count == 65 && f.posted[64] == ResidualStop
                && object.ReferenceEquals(f.postTargets[64], GameManager.Instance.gameObject),
                "899-duck-native-recovery-stop-name-once");
            Require(f.pendingAtRetirement == 1 && f.retiredFramesWereEnd,
                "899-duck-full-retirement-preserved-end");
        });
        Test("899-control-normal-uplink-end-through-pressure", delegate {
            RelayEndFixture f = RelayEndPressure(false, false, 1);
            RelayEndUplink(f, ResidualGunPacket(EtgMultiplayer.AuthoredAudioDeliveryWire.End,
                1, 15, 77UL, 65UL, 64UL, 101UL, 102UL, "s1:g15:t1", "Play_WPN_relay_64"));
            RelayEndAdvance(f);
            Require(f.received.Count == 64 && ((IDictionary)Get(f.host, "authoredAudioUplinks")).Count == 1,
                "899-normal-end-waits-with-live-source");
            Ack(f.host, f.firstAck, 2); RelayEndAdvance(f);
            RelayEndAssertEnds(f, 1, "899-normal-uplink-end-delivered");
            Require(((IDictionary)Get(f.host, "authoredAudioUplinks")).Count == 1
                && object.ReferenceEquals(f.host.FixtureConnection(1), f.sourceConnection)
                && ((IDictionary)Get(f.host, "authoredAudioRelayLeases")).Count == 0
                && ((ICollection)Member(f.delivery, "lifecycle")).Count == 0,
                "899-normal-end-no-source-retirement-or-lifecycle-enrollment");
        });
        Test("899-control-two-owned-leases-end-each-once", delegate {
            RelayEndFixture f = RelayEndPressure(false, false, 2);
            Require(f.last["s1:g15:t1"].EmitterLease != f.last["s1:g38:t2"].EmitterLease
                && f.last["s1:g15:t1"].OwnerLease != f.last["s1:g38:t2"].OwnerLease,
                "899-two-concrete-owner-and-emitter-identities");
            RelayEndRetireSource(f);
            Ack(f.host, f.firstAck, 2); RelayEndAdvance(f);
            RelayEndAssertEnds(f, 2, "899-two-leases-real-end-delivery");
            Require(f.received[64].Guid != f.received[65].Guid && f.pendingAtRetirement == 2
                && f.retiredFramesWereEnd, "899-each-retired-lease-queued-and-ended-once");
        });
        Test("899-control-floor-and-scope-clear-old-pending-end", delegate {
            for (int scope = 0; scope < 2; scope++)
            {
                RelayEndFixture f = RelayEndPressure(false, false, 1);
                RelayEndRetireSource(f);
                if (scope == 0) { Set(f.host, "hostFloorCounter", 3); Set(f.destination, "myFloor", 3); }
                else
                {
                    Guid wire = Guid.NewGuid(); Set(f.host, "wireSessionId", wire); Set(f.destination, "wireSessionId", wire);
                }
                Pump(f.host, f.now);
                object fresh = RelayEndDelivery(f.host, 2);
                EtgMultiplayer.AuthoredAudioDeliverySender sender =
                    (EtgMultiplayer.AuthoredAudioDeliverySender)Member(fresh, "sender");
                Require(!object.ReferenceEquals(fresh, f.delivery) && sender.Stream != f.stream
                    && sender.Count == 0 && ((ICollection)Member(fresh, "lifecycle")).Count == 0
                    && ((IDictionary)Member(fresh, "emitters")).Count == 0,
                    "899-changed-scope-actually-replaced-pending-owner");
                byte[] open = null;
                foreach (byte[] packet in f.host.fixtureSent)
                    if (ResidualRead(packet).Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Open
                        && ResidualRead(packet).Stream == sender.Stream) open = packet;
                Require(open != null, "899-changed-scope-real-new-open");
                Feed(f.destination, open); Ack(f.host, f.destination.fixtureSent[0], 2);
                f.destination.fixtureSent.Clear(); f.host.fixtureSent.Clear();
                Ack(f.host, f.firstAck, 2); Pump(f.host, f.now); Pump(f.destination, f.now);
                Require(ResidualDeliveryFrames(f.host).Count == 0 && sender.Count == 0
                    && ((IDictionary)Get(f.destination, "authoredAudioPlaybackEmitters")).Count == 0,
                    "899-new-stream-no-old-terminal-leak");
            }
        });
        Test("899-control-destination-disconnect-discards-pending-end", delegate {
            RelayEndFixture f = RelayEndPressure(false, false, 1);
            RelayEndRetireSource(f);
            f.host.FixtureDropPeer(2); Pump(f.host, f.now);
            Require(((IDictionary)Get(f.host, "authoredAudioPeers")).Count == 0
                && !((IDictionary)Get(f.host, "peers")).Contains(new EtgMultiplayer.PeerHandle { id = 2 }),
                "899-destination-actual-connection-and-delivery-discarded");
            f.host.FixturePeer(2, true); Pump(f.host, f.now);
            object fresh = RelayEndDelivery(f.host, 2);
            EtgMultiplayer.AuthoredAudioDeliverySender sender =
                (EtgMultiplayer.AuthoredAudioDeliverySender)Member(fresh, "sender");
            Require(!object.ReferenceEquals(f.host.FixtureConnection(2), f.destinationConnection)
                && !object.ReferenceEquals(fresh, f.delivery) && sender.Stream != f.stream
                && sender.Count == 0 && ((ICollection)Member(fresh, "lifecycle")).Count == 0,
                "899-reconnected-destination-no-old-pending-end");
            Require(ResidualDeliveryFrames(f.host).Count == 0, "899-disconnected-destination-no-terminal-packet");
        });
    }
}
