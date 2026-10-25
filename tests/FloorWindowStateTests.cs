// #327 offline regression: FloorWindowState D1/D2 pure transitions.
// Compiled with csc -langversion:5; no Unity, no game.
using System;

namespace EtgMultiplayer
{
    public static class FloorWindowStateTests
    {
        private static int checks;
        private static int failures;

        private static void Check(bool value, string name)
        {
            checks++;
            if (value) { Console.WriteLine("PASS " + name); return; }
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        public static int Main()
        {
            Check(FloorWindowState.Decay(-1f, 1f) == -1f, "idle -1 stays -1 after one tick");
            Check(FloorWindowState.Decay(0f, 1f) == 0f, "idle 0 stays 0 after one tick");
            Check(FloorWindowState.Decay(1.5f, 0.5f) == 1f, "positive timer decays by dt");
            Check(FloorWindowState.Decay(0.1f, 1f) == 0f, "positive timer clamps to 0, not negative");
            Check(FloorWindowState.Complete(0f, true) == -1f, "complete clears matching descriptor window");
            Check(FloorWindowState.Complete(0f, false) == -1f, "complete clears advanced descriptor window");
            Check(FloorWindowState.Complete(1.5f, false) == -1f, "complete clears positive timer even on advance");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}