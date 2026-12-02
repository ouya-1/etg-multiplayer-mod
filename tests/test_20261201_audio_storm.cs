using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public static partial class AkSoundEngine
{
    public static readonly Dictionary<GameObject, uint> audio20261201Playing = new Dictionary<GameObject, uint>();
    public static int audio20261201Queries;
    public static AKRESULT audio20261201QueryResult = AKRESULT.AK_Success;

    public static AKRESULT GetPlayingIDsFromGameObject(GameObject emitter, ref uint count, uint[] ids)
    {
        audio20261201Queries++;
        if (!audio20261201Playing.TryGetValue(emitter, out count)) count = 1;
        return audio20261201QueryResult;
    }
}

public static class AudioStorm20261201
{
    public static int Main(string[] args)
    {
        int existing = AudioCaptureTests.Main(args);
        int storm = AudioCaptureTests.RunAudioStorm20261201();
        int hotPath = AudioCaptureTests.RunAudioHotPath2097(Array.IndexOf(args, "-audio-hot-path-baseline") >= 0);
        return existing == 0 && storm == 0 && hotPath == 0 ? 0 : 1;
    }
}

public static partial class AudioCaptureTests
{
    private static int AudioAckDelayModel(float deliveryDelay, float ackDelay, int count)
    {
        var sender = new AuthoredAudioDeliverySender(2075UL, ResidualRevision);
        var inbox = new AuthoredAudioDeliveryInbox();
        var deliveries = new Queue<KeyValuePair<float, byte[]>>();
        var acknowledgements = new Queue<KeyValuePair<float, byte[]>>();
        var firstPackets = new Dictionary<ulong, byte[]>();
        var admitted = new List<ulong>();
        byte[] packet, ack; ulong sequence;
        Require(sender.TryBorrowSend(-1f, out sequence, out packet));
        sender.Sent(sequence, -1f, true);
        Require(inbox.Receive(packet, ResidualRevision, out ack) && sender.Acknowledge(2075UL, 0UL));
        for (int index = 0; index < count; index++)
        {
            byte kind = index == 0 ? AuthoredAudioDeliveryWire.Event
                : index == count - 1 ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;
            Require(sender.EnqueueOwned(ResidualGunPacket(kind, 1, 149, 2075UL, sender.NextSequence,
                1UL, 1UL, 1UL, "s1:g149:t1", "Play_WPN_loop")));
        }
        if (count == AuthoredAudioDeliverySender.Capacity) Require(!sender.CanEnqueue);
        int transmissions = 0;
        for (int tick = 0; tick <= 300; tick++)
        {
            float now = tick / 100f;
            while (deliveries.Count > 0 && deliveries.Peek().Key <= now)
            {
                packet = deliveries.Dequeue().Value;
                int previousCount = inbox.Count;
                Require(inbox.Receive(packet, ResidualRevision, out ack), "model-in-order-delivery-and-duplicates-accepted");
                if (inbox.Count != previousCount) admitted.Add(ResidualRead(packet).Sequence);
                acknowledgements.Enqueue(new KeyValuePair<float, byte[]>(now + 0.05f + ackDelay, ack));
            }
            while (acknowledgements.Count > 0 && acknowledgements.Peek().Key <= now)
            {
                AuthoredAudioDeliveryWire.Frame receivedAck = ResidualRead(acknowledgements.Dequeue().Value);
                sender.Acknowledge(receivedAck.Stream, receivedAck.Sequence);
            }
            for (int budget = 0; budget < 8; budget++)
            {
                if (!sender.TryBorrowSend(now, out sequence, out packet)) break;
                byte[] original;
                if (firstPackets.TryGetValue(sequence, out original))
                    Require(ReferenceEquals(original, packet), "model-retry-borrows-identical-packet");
                else firstPackets.Add(sequence, packet);
                deliveries.Enqueue(new KeyValuePair<float, byte[]>(now + 0.05f + deliveryDelay, packet));
                sender.Sent(sequence, now, true);
                transmissions++;
            }
        }
        Require(sender.Count == 0 && sender.CanEnqueue && deliveries.Count == 0 && acknowledgements.Count == 0,
            "model-timely-ack-drains-sender-and-network-queues");
        Require(inbox.Count == count && admitted.Count == count, "model-ack-certifies-storage-before-any-playback");
        for (int index = 0; index < count; index++)
        {
            Require(admitted[index] == (ulong)index + 1 && inbox.TryBorrowHead(out packet), "model-event-position-end-order");
            Require(ResidualRead(packet).Kind == (index == 0 ? AuthoredAudioDeliveryWire.Event
                : index == count - 1 ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position));
            Require(inbox.Retire(2075UL, admitted[index]));
        }
        Require(!sender.TryBorrowSend(10f, out sequence, out packet), "model-no-retry-after-ack");
        Console.WriteLine("AUDIO_ACK_MODEL rttMs=100 bfDelayMs=" + (int)(deliveryDelay * 1000f)
            + " ackDelayMs=" + (int)(ackDelay * 1000f) + " unique=" + count + " sends=" + transmissions
            + " retries=" + (transmissions - count) + " pending=0 nativePumpExecution=false");
        return transmissions;
    }

    private static void AudioImmediateReceiptAndPlayback(bool uplink, bool heldPlayback)
    {
        EtgMultiplayerPlugin receiver = uplink ? New() : Client();
        if (uplink) receiver.FixturePeer(1, false);
        else Set(receiver, "mySlot", (byte)2);
        AkSoundEngine.ResetPlaybackFixture();
        int activityQueries = AkSoundEngine.audio20261201Queries;
        Action<byte[]> receive = delegate(byte[] bytes) {
            EtgMultiplayerPlugin.Instance = receiver;
            if (uplink) Invoke(receiver, "HandleAuthoredAudioUplink", bytes, receiver.FixtureConnection(1));
            else Feed(receiver, bytes);
            Require(AkSoundEngine.calls == 0 && AkSoundEngine.registered.Count == 0
                && AkSoundEngine.positions.Count == 0 && AkSoundEngine.switches.Count == 0
                && AkSoundEngine.stopped.Count == 0 && AkSoundEngine.unregistered.Count == 0
                && AkSoundEngine.audio20261201Queries == activityQueries, "receive-only-admits-and-acks-no-wwise");
        };
        var sender = new AuthoredAudioDeliverySender(2077UL, ResidualRevision);
        byte[] packet; ulong sequence;
        Require(sender.TryBorrowSend(0f, out sequence, out packet) && sequence == 0);
        sender.Sent(sequence, 0f, true);
        receive(packet);
        Require(receiver.fixtureSent.Count == 1);
        AuthoredAudioDeliveryWire.Frame ack = ResidualRead(receiver.fixtureSent[0]);
        Require(ack.Kind == AuthoredAudioDeliveryWire.Ack && ack.Stream == sender.Stream && ack.Sequence == 0
            && sender.Acknowledge(ack.Stream, ack.Sequence), "open-ack-before-playback-tick");
        receiver.fixtureSent.Clear();
        AuthoredAudioDeliveryInbox inbox;
        if (uplink)
        {
            object endpoint = ((IDictionary)Get(receiver, "authoredAudioUplinks"))[new PeerHandle { id = 1 }];
            inbox = (AuthoredAudioDeliveryInbox)Member(endpoint, "inbox");
        }
        else inbox = (AuthoredAudioDeliveryInbox)Get(receiver, "authoredAudioInbox");
        const int total = 64;
        Require(AuthoredAudioDeliverySender.Capacity == total);
        for (int index = 1; index <= total; index++)
        {
            AuthoredAudioDeliveryWire.Frame frame = ResidualBuildFrame(AuthoredAudioDeliveryWire.Event, 5,
                1, 149, sender.Stream, sender.NextSequence, (ulong)index, 1UL, heldPlayback ? 1UL : (ulong)index,
                "s1:g149:t1", "Play_WPN_review2076_" + index);
            frame.X = index;
            Require(sender.EnqueueOwned(ResidualEncode(frame)));
        }
        Require(sender.Count == total && !sender.CanEnqueue);
        for (int index = 1; index <= total; index++)
        {
            Require(sender.TryBorrowSend(1f, out sequence, out packet) && sequence == (ulong)index);
            sender.Sent(sequence, 1f, true);
            receive(packet);
            Require(receiver.fixtureSent.Count == index && inbox.Count == index, "one-ack-per-admitted-frame-before-playback");
            ack = ResidualRead(receiver.fixtureSent[index - 1]);
            Require(ack.Kind == AuthoredAudioDeliveryWire.Ack && ack.Stream == sender.Stream && ack.Sequence == sequence
                && sender.Acknowledge(ack.Stream, ack.Sequence), "receive-ack-identifies-exact-sent-frame");
            Require(sender.Count == total - index, "immediate-ack-releases-sender-window");
        }
        Require(inbox.Count == total && sender.Count == 0 && sender.CanEnqueue);
        Require(!sender.TryBorrowSend(1.3f, out sequence, out packet), "received-backlog-does-not-retransmit-at-250ms");
        receiver.fixtureSent.Clear();
        int mainBudget = (int)Plugin.GetField("AuthoredAudioPlaybackBudget",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetRawConstantValue();
        int holdBudget = (int)Plugin.GetField("AuthoredAudioPlaybackHoldBudget",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetRawConstantValue();
        Require(mainBudget == 32 && holdBudget == 8, "actual-product-playback-budgets");
        string tickMethod = uplink ? "TickAuthoredAudioUplinkEndpoints" : "TickAuthoredAudioPlayback";
        if (heldPlayback)
        {
            AkSoundEngine.registerResult = AKRESULT.AK_Fail;
            try
            {
                int attempts = 0;
                while (inbox.Count > 0 && attempts++ < 128) Invoke(receiver, tickMethod);
                Require(inbox.Count == 0 && Held(receiver) == total && AkSoundEngine.calls == 0,
                    "native-refusal-moves-valid-events-to-production-hold-without-posting");
            }
            finally { AkSoundEngine.ResetPlaybackFixture(); }
        }
        var posts = new List<string>();
        int perTick = uplink || heldPlayback ? holdBudget : mainBudget;
        AkSoundEngine.during = delegate { posts.Add(AkSoundEngine.lastName); };
        try
        {
            for (int processed = 0; processed < total; processed += perTick)
            {
                Time.realtimeSinceStartup = 2f + processed / 100f;
                int callsBefore = AkSoundEngine.calls;
                Invoke(receiver, tickMethod);
                int applied = Math.Min(perTick, total - processed);
                Require(AkSoundEngine.calls - callsBefore == applied && posts.Count == processed + applied,
                    "playback-tick-respects-production-budget");
                Require(inbox.Count == (heldPlayback ? 0 : total - processed - applied)
                    && Held(receiver) == (heldPlayback ? total - processed - applied : 0),
                    "unplayed-events-remain-queued-for-next-tick");
                Require(receiver.fixtureSent.Count == 0 && sender.Count == 0, "playback-does-not-generate-delivery-acks");
            }
            Invoke(receiver, tickMethod);
            Require(AkSoundEngine.calls == total && AkSoundEngine.positions.Count == total
                && AkSoundEngine.registered.Count == (heldPlayback ? 1 : total), "valid-emitters-play-exactly-once");
            for (int index = 0; index < total; index++)
                Require(posts[index] == "Play_WPN_review2076_" + (index + 1), "playback-preserves-received-order");
            Require(!sender.TryBorrowSend(10f, out sequence, out packet), "playback-backlog-never-reopens-acked-window");
        }
        finally { AkSoundEngine.during = null; }
        Console.WriteLine("AUDIO_RECEIVE_BUDGET lane=" + (uplink ? "uplink" : heldPlayback ? "client-held" : "client-inbox")
            + " frames=64 immediateAcks=64 receiveWwiseCalls=0 sends=64 retries=0 perTick=" + perTick
            + " playbackTicks=" + (total / perTick) + " posts=64 nativeUnityExecution=false nativePumpExecution=false");
    }

    public static int RunAudioStorm20261201()
    {
        int previousChecks = checks, previousFailures = failures;
        Test("audio-20261201-enemy-159hz-throttle-deadzone-and-z-jitter", delegate {
            EtgMultiplayerPlugin host, client; byte[] first;
            AIActor owner = LifecycleStart(out host, out client, out first);
            float startX = owner.emitter.transform.position.x;
            float startY = owner.emitter.transform.position.y;
            float previousAt = -1f;
            float previousX = startX;
            int positions = 0;
            for (int step = 1; step <= 1590; step++)
            {
                float now = 1f + step / 159f;
                owner.emitter.transform.position = new Vector3(startX + step / 159f, startY, step % 2 == 0 ? 0.0001f : -0.0001f);
                Pump(host, now);
                foreach (byte[] packet in host.fixtureSent)
                {
                    AuthoredAudioDeliveryWire.Frame frame = ResidualRead(packet);
                    Require(frame.Kind == AuthoredAudioDeliveryWire.Position);
                    Require(now - previousAt >= 0.0999f, "position-10hz");
                    Require(frame.X - previousX >= 0.25f, "xy-deadzone");
                    previousAt = now; previousX = frame.X; positions++;
                    Feed(client, packet);
                }
                host.fixtureSent.Clear(); Pump(client, now);
                foreach (byte[] ack in client.fixtureSent) Ack(host, ack, 1);
                client.fixtureSent.Clear();
            }
            Require(positions > 0 && positions <= 40);
            Console.WriteLine("AUDIO_TRAFFIC frames=1590 positions=" + positions + " ack=" + positions
                + " reduction=" + (100.0 * (1590 - positions) / 1590).ToString("F2") + "% speed=1u/s");
        });
        Test("audio-20261201-exact-deadzone-and-fast-motion-rate", delegate {
            EtgMultiplayerPlugin host, client; byte[] first;
            AIActor owner = LifecycleStart(out host, out client, out first);
            Vector3 start = owner.emitter.transform.position;
            owner.emitter.transform.position = new Vector3(start.x + 0.249f, start.y, start.z + 100f);
            Pump(host, 1.1f); Require(host.fixtureSent.Count == 0);
            owner.emitter.transform.position = new Vector3(start.x + 0.25f, start.y, start.z);
            LifecycleExchange(host, client, 1.21f);
            Require(AkSoundEngine.positions.Count == 2);
            int positions = 0;
            for (int step = 1; step <= 159; step++)
            {
                float now = 1.21f + step / 159f;
                owner.emitter.transform.position = new Vector3(start.x + step, start.y, start.z);
                Pump(host, now); positions += host.fixtureSent.Count;
                foreach (byte[] packet in host.fixtureSent) Feed(client, packet);
                host.fixtureSent.Clear(); Pump(client, now);
                foreach (byte[] ack in client.fixtureSent) Ack(host, ack, 1);
                client.fixtureSent.Clear();
            }
            Require(positions >= 8 && positions <= 10);
            Console.WriteLine("AUDIO_FAST frames=159 positions=" + positions + " speed=159u/s");
        });
        Test("audio-20261201-dormant-wakes-on-event-and-preserves-end", delegate {
            EtgMultiplayerPlugin host, client; byte[] first;
            AIActor owner = LifecycleStart(out host, out client, out first);
            Vector3 start = owner.emitter.transform.position;
            AkSoundEngine.audio20261201Playing[owner.emitter] = 0;
            int queries = AkSoundEngine.audio20261201Queries;
            owner.emitter.transform.position = new Vector3(start.x + 5f, start.y, start.z);
            Pump(host, 2.1f); Require(host.fixtureSent.Count == 0);
            for (int step = 1; step <= 1590; step++) Pump(host, 2.1f + step / 159f);
            Require(host.fixtureSent.Count == 0 && AkSoundEngine.audio20261201Queries == queries + 1);
            Require(LiveEmitters(client) == 1 && AkSoundEngine.stopped.Count == 0);
            AkSoundEngine.audio20261201Playing.Remove(owner.emitter);
            EtgMultiplayerPlugin.Instance = host; Play(owner, 3);
            LifecycleExchange(host, client, 13f);
            owner.emitter.transform.position = new Vector3(start.x + 6f, start.y, start.z);
            Pump(host, 13.11f);
            Require(host.fixtureSent.Count == 1 && host.fixtureSent[0][8] == AuthoredAudioDeliveryWire.Position);
            host.fixtureSent.Clear(); host.FixtureRemoveEnemy(10); Pump(host, 13.12f);
            Require(host.fixtureSent.Count == 1 && host.fixtureSent[0][8] == AuthoredAudioDeliveryWire.End);
        });
        Test("audio-20261201-query-failure-does-not-silence-live-loop", delegate {
            EtgMultiplayerPlugin host, client; byte[] first;
            AIActor owner = LifecycleStart(out host, out client, out first);
            AkSoundEngine.audio20261201QueryResult = AKRESULT.AK_Fail;
            try
            {
                owner.emitter.transform.position = new Vector3(100f, 100f, 0f);
                Pump(host, 2.1f);
                Require(host.fixtureSent.Count == 1 && host.fixtureSent[0][8] == AuthoredAudioDeliveryWire.Position);
            }
            finally { AkSoundEngine.audio20261201QueryResult = AKRESULT.AK_Success; }
        });
        Test("audio-20261201-host-gun-and-uplink-dormancy", delegate {
            foreach (bool uplink in new[] { false, true })
            {
                ResidualUplinkFixture relay = uplink ? ResidualLocalUplink(1, 15) : null;
                EtgMultiplayerPlugin host = uplink ? relay.source : New();
                ResidualGunFixture local = uplink ? relay.local : ResidualLocalGun(15);
                if (!uplink) { host.FixturePeer(1, false); ResidualOpenPeerLinks(host, 1); }
                EtgMultiplayerPlugin.Instance = host;
                AkSoundEngine.PostEvent("Play_WPN_audio20261201", local.gun.gameObject);
                Pump(host, 1f);
                Require(ResidualDeliveryFrames(host).Count == 1);
                if (uplink) ResidualUplinkExchange(relay, 1f);
                else
                {
                    AuthoredAudioDeliveryWire.Frame frame = ResidualRead(host.fixtureSent[0]);
                    frame.Kind = AuthoredAudioDeliveryWire.Ack;
                    Ack(host, ResidualEncode(frame), 1); host.fixtureSent.Clear();
                }
                local.gun.transform.position = new Vector3(0.2f, 0f, 90f); Pump(host, 1.01f);
                Require(host.fixtureSent.Count == 0);
                local.gun.transform.position = new Vector3(1f, 0f, 0f); Pump(host, 1.12f);
                Require(host.fixtureSent.Count == 1 && host.fixtureSent[0][8] == AuthoredAudioDeliveryWire.Position);
                if (uplink) ResidualUplinkExchange(relay, 1.12f);
                else
                {
                    AuthoredAudioDeliveryWire.Frame frame = ResidualRead(host.fixtureSent[0]);
                    frame.Kind = AuthoredAudioDeliveryWire.Ack;
                    Ack(host, ResidualEncode(frame), 1); host.fixtureSent.Clear();
                }
                AkSoundEngine.audio20261201Playing[local.gun.gameObject] = 0;
                local.gun.transform.position = new Vector3(3f, 0f, 0f); Pump(host, 2.1f); Pump(host, 4f);
                Require(host.fixtureSent.Count == 0);
                local.gun.CurrentOwner = null; Pump(host, 4.01f);
                Require(host.fixtureSent.Count == 1 && host.fixtureSent[0][8] == AuthoredAudioDeliveryWire.End);
            }
        });
        Test("audio-20261201-packet-reuse-keeps-boundary-ownership", delegate {
            var sender = new AuthoredAudioDeliverySender(123UL, ResidualRevision);
            byte[] packet; ulong sequence;
            Require(sender.TryBorrowSend(0f, out sequence, out packet));
            byte[] firstOpen = packet; sender.Sent(sequence, 0f, true);
            Require(sender.TryBorrowSend(0.3f, out sequence, out packet) && ReferenceEquals(packet, firstOpen));
            Require(sender.Acknowledge(123UL, 0));
            byte[] original = ResidualGunPacket(AuthoredAudioDeliveryWire.Event, 1, 15, 123UL, 1UL, 1UL, 1UL, 1UL, "s1:g15:t1", "Play_audio");
            Require(sender.Enqueue(original));
            original[original.Length - 2] ^= 1;
            Require(sender.TryBorrowSend(1f, out sequence, out packet));
            Require(ResidualRead(packet).Name == "Play_audio");
            byte[] stored = packet; sender.Sent(sequence, 1f, true);
            Require(sender.TryBorrowSend(1.3f, out sequence, out packet) && ReferenceEquals(stored, packet));
            var inbox = new AuthoredAudioDeliveryInbox(); byte[] ack;
            Require(inbox.Receive(firstOpen, ResidualRevision, out ack));
            Require(inbox.Receive(packet, ResidualRevision, out ack));
            Require(inbox.TryBorrowHead(out packet) && !ReferenceEquals(packet, stored));
            byte[] peek = packet;
            Require(inbox.TryBorrowHead(out packet) && ReferenceEquals(packet, peek));
            Require(inbox.TryPeek(out packet) && !ReferenceEquals(packet, peek));
            packet[68] ^= 1;
            Require(inbox.TryBorrowHead(out packet) && packet[68] == stored[68]);
            Require(inbox.Retire(123UL, 1UL));
            Require(inbox.Receive(stored, ResidualRevision, out ack) && inbox.Count == 0);
            Require(sender.Acknowledge(123UL, 1UL));
            byte[] owned = ResidualGunPacket(AuthoredAudioDeliveryWire.End, 1, 15, 123UL, 2UL, 1UL, 1UL, 1UL, "s1:g15:t1", "Play_audio");
            Require(sender.EnqueueOwned(owned));
            Require(sender.TryBorrowSend(2f, out sequence, out packet) && ReferenceEquals(packet, owned));
        });
        Test("audio-review2074-send-clones-open-event-position-end", delegate {
            var sender = new AuthoredAudioDeliverySender(123UL, ResidualRevision);
            byte[] borrowed, copy, secondCopy; ulong sequence;
            Require(sender.TryBorrowSend(0f, out sequence, out borrowed) && sequence == 0);
            Require(sender.TrySend(0f, out sequence, out copy) && !ReferenceEquals(copy, borrowed));
            copy[8] = 255;
            Require(sender.TrySend(0f, out sequence, out secondCopy) && !ReferenceEquals(secondCopy, copy)
                && ResidualRead(secondCopy).Kind == AuthoredAudioDeliveryWire.Open, "open-copy-mutation-isolated");
            sender.Sent(0UL, 0f, true);
            Require(!sender.TrySend(0.1f, out sequence, out copy) && copy == null && sequence == 0);
            Require(sender.TryBorrowSend(0.3f, out sequence, out copy) && ReferenceEquals(copy, borrowed));
            Require(sender.Acknowledge(123UL, 0UL));
            foreach (byte kind in new[] { AuthoredAudioDeliveryWire.Event, AuthoredAudioDeliveryWire.Position, AuthoredAudioDeliveryWire.End })
            {
                ulong expected = sender.NextSequence;
                byte[] owned = ResidualGunPacket(kind, 1, 149, 123UL, expected, 1UL, 1UL, 1UL, "s1:g149:t1", "Play_WPN_loop");
                Require(sender.EnqueueOwned(owned));
                Require(sender.TryBorrowSend(1f, out sequence, out borrowed) && sequence == expected && ReferenceEquals(borrowed, owned));
                Require(sender.TrySend(1f, out sequence, out copy) && sequence == expected && !ReferenceEquals(copy, borrowed));
                copy[8] = 255; copy[68] ^= 1; copy[copy.Length - 2] ^= 1;
                Require(sender.TrySend(1f, out sequence, out secondCopy) && !ReferenceEquals(secondCopy, copy)
                    && AuthoredAudioDeliveryWire.Equal(secondCopy, owned), "delivery-copy-mutation-isolated");
                sender.Sent(sequence, 1f, true);
                Require(sender.TryBorrowSend(1.3f, out sequence, out copy) && ReferenceEquals(copy, owned));
                Require(sender.Acknowledge(123UL, sequence));
            }
            Require(!sender.TrySend(2f, out sequence, out copy) && copy == null && sequence == 0);
            Require(!sender.TryBorrowSend(float.NaN, out sequence, out copy) && copy == null && sequence == 0);
        });
        Test("audio-review2075-ack-before-250ms-avoids-retry", delegate {
            Require(AudioAckDelayModel(0.1f, 0f, 3) == 3);
        });
        Test("audio-review2075-urgent-ack-cuts-deferred-ack-amplification", delegate {
            Require(AudioAckDelayModel(0.35f, 0f, 3) == 6);
            Require(AudioAckDelayModel(0.35f, 0.35f, 3) == 12);
        });
        Test("audio-review2075-urgent-ack-cannot-avoid-long-bf-delay-retries", delegate {
            Require(AudioAckDelayModel(0.7f, 0f, 3) == 12);
        });
        Test("audio-review2075-negative-control-deferred-bf-full-window-drains-without-playback", delegate {
            Console.WriteLine("AUDIO_NEGATIVE_CONTROL deferredBF=700ms timelyACK=true expectedSends=256 unique=64");
            Require(AudioAckDelayModel(0.7f, 0f, AuthoredAudioDeliverySender.Capacity) == 256);
        });
        Test("audio-review2076-timely-bf-and-ack-full-window-no-retry", delegate {
            Require(AudioAckDelayModel(0f, 0f, AuthoredAudioDeliverySender.Capacity) == 64);
        });
        Test("audio-review2076-delivery-receive-acks-64-before-bounded-playback", delegate {
            AudioImmediateReceiptAndPlayback(false, false);
        });
        Test("audio-review2076-uplink-receive-acks-64-before-bounded-playback", delegate {
            AudioImmediateReceiptAndPlayback(true, false);
        });
        Test("audio-review2076-client-held-playback-recovers-eight-per-tick", delegate {
            AudioImmediateReceiptAndPlayback(false, true);
        });
        Test("audio-20261201-event-capture-cannot-reset-position-rate", delegate {
            EtgMultiplayerPlugin host, client; byte[] first;
            AIActor owner = LifecycleStart(out host, out client, out first);
            Vector3 start = owner.emitter.transform.position;
            int positions = 0;
            for (int step = 1; step <= 159; step++)
            {
                float now = 1f + step / 159f;
                EtgMultiplayerPlugin.Instance = host; Play(owner, 3);
                LifecycleExchange(host, client, now);
                owner.emitter.transform.position = new Vector3(start.x + step, start.y, start.z);
                Pump(host, now);
                foreach (byte[] packet in host.fixtureSent)
                {
                    if (packet[8] == AuthoredAudioDeliveryWire.Position) positions++;
                    Feed(client, packet);
                }
                host.fixtureSent.Clear(); Pump(client, now);
                foreach (byte[] ack in client.fixtureSent) Ack(host, ack, 1);
                client.fixtureSent.Clear();
            }
            Require(positions > 0 && positions <= 10);
        });
        Test("audio-20261201-z-only-motion-and-long-loop", delegate {
            EtgMultiplayerPlugin host, client; byte[] first;
            AIActor owner = LifecycleStart(out host, out client, out first);
            Vector3 start = owner.emitter.transform.position;
            for (int step = 1; step <= 159; step++)
            {
                owner.emitter.transform.position = new Vector3(start.x, start.y, start.z + step * 0.001f);
                Pump(host, 1f + step / 159f);
            }
            Require(host.fixtureSent.Count == 0);
            owner.emitter.transform.position = new Vector3(start.x + 1f, start.y, start.z);
            Pump(host, 90f);
            Require(host.fixtureSent.Count == 1 && host.fixtureSent[0][8] == AuthoredAudioDeliveryWire.Position);
        });
        foreach (bool uplink in new[] { false, true })
        foreach (bool stopped in new[] { false, true })
        {
            bool useUplink = uplink, explicitStop = stopped;
            Test("audio-review2074-loop-then-duck-" + (useUplink ? "uplink" : "host")
                + (explicitStop ? "-stop" : "-lower"), delegate {
                ResidualUplinkFixture relay = useUplink ? ResidualLocalUplink(1, 149) : null;
                EtgMultiplayerPlugin source = useUplink ? relay.source : New();
                EtgMultiplayerPlugin client = null;
                if (!useUplink)
                {
                    source.FixturePeer(1, false); client = Client(); Set(client, "mySlot", (byte)1); Open(source, client);
                }
                ResidualGunFixture local = useUplink ? relay.local : ResidualLocalGun(149);
                AkSoundEngine.audio20261201Playing[local.gun.gameObject] = 1;
                AkSoundEngine.audio20261201Playing[local.manager.gameObject] = 0;
                List<string> posts = useUplink ? relay.hostPosts : new List<string>();
                List<GameObject> targets = useUplink ? relay.hostTargets : new List<GameObject>();
                Action<float> deliver = delegate(float now) {
                    if (useUplink) { ResidualUplinkExchange(relay, now); return; }
                    foreach (byte[] packet in source.fixtureSent) Feed(client, packet);
                    source.fixtureSent.Clear();
                    AkSoundEngine.during = delegate { posts.Add(AkSoundEngine.lastName); targets.Add(AkSoundEngine.lastEmitter); };
                    Pump(client, now); AkSoundEngine.during = null;
                    foreach (byte[] ack in client.fixtureSent) Ack(source, ack, 1);
                    client.fixtureSent.Clear();
                };
                EtgMultiplayerPlugin.Instance = source;
                AkSoundEngine.PostEvent("Play_WPN_review2074_loop", local.gun.gameObject); Pump(source, 1f);
                Require(source.fixtureSent.Count == 1);
                AuthoredAudioDeliveryWire.Frame loop = ResidualRead(source.fixtureSent[0]);
                Require(loop.Site == 5 && loop.Kind == AuthoredAudioDeliveryWire.Event);
                deliver(1f);
                EtgMultiplayerPlugin.Instance = source;
                AkSoundEngine.PostEvent(ResidualLower, local.manager.gameObject); Pump(source, 1.01f);
                Require(source.fixtureSent.Count == 1);
                AuthoredAudioDeliveryWire.Frame duck = ResidualRead(source.fixtureSent[0]);
                Require(duck.Site == 6 && duck.Kind == AuthoredAudioDeliveryWire.Event
                    && duck.EmitterLease == loop.EmitterLease && duck.OwnerLease == loop.OwnerLease
                    && duck.Sequence == loop.Sequence + 1, "loop-duck-share-ordered-lease");
                deliver(1.01f);
                if (explicitStop)
                {
                    EtgMultiplayerPlugin.Instance = source;
                    AkSoundEngine.PostEvent(ResidualStop, local.manager.gameObject); Pump(source, 1.02f);
                    Require(source.fixtureSent.Count == 1);
                    AuthoredAudioDeliveryWire.Frame stop = ResidualRead(source.fixtureSent[0]);
                    Require(stop.Site == 6 && stop.Name == ResidualStop && stop.Sequence == duck.Sequence + 1
                        && stop.EmitterLease == loop.EmitterLease, "duck-stop-keeps-shared-order");
                    duck = stop;
                    deliver(1.02f);
                }
                int positions = AkSoundEngine.positions.Count, queries = AkSoundEngine.audio20261201Queries;
                int posted = posts.Count;
                local.gun.transform.position = new Vector3(8f, 13f, 90f); Pump(source, 2.1f);
                Require(source.fixtureSent.Count == 1, "loop-still-tracked-after-duck");
                AuthoredAudioDeliveryWire.Frame moved = ResidualRead(source.fixtureSent[0]);
                Require(moved.Kind == AuthoredAudioDeliveryWire.Position && moved.Site == 5
                    && moved.Name == loop.Name && moved.CaptureSequence == loop.CaptureSequence
                    && moved.OwnerLease == loop.OwnerLease && moved.EmitterLease == loop.EmitterLease
                    && moved.Sequence == duck.Sequence + 1 && moved.X == 8f && moved.Y == 13f && moved.Z == 90f,
                    "position-retains-gun-site-and-capture");
                Require(AkSoundEngine.audio20261201Queries == queries + 1, "gun-activity-polled-after-duck");
                deliver(2.1f);
                Require(posts.Count == posted && AkSoundEngine.positions.Count == positions + 1
                    && targets[0].transform.position.x == 8f && targets[0].transform.position.y == 13f,
                    "loop-position-applied-without-reposting-gun-or-duck");
                float[] projected = AkSoundEngine.positions[AkSoundEngine.positions.Count - 1];
                Require(projected[0] == 8f && projected[1] == 13f && projected[2] == 13f, "gun-position-keeps-native-projection");
                AkSoundEngine.audio20261201Playing[local.gun.gameObject] = 0;
                AkSoundEngine.audio20261201Playing[local.manager.gameObject] = 1;
                local.gun.transform.position = new Vector3(20f, 30f, 0f); Pump(source, 2.7f);
                Require(source.fixtureSent.Count == 0, "manager-music-cannot-keep-idle-gun-tracking");
                queries = AkSoundEngine.audio20261201Queries;
                EtgMultiplayerPlugin.Instance = source;
                string finalDuckName = explicitStop ? ResidualStop : ResidualLower;
                AkSoundEngine.PostEvent(finalDuckName, local.manager.gameObject); Pump(source, 2.71f);
                Require(source.fixtureSent.Count == 1);
                AuthoredAudioDeliveryWire.Frame finalDuck = ResidualRead(source.fixtureSent[0]);
                Require(finalDuck.Site == 6 && finalDuck.Name == finalDuckName && finalDuck.Sequence == moved.Sequence + 1);
                deliver(2.71f);
                for (int step = 1; step <= 159; step++)
                {
                    local.gun.transform.position = new Vector3(20f + step, 30f, 0f);
                    Pump(source, 2.71f + step / 159f);
                    Require(source.fixtureSent.Count == 0, "duck-does-not-wake-idle-gun-position");
                }
                Require(AkSoundEngine.audio20261201Queries == queries);
                local.gun.CurrentOwner = null; Pump(source, 4f);
                Require(source.fixtureSent.Count == 1);
                AuthoredAudioDeliveryWire.Frame end = ResidualRead(source.fixtureSent[0]);
                Require(end.Kind == AuthoredAudioDeliveryWire.End && end.Site == 5 && end.Name == loop.Name
                    && end.Sequence == finalDuck.Sequence + 1 && end.EmitterLease == loop.EmitterLease,
                    "shared-tenure-end-retains-gun-identity-and-order");
                posted = posts.Count;
                deliver(4f);
                Require(posts.Count == posted + (explicitStop ? 0 : 1) && posts[posts.Count - 1] == ResidualStop,
                    "shared-end-recovers-only-missing-duck-stop");
                Pump(source, 5f); Require(source.fixtureSent.Count == 0);
                AkSoundEngine.audio20261201Playing.Remove(local.gun.gameObject);
                AkSoundEngine.audio20261201Playing.Remove(local.manager.gameObject);
            });
            Test("audio-20261201-duck-music-" + (useUplink ? "uplink" : "host")
                + (explicitStop ? "-stopped-end" : "-lowered-end"), delegate {
                ResidualUplinkFixture relay = useUplink ? ResidualLocalUplink(1, 149) : null;
                EtgMultiplayerPlugin source = useUplink ? relay.source : New();
                EtgMultiplayerPlugin client = null;
                if (!useUplink)
                {
                    source.FixturePeer(1, false); client = Client(); Set(client, "mySlot", (byte)1); Open(source, client);
                }
                ResidualGunFixture local = useUplink ? relay.local : ResidualLocalGun(149);
                AkSoundEngine.audio20261201Playing[local.manager.gameObject] = 1;
                List<string> posts = useUplink ? relay.hostPosts : new List<string>();
                Action<float> deliver = delegate(float now) {
                    if (useUplink) { ResidualUplinkExchange(relay, now); return; }
                    foreach (byte[] packet in source.fixtureSent) Feed(client, packet);
                    source.fixtureSent.Clear();
                    AkSoundEngine.during = delegate { posts.Add(AkSoundEngine.lastName); };
                    Pump(client, now); AkSoundEngine.during = null;
                    foreach (byte[] ack in client.fixtureSent) Ack(source, ack, 1);
                    client.fixtureSent.Clear();
                };
                EtgMultiplayerPlugin.Instance = source;
                AkSoundEngine.PostEvent(ResidualLower, local.manager.gameObject); Pump(source, 1f);
                Require(source.fixtureSent.Count == 1);
                AuthoredAudioDeliveryWire.Frame lower = ResidualRead(source.fixtureSent[0]);
                Require(lower.Kind == AuthoredAudioDeliveryWire.Event && lower.Site == 6 && lower.Name == ResidualLower);
                deliver(1f);
                Require(posts.Count == 1 && posts[0] == ResidualLower);
                ulong lastSequence = lower.Sequence;
                if (explicitStop)
                {
                    EtgMultiplayerPlugin.Instance = source;
                    AkSoundEngine.PostEvent(ResidualStop, local.manager.gameObject); Pump(source, 1.1f);
                    Require(source.fixtureSent.Count == 1);
                    AuthoredAudioDeliveryWire.Frame stop = ResidualRead(source.fixtureSent[0]);
                    Require(stop.Kind == AuthoredAudioDeliveryWire.Event && stop.Site == 6 && stop.Name == ResidualStop
                        && stop.Sequence == lastSequence + 1 && stop.EmitterLease == lower.EmitterLease);
                    lastSequence = stop.Sequence;
                    deliver(1.1f); Require(posts.Count == 2 && posts[1] == ResidualStop);
                }
                int queries = AkSoundEngine.audio20261201Queries;
                for (int step = 0; step < 1590; step++)
                {
                    local.gun.transform.position = new Vector3(step, step * 2f, step * 0.001f);
                    Pump(source, 2f + step / 159f);
                    Require(source.fixtureSent.Count == 0, "duck-position-suppressed");
                }
                Require(AkSoundEngine.audio20261201Queries == queries, "duck-does-not-poll-global-music");
                local.gun.CurrentOwner = null; Pump(source, 13f);
                Require(source.fixtureSent.Count == 1);
                AuthoredAudioDeliveryWire.Frame end = ResidualRead(source.fixtureSent[0]);
                Require(end.Kind == AuthoredAudioDeliveryWire.End && end.Site == 6
                    && end.Sequence == lastSequence + 1 && end.EmitterLease == lower.EmitterLease
                    && end.OwnerLease == lower.OwnerLease, "duck-end-preserves-order-and-lease");
                deliver(13f);
                Require(posts.Count == 2 && posts[0] == ResidualLower && posts[1] == ResidualStop,
                    "duck-terminal-recovers-stop-once");
                Pump(source, 14f); Require(source.fixtureSent.Count == 0);
                AkSoundEngine.audio20261201Playing.Remove(local.manager.gameObject);
            });
        }
        Console.WriteLine("AUDIO_20261201_SUMMARY checks=" + (checks - previousChecks) + " failures=" + (failures - previousFailures)
            + " nativeUnityExecution=false");
        return failures == previousFailures ? 0 : 1;
    }
}
