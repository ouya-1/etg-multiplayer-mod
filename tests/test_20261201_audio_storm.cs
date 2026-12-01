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
        return existing == 0 && storm == 0 ? 0 : 1;
    }
}

public static partial class AudioCaptureTests
{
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
            Require(sender.TrySend(0f, out sequence, out packet));
            byte[] firstOpen = packet; sender.Sent(sequence, 0f, true);
            Require(sender.TrySend(0.3f, out sequence, out packet) && ReferenceEquals(packet, firstOpen));
            Require(sender.Acknowledge(123UL, 0));
            byte[] original = ResidualGunPacket(AuthoredAudioDeliveryWire.Event, 1, 15, 123UL, 1UL, 1UL, 1UL, 1UL, "s1:g15:t1", "Play_audio");
            Require(sender.Enqueue(original));
            original[original.Length - 2] ^= 1;
            Require(sender.TrySend(1f, out sequence, out packet));
            Require(ResidualRead(packet).Name == "Play_audio");
            byte[] stored = packet; sender.Sent(sequence, 1f, true);
            Require(sender.TrySend(1.3f, out sequence, out packet) && ReferenceEquals(stored, packet));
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
            Require(sender.TrySend(2f, out sequence, out packet) && ReferenceEquals(packet, owned));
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
