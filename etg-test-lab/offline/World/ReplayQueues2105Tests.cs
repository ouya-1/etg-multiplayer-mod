using System;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;
#if REPLAY_SHRINE_2105
using HarmonyLib;
#endif

internal static class ReplayQueueMetrics2105
{
    internal static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));

    internal static void Report(string label, int samples, int work, long bytes, Stopwatch time)
    {
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "REPLAY_2105 scenario={0} samples={1} work={2} bytes={3} ms={4:F3}", label, samples, work, bytes,
            time.Elapsed.TotalMilliseconds));
    }
}

#if REPLAY_SHRINE_2105
namespace EtgMultiplayer
{
    internal static class ReplayQueues2105Entry
    {
        public static int Main() { return EtgMultiplayerPlugin.TestShrineQueues2105(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static int TestShrineQueues2105()
        {
            Case("shrine-pressure", delegate {
                var plugin = Fresh(true);
                for (int index = 0; index < 25; index++)
                    new ShrineController().transform.position = new Vector3(1f + index, 2f, 0f);
                const int frames = 12000;
                plugin.FindShrine(int.MaxValue);
                UnityEngine.Object.discoveryCalls = 0;
                var watch = new Stopwatch();
                long start = ReplayQueueMetrics2105.Allocated();
                watch.Start();
                for (int frame = 0; frame < frames; frame++)
                {
                    Time.unscaledTime = 100f + frame / 60f;
                    plugin.FindShrine(int.MaxValue);
                }
                watch.Stop();
                int scans = UnityEngine.Object.discoveryCalls;
                ReplayQueueMetrics2105.Report("shrine-miss", frames, scans, ReplayQueueMetrics2105.Allocated() - start, watch);
                if (AccessTools.Field(typeof(EtgMultiplayerPlugin), "shrineScanAgainAt") != null)
                    Check(scans == 396, "60Hz misses do not exceed a scan per two seconds");
            });
            if (AccessTools.Field(typeof(EtgMultiplayerPlugin), "shrineScanAgainAt") != null)
            {
                Case("shrine-inactive-miss-replacement-and-floor-reset", delegate {
                    var plugin = Fresh(true);
                    var first = new ShrineController();
                    int id = ShrineIdOf(first);
                    Check(!first.gameObject.activeInHierarchy && ReferenceEquals(plugin.FindShrine(id), first), "inactive loaded shrine indexed");
                    first.gameObject.scene.isLoaded = false;
                    var late = new ShrineController();
                    Check(plugin.FindShrine(id) == null, "unloaded result evicted and miss cooldown respected");
                    Time.unscaledTime += 2f;
                    Check(ReferenceEquals(plugin.FindShrine(id), late), "late same-position shrine discovered after cooldown");
                    late.destroyed = true;
                    var next = new ShrineController();
                    plugin.RetireShrineWork(false);
                    Check(ReferenceEquals(plugin.FindShrine(id), next), "floor reset clears old objects and miss cooldown");
                });
                Case("shrine-expiry-reopened-only-by-late-state", delegate {
                    var plugin = Fresh(true);
                    var shrine = new ShrineController();
                    int id = ShrineIdOf(shrine);
                    shrine.gameObject.scene.isLoaded = false;
                    byte[] packet = State(id, ShrineRepeatTxn, 0, ShrineVerdict.Spent, ShrineRules.StateFlagSpent, 10);
                    plugin.HandleShrineStatePacket(packet); plugin.DrainShrineReplays();
                    for (int frame = 0; frame < 30; frame++) plugin.DrainShrineReplays();
                    Check(plugin.shrineReplaysDeferred == 1, "refill did not recreate not-due work");
                    Time.unscaledTime += 16f;
                    shrine.gameObject.scene.isLoaded = true;
                    plugin.DrainShrineReplays();
                    Check(ShrineUseCountOf(shrine) == 0, "expired background queue remained dormant");
                    plugin.HandleShrineStatePacket(packet); plugin.DrainShrineReplays();
                    Check(ShrineUseCountOf(shrine) > 0, "late legitimate repeat reopened unattempted state");
                });
            }
            Console.WriteLine("SHRINE-TRANSACTIONS checks=" + checks + " failures=" + failures + " native=fixture");
            return failures == 0 ? 0 : 1;
        }
    }
}
#endif

#if REPLAY_AUDIO_2105
internal static class ReplayQueues2105Entry
{
    public static int Main() { return AudioCaptureTests.TestAudioQueues2105(); }
}

public static partial class AudioCaptureTests
{
    private static byte[] QueueAudio2105(EtgMultiplayer.EtgMultiplayerPlugin client, ulong sequence, string name)
    {
        return EtgMultiplayer.AuthoredAudioDeliveryWire.Encode(new EtgMultiplayer.AuthoredAudioDeliveryWire.Frame {
            Kind = 1, Site = 3, Stream = ((EtgMultiplayer.AuthoredAudioDeliveryInbox)Get(client, "authoredAudioInbox")).Stream,
            Sequence = sequence,
            CaptureSequence = sequence, OwnerLease = 1, EmitterLease = 1, OwnerId = 10, Guid = "resource_10", Name = name
        }, 255);
    }

    internal static int TestAudioQueues2105()
    {
        bool candidate = Field("authoredAudioPlaybackHoldRetries") != null;
        Test("authored-hold-native-refusal-pressure", delegate {
            var host = New(); host.FixturePeer(1, false); var client = Client(); Open(host, client);
            AkSoundEngine.ResetPlaybackFixture(); AkSoundEngine.registered.Capacity = 90000;
            AkSoundEngine.registerResult = AKRESULT.AK_Fail;
            Feed(client, QueueAudio2105(client, 1, "Play_ENM_fixture_loop"));
            var playback = (Action)Delegate.CreateDelegate(typeof(Action), client, Plugin.GetMethod("TickAuthoredAudioPlayback", Private));
            for (int frame = 0; frame < 60; frame++) TickQueue2105(playback, frame / 60f);
            int callsBefore = AkSoundEngine.registered.Count, maximum = 0;
            const int frames = 6000;
            var watch = new Stopwatch();
            long start = ReplayQueueMetrics2105.Allocated();
            watch.Start();
            for (int frame = 0; frame < frames; frame++)
            {
                int before = AkSoundEngine.registered.Count;
                TickQueue2105(playback, 1f + frame / 60f);
                maximum = Math.Max(maximum, AkSoundEngine.registered.Count - before);
            }
            watch.Stop();
            ReplayQueueMetrics2105.Report("audio-refusal", frames, AkSoundEngine.registered.Count - callsBefore,
                ReplayQueueMetrics2105.Allocated() - start, watch);
            Console.WriteLine("REPLAY_2105 audioMaxRegistersPerFrame=" + maximum);
            if (candidate) Require(maximum == 1);
            Require(Held(client) == 1);
            AkSoundEngine.registerResult = AKRESULT.AK_Success;
            TickQueue2105(playback, 104f);
            Require(Held(client) == 0 && AkSoundEngine.calls == 1);
        });
        if (candidate) Test("authored-one-shot-expires-before-following-loop-and-scope-reset", delegate {
            var host = New(); host.FixturePeer(1, false); var client = Client(); Open(host, client);
            AkSoundEngine.ResetPlaybackFixture(); AkSoundEngine.registerResult = AKRESULT.AK_Fail;
            Feed(client, QueueAudio2105(client, 1, "Play_ENM_hurt"));
            Feed(client, QueueAudio2105(client, 2, "Play_ENM_fixture_loop"));
            Feed(client, QueueAudio2105(client, 3, "Play_ENM_death"));
            for (int frame = 0; frame < 450; frame++) Pump(client, 1f + frame / 60f);
            Require(AkSoundEngine.calls == 0 && Held(client) == 1 && Inbox(client) == 0);
            AkSoundEngine.registerResult = AKRESULT.AK_Success;
            Pump(client, 11f);
            Require(Held(client) == 0 && AkSoundEngine.calls == 1 && AkSoundEngine.lastName == "Play_ENM_fixture_loop");
            var inbox = (EtgMultiplayer.AuthoredAudioDeliveryInbox)Get(client, "authoredAudioInbox");
            ulong reopened = inbox.Stream + 1;
            Feed(client, EtgMultiplayer.AuthoredAudioDeliveryWire.Encode(new EtgMultiplayer.AuthoredAudioDeliveryWire.Frame {
                Kind = EtgMultiplayer.AuthoredAudioDeliveryWire.Open, Stream = reopened
            }, 255));
            Require(Held(client) == 0 && HeldLeases(client) == 0
                && (int)Member(Get(client, "authoredAudioPlaybackHoldRetries"), "Count") == 0);
            Require(inbox.Stream == reopened);
            Feed(client, QueueAudio2105(client, 1, "Play_ENM_fixture_loop"));
            Pump(client, 12f);
            Require(AkSoundEngine.calls == 2 && Inbox(client) == 0);
        });
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " skipped=0 blocked=0 uncovered=0");
        return failures == 0 ? 0 : 1;
    }

    private static void TickQueue2105(Action tick, float now)
    {
        Time.frameCount++;
        Time.realtimeSinceStartup = now;
        tick();
    }
}
#endif
