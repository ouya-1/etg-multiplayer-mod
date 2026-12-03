using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int clockChecks, clockFailures;
        private void PresentNativeExplosionDefaultSound(ExplosionView view) { explosionSoundPlayed++; }

        private static void ClockCheck(bool condition, string label)
        {
            clockChecks++;
            if (!condition) { clockFailures++; Console.WriteLine("FAIL " + label); }
        }

        private static EnemyExplosionWire.Frame ClockFrame(byte kind, uint sequence)
        {
            uint stamp = unchecked((uint)Environment.TickCount);
            return new EnemyExplosionWire.Frame { Enemy = new Guid("11111111222233334444555566667777"),
                Kind = kind, Sequence = sequence, Fps = 20, RoomX = 4, RoomY = 5,
                CreatedMs = stamp, SentMs = stamp };
        }

        private static EtgMultiplayerPlugin ClockClient()
        {
            Time.unscaledTime = 100f;
            BraveTime.ScaledTimeSinceStartup = 10f;
            var client = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
            Switch(client);
            SetClientRoom(4, 5);
            return client;
        }

        private static void AdvanceClock(EtgMultiplayerPlugin plugin, float wallSeconds, float scale)
        {
            Time.unscaledTime += wallSeconds;
            BraveTime.ScaledTimeSinceStartup += wallSeconds * scale;
            Time.frameCount++;
            plugin.TickEnemyExplosionVisuals();
        }

        private static void Lifetime(byte kind)
        {
            var client = ClockClient();
            var frame = ClockFrame(kind, 10);
            byte[] packet = EnemyExplosionWire.Encode(frame, client.ProtocolRevision);
            client.HandleEnemyExplosionVisual(packet);
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            var view = client.explosionViews[frame.Sequence];
            float duration = kind == EnemyExplosionWire.Warning ? .65f : 6f;
            ClockCheck(!view.go.destroyed, "accepted live effect " + kind);
            AdvanceClock(client, 20f, 0f);
            ClockCheck(client.explosionViews.ContainsKey(frame.Sequence) && !view.go.destroyed,
                "pause retains effect beyond wall deadline " + kind);
            AdvanceClock(client, duration * 50f, .01f);
            ClockCheck(client.explosionViews.ContainsKey(frame.Sequence), "one percent speed retains half-lived effect " + kind);
            client.HandleEnemyExplosionVisual(packet);
            ClockCheck(client.explosionRendered == 1, "repeated packet never restarts slowed effect " + kind);
            AdvanceClock(client, duration * .49f, 1f);
            ClockCheck(client.explosionViews.ContainsKey(frame.Sequence), "resumed effect survives before deadline " + kind);
            AdvanceClock(client, duration * .02f, 1f);
            ClockCheck(!client.explosionViews.ContainsKey(frame.Sequence) && view.go.destroyed,
                "game clock retires effect after remaining duration " + kind);
            bool childrenGone = true;
            foreach (GameObject child in view.owned) childrenGone &= child.destroyed;
            ClockCheck(childrenGone, "retirement clears owned children " + kind);
        }

        private static void EndAndReset()
        {
            var client = ClockClient();
            var frame = ClockFrame(EnemyExplosionWire.Warning, 20);
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            var view = client.explosionViews[frame.Sequence];
            var ending = ClockFrame(EnemyExplosionWire.End, 21);
            ending.Target = frame.Sequence;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(ending, client.ProtocolRevision));
            ClockCheck(view.go.destroyed && client.explosionViews.Count == 0, "End retires while game time stopped");
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
            ClockCheck(client.explosionViews.Count == 0, "End prevents duplicate resurrection");
            frame.Sequence = 22;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            view = client.explosionViews[frame.Sequence];
            client.ClearEnemyExplosionVisuals();
            ClockCheck(view.go.destroyed && client.explosionViews.Count == 0, "clear retires paused view");
            frame.Sequence = 23;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            view = client.explosionViews[frame.Sequence];
            SetClientRoom(9, 9);
            AdvanceClock(client, 0f, 0f);
            ClockCheck(view.go.destroyed && client.explosionViews.Count == 0, "room change retires paused view");
        }

        private static void TransportClock()
        {
            var host = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
            Switch(host);
            Time.unscaledTime = 100f;
            BraveTime.ScaledTimeSinceStartup = 10f;
            host.explosionPulseAt = 1000f;
            host.QueueEnemyExplosionVisual(ClockFrame(EnemyExplosionWire.Blast, 30));
            ClockCheck(host.broadcast.Count == 1, "initial network send");
            AdvanceClock(host, .11f, 0f);
            ClockCheck(host.broadcast.Count == 2, "retry still follows wall time during pause");
            AdvanceClock(host, .7f, 0f);
            ClockCheck(host.explosionSends.Count == 0 && host.broadcast.Count == 2,
                "retry expiry still follows wall time during pause");

            var client = ClockClient();
            var old = ClockFrame(EnemyExplosionWire.Blast, 31);
            old.CreatedMs = old.SentMs - 801u;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(old, client.ProtocolRevision));
            ClockCheck(client.explosionViews.Count == 0, "network stale age remains milliseconds");
        }

        private static void RetryPhase(byte kind, float[] steps, float[] scales, float expectedPhase)
        {
            var host = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
            Switch(host);
            Time.unscaledTime = 100f;
            BraveTime.ScaledTimeSinceStartup = 10f;
            host.explosionPulseAt = 1000f;
            var frame = ClockFrame(kind, 40);
            host.QueueEnemyExplosionVisual(frame);
            for (int index = 0; index < steps.Length; index++)
                AdvanceClock(host, steps[index], scales[index]);
            EnemyExplosionWire.Frame retry;
            EnemyExplosionWire.TryRead(host.broadcast[host.broadcast.Count - 1], host.ProtocolRevision, out retry);
            retry.SentMs = unchecked((uint)Environment.TickCount);
            retry.CreatedMs = retry.SentMs - 300u;
            byte[] packet = EnemyExplosionWire.Encode(retry, host.ProtocolRevision);
            var client = ClockClient();
            BraveTime.ScaledTimeSinceStartup = 1234f;
            client.HandleEnemyExplosionVisual(packet);
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            var view = client.explosionViews[frame.Sequence];
            var animator = AnimatorOf(view.owned[0]);
            ClockCheck(Near(animator.playedStart, expectedPhase),
                "lost first packet recovers host game phase " + kind + " expected=" + expectedPhase + " actual=" + animator.playedStart);
            if (kind == EnemyExplosionWire.Warning)
                ClockCheck(Near(view.expires - BraveTime.ScaledTimeSinceStartup, .65f - expectedPhase),
                    "warning remaining lifetime subtracts host game phase " + expectedPhase);
            else
                ClockCheck(view.soundAgeMs == 300u, "sound age remains transport milliseconds");
            AdvanceClock(client, 2f, 0f);
            client.HandleEnemyExplosionVisual(packet);
            ClockCheck(animator.playCalls == 1 && client.explosionRendered == 1,
                "duplicate does not rewind accepted phase " + kind);
            client.ClearEnemyExplosionVisuals();
            client.HandleEnemyExplosionVisual(packet);
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            animator = AnimatorOf(client.explosionViews[frame.Sequence].owned[0]);
            ClockCheck(Near(animator.playedStart, expectedPhase), "recovery reuses host phase after local clear " + kind);
            client.ClearEnemyExplosionVisuals();
        }

        private static void PhaseWire()
        {
            var frame = ClockFrame(EnemyExplosionWire.Warning, 50);
            byte[] packet = EnemyExplosionWire.Encode(frame, WireProtocol.Revision);
            ClockCheck(packet.Length == 100, "phase wire is 100 bytes");
            if (packet.Length != 100) return;
            var legacy = new byte[96];
            Array.Copy(packet, legacy, legacy.Length);
            ClockCheck(!EnemyExplosionWire.Valid(legacy, WireProtocol.Revision), "legacy phase-less packet rejected");
            ClockCheck(!EnemyExplosionWire.Valid(packet, (byte)(WireProtocol.Revision - 1)), "mixed revision rejected");
            foreach (float phase in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -.001f })
            {
                Array.Copy(BitConverter.GetBytes(phase), 0, packet, 96, 4);
                ClockCheck(!EnemyExplosionWire.Valid(packet, WireProtocol.Revision), "invalid phase rejected " + phase);
            }
            foreach (float phase in new float[] { 0f, .003f, .75f })
            {
                Array.Copy(BitConverter.GetBytes(phase), 0, packet, 96, 4);
                EnemyExplosionWire.Frame decoded;
                ClockCheck(EnemyExplosionWire.TryRead(packet, WireProtocol.Revision, out decoded), "finite phase admitted " + phase);
                byte[] roundtrip = EnemyExplosionWire.Encode(decoded, WireProtocol.Revision);
                ClockCheck(Near(BitConverter.ToSingle(roundtrip, 96), phase), "phase roundtrip " + phase);
            }
            var replay = new EnemyExplosionWire.Replay();
            uint age;
            frame.CreatedMs = uint.MaxValue - 10u;
            frame.SentMs = 5u;
            ClockCheck(replay.Accept(frame, 100u, out age) && age == 16u, "transport tick wrap preserved");
            replay.Clear();
            var end = ClockFrame(EnemyExplosionWire.End, 51);
            end.Target = frame.Sequence;
            ClockCheck(replay.Accept(end, end.SentMs, out age), "end accepted before retry");
            frame.CreatedMs = frame.SentMs = end.SentMs;
            ClockCheck(!replay.Accept(frame, end.SentMs, out age), "ended phase cannot revive from retry");
        }

        private static void PendingFences()
        {
            var client = ClockClient();
            var warning = ClockFrame(EnemyExplosionWire.Warning, 60);
            var end = ClockFrame(EnemyExplosionWire.End, 61);
            end.Target = warning.Sequence;
            byte[] packet = EnemyExplosionWire.Encode(warning, client.ProtocolRevision);
            client.HandleEnemyExplosionVisual(packet);
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(end, client.ProtocolRevision));
            client.HandleEnemyExplosionVisual(packet);
            AdvanceClock(client, 0f, 0f);
            ClockCheck(client.explosionRendered == 0, "End cancels a queued warning before it can flash or revive");

            warning.Sequence = 62;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(warning, client.ProtocolRevision));
            SetClientRoom(4, 5);
            AdvanceClock(client, 0f, 0f);
            ClockCheck(client.explosionRendered == 0, "queued warning cannot cross into another room object with the same coordinates");

            warning.Sequence = 63;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(warning, client.ProtocolRevision));
            AdvanceClock(client, 1f, 0f);
            ClockCheck(client.explosionRendered == 0, "wall-clock expiry also applies after queue admission");

            warning.Sequence = 64;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(warning, client.ProtocolRevision));
            client.dummiesAllowed = false;
            AdvanceClock(client, 0f, 0f);
            ClockCheck(client.explosionRendered == 0, "presentation requires readiness at drain");

            client.dummiesAllowed = true;
            warning.Sequence = 65;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(warning, client.ProtocolRevision));
            client.ClearEnemyExplosionVisuals();
            AdvanceClock(client, 0f, 0f);
            ClockCheck(client.explosionRendered == 0 && client.pendingExplosionVisuals.Count == 0, "floor clear discards queued presentation");

            var first = ClockFrame(EnemyExplosionWire.Blast, 67);
            var second = ClockFrame(EnemyExplosionWire.Blast, 66);
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(first, client.ProtocolRevision));
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(second, client.ProtocolRevision));
            AdvanceClock(client, 0f, 0f);
            ClockCheck(client.explosionRendered == 2 && client.explosionSoundPlayed == 2,
                "tick presents both approved blasts and plays the sound once per view");
            ClockCheck(client.explosionViews[67].go.GetInstanceID() < client.explosionViews[66].go.GetInstanceID(),
                "presentation follows arrival order rather than sorting sequences");
        }

        public static int RunIssue1293()
        {
            Main();
            Lifetime(EnemyExplosionWire.Blast);
            Lifetime(EnemyExplosionWire.ChainBlast);
            Lifetime(EnemyExplosionWire.Warning);
            EndAndReset();
            TransportClock();
            RetryPhase(EnemyExplosionWire.Warning, new float[] { .30f }, new float[] { .01f }, .003f);
            RetryPhase(EnemyExplosionWire.Warning, new float[] { .30f }, new float[] { 0f }, 0f);
            RetryPhase(EnemyExplosionWire.Warning, new float[] { .11f, .22f }, new float[] { 1f, .01f }, .1122f);
            RetryPhase(EnemyExplosionWire.Warning, new float[] { .11f, .22f }, new float[] { .01f, 1f }, .2211f);
            RetryPhase(EnemyExplosionWire.Blast, new float[] { .30f }, new float[] { .01f }, .003f);
            RetryPhase(EnemyExplosionWire.ChainBlast, new float[] { .30f }, new float[] { 0f }, 0f);
            PhaseWire();
            PendingFences();
            Console.WriteLine("EXPLOSION1293 checks={0} failures={1}", clockChecks, clockFailures);
            return clockFailures == 0 ? 0 : 1;
        }
    }
}
