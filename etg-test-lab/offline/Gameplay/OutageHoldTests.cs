using System;
using System.Collections.Generic;

// #366: offline contract for the client's enemy-replica and teammate-body hold during a downlink outage.
// test_outage_hold.ps1 slices ReplicaHeldByOutage, its two callers EnemyReplicaHeldByOutage and RemotePoseFresh,
// AdvanceDownlinkSilence and ClientRecoveryBlocked, and compiles the production connection clock.
// Time is a stub clock, Peer and IsClient are stubs. The timeline below replays the native failure shape
// of 2026-10-29: poses/heartbeats every frame, an on-screen enemy refreshed only every 0.3 s (snapshots
// rotate through the tracked set), a 4 s outage, and snapshots that need a few rounds to resume.
public static class Time { public static float unscaledTime; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool recoveryRuntimeEnabled = true, sessionStarted = true;
        private bool clientRecoveryRequired = false, clientHostResumeRequired = false, gunSoulWorldRecovering = false;
        private int mySlot = 1;
        private bool clientRole = true;
        private bool IsClient { get { return clientRole; } }
        private sealed class Peer { public float lastPacketTime; }
        private int failures, checks;

        private void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        // Runs the client loop at 60 fps from 0 to `end`. Packets arrive every frame outside [outStart, outEnd).
        // The enemy gets a snapshot every `period` seconds until `lastSnapshotBefore`, never inside the outage,
        // and from `outEnd + resumeDelay` on. Returns the time the timeout branch would destroy it (or -1).
        private float Replay(float outStart, float outEnd, float period, float lastSnapshotBefore, float resumeDelay, float end)
        {
            connectionState.SetSinceLastRx(999f);
            lastDownlinkGap = 0f; lastDownlinkGapEndedAt = -100f;
            clientRole = true;
            const float dt = 1f / 60f;
            float lastSnapshot = -100f, nextSnapshot = 0f;
            for (float t = 0f; t < end; t += dt)
            {
                Time.unscaledTime = t;
                bool linkUp = t < outStart || t >= outEnd;
                if (linkUp) connectionState.ResetSinceLastRx();
                if (t >= nextSnapshot)
                {
                    bool beforeLoss = t < lastSnapshotBefore;
                    bool resumed = t >= outEnd + resumeDelay;
                    if (linkUp && (beforeLoss || resumed)) lastSnapshot = t;
                    nextSnapshot = t + period;
                }
                AdvanceDownlinkSilence(dt);
                if (lastSnapshot > -50f && t - lastSnapshot >= 3f && !EnemyReplicaHeldByOutage(t - lastSnapshot))
                    return t;
            }
            return -1f;
        }

        private int Run()
        {
            // PumpReceive runs before TickSend. The elapsed frame ends with the new packet.
            Time.unscaledTime = 10f;
            connectionState.ResetSinceLastRx();
            AdvanceDownlinkSilence(0.25f);
            Time.unscaledTime += 3f;
            connectionState.ResetSinceLastRx();
            connectionState.ResetSinceLastRx();
            AdvanceDownlinkSilence(3f);
            Check(!ClientRecoveryBlocked && sinceLastRx == 0f, "fresh-after-stall silence=" + sinceLastRx);
            Check(EnemyReplicaHeldByOutage(3.2f), "snapshot-can-catch-up-after-stall");

            Time.unscaledTime += 2f;
            AdvanceDownlinkSilence(2f);
            Check(!ClientRecoveryBlocked && sinceLastRx == 2f, "no-packet-at-recovery-boundary");
            Time.unscaledTime += 0.25f;
            AdvanceDownlinkSilence(0.25f);
            Check(ClientRecoveryBlocked, "real-silence-blocks-transactions");

            Time.unscaledTime += PeerTimeout;
            connectionState.ResetSinceLastRx();
            AdvanceDownlinkSilence(PeerTimeout);
            Check(sinceLastRx == 0f && !EnemyReplicaHeldByOutage(3.2f),
                "fresh-after-timeout-length-frame silence=" + sinceLastRx);
            Time.unscaledTime += PeerTimeout;
            AdvanceDownlinkSilence(PeerTimeout);
            Check(sinceLastRx == PeerTimeout && EnemyReplicaHeldByOutage(12f), "no-packet-times-out");

            // Point checks of the rule itself.
            Check(!ReplicaHeldByOutage(3.0f, 0.05f, 0f, 99f), "live-link-stale-enemy-destroyed");
            Check(ReplicaHeldByOutage(3.05f, 2.95f, 0f, 99f), "outage-just-under-threshold-held");
            Check(ReplicaHeldByOutage(4.4f, 0.02f, 4.0f, 0.3f), "just-after-outage-held-while-catching-up");
            Check(!ReplicaHeldByOutage(6.1f, 0.01f, 4.0f, 2.0f), "after-grace-unrefreshed-destroyed");
            Check(!ReplicaHeldByOutage(4.2f, 3.0f, 0f, 99f), "enemy-stale-before-outage-destroyed");

            // Timeline: 4 s outage at 10 s, on-screen enemy refreshed every 0.3 s, snapshots resume 0.4 s after.
            float killed = Replay(10f, 14f, 0.3f, 999f, 0.4f, 20f);
            Check(killed < 0f, "outage-4s-on-screen-replica-survives (destroyed at " + killed.ToString("F2") + ")");
            // Same, snapshots need 1.2 s to come back for this enemy.
            killed = Replay(10f, 14f, 0.3f, 999f, 1.2f, 20f);
            Check(killed < 0f, "outage-4s-slow-resume-survives (destroyed at " + killed.ToString("F2") + ")");
            // A 2 s outage never reaches the timeout at all.
            killed = Replay(10f, 12f, 0.3f, 999f, 0.4f, 20f);
            Check(killed < 0f, "outage-2s-survives (destroyed at " + killed.ToString("F2") + ")");
            // The host stopped sending this enemy 2 s before the outage: it is really gone and must go.
            killed = Replay(10f, 14f, 0.3f, 8f, 999f, 20f);
            Check(killed > 0f && killed < 12.5f, "enemy-lost-before-outage-destroyed-inside-gap (at " + killed.ToString("F2") + ")");
            // The enemy never comes back after the outage: destroyed once the recovery grace has passed.
            killed = Replay(10f, 14f, 0.3f, 10f, 999f, 20f);
            Check(killed > 14f && killed < 16f, "unrefreshed-after-outage-destroyed-after-grace (at " + killed.ToString("F2") + ")");
            // No outage, enemy silently dropped at 5 s: ordinary 3 s timeout.
            killed = Replay(999f, 999f, 0.3f, 5f, 999f, 12f);
            Check(killed > 7.9f && killed < 8.4f, "no-outage-ordinary-timeout (at " + killed.ToString("F2") + ")");

            // Connect and reconnect park sinceLastRx at 999 or PeerTimeout. The first packet afterwards is not an
            // outage the link rode out and must not open the recovery grace for long-stale replicas.
            foreach (float parked in new float[] { 999f, 8f })
            {
                connectionState.ResetSinceLastRx();
                connectionState.SetSinceLastRx(parked);
                lastDownlinkGap = 0f; lastDownlinkGapEndedAt = -100f;
                Time.unscaledTime = 50f;
                AdvanceDownlinkSilence(1f / 60f);
                Check(sinceLastRx >= parked, "park-overrides-earlier-packet-" + parked);
                connectionState.ResetSinceLastRx();
                Time.unscaledTime = 50.02f;
                AdvanceDownlinkSilence(1f / 60f);
                Check(lastDownlinkGapEndedAt < 0f, "parked-silence-" + parked + "-not-recorded-as-gap");
                Check(!EnemyReplicaHeldByOutage(20f), "stale-replica-after-reconnect-" + parked + "-destroyed");
            }
            // From PeerTimeout on the link counts as lost: every client replica waits frozen, as on 2026-10-27.
            lastDownlinkGapEndedAt = -100f;
            connectionState.SetSinceLastRx(8.5f);
            Check(EnemyReplicaHeldByOutage(12f), "lost-link-replica-held");
            // The host never applies the outage hold.
            clientRole = false;
            connectionState.SetSinceLastRx(2.9f);
            Check(!EnemyReplicaHeldByOutage(3.1f), "host-enemy-timeout-unchanged");

            // Teammate bodies: held while the outage explains the pose's silence, hidden from PeerTimeout on.
            Peer teammate = new Peer();
            clientRole = true;
            Time.unscaledTime = 100f;
            teammate.lastPacketTime = 96.5f; connectionState.SetSinceLastRx(3.4f);
            Check(RemotePoseFresh(teammate), "client-body-held-through-outage");
            teammate.lastPacketTime = 91f; connectionState.SetSinceLastRx(8.9f);
            Check(!RemotePoseFresh(teammate), "client-body-hidden-past-peer-timeout");
            teammate.lastPacketTime = 96.5f; connectionState.SetSinceLastRx(0.05f);
            Check(!RemotePoseFresh(teammate), "client-body-stale-on-live-link-hidden");
            clientRole = false; connectionState.SetSinceLastRx(3.4f);
            Check(!RemotePoseFresh(teammate), "host-body-rule-unchanged");
            teammate.lastPacketTime = 98f;
            Check(RemotePoseFresh(teammate), "fresh-pose-shown");

            Console.WriteLine("OUTAGE-HOLD checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        public static int Main()
        {
            try { return new EtgMultiplayerPlugin().Run(); }
            catch (Exception exception)
            {
                Console.WriteLine("FAIL exception " + exception.GetType().Name + ": " + exception.Message);
                return 1;
            }
        }
    }
}
