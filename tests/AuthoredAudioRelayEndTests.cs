using System;
using System.Collections;
using System.Collections.Generic;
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

    private static void RegisterRelayEndTests()
    {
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
