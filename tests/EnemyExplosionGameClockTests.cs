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
            var view = client.explosionViews[frame.Sequence];
            var ending = ClockFrame(EnemyExplosionWire.End, 21);
            ending.Target = frame.Sequence;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(ending, client.ProtocolRevision));
            ClockCheck(view.go.destroyed && client.explosionViews.Count == 0, "End retires while game time stopped");
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
            ClockCheck(client.explosionViews.Count == 0, "End prevents duplicate resurrection");
            frame.Sequence = 22;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
            view = client.explosionViews[frame.Sequence];
            client.ClearEnemyExplosionVisuals();
            ClockCheck(view.go.destroyed && client.explosionViews.Count == 0, "clear retires paused view");
            frame.Sequence = 23;
            client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(frame, client.ProtocolRevision));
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

        public static int RunIssue1293()
        {
            Main();
            Lifetime(EnemyExplosionWire.Blast);
            Lifetime(EnemyExplosionWire.ChainBlast);
            Lifetime(EnemyExplosionWire.Warning);
            EndAndReset();
            TransportClock();
            Console.WriteLine("EXPLOSION1293 checks={0} failures={1}", clockChecks, clockFailures);
            return clockFailures == 0 ? 0 : 1;
        }
    }
}
