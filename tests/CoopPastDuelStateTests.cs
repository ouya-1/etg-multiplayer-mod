using System;
using EtgMultiplayer;

public static class CoopPastDuelStateTests
{
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    public static int Main()
    {
        try
        {
            int[] alive = new int[] { 0, 1, 2, 3 };
            int[] matches = new int[4];
            int slotA;
            int slotB;
            Check(CoopPastDuelRules.ChoosePair(alive, matches, out slotA, out slotB) && slotA == 0 && slotB == 1,
                "first pair is the lowest two connected slots");
            matches[0]++;
            matches[1]++;
            Check(CoopPastDuelRules.ChoosePair(alive, matches, out slotA, out slotB) && slotA == 2 && slotB == 3,
                "three/four-player rotation reaches the spectator slots");
            matches[2]++;
            matches[3]++;
            Check(CoopPastDuelRules.ChoosePair(alive, matches, out slotA, out slotB) && slotA == 0 && slotB == 1,
                "equal match counts return to the smallest pair");

            Check(CoopPastDuelRules.ChooseWinner(0, 1, true, false, -1, -1) == 1,
                "dead A means B wins");
            Check(CoopPastDuelRules.ChooseWinner(0, 1, false, true, -1, -1) == 0,
                "dead B means A wins");
            Check(CoopPastDuelRules.ChooseWinner(0, 1, true, true, 1, 0) == -1,
                "simultaneous death has no match winner");
            Check(CoopPastDuelRules.ChooseWinner(2, 3, true, true, 2, 3) == -1,
                "last hit facts do not invent a survivor after double knockout");
            Check(CoopPastDuelRules.ChooseWinner(0, 1, true, false, 0, 1) == 1,
                "actual death decides even if last hit came from the victim");
            Check(CoopPastDuelRules.ChooseWinner(0, 1, false, false, 0, 1) == -1,
                "an authorized hit alone does not fabricate a winner");

            Check(CoopPastDuelRules.SegmentHitsBox(0f, 0f, 2f, 0f, 1f, 0f, 0.25f, 0.25f),
                "shot segment crosses the actual hitbox");
            Check(CoopPastDuelRules.SegmentHitsBox(0f, 2f, 2f, 2f, 1f, 0f, 0.25f, 0.25f) == false,
                "parallel segment outside the hitbox misses");
            Check(CoopPastDuelRules.SegmentHitsBox(0f, 0f, 0.5f, 0f, 1f, 0f, 0.25f, 0.25f) == false,
                "short segment stopping before the hitbox misses");
            Check(CoopPastDuelRules.SegmentHitsBox(1f, 0f, 1f, 0f, 1f, 0f, 0.25f, 0.25f),
                "a sample inside the hitbox counts once");
            Check(CoopPastDuelRules.SegmentHitsBox(0f, 0f, 2f, 0f, 1f, 0f, 0f, 0.25f),
                "degenerate-width hitbox uses the same segment rule");
            Check(CoopPastDuelRules.SegmentHitsBox(0f, 0f, 2f, 0f, 1f, 0f, 0.25f, 0.25f),
                "segment sweep is deterministic");

            Console.WriteLine("COOPPAST_DUEL_STATE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
