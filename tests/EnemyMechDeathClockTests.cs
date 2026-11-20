using System;
using UnityEngine;

public partial class DeathTimingFixture
{
    public static int RunMechClock()
    {
        var fixture = new DeathTimingFixture();
        var actor = new AIActor();
        actor.aiAnimator.CurrentClipLength = .4f;
        Time.unscaledTime = Time.time = 0f;
        BraveTime.DeltaTime = 0f;
        var routine = fixture.ReplayMechDeathShowRoutine(actor, 11);
        Check(routine.MoveNext(), "mech starts authored death before timing");
        Check(routine.MoveNext(), "mech begins clip hold");
        Advance(routine, 100, .1f, .01f);
        Check(fixture.retired == 0, "mech body survives ten wall seconds at one percent speed");
        Advance(routine, 100, .1f, 0f);
        Check(fixture.retired == 0, "mech body remains while paused");
        Advance(routine, 2, .1f, 1f);
        Check(fixture.retired == 0, "mech body retains remaining game duration after resume");
        Advance(routine, 2, .1f, 1f);
        Check(fixture.retired == 1 && !routine.MoveNext(), "mech retires once after game clip duration");
        Console.WriteLine("MECH-DEATH-CLOCK checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
