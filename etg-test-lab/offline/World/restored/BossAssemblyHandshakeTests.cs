// Offline self-check for the fixture-side boss-door assembly contract.
//
// It exercises etg-test-lab/probes/BossAssemblyHandshake.cs (the same predicates the native floor-progression
// fixture applies) and parses the product + fixture sources, so a rename of the product's gate
// fields, a weakened presence test, or a fixture that skips the handshake fails here without a game.
//
// Run (no Unity, no game, no network):
//   csc -nologo -langversion:5 -out:<tmp>\BossAssemblyHandshakeTests.exe etg-test-lab\probes\BossAssemblyHandshake.cs etg-test-lab\offline\World\restored\BossAssemblyHandshakeTests.cs
//   <tmp>\BossAssemblyHandshakeTests.exe <repository root>
using System;
using System.Globalization;
using System.IO;
using System.Text;

internal static class BossAssemblyHandshakeTests
{
    private static int failures;

    private static void Assert(bool ok, string label)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        if (!ok) failures++;
    }

    private static BossAssemblyHandshake.Observation Complete()
    {
        BossAssemblyHandshake.Observation o = new BossAssemblyHandshake.Observation();
        o.gateFound = true;
        o.phase = 2;
        o.present = 2;
        o.required = 2;
        o.radius = 2.5f;
        o.sawInsideMeetingCircle = true;
        o.closestMeetingSquared = 0.04f;
        o.landingSquared = 0.01f;
        o.roomEntered = true;
        o.boarded = true;
        o.introObserved = true;
        return o;
    }

    private static string Failed(bool gate, int phase, int present, int required, float radius,
        bool inside, float landingSquared, bool room, bool boarded, bool intro, bool bypassed, bool timeout)
    {
        BossAssemblyHandshake.Observation o = Complete();
        o.gateFound = gate;
        o.phase = phase;
        o.present = present;
        o.required = required;
        o.radius = radius;
        o.sawInsideMeetingCircle = inside;
        o.landingSquared = landingSquared;
        o.roomEntered = room;
        o.boarded = boarded;
        o.introObserved = intro;
        o.bypassed = bypassed;
        o.timedOut = timeout;
        return BossAssemblyHandshake.Failed(o);
    }

    public static int Main(string[] args)
    {
        Console.WriteLine("BossAssemblyHandshake offline self-check");
        Console.WriteLine("arrivalSquared=" + BossAssemblyHandshake.ArrivalSquared.ToString("0.0000", CultureInfo.InvariantCulture));

        // --- the product's own distance predicates -------------------------------------------
        Assert(BossAssemblyHandshake.InsideMeetingCircle(6.25f, 2.5f), "inside: exactly ExitGateRadius is inside");
        Assert(!BossAssemblyHandshake.InsideMeetingCircle(6.26f, 2.5f), "inside: farther than ExitGateRadius is outside");
        Assert(!BossAssemblyHandshake.InsideMeetingCircle(0f, 0f), "inside: unreadable (zero) radius never counts as inside");
        Assert(!BossAssemblyHandshake.InsideMeetingCircle(float.NaN, 2.5f), "inside: NaN distance is outside");
        Assert(BossAssemblyHandshake.LandedAtLanding(0.5625f), "landing: exactly BossArrivalMatches tolerance");
        Assert(!BossAssemblyHandshake.LandedAtLanding(0.5626f), "landing: past BossArrivalMatches tolerance");
        Assert(!BossAssemblyHandshake.LandedAtLanding(float.MaxValue), "landing: never observed is a failure");

        // --- the handshake itself: complete run passes -----------------------------------------
        Assert(BossAssemblyHandshake.Failed(Complete()) == "", "complete observation proves the handshake");
        Assert(BossAssemblyHandshake.Failed(null) == "observation", "missing observation fails");

        // --- negative controls ----------------------------------------------------------------
        string noHandshake = Failed(true, 0, 0, 2, 2.5f, false, float.MaxValue, false, false, false, false, true);
        Assert(noHandshake.IndexOf("phase") >= 0, "no handshake: phase never committed");
        Assert(noHandshake.IndexOf("both-ends") >= 0, "no handshake: both ends never gathered");
        Assert(noHandshake.IndexOf("timeout") >= 0, "no handshake: timeout recorded");
        Console.WriteLine("  no-handshake failing=" + noHandshake);

        string oneEnd = Failed(true, 0, 1, 2, 2.5f, true, float.MaxValue, false, false, false, false, true);
        Assert(oneEnd.IndexOf("both-ends") >= 0, "one end only: present=1 of required=2 fails both-ends");
        Assert(oneEnd.IndexOf("phase") >= 0, "one end only: door stays at phase 0");
        Console.WriteLine("  one-end failing=" + oneEnd);

        string oneRequired = Failed(true, 2, 1, 1, 2.5f, true, 0.01f, true, true, true, false, false);
        Assert(oneRequired.IndexOf("both-ends") >= 0, "one required slot is not a two-peer gather");

        string wrongMeeting = Failed(true, 2, 2, 2, 2.5f, false, 0.01f, true, true, true, false, false);
        Assert(wrongMeeting == "meeting", "bot never inside ExitGateRadius of gate.meeting fails meeting only");

        string notEntered = Failed(true, 2, 2, 2, 2.5f, true, float.MaxValue, false, true, true, false, false);
        Assert(notEntered.IndexOf("room") >= 0, "committed but not inside the boss room fails room");
        Assert(notEntered.IndexOf("landing") >= 0, "committed without a landing fails landing");

        string notBoarded = Failed(true, 2, 2, 2, 2.5f, true, 0.01f, true, false, true, false, false);
        Assert(notBoarded == "boarding", "inside without the product's boarding record fails boarding only");

        string noIntro = Failed(true, 2, 2, 2, 2.5f, true, 0.01f, true, true, false, false, true);
        Assert(noIntro.IndexOf("intro") >= 0, "no native boss intro observed fails intro");
        Console.WriteLine("  no-intro failing=" + noIntro);

        string bypass = Failed(true, 0, 0, 2, 2.5f, false, float.MaxValue, true, false, false, true, true);
        Assert(bypass == "bypassed", "walking in before the handshake fails as bypassed, not as a timeout");

        string farLanding = Failed(true, 2, 2, 2, 2.5f, true, 1.0f, true, true, true, false, false);
        Assert(farLanding == "landing", "landed more than 0.75 units from gate.landing fails landing only");

        // --- source contract: product fields the fixture reads by reflection -------------------
        if (args == null || args.Length == 0)
        {
            Assert(false, "repository root argument is required for the source contract");
            return failures == 0 ? 0 : 1;
        }
        string root = args[0];
        string assembly = Read(root, "src/Gameplay/Combat/EtgMultiplayerBossAssembly.cs");
        string exits = Read(root, "src/World/EtgMultiplayerExits.cs");
        string manualPeer = Read(root, "src/Session/EtgMultiplayerModNetworkHeartbeat.cs");
        string slotIdentity = Read(root, "src/Session/EtgMultiplayerSessionAuthorityCore.cs");
        string mod = manualPeer != null && slotIdentity != null ? manualPeer + "\n" + slotIdentity : null;
        string rooms = Read(root, "src/World/EtgMultiplayerRooms.cs");
        string fixture = Read(root, "etg-test-lab/probes/RealPlayFloorProgressionInstance.cs");

        Assert(assembly != null && exits != null && mod != null && rooms != null && fixture != null,
            "all contract sources are readable");
        if (assembly == null || exits == null || mod == null || rooms == null || fixture == null)
            return failures == 0 ? 0 : 1;

        Assert(exits.IndexOf("private const float ExitGateRadius = 2.5f;", StringComparison.Ordinal) >= 0,
            "product still declares ExitGateRadius as the private const the fixture reads by reflection");
        Assert(assembly.IndexOf("private readonly Dictionary<int, BossAssembly> bossAssemblies", StringComparison.Ordinal) >= 0,
            "product still keeps the per-room boss assembly ledger");
        Assert(rooms.IndexOf("private static int NetworkRoomKey(IntVector2 origin)", StringComparison.Ordinal) >= 0,
            "product still derives the ledger key with NetworkRoomKey");
        Assert(assembly.IndexOf("sqrMagnitude <= ExitGateRadius * ExitGateRadius", StringComparison.Ordinal) >= 0,
            "product still counts a slot present only inside ExitGateRadius of gate.meeting");
        Assert(Count(assembly, "sqrMagnitude <= 0.5625f") >= 2,
            "product still accepts a landing only within 0.5625 (local and remote arrivals)");
        Assert(assembly.IndexOf("gate.meeting = meeting - direction;", StringComparison.Ordinal) >= 0,
            "product still derives gate.meeting from the native near-door positions");
        Assert(assembly.IndexOf("GetUpstreamNearDoorPosition()", StringComparison.Ordinal) >= 0
            && assembly.IndexOf("GetDownstreamNearDoorPosition()", StringComparison.Ordinal) >= 0,
            "product still uses the native exit definition for the meeting point");
        Assert(assembly.IndexOf("gate.phase = 2;", StringComparison.Ordinal) >= 0,
            "product still commits the handshake by moving the gate to phase 2");
        Assert(assembly.IndexOf("localBossBoardingKey = gate.key;", StringComparison.Ordinal) >= 0,
            "product still records which gate boarded this end");
        Assert(mod.IndexOf("private bool HasManualPeer;", StringComparison.Ordinal) >= 0
            && mod.IndexOf("private byte mySlot;", StringComparison.Ordinal) >= 0,
            "product still exposes the client/slot identity the fixture reads");

        // Every ledger field the fixture reads must still be declared on BossAssembly.
        string gateBody = ClassBody(assembly, "private sealed class BossAssembly");
        Assert(gateBody.Length > 0, "BossAssembly class body is locatable");
        string[] fields = new string[] { "key", "room", "selectedIntro", "door", "bound", "meeting",
            "inside", "phase", "present", "required", "mask", "acknowledgements", "sequence", "token",
            "localToken", "nextAck", "landing", "identities" };
        foreach (string field in fields)
        {
            bool declared = Declares(gateBody, field);
            Assert(declared, "BossAssembly still declares '" + field + "'");
        }
        Assert(assembly.IndexOf("private long bossAssemblyIntrosStarted;", StringComparison.Ordinal) >= 0
            && assembly.IndexOf("private long bossBoardingsApplied;", StringComparison.Ordinal) >= 0,
            "product still publishes the intro/boarding counters the receipt records");

        // --- source contract: the fixture really walks the handshake --------------------------
        Assert(fixture.IndexOf("yield return AssembleBossDoor(boss, floor);", StringComparison.Ordinal) >= 0,
            "fixture runs the assembly handshake for the boss room");
        int assemblyAt = fixture.IndexOf("yield return AssembleBossDoor(", StringComparison.Ordinal);
        int bossWalkAt = fixture.IndexOf("yield return WalkCombatRoom(boss, floor, ++step);", StringComparison.Ordinal);
        Assert(assemblyAt > 0 && bossWalkAt > assemblyAt,
            "fixture enters the boss room through the handshake before walking the boss room");
        Assert(fixture.IndexOf("boss-assembly-timeout", StringComparison.Ordinal) >= 0,
            "fixture fails the floor with boss-assembly-timeout");
        Assert(fixture.IndexOf("boss-assembly-bypassed", StringComparison.Ordinal) >= 0,
            "fixture fails the floor when the bot got in without the handshake");
        Assert(fixture.IndexOf("BossAssemblyHandshake.Failed(", StringComparison.Ordinal) >= 0,
            "fixture judges with the shared handshake contract");
        Assert(fixture.IndexOf("BossAssemblyRadius(", StringComparison.Ordinal) >= 0
            && fixture.IndexOf("BossAssemblyGate(", StringComparison.Ordinal) >= 0,
            "fixture reads the product's meeting point and radius instead of hard-coding them");
        Assert(fixture.IndexOf("WarpToPoint(", StringComparison.Ordinal) < 0,
            "fixture never warps the bot through the handshake");
        Assert(fixture.IndexOf("evidence.passed = arrived && fingerprintsMatch && timingComplete && deltaRecorded;",
                StringComparison.Ordinal) >= 0,
            "fixture keeps its existing per-floor criteria unchanged");

        Console.WriteLine(failures == 0 ? "SELF-CHECK PASS" : "SELF-CHECK FAIL " + failures);
        return failures == 0 ? 0 : 1;
    }

    private static string Read(string root, string relative)
    {
        try
        {
            string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static int Count(string text, string token)
    {
        int count = 0, at = text.IndexOf(token, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal);
        }
        return count;
    }

    private static string ClassBody(string text, string declaration)
    {
        int at = text.IndexOf(declaration, StringComparison.Ordinal);
        if (at < 0) return "";
        int start = text.IndexOf('{', at);
        if (start < 0) return "";
        int depth = 0;
        for (int i = start; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0) return text.Substring(start, i - start + 1);
            }
        }
        return "";
    }

    private static bool Declares(string body, string name)
    {
        return body.IndexOf(" " + name + ";", StringComparison.Ordinal) >= 0
            || body.IndexOf(" " + name + " = ", StringComparison.Ordinal) >= 0;
    }
}
