using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private static void Require(bool passed, string detail) { if (!passed) throw new Exception(detail); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.002f; }
        private static void Case(string name, Action body)
        {
            checks++;
            Time.unscaledDeltaTime = BraveTime.DeltaTime = 1f / 60f;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        private static byte[] MotionPacket(bool teammate, uint id, uint sequence, uint sourceMillis)
        {
            int header = teammate ? PlayerShotHeaderSize : ProjectileHeaderSize;
            byte[] packet = new byte[header + ProjectileRecordSize];
            BitConverter.GetBytes(Magic).CopyTo(packet, 0);
            packet[4] = teammate ? MsgPlayerShots : MsgProjectileSnapshot;
            packet[5] = teammate ? (byte)2 : ProtocolRevision;
            packet[6] = 1;
            packet[7] = teammate ? ProtocolRevision : (byte)0;
            BitConverter.GetBytes(sequence).CopyTo(packet, 8);
            if (teammate)
            {
                BitConverter.GetBytes(1).CopyTo(packet, 12);
                BitConverter.GetBytes(1u).CopyTo(packet, 16);
            }
            BitConverter.GetBytes(sourceMillis).CopyTo(packet, teammate ? PlayerShotSourceOffset : ProjectileSourceOffset);
            BitConverter.GetBytes(id).CopyTo(packet, header);
            BitConverter.GetBytes((ushort)1).CopyTo(packet, header + 4);
            if (teammate)
            {
                packet[header + 8] = 1;
                BitConverter.GetBytes(-1f).CopyTo(packet, header + 20);
                BitConverter.GetBytes(10f).CopyTo(packet, header + 24);
                BitConverter.GetBytes(1f).CopyTo(packet, header + 36);
                BitConverter.GetBytes(1f).CopyTo(packet, header + 40);
            }
            else
            {
                BitConverter.GetBytes(10f).CopyTo(packet, header + 20);
                BitConverter.GetBytes(1f).CopyTo(packet, header + 28);
                BitConverter.GetBytes(1f).CopyTo(packet, header + 40);
                BitConverter.GetBytes(1f).CopyTo(packet, header + 44);
            }
            return packet;
        }
        private bool ReceiveMotionPacket(bool teammate, uint id, uint sequence, uint sourceMillis, float arrivedAt)
        {
            Time.unscaledTime = arrivedAt;
            byte[] packet = MotionPacket(teammate, id, sequence, sourceMillis);
            if (teammate) return HandlePlayerShots(packet);
            HandleProjectileSnapshot(packet);
            NetworkProjectile state;
            return pendingProjectiles.TryGetValue(id, out state) && state.sequence == sequence;
        }
        private ProjectileMotionHistory ReceivedHistory(bool teammate, uint id)
        {
            return teammate ? teammateShots[PlayerShotKey(2, id)].motion : pendingProjectiles[id].motion;
        }
        private bool HasReceivedShot(bool teammate, uint id)
        {
            return teammate ? teammateShots.ContainsKey(PlayerShotKey(2, id)) : pendingProjectiles.ContainsKey(id);
        }
        private sealed class FlightPacket
        {
            public byte[] packet;
            public float arrives;
        }
        private static void SimulateJointMotion(float timeScale, bool stall)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            Projectile native = new Projectile();
            native.specRigidbody.Velocity = new Vector2(10f, 0f);
            NetworkProjectile host = new NetworkProjectile { id = 1u, projectile = native };
            List<FlightPacket> packets = new List<FlightPacket>();
            NetworkProjectile replica = null;
            float now = 10f, maximumError = 0f, minimumStep = 0f, maximumStep = 0f;
            int sent = 0;
            for (int frame = 0; frame < 420; frame++)
            {
                float wallDelta = stall && frame == 100 ? 0.25f : 1f / 60f;
                Time.unscaledDeltaTime = wallDelta;
                BraveTime.DeltaTime = Math.Min(wallDelta, 1f / 30f) * timeScale;
                now += wallDelta;
                Time.unscaledTime = now;
                Time.frameCount = frame + 1;
                client.AdvanceReplicaPresentationClock();
                native.transform.position += new Vector3(10f * BraveTime.DeltaTime, 0f, 0f);
                client.ReadHostProjectile(host);
                if (HostProjectileNeedsSend(host, now))
                {
                    MarkHostProjectileSent(host, now);
                    byte[] packet = MotionPacket(false, 1u, (uint)++sent, SourceClock.ToMillis(now));
                    client.WriteProjectileRecord(packet, ProjectileHeaderSize, host);
                    packets.Add(new FlightPacket { packet = packet, arrives = now + 0.05f });
                }
                foreach (FlightPacket delivery in packets)
                    if (delivery.arrives <= now && delivery.packet != null)
                    {
                        client.HandleProjectileSnapshot(delivery.packet);
                        delivery.packet = null;
                    }
                if (replica == null && client.pendingProjectiles.TryGetValue(1u, out replica))
                {
                    replica.projectile = new Projectile();
                    replica.projectile.transform.position = client.SampleProductionSpawn(replica);
                    client.remoteProjectiles[1u] = replica;
                    client.pendingProjectiles.Remove(1u);
                }
                if (replica == null) continue;
                float before = replica.projectile.transform.position.x;
                client.TickProductionRemote(new List<NetworkProjectile> { replica });
                replica.projectile.transform.position += new Vector3(replica.projectile.specRigidbody.Velocity.x * BraveTime.DeltaTime, 0f, 0f);
                float movement = replica.projectile.transform.position.x - before;
                if (frame > 20)
                {
                    minimumStep = Math.Min(minimumStep, movement);
                    maximumStep = Math.Max(maximumStep, movement);
                    maximumError = Math.Max(maximumError, Math.Abs(replica.projectile.transform.position.x - native.transform.position.x));
                    if (frame > 150) Require(movement >= -0.005f, "steady keepalive caused periodic rebound");
                }
            }
            Console.WriteLine("JOINT_MOTION scale=" + timeScale + " stall=" + stall + " sent=" + sent
                + " maxError=" + maximumError + " minStep=" + minimumStep + " maxStep=" + maximumStep);
            Require(replica != null && replica.motion.Count > 1 && replica.clock.interpFrames > 0
                && replica.clock.extrapFrames > 0, "joint test did not exercise production receive/interpolation/extrapolation");
            Require(Near(client.replicaPresentationTime, now - ProjectileMotionHistory.Delay), "shared presentation clock retained a slow-motion backlog");
            Require(sent < 40, "wall/game mismatch caused repeated drift sends");
            Require(maximumError < 1.5f && minimumStep > -0.4f && maximumStep < 0.75f, "joint simulation exceeded bounded correction");
        }
        public static int Main()
        {
            Case("host-straight-keepalive-and-loss-recovery", delegate {
                NetworkProjectile state = new NetworkProjectile { velocity = new Vector2(10f, 0f) };
                MarkHostProjectileSent(state, 10f);
                float sentAt = 10f;
                int sent = 0;
                for (int frame = 1; frame <= 180; frame++)
                {
                    BraveTime.DeltaTime = 1f / 60f;
                    float now = 10f + frame / 60f;
                    state.position = new Vector3(frame / 6f, 0f, 0f);
                    if (!HostProjectileNeedsSend(state, now)) continue;
                    Require(now - sentAt >= 0.35f && now - sentAt <= 0.43f, "keepalive interval");
                    MarkHostProjectileSent(state, now);
                    sentAt = now;
                    sent++;
                }
                Require(sent >= 7 && sent <= 8, "straight bullet keepalive missing or excessive");
            });
            Case("host-turn-stop-and-short-confirm", delegate {
                NetworkProjectile state = new NetworkProjectile { velocity = new Vector2(10f, 0f) };
                MarkHostProjectileSent(state, 10f);
                BraveTime.DeltaTime = 0.016f;
                state.velocity = new Vector2(0f, 10f);
                Require(HostProjectileNeedsSend(state, 10.016f), "birth turn must send immediately");
                MarkHostProjectileSent(state, 10.016f);
                Require(Near(state.hostAnchorVel.y, 10f) && Near(state.hostAnchorVel.x, 0f), "anchor uses latest velocity");
                state.position = new Vector3(0f, 0.34f, 0f);
                BraveTime.DeltaTime = 0.034f;
                Require(HostProjectileNeedsSend(state, 10.05f), "short confirmation missing");
                MarkHostProjectileSent(state, 10.05f);
                state.velocity = Vector2.zero;
                Require(HostProjectileNeedsSend(state, 10.1f), "stop packet missing");
                MarkHostProjectileSent(state, 10.1f);
                Require(state.hostAnchorVel.sqrMagnitude == 0f, "stop retained secant velocity");
                Require(HostProjectileNeedsSend(state, 10.15f), "stop confirmation missing");
            });
            Case("host-hitstop-does-not-poison-anchor", delegate {
                NetworkProjectile state = new NetworkProjectile { velocity = new Vector2(10f, 0f) };
                MarkHostProjectileSent(state, 10f);
                BraveTime.DeltaTime = 0f;
                state.velocity = Vector2.zero;
                Require(!HostProjectileNeedsSend(state, 11f), "pause generated motion update");
                Require(Near(state.hostAnchorVel.x, 10f), "pause changed anchor velocity");
                BraveTime.DeltaTime = 0.016f;
                state.velocity = new Vector2(10f, 0f);
                state.position = new Vector3(0.16f, 0f, 0f);
                Require(HostProjectileNeedsSend(state, 11.016f), "resume heartbeat missing");
                MarkHostProjectileSent(state, 11.016f);
                Require(Near(state.hostAnchorVel.x, 10f) && !state.hostConfirmSend, "wall time contaminated prediction");
            });
            Case("host-zero-birth-first-speed-established", delegate {
                NetworkProjectile state = new NetworkProjectile();
                MarkHostProjectileSent(state, 20f);
                BraveTime.DeltaTime = 0.0063f;
                state.velocity = new Vector2(20f, 0f);
                Require(HostProjectileNeedsSend(state, 20.0063f), "first velocity blocked by 33ms throttle");
            });
            Case("production-host-read-pause-and-paused-birth-anchor", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                foreach (float rate in new float[] { 1f, 0.5f })
                {
                    Projectile native = new Projectile();
                    native.specRigidbody.Velocity = new Vector2(10f, 0f);
                    NetworkProjectile state = new NetworkProjectile { projectile = native };
                    Time.unscaledDeltaTime = 1f / 60f;
                    BraveTime.DeltaTime = Time.unscaledDeltaTime * rate;
                    plugin.ReadHostProjectile(state);
                    MarkHostProjectileSent(state, 10f);
                    BraveTime.DeltaTime = 0f;
                    for (int frame = 1; frame <= 900; frame++)
                    {
                        float now = 10f + frame / 60f;
                        plugin.ReadHostProjectile(state);
                        Require(state.velocity.sqrMagnitude == 0f, "paused native read published motion");
                        Require(!HostProjectileNeedsSend(state, now), "paused host requested send/mark");
                        Require(state.hostSendCount == 1 && Near(state.hostAnchorVel.x, 10f * rate), "pause polluted existing anchor");
                    }
                    MarkHostProjectileSent(state, 25f);
                    Require(Near(state.hostAnchorVel.x, 10f * rate), "zero-delta mark replaced live anchor velocity");
                    NetworkProjectile birth = new NetworkProjectile { projectile = native };
                    plugin.ReadHostProjectile(birth);
                    MarkHostProjectileSent(birth, 25f);
                    Require(birth.hostAnchorVel.sqrMagnitude == 0f, "paused birth invented movement");
                    Time.unscaledDeltaTime = 0.006f;
                    BraveTime.DeltaTime = Time.unscaledDeltaTime * rate;
                    native.transform.position = new Vector3(10f * BraveTime.DeltaTime, 0f, 0f);
                    foreach (NetworkProjectile resumed in new NetworkProjectile[] { state, birth })
                    {
                        plugin.ReadHostProjectile(resumed);
                        Require(HostProjectileNeedsSend(resumed, 25.006f), "resume/paused birth velocity correction was throttled");
                        MarkHostProjectileSent(resumed, 25.006f);
                        Require(Near(resumed.hostAnchorVel.x, 10f * rate), "resume did not establish wall-time velocity");
                    }
                }
            });
            Case("latest-packet-velocity-wins-at-turn-and-stop", delegate {
                ProjectileMotionHistory history = new ProjectileMotionHistory();
                history.Add(0f, 0f, -1f, 1f, 1u);
                history.Add(1f, 0f, -1f, 1.1f, 2u);
                float horizontal, vertical, depth;
                history.Extrapolate(0.1f, 0f, 10f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 1f) && Near(vertical, 1f), "secant overrode turn velocity");
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 1f) && Near(vertical, 0f), "stop drifted");
            });
            Case("legacy-five-argument-history-extrapolation-contract", delegate {
                ProjectileMotionHistory history = new ProjectileMotionHistory();
                history.Add(0f, 0f, 0f, 1f, 1u);
                history.Add(1f, 2f, 3f, 1.1f, 2u);
                float horizontal, vertical, depth;
                history.Extrapolate(0.1f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 2f) && Near(vertical, 4f) && Near(depth, 6f), "legacy position-only secant changed");
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 1f) && Near(vertical, 2f) && Near(depth, 3f), "legacy explicit zero velocity stopped holding");
                history.Extrapolate(0.1f, -10f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 0f) && Near(vertical, 2f), "legacy instantaneous turn ignored");
                history.Extrapolate(0.1f, float.NaN, float.NaN, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 2f) && Near(vertical, 4f), "legacy missing-velocity secant changed");
                history.Add(2f, 2f, 3f, 1.2f, 3u, 0f, 0f);
                history.Add(3f, 2f, 3f, 1.3f, 4u, 0f, 0f);
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 4f), "velocity-aware zero-wire movement did not establish secant");
                Require(!history.Add(9f, 9f, 9f, 1.4f, 3u), "old legacy sample was accepted");
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 4f), "rejected legacy sample changed extrapolation metadata");
                history.Add(4f, 2f, 3f, 1.4f, 5u);
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 4f), "legacy caller inherited zero-wire secant metadata");
                history.Extrapolate(0.1f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 5f), "legacy caller lost position-only secant after overload change");
            });
            Case("remote-extrapolation-holds-at-half-second", delegate {
                ProjectileMotionHistory history = new ProjectileMotionHistory();
                history.Add(0f, 0f, 0f, 1f, 1u);
                SourceSampleClock clock = new SourceSampleClock();
                clock.Seed(11f);
                float horizontal, vertical, depth;
                byte mode = clock.SampleTarget(history, RemoteProjectileExtrapolationLimit, 10f, 0f, out horizontal, out vertical, out depth);
                Require(mode == SourceSampleClock.ModeHold && Near(horizontal, 5f), "unbounded free flight");
            });
            Case("offset-arbitrary-process-origins", delegate {
                foreach (float difference in new float[] { -3060f, 3060f, -86400f, 86400f })
                {
                    SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                    float source = difference < 0f ? 90000f : 10f;
                    estimator.Observe(SourceClock.ToMillis(source), source + difference + 0.05f);
                    Require(estimator.Has && estimator.Samples == 1 && estimator.RejectedAges == 0, "startup offset rejected");
                    Require(Math.Abs(estimator.Offset - difference - 0.05f) < 0.01f, "incorrect origin");
                }
            });
            Case("offset-sliding-envelope-adapts-both-directions", delegate {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                for (int sample = 0; sample < 100; sample++) estimator.Observe((uint)(10000 + sample * 50), 20f + sample * 0.05f + 0.05f);
                for (int sample = 100; sample < 500; sample++) estimator.Observe((uint)(10000 + sample * 50), 20f + sample * 0.05f + 0.15f);
                Require(Math.Abs(estimator.Offset - 10.15f) < 0.008f, "rising RTT did not replace stale minimum");
                for (int sample = 500; sample < 700; sample++) estimator.Observe((uint)(10000 + sample * 50), 20f + sample * 0.05f + 0.04f);
                Require(Math.Abs(estimator.Offset - 10.04f) < 0.008f && estimator.Samples == 700, "falling RTT stayed locked");
            });
            Case("offset-future-streak-recalibrates-three-distinct-samples", delegate {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                for (int sample = 0; sample < 8; sample++) estimator.Observe((uint)(10000 + sample * 50), 20.6f + sample * 0.05f);
                estimator.Observe(10400u, 20.45f);
                for (int duplicate = 0; duplicate < 30; duplicate++) estimator.Observe(10400u, 20.45f);
                Require(estimator.Recalibrations == 0, "split datagrams counted as independent samples");
                estimator.Observe(10450u, 20.50f);
                estimator.Observe(10500u, 20.55f);
                Require(estimator.Recalibrations == 1 && Math.Abs(estimator.Offset - 10.05f) < 0.002f, "future streak did not recover");
                Require(!SourceClock.IsFutureSampleAnomaly(SourceClock.Map(10500u, estimator.Offset), 20.495f, 20.55f), "normal packet still rejected");
            });
            Case("offset-single-outlier-does-not-poison-envelope", delegate {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                for (int sample = 0; sample < 8; sample++) estimator.Observe((uint)(10000 + sample * 50), 20.05f + sample * 0.05f);
                estimator.Observe(10400u, 19.45f);
                estimator.Observe(10450u, 20.5f);
                Require(Near(estimator.Offset, 10.05f) && estimator.Recalibrations == 0, "single inconsistent sample poisoned rolling minimum");
                estimator.Observe(999000u, 20.55f);
                estimator.Observe(10550u, 20.6f);
                Require(Near(estimator.Offset, 10.05f) && estimator.Samples == 10, "one future timestamp locked subsequent good samples");
                estimator.Reset();
                estimator.Observe(4000000u, 10f);
                Require(estimator.Has && estimator.Recalibrations == 0 && Near(estimator.Offset, -3990f), "reset retained process origin");
            });
            Case("production-handlers-reject-future-new-id-before-history", delegate {
                foreach (bool teammate in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                    Require(plugin.ReceiveMotionPacket(teammate, 1u, 1u, 10000u, 20.6f), "initial packet rejected");
                    int casings = plugin.casingCalls;
                    Require(!plugin.ReceiveMotionPacket(teammate, 2u, 2u, 10600u, 20.61f), "future new-id packet accepted");
                    Require(!plugin.HasReceivedShot(teammate, 2u), "rejected new id entered history or pending");
                    Require(plugin.casingCalls == casings, "rejected new id spawned presentation");
                    Require(!plugin.ReceiveMotionPacket(teammate, 3u, 3u, 10600u, 20.61f), "rejected split timestamp accepted");
                    Require(!plugin.HasReceivedShot(teammate, 3u), "rejected split packet created a new id");
                    Require(!plugin.ReceiveMotionPacket(teammate, 2u, 4u, 10650u, 20.66f), "recalibration completed before three distinct samples");
                    Require(plugin.ReceiveMotionPacket(teammate, 2u, 5u, 10700u, 20.71f), "consistent future streak did not recover");
                    Require(Near(plugin.ReceivedHistory(teammate, 2u).NewestTime, 20.71f), "new id retained future history after recovery");
                    Require(plugin.ReceiveMotionPacket(teammate, 1u, 6u, 10750u, 20.76f), "existing id did not resume");
                    Require(plugin.ReceivedHistory(teammate, 1u).Count == 1 && Near(plugin.ReceivedHistory(teammate, 1u).NewestTime, 20.76f), "existing history did not change calibration");
                    int samples = teammate ? plugin.playerShotSourceOffset[2].Samples : plugin.projectileSourceOffset.Samples;
                    Require(plugin.ReceiveMotionPacket(teammate, 4u, 7u, 10750u, 20.76f), "accepted same-tick split packet was dropped");
                    Require(Near(plugin.ReceivedHistory(teammate, 4u).NewestTime, 20.76f), "split packet mapped to wrong time");
                    Require(samples == (teammate ? plugin.playerShotSourceOffset[2].Samples : plugin.projectileSourceOffset.Samples), "same-tick split double-counted estimator sample");
                }
            });
            Case("production-handlers-recover-from-invalid-first-source", delegate {
                foreach (bool teammate in new bool[] { false, true })
                    foreach (uint firstSource in new uint[] { 999000u, 10u, 2147484000u, 3999999999u })
                    {
                        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                        Require(plugin.ReceiveMotionPacket(teammate, 1u, 1u, firstSource, 20f), "first source origin was absolutely restricted");
                        Require(!plugin.ReceiveMotionPacket(teammate, 2u, 2u, 10000u, 20.05f), "first inconsistent follow-up accepted");
                        Require(!plugin.ReceiveMotionPacket(teammate, 2u, 3u, 10000u, 20.05f), "duplicate recalibrated the source");
                        Require(!plugin.ReceiveMotionPacket(teammate, 2u, 4u, 10050u, 20.1f), "second follow-up accepted before consistency window");
                        Require(plugin.ReceiveMotionPacket(teammate, 1u, 5u, 10100u, 20.15f), "initial timestamp permanently locked estimator");
                        SourceOffsetEstimator estimator = teammate ? plugin.playerShotSourceOffset[2] : plugin.projectileSourceOffset;
                        Require(estimator.Recalibrations == 1 && Near(estimator.Offset, 10.05f), "relative increments did not establish new origin");
                        Require(plugin.ReceivedHistory(teammate, 1u).Count == 1 && Near(plugin.ReceivedHistory(teammate, 1u).NewestTime, 20.15f), "first id kept its invalid timeline");
                        Require(plugin.ReceiveMotionPacket(teammate, 2u, 6u, 10150u, 20.2f), "new id stayed blocked after recalibration");
                        Require(Near(plugin.ReceivedHistory(teammate, 2u).NewestTime, 20.2f), "new id did not use corrected origin");
                    }
            });
            Case("offset-recalibration-requires-consistent-adjacent-increments", delegate {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                Require(estimator.Observe(999000u, 20f), "first arbitrary origin rejected");
                Require(!estimator.Observe(10000u, 20.05f), "first replacement accepted");
                Require(!estimator.Observe(15000u, 20.1f), "inconsistent increment accepted");
                Require(!estimator.Observe(10100u, 20.15f), "reversed candidate counted toward window");
                Require(!estimator.Observe(10150u, 20.2f), "window completed too early");
                Require(estimator.Observe(10200u, 20.25f) && estimator.Recalibrations == 1, "consistent replacement stream stayed blocked");
            });
            Case("C1-reordered-old-udp-does-not-reanchor-or-block-relay", delegate {
                foreach (bool teammate in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                    plugin.IsClient = false;
                    for (uint sample = 0; sample < 9; sample++)
                        Require(plugin.ReceiveMotionPacket(teammate, 1u, sample + 1u, 10000u + sample * 50u, 20f + sample * 0.05f), "ordered sample rejected");
                    for (uint old = 0; old < 3; old++)
                    {
                        Require(plugin.ReceiveMotionPacket(teammate, 10u + old, 2u + old, 10050u + old * 50u, 20.4f), "250-400ms late packet blocked relay/new-id");
                        SourceOffsetEstimator estimator = teammate ? plugin.playerShotSourceOffset[2] : plugin.projectileSourceOffset;
                        Require(estimator.Watermark == 10400u && estimator.Recalibrations == 0, "old packet rewound source watermark");
                        Require(estimator.Samples == 9 && Near(estimator.Offset, 10f), "old packet changed offset envelope");
                        Require(Near(plugin.ReceivedHistory(teammate, 10u + old).NewestTime, 20.05f + old * 0.05f), "old packet was relabelled as current");
                        byte[] stale = MotionPacket(teammate, 1u, 2u + old, 10050u + old * 50u);
                        if (teammate) Require(plugin.HandlePlayerShots(stale), "old existing-id packet blocked host relay");
                        else plugin.HandleProjectileSnapshot(stale);
                        Require(Near(plugin.ReceivedHistory(teammate, 1u).NewestTime, 20.4f), "old packet rewound existing entity history");
                    }
                    Require(plugin.ReceiveMotionPacket(teammate, 1u, 10u, 10450u, 20.45f), "new ordered packet blocked after reorder burst");
                    Require(!plugin.ReceiveMotionPacket(teammate, 15u, 3u, 999000u, 20.4f), "old-sequence corrupt timestamp bypassed new-id admission");
                }
            });
            Case("production-fresh-sequence-old-source-terminal-replay", delegate {
                foreach (bool terminal in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
                    EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
                    receiver.IsClient = false;
                    sender.localPlayerShotOwner = new PlayerShotOwnerLease { slot = 2, floor = 1, binding = 1u };
                    sender.playerShotSequence = 92u;
                    PlayerShot live = new PlayerShot { ownerLease = sender.localPlayerShotOwner,
                        frame = new NetworkProjectile { id = 1u, kind = 1, template = 1, scale = Vector2.one, velocity = new Vector2(10f, 0f) } };
                    PlayerShotProductionEntry current = new PlayerShotProductionEntry { id = 1u, local = live, owner = sender.localPlayerShotOwner };
                    for (uint sample = 0; sample < 8; sample++)
                    {
                        current.sampleMillis = live.frame.sourceMillis = 10140u + sample * 50u;
                        Time.unscaledTime = 20.19f + sample * 0.05f;
                        byte[] packet = sender.BuildPlayerShotProductionBatch(new List<PlayerShotProductionEntry> { current }, false, true);
                        Require(receiver.HandlePlayerShots(packet), "production seed packet rejected");
                    }
                    Require(sender.playerShotSequence == 100u && receiver.playerShotSourceOffset[2].Watermark == 10490u
                        && Near(receiver.playerShotSourceOffset[2].Offset, 10.05f), "replay scenario did not establish exact seed");
                    Time.unscaledTime = 20.60f;
                    for (uint replay = 0; replay < 3; replay++)
                    {
                        uint source = 10300u + replay * 10u;
                        PlayerShot shot = new PlayerShot { ownerLease = sender.localPlayerShotOwner,
                            frame = new NetworkProjectile { id = replay + 2u, kind = 1, template = 1, scale = Vector2.one,
                                sourceMillis = source, velocity = new Vector2(10f, 0f) } };
                        PlayerShotProductionEntry entry = new PlayerShotProductionEntry { id = shot.frame.id, local = shot,
                            owner = sender.localPlayerShotOwner, sampleMillis = source };
                        sender.playerShotProduction.Add(PlayerShotKey(2, entry.id), entry);
                        if (terminal)
                        {
                            sender.EndPlayerShotProduction(shot);
                            Require(entry.ended && shot.frame.velocity.sqrMagnitude == 0f
                                && (shot.frame.flags & PlayerShotTerminalReplay) != 0, "production terminal transition not exercised");
                        }
                        Require(entry.sampleMillis == source && shot.frame.sourceMillis == source, "terminal transition retimed old source");
                        byte[] packet = sender.BuildPlayerShotProductionBatch(new List<PlayerShotProductionEntry> { entry }, false, true);
                        Require(BitConverter.ToUInt32(packet, 8) == 101u + replay
                            && BitConverter.ToUInt32(packet, PlayerShotSourceOffset) == source, "production replay did not retain source with fresh sequence");
                        Require(receiver.HandlePlayerShots(packet), "fresh-sequence old-source packet blocked relay");
                        SourceOffsetEstimator estimator = receiver.playerShotSourceOffset[2];
                        Require(estimator.Watermark == 10490u && estimator.Samples == 8 && estimator.Recalibrations == 0
                            && Near(estimator.Offset, 10.05f), "replay changed estimator watermark or calibration");
                        Require(Near(receiver.ReceivedHistory(true, entry.id).NewestTime, 20.35f + replay * 0.01f), "replay was mapped to its send time");
                    }
                    current.sampleMillis = live.frame.sourceMillis = 10550u;
                    byte[] next = sender.BuildPlayerShotProductionBatch(new List<PlayerShotProductionEntry> { current }, false, true);
                    Require(BitConverter.ToUInt32(next, 8) == 104u && receiver.HandlePlayerShots(next), "live sample rejected after replay burst");
                    Require(receiver.teammateShots[PlayerShotKey(2, 1u)].frame.sequence == 104u
                        && Near(receiver.ReceivedHistory(true, 1u).NewestTime, 20.60f)
                        && receiver.sourceClockAnomalies == 0, "live sample became future after replay burst");
                }
            });
            Case("C2-signed-rollover-and-large-first-source", delegate {
                SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                Require(estimator.Observe(4294967250u, 20f, 1u), "rollover seed rejected");
                Require(estimator.Observe(50u, 20.096f, 2u), "rollover next sample rejected");
                Require(Near(estimator.Map(50u), 20.096f) && Near(estimator.Map(4294967250u), 20f), "rollover unsigned subtraction lost 96ms interval");
                Require(estimator.Recalibrations == 0, "normal wrap triggered recalibration");
                foreach (bool teammate in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                    Require(plugin.ReceiveMotionPacket(teammate, 1u, uint.MaxValue, 4294967250u, 20f), "handler rejected pre-wrap birth");
                    Require(plugin.ReceiveMotionPacket(teammate, 1u, 1u, 50u, 20.096f), "handler rejected wrapped source/sequence");
                    Require(plugin.ReceivedHistory(teammate, 1u).Count == 2
                        && Near(plugin.ReceivedHistory(teammate, 1u).NewestTime, 20.096f), "handler history did not preserve 96ms rollover span");
                }
                foreach (uint bad in new uint[] { 2147484000u, 3999999999u })
                {
                    estimator.Reset();
                    estimator.Observe(bad, 30f, 1u);
                    Require(!estimator.Observe(10000u, 30.05f, 2u), "corrupt first follow-up escaped consistency test");
                    Require(!estimator.Observe(10050u, 30.1f, 3u), "corrupt first follow-up accepted too early");
                    Require(estimator.Observe(10100u, 30.15f, 4u), "corrupt >2^31 first timestamp never recovered");
                    Require(Near(estimator.Map(10100u), 30.15f) && estimator.Recalibrations == 1, "large offset lost mapping precision");
                }
            });
            Case("C2-sustained-clock-errors-both-signs-reanchor", delegate {
                foreach (int jump in new int[] { -2000, 1000, 2000 })
                {
                    SourceOffsetEstimator estimator = new SourceOffsetEstimator();
                    estimator.Observe(10000u, 20f, 1u);
                    estimator.Observe((uint)(10050 + jump), 20.05f, 2u);
                    estimator.Observe((uint)(10100 + jump), 20.1f, 3u);
                    Require(estimator.Observe((uint)(10150 + jump), 20.15f, 4u), "clock shift stayed blocked");
                    Require(Near(estimator.Map((uint)(10150 + jump)), 20.15f) && estimator.Recalibrations == 1, "clock shift retained wrong epoch");
                }
                SourceOffsetEstimator delayedReset = new SourceOffsetEstimator();
                delayedReset.Observe(10000u, 20f, 1u);
                for (uint sample = 1; sample <= 23; sample++)
                {
                    bool accepted = delayedReset.Observe(9000u + sample * 50u, 20f + sample * 0.05f, sample + 1u);
                    if (sample <= 20)
                        Require(accepted && delayedReset.Recalibrations == 0 && delayedReset.Watermark == 10000u,
                            "one-second backward reset was not treated as possible replay");
                    else if (sample < 23) Require(!accepted, "reset recalibrated before three forward inconsistent samples");
                    else Require(accepted && delayedReset.Recalibrations == 1 && Near(delayedReset.Map(10150u), 21.15f),
                        "sustained small reset did not recover after passing old watermark");
                }
            });
            Case("projectile-minimum-survives-expensive-ghost-phase", delegate {
                FrameWorkGovernor governor = new FrameWorkGovernor();
                governor.BeginFrame(0);
                governor.Enter(FrameWorkGovernor.PhaseState, 0);
                Require(!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, double.NaN), "minimum accepted NaN clock");
                Require(!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, double.PositiveInfinity), "minimum accepted infinite clock");
                for (int count = 0; count < 12; count++) Require(governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, 8.0), "projectile starved");
                Require(!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, 8.0), "minimum bypassed budget indefinitely");
                governor.BeginFrame(16.0);
                Require(governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, 16.0), "minimum not rearmed");
                governor.BeginFrame(32.0);
                int granted = 0;
                while (governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, 32.0)) granted++;
                Require(granted == 128, "healthy frames lost available burst capacity");
            });
            Case("production-delayed-spawn-aligns-before-collider-creation", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.replicaPresentationTime = 10.3f;
                Time.unscaledTime = 10.355f;
                NetworkProjectile state = new NetworkProjectile { velocity = new Vector2(10f, 0f) };
                state.motion.Add(0f, 0f, -1f, 10f, 1u);
                Vector3 spawn = plugin.SampleProductionSpawn(state);
                Require(Near(spawn.x, 3f), "late spawn used old birth point");
                plugin.replicaPresentationTime = 15f;
                spawn = plugin.SampleProductionSpawn(state);
                Require(Near(spawn.x, 5f), "spawn alignment exceeded extrapolation bound");
            });
            Case("production-birth-group-clock-advances-once", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                NetworkProjectile state = new NetworkProjectile { id = 1u, projectile = new Projectile(), velocity = new Vector2(10f, 0f) };
                state.motion.Add(0f, 0f, -1f, 10f, 1u);
                state.motion.Add(1f, 0f, -1f, 10.1f, 2u);
                state.clock.Seed(10.15f);
                Time.unscaledTime = 10.3f;
                Time.frameCount = 42;
                BraveTime.DeltaTime = 1f / 60f;
                Require(plugin.CommitPreparedGroupMember(state, Time.unscaledTime), "commit failed");
                float committed = state.clock.DisplayTime;
                AdvanceProductionClock(state, BraveTime.DeltaTime);
                Require(Near(state.clock.DisplayTime, committed), "clock advanced twice");
                Require(Near(state.projectile.specRigidbody.Velocity.x, 10f), "group commit invented overshoot velocity");
                plugin.TickProductionRemote(new List<NetworkProjectile> { state });
                Require(Near(state.projectile.specRigidbody.Velocity.x, 10f), "commit frame main loop overwrote initial velocity");
                Time.frameCount++;
                AdvanceProductionClock(state, BraveTime.DeltaTime);
                Require(state.clock.DisplayTime > committed, "next frame did not advance");
            });
            Case("production-birth-group-client-only-stall-caps-first-sweep", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                NetworkProjectile state = new NetworkProjectile { id = 1u, projectile = new Projectile(), velocity = new Vector2(10f, 0f) };
                state.motion.Add(0f, 0f, -1f, 10f, 1u, 10f, 0f);
                state.motion.Add(1f, 0f, -1f, 10.1f, 2u, 10f, 0f);
                state.clock.Seed(10.045f);
                Time.unscaledTime = 10.3f;
                Time.unscaledDeltaTime = 0.25f;
                BraveTime.DeltaTime = 1f / 30f;
                Time.frameCount = 100;
                Require(plugin.CommitPreparedGroupMember(state, Time.unscaledTime), "stalled group commit failed");
                float committedClock = state.clock.DisplayTime;
                Vector3 aligned = state.projectile.transform.position;
                float firstStep = state.projectile.specRigidbody.Velocity.x * BraveTime.DeltaTime;
                Require(firstStep > 0f && firstStep <= 0.667f, "commit bypassed clamp with 2.5-unit native sweep");
                Require(Near(state.clientSmoothVel.x, state.projectile.specRigidbody.Velocity.x), "commit smoothing kept unclamped velocity");
                plugin.TickProductionRemote(new List<NetworkProjectile> { state });
                Require(Near(state.clock.DisplayTime, committedClock) && state.projectile.transform.position == aligned,
                    "same-frame main loop advanced committed clock or position");
                Require(Near(state.projectile.specRigidbody.Velocity.x * BraveTime.DeltaTime, firstStep), "main loop overwrote bounded initial velocity");
                state.projectile.transform.position += new Vector3(firstStep, 0f, 0f);
                for (int frame = 0; frame < 6; frame++)
                {
                    Time.frameCount++;
                    Time.unscaledDeltaTime = BraveTime.DeltaTime = 1f / 60f;
                    Time.unscaledTime += Time.unscaledDeltaTime;
                    plugin.TickProductionRemote(new List<NetworkProjectile> { state });
                    float step = state.projectile.specRigidbody.Velocity.x * BraveTime.DeltaTime;
                    Require(Math.Abs(step) <= 0.334f, "resume retained oversized commit step");
                    state.projectile.transform.position += new Vector3(step, 0f, 0f);
                }
                Require(state.clock.DisplayTime > committedClock && state.projectile.specRigidbody.Velocity.x > 0f,
                    "resume did not return to forward motion");
            });
            Case("first-sample-and-long-frame-step-caps", delegate {
                NetworkProjectile state = new NetworkProjectile { projectile = new Projectile(), velocity = new Vector2(20f, 0f) };
                state.motion.Add(0f, 0f, 0f, 1f, 1u);
                Vector2 target = ClampProductionTarget(state, new Vector2(10f, 0f), 1f / 60f);
                Require(target.x > 0.6f && target.x < 0.67f, "production count-one path bypassed cap");
                state.motion.Add(0f, 0f, 0f, 1.1f, 2u);
                target = ClampProductionTarget(state, new Vector2(10f, 0f), 1f / 60f);
                Require(target.x > 0.6f && target.x < 0.67f, "production count-two path bypassed cap");
                SourceSampleClock clock = new SourceSampleClock();
                float horizontal = 10f, vertical = 0f;
                clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 0f, 1f / 60f, 20f);
                Require(horizontal > 0.6f && horizontal < 0.67f, "new high-speed bullet locked to 0.02 or teleported");
                horizontal = 100f;
                clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 20f, 0.38f, 20f);
                Require(horizontal < 1.34f, "GC frame swept ten frames of collision");
                horizontal = 100f;
                clock.ClampCorrection(ref horizontal, ref vertical, 3f, 0f, 20f, 0f, 20f);
                Require(Near(horizontal, 3f), "hitstop moved correction");
            });
            Case("split-recovery-expires-within-eight-frames", delegate {
                SourceSampleClock clock = new SourceSampleClock();
                float horizontal, vertical = 0f;
                for (int frame = 0; frame < 12; frame++)
                {
                    horizontal = 0.1f;
                    clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 6f, 1f / 60f);
                }
                horizontal = 10f;
                clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 6f, 0.2f);
                for (int frame = 0; frame < 8; frame++)
                {
                    horizontal = 10f;
                    clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 6f, 1f / 60f);
                }
                Require(Near(horizontal, 0.2f), "old sixty-frame split tail remains");
            });
            Case("production-normal-motion-at-sustained-low-fps", delegate {
                foreach (float delta in new float[] { 0.1f, 0.2f })
                {
                    NetworkProjectile state = new NetworkProjectile { projectile = new Projectile(), velocity = new Vector2(10f, 0f) };
                    state.motion.Add(0f, 0f, 0f, 1f, 1u);
                    float expected = 0f;
                    for (int frame = 0; frame < 200; frame++)
                    {
                        Time.unscaledDeltaTime = delta;
                        expected += 10f * delta;
                        Vector2 target = ClampProductionTarget(state, new Vector2(expected, 0f), delta);
                        if (frame == 0) Require(target.x <= 0.667f, "first long frame bypassed clamp");
                        if (frame > 1) Require(Near(target.x, expected), "normal low-fps movement was capped below native speed");
                        state.projectile.transform.position = new Vector3(target.x, target.y, 0f);
                    }
                }
            });
            Case("production-fps-step-recovers-after-single-split-frame", delegate {
                NetworkProjectile state = new NetworkProjectile { projectile = new Projectile(), velocity = new Vector2(10f, 0f) };
                state.motion.Add(0f, 0f, 0f, 1f, 1u);
                float expected = 0f;
                for (int frame = 0; frame < 90; frame++)
                {
                    float delta = frame < 30 ? 1f / 60f : 0.1f;
                    Time.unscaledDeltaTime = delta;
                    expected += 10f * delta;
                    Vector2 target = ClampProductionTarget(state, new Vector2(expected, 0f), delta);
                    if (frame == 30) Require(expected - target.x > 0.1f, "isolated transition frame did not split");
                    if (frame > 30) Require(Near(target.x, expected), "persistent low fps retained the 1/30 cap");
                    state.projectile.transform.position = new Vector3(target.x, target.y, 0f);
                }
            });
            Case("C3-instantaneous-speed-floor-is-frame-local", delegate {
                SourceSampleClock clock = new SourceSampleClock();
                float horizontal, vertical = 0f;
                for (int frame = 0; frame < 12; frame++)
                {
                    horizontal = 20f / 144f;
                    clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 20f, 1f / 144f, 20f);
                }
                horizontal = 4f;
                clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 20f, 0.2f, 20f);
                Require(horizontal <= 0.667f, "spike was not split");
                horizontal = 4f;
                clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 20f, 1f / 144f, 20f);
                Require(horizontal <= 0.202f && horizontal >= 20f / 144f, "spike permanently enlarged splitLimit");
                clock = new SourceSampleClock();
                horizontal = 4f;
                clock.ClampCorrection(ref horizontal, ref vertical, 0f, 0f, 20f, 0.2f, 20f);
                Require(horizontal <= 1.334f, "first dt spike bypassed clamp");
            });
            Case("C4-joint-host-client-stall", delegate { SimulateJointMotion(1f, true); });
            Case("C4-joint-host-client-half-timescale", delegate { SimulateJointMotion(0.5f, false); });
            Case("C4-joint-host-client-half-timescale-stall", delegate { SimulateJointMotion(0.5f, true); });
            Case("production-shared-clock-half-speed-new-enemy-and-player", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Time.unscaledDeltaTime = 1f / 60f;
                BraveTime.DeltaTime = Time.unscaledDeltaTime * 0.5f;
                for (int frame = 0; frame <= 1200; frame++)
                {
                    Time.unscaledTime = 10f + frame / 60f;
                    plugin.AdvanceReplicaPresentationClock();
                }
                float firstGoal = Time.unscaledTime - ProjectileMotionHistory.Delay;
                Require(Near(plugin.replicaPresentationTime, firstGoal), "shared clock retained 250ms half-speed delay");
                Require(plugin.ReceiveMotionPacket(false, 1u, 1u, 10000u, 30f), "new enemy receive failed");
                Require(plugin.ReceiveMotionPacket(true, 1u, 1u, 10000u, 30f), "new player receive failed");
                NetworkProjectile enemy = plugin.pendingProjectiles[1u];
                PlayerShot player = plugin.teammateShots[PlayerShotKey(2, 1u)];
                Require(Near(enemy.clock.DisplayTime, firstGoal) && Near(player.clock.DisplayTime, firstGoal), "new entity inherited stale shared clock");
                for (int frame = 1; frame <= 6; frame++)
                {
                    Time.unscaledTime = 30f + frame / 60f;
                    plugin.AdvanceReplicaPresentationClock();
                }
                Vector3 spawn = plugin.SampleProductionSpawn(enemy);
                Require(Near(enemy.clock.DisplayTime, Time.unscaledTime - ProjectileMotionHistory.Delay)
                    && Near(spawn.x, 0.45f), "delayed spawn did not consume wall-domain shared clock");
                float frozen = plugin.replicaPresentationTime;
                BraveTime.DeltaTime = 0f;
                for (int frame = 1; frame <= 15; frame++)
                {
                    Time.unscaledTime = 30.1f + frame / 60f;
                    plugin.AdvanceReplicaPresentationClock();
                    Require(Near(plugin.replicaPresentationTime, frozen), "shared clock advanced while paused");
                }
                BraveTime.DeltaTime = Time.unscaledDeltaTime * 0.5f;
                for (int frame = 1; frame <= 180; frame++)
                {
                    Time.unscaledTime = 30.35f + frame / 60f;
                    plugin.AdvanceReplicaPresentationClock();
                }
                Require(Near(plugin.replicaPresentationTime, Time.unscaledTime - ProjectileMotionHistory.Delay), "shared clock never recovered after half-speed pause");
            });
            Case("C4-player-velocity-published-in-wall-time-domain", delegate {
                PlayerShot shot = new PlayerShot { frame = new NetworkProjectile { projectile = new Projectile() } };
                shot.frame.projectile.specRigidbody.Velocity = new Vector2(10f, 0f);
                Time.unscaledDeltaTime = 1f / 60f;
                BraveTime.DeltaTime = Time.unscaledDeltaTime * 0.5f;
                ReadProductionPlayerVelocity(shot);
                Require(Near(shot.frame.velocity.x, 5f), "player velocity stayed in game time during slow motion");
                Time.unscaledDeltaTime = 0.25f;
                BraveTime.DeltaTime = 1f / 30f;
                ReadProductionPlayerVelocity(shot);
                Require(Near(shot.frame.velocity.x, 10f / 7.5f), "player velocity overpredicted clamped stall");
            });
            Case("production-teammate-clock-and-correction-hold-during-pause", delegate {
                foreach (bool linear in new bool[] { false, true })
                    foreach (float pause in new float[] { 0.25f, 15f })
                    {
                        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                        PlayerShot shot = new PlayerShot { frame = new NetworkProjectile { velocity = new Vector2(10f, 0f) }, modelLinear = linear };
                        shot.motion.Add(0f, 0f, 0f, 19.9f, 1u, 10f, 0f);
                        shot.motion.Add(1f, 0f, 0f, 20f, 2u, 10f, 0f);
                        shot.model.Seed(20f, 1f, 0f, 0f, 10f, 0f);
                        shot.clock.Seed(20f);
                        tk2dSprite sprite = new tk2dSprite();
                        sprite.transform.position = new Vector3(1f, 0f, 0f);
                        BraveTime.DeltaTime = 0f;
                        Time.unscaledDeltaTime = 1f / 60f;
                        for (int frame = 1; frame <= (int)(pause * 60f); frame++)
                        {
                            Time.unscaledTime = 20.055f + frame / 60f;
                            Vector3 displayed = plugin.SampleProductionPlayer(shot, sprite);
                            Require(displayed == sprite.transform.position && Near(shot.clock.DisplayTime, 20f),
                                "teammate moved or clock advanced while paused");
                        }
                        BraveTime.DeltaTime = Time.unscaledDeltaTime;
                        Time.unscaledTime += Time.unscaledDeltaTime;
                        Vector3 resumed = plugin.SampleProductionPlayer(shot, sprite);
                        Require(shot.clock.DisplayTime > 20f && resumed.x > 1f && resumed.x - 1f <= 0.334f,
                            "teammate resume stalled or bypassed correction clamp");
                    }
            });
            Case("C5-new-id-inherits-current-calibration-without-realign", delegate {
                foreach (bool teammate in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                    plugin.ReceiveMotionPacket(teammate, 1u, 1u, 999000u, 20f);
                    plugin.ReceiveMotionPacket(teammate, 1u, 2u, 10000u, 20.05f);
                    plugin.ReceiveMotionPacket(teammate, 1u, 3u, 10050u, 20.1f);
                    plugin.ReceiveMotionPacket(teammate, 1u, 4u, 10100u, 20.15f);
                    plugin.replicaPresentationTime = 20f;
                    Require(plugin.ReceiveMotionPacket(teammate, 2u, 5u, 10150u, 20.2f), "post-calibration new id failed");
                    float display = teammate ? plugin.teammateShots[PlayerShotKey(2, 2u)].clock.DisplayTime : plugin.pendingProjectiles[2u].clock.DisplayTime;
                    Require(Near(display, 20f), "new id forced wall-clock realign because calibration defaulted to zero");
                }
            });
            Case("C5-keepalive-phases-distribute-same-frame-wave", delegate {
                int[] histogram = new int[28];
                for (uint id = 1; id <= 160; id++)
                {
                    NetworkProjectile state = new NetworkProjectile { id = id, velocity = new Vector2(10f, 0f) };
                    MarkHostProjectileSent(state, 10f);
                    state.position = new Vector3(0.5f, 0f, 0f);
                    MarkHostProjectileSent(state, 10.05f);
                    for (int frame = 1; frame < histogram.Length; frame++)
                    {
                        float now = 10.05f + frame / 60f;
                        state.position = new Vector3((now - 10f) * 10f, 0f, 0f);
                        if (!HostProjectileNeedsSend(state, now)) continue;
                        histogram[frame]++;
                        Require(now - 10.05f <= 0.45f, "stagger exceeded safe keepalive bound");
                        break;
                    }
                }
                int peak = 0, occupied = 0, total = 0;
                foreach (int count in histogram) { peak = Math.Max(peak, count); if (count > 0) occupied++; total += count; }
                Require(total == 160 && occupied >= 12 && peak <= 20, "same-frame wave keepalives remained synchronized");
            });
            Case("C5-zero-wire-script-motion-and-real-stop", delegate {
                ProjectileMotionHistory history = new ProjectileMotionHistory();
                history.Add(0f, 0f, 0f, 1f, 1u, 0f, 0f);
                history.Add(1f, 0f, 0f, 1.1f, 2u, 0f, 0f);
                float horizontal, vertical, depth;
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 2f), "moving zero-wire script held instead of using secant");
                history.Add(1f, 0f, 0f, 1.2f, 3u, 0f, 0f);
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 1f), "stationary script retained secant");
                history.Add(2f, 0f, 0f, 1.3f, 4u, 10f, 0f);
                history.Add(3f, 0f, 0f, 1.4f, 5u, 0f, 0f);
                history.Extrapolate(0.1f, 0f, 0f, out horizontal, out vertical, out depth);
                Require(Near(horizontal, 3f), "real velocity-to-zero stop extrapolated old movement");
            });
            Case("production-receive-transform-motion-and-moving-to-stop", delegate {
                foreach (bool teammate in new bool[] { false, true })
                    foreach (bool transformDriven in new bool[] { false, true })
                    {
                        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                        Projectile native = new Projectile();
                        NetworkProjectile host = new NetworkProjectile { id = 1u, projectile = native };
                        for (uint sample = 0; sample < 3; sample++)
                        {
                            Time.unscaledTime = 20f + sample * 0.1f;
                            native.transform.position = new Vector3(sample == 2 && transformDriven ? 1f : sample, 0f, -1f);
                            native.specRigidbody.Velocity = new Vector2(transformDriven || sample == 2 ? 0f : 10f, 0f);
                            plugin.ReadHostProjectile(host);
                            byte[] packet = MotionPacket(teammate, 1u, sample + 1u, 10000u + sample * 100u);
                            if (teammate)
                            {
                                BitConverter.GetBytes(host.position.x).CopyTo(packet, PlayerShotHeaderSize + 12);
                                BitConverter.GetBytes(host.velocity.x).CopyTo(packet, PlayerShotHeaderSize + 24);
                                Require(plugin.HandlePlayerShots(packet), "player receive rejected transform/stop sample");
                            }
                            else
                            {
                                plugin.WriteProjectileRecord(packet, ProjectileHeaderSize, host);
                                plugin.HandleProjectileSnapshot(packet);
                            }
                            ProjectileMotionHistory history = plugin.ReceivedHistory(teammate, 1u);
                            NetworkProjectile received = teammate ? plugin.teammateShots[PlayerShotKey(2, 1u)].frame : plugin.pendingProjectiles[1u];
                            Require(history.Count == sample + 1 && received.sequence == sample + 1u, "production receive did not add each sample");
                            if (sample == 0) continue;
                            SourceSampleClock clock = new SourceSampleClock();
                            clock.Seed(history.NewestTime + 0.1f);
                            float horizontal, vertical, depth;
                            byte mode = clock.SampleTarget(history, RemoteProjectileExtrapolationLimit,
                                received.velocity.x, received.velocity.y, out horizontal, out vertical, out depth);
                            Require(mode == SourceSampleClock.ModeExtrap, "receive history did not reach production extrapolator");
                            Require(Near(horizontal, sample == 1 ? 2f : native.transform.position.x),
                                "receive path lost transform secant or extrapolated through a real stop");
                            if (sample == 2) Require(history.RecentSpeed() > 1f && received.velocity.sqrMagnitude == 0f,
                                "stop test lacks prior motion or latest zero velocity");
                        }
                    }
            });
            Case("C5-long-pause-preserves-live-projectile", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                NetworkProjectile state = new NetworkProjectile { id = 1u, projectile = new Projectile(), lastPacket = 10f };
                state.motion.Add(0f, 0f, 0f, 10f, 1u);
                plugin.remoteProjectiles[1u] = state;
                for (int frame = 0; frame < 900; frame++)
                {
                    Time.frameCount = frame + 1;
                    Time.unscaledTime = 10f + frame / 60f;
                    BraveTime.DeltaTime = 0f;
                    plugin.TickProductionRemote(new List<NetworkProjectile> { state });
                }
                Require(plugin.remoteProjectiles.ContainsKey(1u) && state.silence == 0f, "paused projectile expired on wall time");
                BraveTime.DeltaTime = 1f / 60f;
                Time.frameCount++;
                plugin.TickProductionRemote(new List<NetworkProjectile> { state });
                Require(plugin.remoteProjectiles.ContainsKey(1u), "resume expired paused projectile before fresh snapshot");
                Require(state.clock.DisplayTime > 24f, "long pause left clock permanently behind wall-time samples");
                for (int frame = 0; frame < 610; frame++)
                {
                    Time.frameCount++;
                    plugin.TickProductionRemote(new List<NetworkProjectile> { state });
                }
                Require(!plugin.remoteProjectiles.ContainsKey(1u), "unpaused stale projectile never expired");
            });
            Case("draw-smoothing-projectile-offset-bounded-and-restored", delegate {
                DrawSmoothing.ClearAll();
                Projectile projectile = new Projectile();
                projectile.transform.position = new Vector3(5f, 2f, -1f);
                for (int frame = 0; frame < 100; frame++)
                {
                    DrawSmoothing.Corrected(projectile, new Vector2(0.08f, 0f), Vector2.zero);
                    Camera.Before();
                    Require(projectile.transform.position.x - 5f <= 0.126f, "visual separated from collider");
                    Camera.After();
                    Require(Near(projectile.transform.position.x, 5f), "render offset leaked into physics");
                }
                DrawSmoothing.Corrected(projectile, new Vector2(2f, 0f), Vector2.zero);
                Camera.Before();
                Require(Near(projectile.transform.position.x, 5f), "large jump retained visual offset");
                Camera.After();
                DrawSmoothing.ClearAll();
            });
            Console.WriteLine("MOTION_20261201 checks=" + checks + " failures=" + failures + " nativeUnity=false productionMembers=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
