using System;

// Standalone runner for the game-free fixture counterexamples.  Compiling just
// the pure accounting module and the counterexample suite into a console
// program lets the rules be verified without starting Enter the Gungeon (the
// same suite also runs inside the in-game smoke test).
internal static class FixtureCounterexampleRunner
{
    private static int failures;

    private static int Main()
    {
        StutterFixtureCounterexamples.Run(Check);
        TransactionCounterexamples.Run(Check);
        Console.WriteLine(failures == 0
            ? "FIXTURE-COUNTEREXAMPLES: all rules verified"
            : "FIXTURE-COUNTEREXAMPLES: " + failures + " rule(s) FAILED");
        return failures == 0 ? 0 : 1;
    }

    private static void Check(string what, bool ok)
    {
        if (!ok) failures++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
    }
}
