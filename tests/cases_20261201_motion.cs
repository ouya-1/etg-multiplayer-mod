using System;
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
                Require(Near(state.hostAnchorVel.x, 10f) && Near(state.hostGameTime, 0f), "pause changed anchor");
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
                    foreach (uint firstSource in new uint[] { 999000u, 10u })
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
            Case("projectile-minimum-survives-expensive-ghost-phase", delegate {
                FrameWorkGovernor governor = new FrameWorkGovernor();
                governor.BeginFrame(0);
                governor.Enter(FrameWorkGovernor.PhaseState, 0);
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
                Time.frameCount++;
                AdvanceProductionClock(state, BraveTime.DeltaTime);
                Require(state.clock.DisplayTime > committed, "next frame did not advance");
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
                        expected += 10f * delta;
                        Vector2 target = ClampProductionTarget(state, new Vector2(expected, 0f), delta);
                        Require(Near(target.x, expected), "normal low-fps movement was capped below native speed");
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
                    expected += 10f * delta;
                    Vector2 target = ClampProductionTarget(state, new Vector2(expected, 0f), delta);
                    if (frame == 30) Require(expected - target.x > 0.1f, "isolated transition frame did not split");
                    if (frame > 30) Require(Near(target.x, expected), "persistent low fps retained the 1/30 cap");
                    state.projectile.transform.position = new Vector3(target.x, target.y, 0f);
                }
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
