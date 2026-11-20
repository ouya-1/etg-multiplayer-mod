using System;
using System.Collections;
using System.Collections.Generic;

public partial class DeathTimingFixture
{
    private readonly Dictionary<int, float> replicaDiscardDeadlines = new Dictionary<int, float>();
    private long enemyReplicasDiscarded;

    private void StepDeathRoutines(int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            Time.unscaledTime += .05f;
            BraveTime.DeltaTime = .05f;
            foreach (IEnumerator routine in scheduled.ToArray())
                if (!routine.MoveNext()) scheduled.Remove(routine);
        }
    }

    private void ClearOwnedDeaths()
    {
        ClearCorpseGraces();
        ClearDeathFx();
    }

    private void ClearDuringDeath(bool dissolve)
    {
        BraveTime.DeltaTime = .01f;
        dissolveFrames = dissolve ? 20 : 0;
        var actor = new AIActor();
        var other = new AIActor();
        var descriptor = new EnemyDeathDescriptor { corpsePolicy = 2, variant = (byte)(dissolve ? 4 : 0) };
        ReplayEnemyDeathVisuals(new EnemyState { actor = actor, wireId = 7 }, descriptor);
        ReplayEnemyDeathVisuals(new EnemyState { actor = other, wireId = 8 }, descriptor);
        Check(scheduled.Count >= 2 && built == 0, "two dying bodies own running timelines " + dissolve);
        int writes = dissolveWrites;
        ClearOwnedDeaths();
        Check(actor.gameObject.destroyed && other.gameObject.destroyed, "clear destroys both retiring bodies " + dissolve);
        Check(scheduled.Count == 0, "clear stops parent and dissolve timelines " + dissolve);
        ClearOwnedDeaths();
        StepDeathRoutines(60);
        Check(built == 0 && nativeCorpses.Count == 0, "old death cannot create corpse after clear " + dissolve);
        Check(dissolveWrites == writes, "cleared dissolve cannot keep writing material " + dissolve);
        Check(actor.OnCorpseVFX.positions.Count == 0, "cleared timeline cannot emit corpse dust " + dissolve);

        var replacement = new AIActor();
        ReplayEnemyDeathVisuals(new EnemyState { actor = replacement, wireId = 7 },
            new EnemyDeathDescriptor { corpsePolicy = 2 });
        StepDeathRoutines(2);
        Check(!replacement.gameObject.destroyed && built == 0, "same wire id new body survives old reset " + dissolve);
        replacement.spriteAnimator.Playing = false;
        StepDeathRoutines(1);
        Check(replacement.gameObject.destroyed && built == 1 && nativeCorpses.Count == 1,
            "replacement completes its own single corpse " + dissolve);
        ClearOwnedDeaths();
        Check(nativeCorpses.Count == 0, "completed replacement corpse clears " + dissolve);
    }

    private void ClearGrace(string outcome)
    {
        var actor = new AIActor();
        BeginCorpseGrace(4, new EnemyState { actor = actor, wireId = 4 });
        if (outcome == "descriptor")
        {
            EnemyState state = TakeCorpseGrace(4);
            ReplayEnemyDeathVisuals(state, new EnemyDeathDescriptor { corpsePolicy = 2 });
        }
        else if (outcome == "expired")
        {
            Time.unscaledTime += 2f;
            ExpireCorpseGraces();
        }
        ClearOwnedDeaths();
        Check(actor.gameObject.destroyed && corpseGraces.Count == 0, "grace body reclaimed " + outcome);
        Check(TakeCorpseGrace(4) == null, "late descriptor cannot take cleared grace " + outcome);
        StepDeathRoutines(60);
        Check(built == 0 && deathFxCorpses.Count == 0, "cleared grace cannot grow corpse " + outcome);
    }

    private void CompleteImmediately()
    {
        var actor = new AIActor();
        actor.spriteAnimator.CurrentClip = null;
        ReplayEnemyDeathVisuals(new EnemyState { actor = actor, wireId = 2 },
            new EnemyDeathDescriptor { corpsePolicy = 2 });
        Check(actor.gameObject.destroyed && built == 1 && scheduled.Count == 0, "no clip completes synchronously");
        ClearOwnedDeaths();
        Check(stopped == 0 && nativeCorpses.Count == 0, "synchronous completion leaves no active coroutine");
    }

    private void FireQuality()
    {
        foreach (GameOptions.GenericHighMedLowOption quality in Enum.GetValues(typeof(GameOptions.GenericHighMedLowOption)))
        {
            GameManager.Options.ShaderQuality = quality;
            GlobalSparksDoer.bursts = SpawnManager.effects = 0;
            PresentDeathParticles(new AIActor(), new EnemyDeathDescriptor { causeFlags = EnemyDeathProfiles.StatusBurning });
            Check(GlobalSparksDoer.bursts == (quality == GameOptions.GenericHighMedLowOption.HIGH ? 1 : 0),
                "native fire particle quality " + quality);
            Check(SpawnManager.effects == 1, "death effect unaffected by fire quality " + quality);
        }
        GameManager.Options.ShaderQuality = GameOptions.GenericHighMedLowOption.HIGH;
        GlobalSparksDoer.bursts = 0;
        PresentDeathParticles(new AIActor(), new EnemyDeathDescriptor());
        PresentDeathParticles(new AIActor(), null);
        Check(GlobalSparksDoer.bursts == 0, "no burning descriptor emits no death embers");
    }

    public static int RunIssue1293()
    {
        Run();
        new DeathTimingFixture().ClearDuringDeath(false);
        new DeathTimingFixture().ClearDuringDeath(true);
        foreach (string outcome in new[] { "pending", "descriptor", "expired" })
            new DeathTimingFixture().ClearGrace(outcome);
        new DeathTimingFixture().CompleteImmediately();
        new DeathTimingFixture().FireQuality();
        Console.WriteLine("DEATH1293 checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
