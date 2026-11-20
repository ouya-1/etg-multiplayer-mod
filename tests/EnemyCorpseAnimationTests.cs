using System;

public partial class DeathTimingFixture
{
    private void CorpsePolicyTimeline(byte policy, bool descriptorPresent)
    {
        BraveTime.DeltaTime = .01f;
        var actor = new AIActor();
        EnemyDeathDescriptor? descriptor = descriptorPresent
            ? (EnemyDeathDescriptor?)new EnemyDeathDescriptor { corpsePolicy = policy } : null;
        ReplayEnemyDeathVisuals(new EnemyState { actor = actor, wireId = 9 }, descriptor);
        string label = descriptorPresent ? policy.ToString() : "missing";
        Check(actor.spriteAnimator.Playing && actor.spriteAnimator.plays == 1 && !actor.gameObject.destroyed,
            "corpse policy keeps death clip " + label);
        Check(built == 0 && deathFxCorpsesBuilt == 0 && blackDeathPlaybackCalls == 0,
            "no corpse or black terminal playback before clip end " + label);
        actor.spriteAnimator.CurrentFrame = actor.spriteAnimator.CurrentClip.frames.Length - 1;
        StepDeathRoutines(1);
        Check(!actor.gameObject.destroyed && built == 0, "last death frame duration preserved " + label);
        actor.spriteAnimator.Playing = false;
        StepDeathRoutines(1);
        Check(actor.gameObject.destroyed && actor.OnCorpseVFX.positions.Count == 1,
            "body and corpse dust complete regardless corpse policy " + label);
        Check(built == (descriptorPresent && policy == 2 ? 1 : 0)
            && deathFxCorpsesBuilt == (!descriptorPresent || policy == 1 ? 1 : 0),
            "none has no corpse while missing descriptor keeps visual fallback " + label);
        Check(blackDeathPlaybackCalls == 1, "terminal black effect dispatch independent of corpse policy " + label);
    }

    public static int RunIssue1297Timeline()
    {
        RunIssue1293();
        new DeathTimingFixture().CorpsePolicyTimeline(0, true);
        new DeathTimingFixture().CorpsePolicyTimeline(1, true);
        new DeathTimingFixture().CorpsePolicyTimeline(2, true);
        new DeathTimingFixture().CorpsePolicyTimeline(0, false);
        Console.WriteLine("CORPSE1297-TIMELINE checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
