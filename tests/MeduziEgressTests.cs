using System;
using System.Collections.Generic;
using System.IO;

// Focused offline fixture for the R79/R80 Meduzi boss-egress entry gate.
// It compiles the REAL extracted methods FullRunBossExitConnectionReady and
// FullRunBossExitConnectionBlocker (from tests/RealPlayFullRun.cs) against the minimal
// RoomHandler surface those methods touch, so each required sub-condition can be exercised
// independently and a mutant that drops any one sub-condition must be caught.
//
// This is an offline unit harness: no Unity, no network, nativeUnityExecution=false.

namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public bool IsSealed;
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
    }
}

public sealed partial class RealPlayProbe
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

    private static void Equal(string expected, string actual, string name)
    {
        Check(expected == actual, name + " [expected=" + (expected ?? "<null>") + " actual=" + (actual ?? "<null>") + "]");
    }

    // Real methods are injected here by the extraction step (MeduziEgressMethods.cs).
    // See tests/test_meduzi_egress.ps1.

    public static int Main(string[] args)
    {
        RunMeduziEgressChecks();
        Console.WriteLine("MEDUZI-EGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }

    private static void RunMeduziEgressChecks()
    {
        Dungeonator.RoomHandler boss = new Dungeonator.RoomHandler();
        Dungeonator.RoomHandler exit = new Dungeonator.RoomHandler();
        Dungeonator.RoomHandler other = new Dungeonator.RoomHandler();
        boss.connectedRooms.Add(exit);

        // Ready only when unsealed, no living combat enemy, and natively connected.
        Check(FullRunBossExitConnectionReady(boss, exit, 0),
            "egress entry accepts an unsealed cleared boss room with a native connection");
        Check(FullRunBossExitConnectionBlocker(boss, exit, 0) == null,
            "ready egress entry reports no blocker");

        // Sealed boss room blocks (the exact R79 Meduzi symptom would name this).
        boss.IsSealed = true;
        Check(!FullRunBossExitConnectionReady(boss, exit, 0),
            "egress entry rejects a sealed boss room");
        Equal("boss-room-still-sealed", FullRunBossExitConnectionBlocker(boss, exit, 0),
            "sealed boss room names the seal blocker");
        boss.IsSealed = false;

        // A surviving combat enemy blocks.
        Check(!FullRunBossExitConnectionReady(boss, exit, 1),
            "egress entry rejects a boss room with a living combat enemy");
        Equal("combat-enemies-remain", FullRunBossExitConnectionBlocker(boss, exit, 1),
            "surviving enemy names the combat blocker");

        // No native connection blocks (the graph entry the combined check asserts).
        Check(!FullRunBossExitConnectionReady(boss, other, 0),
            "egress entry rejects an unconnected target room");
        Equal("no-native-connection", FullRunBossExitConnectionBlocker(boss, other, 0),
            "unconnected target names the connection blocker");

        // Null tolerance.
        Check(!FullRunBossExitConnectionReady(null, exit, 0), "egress entry rejects a null boss room");
        Equal("boss-room-missing", FullRunBossExitConnectionBlocker(null, exit, 0),
            "null boss room names the missing-room blocker");
        Check(!FullRunBossExitConnectionReady(boss, null, 0), "egress entry rejects a null route target");
        Equal("route-target-missing", FullRunBossExitConnectionBlocker(boss, null, 0),
            "null target names the missing-target blocker");

        // Blocker precedence mirrors condition order: seal is checked before enemies.
        boss.IsSealed = true;
        Equal("boss-room-still-sealed", FullRunBossExitConnectionBlocker(boss, exit, 3),
            "seal blocker takes precedence over remaining enemies");
        boss.IsSealed = false;

        // A re-seal after the entry check is exactly the R79 client symptom: the same room that
        // was unsealed and cleared becomes sealed again, which must still block a fresh entry.
        boss.IsSealed = false;
        Check(FullRunBossExitConnectionReady(boss, exit, 0), "cleared room is egress-ready before re-seal");
        boss.IsSealed = true;
        Check(!FullRunBossExitConnectionReady(boss, exit, 0), "re-sealed room blocks egress entry");
        Equal("boss-room-still-sealed", FullRunBossExitConnectionBlocker(boss, exit, 0),
            "re-sealed room is attributed to the seal, not the native connection");
        boss.IsSealed = false;

        // The connection entry itself must be honoured (its removal is the graph-mismatch mutant).
        boss.connectedRooms.Clear();
        Check(!FullRunBossExitConnectionReady(boss, exit, 0),
            "egress entry requires a native adjacent connection");
        Equal("no-native-connection", FullRunBossExitConnectionBlocker(boss, exit, 0),
            "cleared native connection names the connection blocker");
        boss.connectedRooms.Add(exit);
    }
}
