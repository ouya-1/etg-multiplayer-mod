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
        fixture = new DeathTimingFixture();
        actor = new AIActor();
        actor.aiAnimator.CurrentClipLength = .4f;
        BraveTime.DeltaTime = 0f;
        fixture.BeginMechForTest(actor, 12);
        Check(fixture.activeEnemyDeaths.Count == 1 && fixture.scheduled.Count == 1,
            "actual mech entry registers its body and coroutine");
        foreach (System.Collections.IEnumerator pending in fixture.scheduled.ToArray()) pending.MoveNext();
        fixture.ClearOwnedDeaths();
        Check(actor.gameObject.destroyed, "paused mech body reclaimed during same-scene clear");
        Check(fixture.scheduled.Count == 0 && fixture.activeEnemyDeaths.Count == 0,
            "paused mech coroutine stopped and ownership removed");
        fixture.ClearOwnedDeaths();
        fixture.StepDeathRoutines(60);
        Check(fixture.retired == 0 && fixture.stopped == 1,
            "resume cannot retire cleared mech again");
        fixture = new DeathTimingFixture();
        actor = new AIActor();
        actor.aiAnimator.CurrentClipLength = .1f;
        fixture.BeginMechForTest(actor, 13);
        fixture.StepDeathRoutines(10);
        Check(fixture.retired == 1 && fixture.activeEnemyDeaths.Count == 0,
            "normal mech completion releases ownership once");
        fixture.ClearOwnedDeaths();
        Check(fixture.stopped == 0, "completed mech has no registered coroutine to cancel");
        Console.WriteLine("MECH-DEATH-CLOCK checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
