// #327 offline regression: FloorWindowState D1/D2 pure transitions and the client pose gate.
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
            Check(FloorWindowState.PoseGate(false, false, false) == null, "pose flows on an ordinary frame");
            Check(FloorWindowState.PoseGate(true, false, false) == "pending-start", "start in progress withholds the pose");
            Check(FloorWindowState.PoseGate(false, true, false) == "follow-window", "floor change window withholds the pose");
            Check(FloorWindowState.PoseGate(true, true, false) == "pending-start", "pending start keeps precedence over the window");
            Check(FloorWindowState.PoseGate(true, false, true) == null,
                "established floor: an input-lock re-arm (boss intro, conversation) keeps the pose flowing");
            Check(FloorWindowState.PoseGate(true, true, true) == "pending-start",
                "established floor still withholds the pose inside a floor change window (label unchanged)");
            Check(FloorWindowState.PoseGate(false, true, true) == "follow-window",
                "established floor does not open the floor change window");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}