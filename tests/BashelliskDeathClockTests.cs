using System;
using UnityEngine;

public static class BashelliskClockRunner
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunClock(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int clockChecks, clockFailures;
        private static void ClockCheck(bool condition, string label)
        {
            clockChecks++;
            if (!condition) { clockFailures++; Console.WriteLine("FAIL " + label); }
        }

        public static int RunClock()
        {
            Time.unscaledTime = BraveTime.ScaledTimeSinceStartup = 0f;
#if CAPTURE
            var plugin = Instance = new EtgMultiplayerPlugin();
            var controller = new BashelliskDeathController();
            controller.head.Body.Add(controller.head);
            plugin.enemyStates.Add(0, new EnemyState { actor = controller.actor });
            var capture = plugin.BeginBashelliskCapture(controller);
            ClockCheck(capture != null && plugin.BashelliskCaptureCurrent(capture), "host begins native death capture");
            Time.unscaledTime = 30f;
            BraveTime.ScaledTimeSinceStartup = .3f;
            ClockCheck(plugin.BashelliskCaptureCurrent(capture), "host retains capture through native 0.3 scaled-second segment wait");
            plugin.TickBashelliskDeathCaptures();
            ClockCheck(plugin.bashelliskDeathCaptures.Count == 1 && !capture.sampler.disposed,
                "host keeps resources and samples after thirty wall seconds");
            Time.unscaledTime = 300f;
            plugin.TickBashelliskDeathCaptures();
            ClockCheck(plugin.BashelliskCaptureCurrent(capture), "host pause does not expire death capture");
            BraveTime.ScaledTimeSinceStartup = 7.99f;
            ClockCheck(plugin.BashelliskCaptureCurrent(capture), "host retains existing game lifetime bound");
            BraveTime.ScaledTimeSinceStartup = 8f;
            plugin.TickBashelliskDeathCaptures();
            ClockCheck(plugin.bashelliskDeathCaptures.Count == 0 && capture.sampler.disposed,
                "host game deadline releases capture resources");
            capture = plugin.BeginBashelliskCapture(controller);
            plugin.ClearBashelliskDeathCaptures();
            ClockCheck(!plugin.BashelliskCaptureCurrent(capture) && capture.resources.disposed,
                "host clear invalidates paused generation");
#else
            var plugin = new EtgMultiplayerPlugin { IsClient = true };
            var room = new Dungeonator.RoomHandler();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            GameManager.Instance.Dungeon.data.room = room;
            var actor = plugin.Track(new AIActor());
            plugin.HandleBashelliskDeath(Packet(1));
            ClockCheck(plugin.TryBeginBashelliskDeathView(0, actor), "client binds native death stream");
            var stream = plugin.bashelliskDeathStreams[0];
            var view = stream.view;
            Time.unscaledTime = 30f;
            BraveTime.ScaledTimeSinceStartup = .3f;
            plugin.HandleBashelliskDeath(Packet(2));
            plugin.TickBashelliskDeathStreams();
            ClockCheck(!stream.closed && !view.disposed && stream.frame != null && stream.frame.Sequence == 2,
                "client applies later native segment after thirty wall seconds");
            Time.unscaledTime = 300f;
            plugin.TickBashelliskDeathStreams();
            ClockCheck(!stream.closed && !view.disposed, "client pause retains death stream");
            plugin.HandleBashelliskDeath(Packet(3, 0, true));
            plugin.TickBashelliskDeathStreams();
            ClockCheck(stream.closed && view.disposed, "terminal closes paused native death view");
            plugin.HandleBashelliskDeath(Packet(4));
            ClockCheck(stream.frame != null && stream.frame.Ended, "late frame cannot reopen terminal");
            plugin.ClearBashelliskDeathStreams();
            plugin.HandleBashelliskDeath(Packet(1));
            stream = plugin.bashelliskDeathStreams[0];
            BraveTime.ScaledTimeSinceStartup = 8.29f;
            plugin.TickBashelliskDeathStreams();
            ClockCheck(!stream.closed, "client retains bound measured from its first receive");
            BraveTime.ScaledTimeSinceStartup = 8.31f;
            plugin.TickBashelliskDeathStreams();
            ClockCheck(stream.closed, "client game deadline closes owner");
            plugin.ClearBashelliskDeathStreams();
#endif
            Console.WriteLine("BASHELLISK-DEATH-CLOCK checks={0} failures={1}", clockChecks, clockFailures);
            return clockFailures == 0 ? 0 : 1;
        }
    }
}
