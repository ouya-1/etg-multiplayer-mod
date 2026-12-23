using System;
using System.Collections;
using UnityEngine;

public static partial class AudioCaptureTests
{
    private static AIActor LifecycleStart(out EtgMultiplayer.EtgMultiplayerPlugin h,
        out EtgMultiplayer.EtgMultiplayerPlugin c, out byte[] first)
    {
        h = New(); h.FixturePeer(1, false); c = Client(); Open(h, c);
        var a = AudioOwner(h); Play(a, 3); Pump(h, 1); first = h.fixtureSent[0];
        AkSoundEngine.ResetPlaybackFixture();
        Feed(c, first); Pump(c, 1); Ack(h, c.fixtureSent[0], 1);
        h.fixtureSent.Clear(); c.fixtureSent.Clear();
        return a;
    }
    private static byte[] LifecycleFrame(byte[] first, byte kind, ulong sequence)
    {
        var packet = Changed(first, 24, BitConverter.GetBytes(sequence));
        packet[8] = kind;
        return packet;
    }
    private static int LiveEmitters(EtgMultiplayer.EtgMultiplayerPlugin p)
    { return ((IDictionary)Get(p, "authoredAudioPlaybackEmitters")).Count; }
    private static void LifecycleExchange(EtgMultiplayer.EtgMultiplayerPlugin h,
        EtgMultiplayer.EtgMultiplayerPlugin c, float now)
    {
        Pump(h, now);
        foreach (var packet in h.fixtureSent.ToArray()) Feed(c, packet);
        h.fixtureSent.Clear(); Pump(c, now);
        foreach (var ack in c.fixtureSent.ToArray()) Ack(h, ack, 1);
        c.fixtureSent.Clear();
    }

    private static void RunLifecycleCases()
    {
        Test("lifecycle-move-without-event-updates-native-position-only", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            a.emitter.transform.position = new Vector3(8, -3, 19); Pump(h, 2);
            Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 3);
            Feed(c, h.fixtureSent[0]); Pump(c, 2);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.positions.Count == 2
                && AkSoundEngine.positions[1][0] == 8 && AkSoundEngine.positions[1][2] == -3);
        });
        Test("lifecycle-unchanged-pose-does-not-enqueue", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); Pump(h, 2); Pump(h, 3);
            Require(h.fixtureSent.Count == 0);
        });
        Test("lifecycle-position-follows-older-journal-event", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            a.emitter.transform.position = new Vector3(1, 2, 3); Play(a, 3);
            a.emitter.transform.position = new Vector3(8, 9, 10); Pump(h, 2);
            Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 1
                && BitConverter.ToSingle(h.fixtureSent[0], 68) == 1);
            Feed(c, h.fixtureSent[0]); Pump(c, 2); Ack(h, c.fixtureSent[0], 1);
            h.fixtureSent.Clear(); c.fixtureSent.Clear(); Pump(h, 3);
            Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 3);
            Feed(c, h.fixtureSent[0]); Pump(c, 3);
            Require(AkSoundEngine.positions.Count == 3 && AkSoundEngine.positions[1][0] == 1
                && AkSoundEngine.positions[2][0] == 8 && AkSoundEngine.calls == 3);
        });
        Test("lifecycle-position-waits-through-partial-journal-drain", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            for (int i = 1; i <= 40; i++) {
                a.emitter.transform.position = new Vector3(i, 2, 3); Play(a, 3);
            }
            a.emitter.transform.position = new Vector3(99, 9, 10); Pump(h, 2);
            Require(Outbox(h, 1) == 32 && (int)Member(Get(h, "authoredAudioJournal"), "Count") == 8);
            Pump(h, 2);
            Require(Outbox(h, 1) == 40 && (int)Member(Get(h, "authoredAudioJournal"), "Count") == 0);
            Pump(h, 2); Require(Outbox(h, 1) == 41);
            for (int i = 0; i < 12; i++) Pump(h, 2);
            Require(h.fixtureSent.Count == 41);
            for (int i = 0; i < 40; i++)
                Require(h.fixtureSent[i][8] == 1 && BitConverter.ToSingle(h.fixtureSent[i], 68) == i + 1);
            Require(h.fixtureSent[40][8] == 3 && BitConverter.ToSingle(h.fixtureSent[40], 68) == 99);
            foreach (var packet in h.fixtureSent) Feed(c, packet);
            Pump(c, 2); Pump(c, 2);
            Require(Inbox(c) == 0 && AkSoundEngine.positions.Count == 42
                && AkSoundEngine.positions[41][0] == 99);
        });
        foreach (bool admitted in new[] { true, false }) {
            bool captured = admitted;
            Test("lifecycle-position-waits-for-native-post-" + (captured ? "reserved" : "unreserved"), delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
                var a = LifecycleStart(out h, out c, out first);
                a.emitter.transform.position = new Vector3(1, 2, 3);
                AkSoundEngine.during = delegate {
                    AkSoundEngine.during = null;
                    a.emitter.transform.position = new Vector3(8, 9, 10); Pump(h, 2);
                    Require(h.fixtureSent.Count == 0 && Outbox(h, 1) == 0);
                };
                Play(captured ? a : new AIActor(), 3); Pump(h, 3);
                Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == (captured ? 1 : 3));
            });
        }
        Test("lifecycle-position-waits-for-every-required-peer", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            h.FixturePeer(2, false); Pump(h, 1);
            var peers = (IDictionary)Get(h, "authoredAudioPeers");
            object second = Member(peers[new EtgMultiplayer.PeerHandle { id = 2 }], "sender");
            byte[] packet = Changed(first, 16, BitConverter.GetBytes((ulong)Member(second, "Stream")));
            for (ulong i = 1; i <= 64; i++)
                Require((bool)CoreCall(second, "Enqueue", Changed(packet, 24, BitConverter.GetBytes(i))));
            h.fixtureSent.Clear();
            a.emitter.transform.position = new Vector3(1, 2, 3); Play(a, 3);
            a.emitter.transform.position = new Vector3(8, 9, 10); Pump(h, 2);
            Require(Outbox(h, 1) == 0 && (int)Member(Get(h, "authoredAudioJournal"), "Count") == 1);
            h.FixtureDropPeer(2); h.fixtureSent.Clear(); Pump(h, 3);
            Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 1
                && BitConverter.ToSingle(h.fixtureSent[0], 68) == 1);
        });
        Test("lifecycle-terminal-remains-available-during-native-post", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); h.FixtureRemoveEnemy(10);
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = null; Pump(h, 2);
                Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 4);
            };
            Play(new AIActor(), 3);
            Feed(c, h.fixtureSent[0]); Pump(c, 2);
            Require(LiveEmitters(c) == 0 && AkSoundEngine.stopped.Count == 1);
        });
        foreach (string mode in new[] { "owner-gone", "owner-replaced", "guid", "companion",
            "emitter-disabled", "emitter-reparented", "emitter-destroyed" }) {
            string fault = mode;
            Test("lifecycle-terminal-" + fault, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
                var a = LifecycleStart(out h, out c, out first);
                if (fault == "owner-gone") h.FixtureRemoveEnemy(10);
                if (fault == "owner-replaced") h.FixtureEnemy(10, new AIActor(), 2);
                if (fault == "guid") {
                    var state = ((IDictionary)Get(h, "enemyStates"))[10];
                    state.GetType().GetField("guid").SetValue(state, "other");
                }
                if (fault == "companion") a.CompanionOwner = new object();
                if (fault == "emitter-disabled") a.emitter.FixtureEnable(false);
                if (fault == "emitter-reparented") a.emitter.FixtureSignal("OnTransformParentChanged");
                if (fault == "emitter-destroyed") UnityEngine.Object.Destroy(a.emitter);
                Pump(h, 2);
                Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 4);
                Feed(c, h.fixtureSent[0]); Pump(c, 2);
                Require(AkSoundEngine.calls == 1 && AkSoundEngine.stopped.Count == 1
                    && AkSoundEngine.unregistered.Count == 1 && LiveEmitters(c) == 0 && Inbox(c) == 0);
            });
        }
        Test("lifecycle-pool-reuse-ends-old-before-new-event", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            a.emitter.FixtureEnable(false); a.emitter.FixtureEnable(true);
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = h; Play(a, 3); Pump(h, 2);
            Require(h.fixtureSent.Count == 2 && h.fixtureSent[0][8] == 4 && h.fixtureSent[1][8] == 1);
            Require(BitConverter.ToUInt64(h.fixtureSent[0], 48) != BitConverter.ToUInt64(h.fixtureSent[1], 48));
            int calls = AkSoundEngine.calls;
            Feed(c, h.fixtureSent[0]); Feed(c, h.fixtureSent[1]); Pump(c, 2);
            Require(AkSoundEngine.calls == calls + 1 && AkSoundEngine.stopped.Count == 1 && LiveEmitters(c) == 1);
        });
        Test("lifecycle-lost-terminal-retries-identical-and-duplicate-does-not-stop-twice", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); h.FixtureRemoveEnemy(10); Pump(h, 2);
            Require(h.fixtureSent.Count == 1); var end = (byte[])h.fixtureSent[0].Clone();
            Pump(h, 2.3f); Require(h.fixtureSent.Count == 2
                && Convert.ToBase64String(end) == Convert.ToBase64String(h.fixtureSent[1]));
            Feed(c, end); Pump(c, 3); Feed(c, end); Pump(c, 4);
            Require(AkSoundEngine.stopped.Count == 1 && c.fixtureSent.Count == 2);
            Ack(h, c.fixtureSent[1], 1); Require(Outbox(h, 1) == 0);
        });
        Test("lifecycle-reordered-pose-and-end-recover-in-sequence", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first);
            var pose = LifecycleFrame(first, 3, 2); var end = LifecycleFrame(first, 4, 3);
            Feed(c, end); Require(c.fixtureSent.Count == 0 && Inbox(c) == 0);
            Feed(c, pose); Feed(c, end); Pump(c, 2);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.stopped.Count == 1 && Inbox(c) == 0);
        });
        Test("lifecycle-retired-terminal-conflict-not-acked", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); var end = LifecycleFrame(first, 4, 2);
            Feed(c, end); Pump(c, 2); Require(c.fixtureSent.Count == 1);
            Feed(c, Changed(end, 40, BitConverter.GetBytes(99UL))); Pump(c, 3);
            Require(c.fixtureSent.Count == 1 && AkSoundEngine.stopped.Count == 1);
        });
        Test("lifecycle-position-native-failure-retries-without-repost", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); var pose = LifecycleFrame(first, 3, 2);
            Feed(c, pose); AkSoundEngine.positionResult = AKRESULT.AK_Fail; Pump(c, 2);
            Require(Inbox(c) == 1 && AkSoundEngine.calls == 1);
            AkSoundEngine.positionResult = AKRESULT.AK_Success; Pump(c, 3);
            Require(Inbox(c) == 0 && AkSoundEngine.calls == 1);
        });
        Test("lifecycle-terminal-unregister-failure-retains-cleanup", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first);
            AkSoundEngine.unregisterResult = AKRESULT.AK_Fail;
            Feed(c, LifecycleFrame(first, 4, 2)); Pump(c, 2);
            Require(Inbox(c) == 0 && AkSoundEngine.stopped.Count == 1
                && ((IList)Get(c, "authoredAudioPlaybackCleanup")).Count == 1);
            AkSoundEngine.unregisterResult = AKRESULT.AK_Success; Pump(c, 3);
            Require(((IList)Get(c, "authoredAudioPlaybackCleanup")).Count == 0 && AkSoundEngine.stopped.Count == 1);
        });
        Test("lifecycle-floor-change-fences-old-terminal", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); var end = LifecycleFrame(first, 4, 2);
            Set(c, "myFloor", 3); Pump(c, 2); Feed(c, end); Pump(c, 3);
            Require(LiveEmitters(c) == 0 && AkSoundEngine.stopped.Count == 1 && Inbox(c) == 0);
        });
        Test("lifecycle-revision-from-product-rejects-previous", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first);
            // The generation fence must track the product's single source of truth
            // (the extracted WireProtocol.Revision), never a captured literal.
            byte revision = EtgMultiplayer.AudioFixtureProtocol.Revision;
            Require(revision > 0 && first[7] == revision);
            var pose = LifecycleFrame(first, 3, 2); pose[7] = (byte)(revision - 1); Feed(c, pose);
            Require(c.fixtureSent.Count == 0 && Inbox(c) == 0);
            // Positive control on the same frame shape: the current generation is
            // admitted and acknowledged, so the refusal above is not vacuous.
            var current = LifecycleFrame(first, 3, 2); current[7] = revision; Feed(c, current);
            Require(c.fixtureSent.Count == 1 && Inbox(c) == 1);
        });
        Test("lifecycle-unknown-position-and-end-never-allocate-or-post", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first);
            var unknown = Changed(first, 48, BitConverter.GetBytes(99UL));
            Feed(c, LifecycleFrame(unknown, 3, 2)); Feed(c, LifecycleFrame(unknown, 4, 3)); Pump(c, 2);
            Require(Inbox(c) == 0 && LiveEmitters(c) == 1 && AkSoundEngine.calls == 1
                && AkSoundEngine.registered.Count == 1 && AkSoundEngine.stopped.Count == 0
                && c.fixtureSent.Count == 2);
        });
        Test("lifecycle-shared-emitter-has-distinct-owner-leases", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first); var b = new AIActor { emitter = a.emitter };
            h.FixtureEnemy(11, b, 2); EtgMultiplayer.EtgMultiplayerPlugin.Instance = h; Play(b, 3);
            LifecycleExchange(h, c, 2); Require(LiveEmitters(c) == 2);
            h.FixtureRemoveEnemy(10); LifecycleExchange(h, c, 3);
            Require(LiveEmitters(c) == 1 && AkSoundEngine.stopped.Count == 1);
            b.emitter.transform.position = new Vector3(5, 6, 7); LifecycleExchange(h, c, 4);
            Require(AkSoundEngine.positions[AkSoundEngine.positions.Count - 1][0] == 5
                && AkSoundEngine.stopped.Count == 1 && Inbox(c) == 0);
        });
        Test("lifecycle-budget-fair-scan-thirty-two-and-send-eight", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var actors = new AIActor[40];
            for (int i = 0; i < actors.Length; i++) {
                var a = actors[i] = new AIActor(); h.FixtureEnemy(100 + i, a, 2);
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = h; Play(a, 3); LifecycleExchange(h, c, 1);
            }
            foreach (var a in actors) a.emitter.transform.position = new Vector3(5, 6, 7);
            Pump(h, 2); Require(Outbox(h, 1) == 32 && h.fixtureSent.Count == 8);
            Pump(h, 2); Require(Outbox(h, 1) == 40 && h.fixtureSent.Count == 16);
        });
        Test("lifecycle-emitter-cap-allows-terminal-before-waiting-new-event", delegate {
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            for (int i = 0; i < 128; i++) {
                var a = new AIActor(); h.FixtureEnemy(100 + i, a, 2);
                EtgMultiplayer.EtgMultiplayerPlugin.Instance = h; Play(a, 3); LifecycleExchange(h, c, 1);
            }
            Require(LiveEmitters(c) == 128);
            var next = new AIActor(); h.FixtureEnemy(500, next, 2);
            EtgMultiplayer.EtgMultiplayerPlugin.Instance = h; Play(next, 3); Pump(h, 2);
            Require(h.fixtureSent.Count == 0 && (int)Member(Get(h, "authoredAudioJournal"), "Count") == 1);
            for (int i = 0; i < 128; i++) h.FixtureRemoveEnemy(100 + i);
            for (int i = 0; i < 25; i++) {
                LifecycleExchange(h, c, 3 + i);
                Require(LiveEmitters(c) <= 128);
            }
            Require(LiveEmitters(c) == 1 && (int)Member(Get(h, "authoredAudioJournal"), "Count") == 0
                && Outbox(h, 1) == 0 && Inbox(c) == 0);
        });
        Test("lifecycle-saturated-sender-retains-terminal-until-room", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); object sender = Sender(h);
            for (ulong i = 2; i < 66; i++)
                Require((bool)CoreCall(sender, "Enqueue", Changed(first, 24, BitConverter.GetBytes(i))));
            h.FixtureRemoveEnemy(10); Pump(h, 2); Require(Outbox(h, 1) == 64);
            for (int i = 0; i < 12; i++) LifecycleExchange(h, c, 3 + i);
            Require(Outbox(h, 1) == 0 && LiveEmitters(c) == 0 && AkSoundEngine.stopped.Count == 1);
        });
        Test("lifecycle-sequence-exhaustion-does-not-wrap-or-discard-terminal", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); CoreSet(Sender(h), "nextSequence", ulong.MaxValue);
            h.FixtureRemoveEnemy(10); Pump(h, 2); Pump(h, 3);
            Require(h.fixtureSent.Count == 0);
            CoreSet(Sender(h), "nextSequence", 2UL); Pump(h, 4);
            Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 4);
        });
        Test("lifecycle-invalid-pose-does-not-poison-terminal", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            a.emitter.transform.position = new Vector3(float.NaN, 3, 4); Pump(h, 2);
            Require(h.fixtureSent.Count == 0); h.FixtureRemoveEnemy(10); LifecycleExchange(h, c, 3);
            Require(LiveEmitters(c) == 0 && AkSoundEngine.stopped.Count == 1);
        });
        Test("lifecycle-pending-pose-retry-is-immutable-after-new-movement", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            a.emitter.transform.position = new Vector3(2, 3, 4); Pump(h, 2);
            Require(h.fixtureSent.Count == 1); string original = Convert.ToBase64String(h.fixtureSent[0]);
            a.emitter.transform.position = new Vector3(8, 9, 10); Pump(h, 2.3f);
            Require(h.fixtureSent.Count == 3 && Convert.ToBase64String(h.fixtureSent[1]) == original
                && BitConverter.ToSingle(h.fixtureSent[2], 68) == 8);
        });
        Test("lifecycle-replaced-connection-never-inherits-old-stream-terminal", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            LifecycleStart(out h, out c, out first); h.FixtureRemoveEnemy(10); Pump(h, 2);
            Require(h.fixtureSent.Count == 1); var oldEnd = h.fixtureSent[0]; h.fixtureSent.Clear();
            h.FixturePeer(1, true); Pump(h, 3);
            Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 0);
            Feed(c, h.fixtureSent[0]); c.fixtureSent.Clear(); Feed(c, oldEnd); Pump(c, 3);
            Require(LiveEmitters(c) == 0 && c.fixtureSent.Count == 0
                && (bool)Get(h, "authoredAudioDeliveryNeedsBaseline"));
        });
        Test("lifecycle-host-send-reentry-does-not-duplicate", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
            var a = LifecycleStart(out h, out c, out first);
            a.emitter.transform.position = new Vector3(2, 3, 4);
            h.fixtureDuringSend = delegate { h.fixtureDuringSend = null; Pump(h, 2); };
            Pump(h, 2); Require(h.fixtureSent.Count == 1 && Outbox(h, 1) == 1);
        });
        foreach (string boundary in new[] { "floor", "connection" }) {
            string fault = boundary;
            Test("lifecycle-host-send-fences-" + fault, delegate {
                EtgMultiplayer.EtgMultiplayerPlugin h, c; byte[] first;
                var a = LifecycleStart(out h, out c, out first);
                a.emitter.transform.position = new Vector3(2, 3, 4);
                h.fixtureDuringSend = delegate {
                    h.fixtureDuringSend = null;
                    if (fault == "floor") Set(h, "hostFloorCounter", 3);
                    else h.FixturePeer(1, true);
                    Pump(h, 2);
                };
                Pump(h, 2); Require(h.fixtureSent.Count == 1);
                h.fixtureSent.Clear(); Pump(h, 3);
                Require(h.fixtureSent.Count == 1 && h.fixtureSent[0][8] == 0);
            });
        }
    }
}
