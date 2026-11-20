using System;

namespace UnityEngine { public static class Time { public static float unscaledTime; } }
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public static class Issue1293Runner { public static int Main() { return DeathDropClockFixture.Run(); } }

public partial class DeathDropClockFixture
{
    private bool hosting = true;
    private static int checks, failures;
    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + label); }
    }

    public static int Run()
    {
        var fixture = new DeathDropClockFixture();
        UnityEngine.Time.unscaledTime = BraveTime.ScaledTimeSinceStartup = 0f;
        fixture.NoteDeathDropDeathId(10, 0);
        Check(fixture.DeathDropIdForInstance(10) == 0, "wire zero remains valid death owner");
        UnityEngine.Time.unscaledTime = 350f;
        BraveTime.ScaledTimeSinceStartup = 3.5f;
        Check(fixture.DeathDropIdForInstance(10) == 0, "helicopter final debris retains owner after slowed native wait");
        UnityEngine.Time.unscaledTime = 1000f;
        Check(fixture.DeathDropIdForInstance(10) == 0, "paused native debris owner remains registered");
        BraveTime.ScaledTimeSinceStartup = 29.99f;
        Check(fixture.DeathDropIdForInstance(10) == 0, "remaining ownership uses existing game duration");
        BraveTime.ScaledTimeSinceStartup = 30.01f;
        Check(fixture.DeathDropIdForInstance(10) == -1, "expired game ownership is retired");
        fixture.NoteDeathDropDeathId(11, 21);
        Check(fixture.DeathDropIdForInstance(11) == 21, "new generation owner registers after expiry");
        Console.WriteLine("DEATH-DROP-CLOCK checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
