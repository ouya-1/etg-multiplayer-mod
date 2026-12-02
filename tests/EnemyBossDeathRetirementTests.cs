using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return null; }
    }
}

class Component { }
class MeduziDeathController : Component
{
    public int shatters;
    public void Shatter() { shatters++; }
}
class BossFinalGuideDeathController : Component { }
class BossFinalConvictDeathController : Component { }
class GuidePastController { }
class ConvictPastController { }
struct Color { public static Color white { get { return new Color(); } } }
class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public int fades;
    public void FadeToColor(float duration, Color color) { fades++; }
}

public partial class DeathTimingFixture
{
    private bool clientEndingReplayAborted;
    private bool IsClient = true, guideReplayHooksInstalled = true, convictReplayHooksInstalled = true;
    private long guideDeathShows, guideReplayCompletions, guideEndingRefusals;
    private long convictDeathShows, convictReplayCompletions, convictEndingRefusals;
    private int endings;
    private void StartGuideEndingReplay(GuidePastController controller) { endings++; }
    private void StartConvictEndingReplay(ConvictPastController controller, Vector3 position) { endings++; }

    // The input is a received host terminal. The native Shatter sources and C7 delivery
    // are exercised by test_meduzi_corpse; this suite follows the retiring body only.
    private readonly HashSet<ushort> meduziCorpseTerminals = new HashSet<ushort>();
    private const ushort MeduziId = 713;

    private void BeginBossForTest(string kind, AIActor actor, Component controller, int token, ushort wireId = MeduziId)
    {
        if (kind == "rat") BeginRatForTest(actor, token);
        else if (kind == "meduzi") BeginMeduziForTest(new EnemyState { actor = actor, wireId = wireId }, controller, token);
        else if (kind == "guide") ReplayGuideDeathShow(actor, controller, token);
        else if (kind == "convict") ReplayConvictDeathShow(actor, controller, token);
        else BeginWatcherForTest(actor, token);
    }

    private void StepBossRoutines(int frames, float gameDelta)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            Time.unscaledTime += .05f;
            Time.time += gameDelta;
            BraveTime.DeltaTime = gameDelta;
            foreach (IEnumerator routine in scheduled.ToArray())
                if (!routine.MoveNext()) scheduled.Remove(routine);
        }
    }

    private static void ClearBossDuringPause(string kind)
    {
        GameManager.Instance = null;
        Time.time = Time.unscaledTime = 0f;
        BraveTime.DeltaTime = 0f;
        Pixelator.Instance.fades = 0;
        var fixture = new DeathTimingFixture();
        var actor = new AIActor();
        actor.spriteAnimator.Playing = true;
        var controller = new MeduziDeathController();
        int token = actor.gameObject.GetInstanceID();
        fixture.BeginBossForTest(kind, actor, controller, token);
        fixture.StepBossRoutines(4, 0f);
        Check(fixture.activeEnemyDeaths.Count == 1 && fixture.scheduled.Count == 1,
            kind + " actual entry registers its paused body and coroutine");
        Vector3 pausedAt = actor.transform.position;
        fixture.ClearOwnedDeaths();
        Check(actor.gameObject.destroyed, kind + " same-scene clear reclaims paused body");
        Check(fixture.scheduled.Count == 0 && fixture.activeEnemyDeaths.Count == 0,
            kind + " same-scene clear stops and releases owned coroutine");
        fixture.ClearOwnedDeaths();
        if (kind == "meduzi") fixture.meduziCorpseTerminals.Add(MeduziId);
        fixture.StepBossRoutines(200, .05f);
        Check(fixture.retired == 0 && fixture.stopped == 1,
            kind + " resumed scheduler cannot execute cleared retirement");
        Check(controller.shatters == 0 && actor.spriteAnimator.playAndDestroyCalls == 0
            && actor.transform.position.x == pausedAt.x && actor.transform.position.y == pausedAt.y,
            kind + " resumed scheduler cannot shatter, burst or move cleared body");
        Check(fixture.endings == 0 && Pixelator.Instance.fades == 0,
            kind + " cleared death cannot start a later ending or fade");

        var replacement = new AIActor();
        replacement.spriteAnimator.Playing = true;
        fixture.BeginBossForTest(kind, replacement, controller, token, MeduziId + 1);
        fixture.StepBossRoutines(1, 0f);
        Check(!replacement.gameObject.destroyed && replacement.spriteAnimator.playAndDestroyCalls == 0
            && fixture.activeEnemyDeaths.Count == 1,
            kind + " new body under reused token keeps its own lifetime");
        fixture.ClearOwnedDeaths();
        Check(replacement.gameObject.destroyed && fixture.scheduled.Count == 0,
            kind + " replacement clears through same ownership path");
    }

    private static void CompleteBossNormally(string kind)
    {
        GameManager.Instance = null;
        Time.time = Time.unscaledTime = 0f;
        BraveTime.DeltaTime = .05f;
        Pixelator.Instance.fades = 0;
        var fixture = new DeathTimingFixture();
        var actor = new AIActor();
        actor.spriteAnimator.Playing = true;
        var controller = new MeduziDeathController();
        if (kind == "meduzi") actor.spriteAnimator.authored = new tk2dSpriteAnimationClip { name = "burst" };
        fixture.BeginBossForTest(kind, actor, controller, actor.gameObject.GetInstanceID());
        actor.spriteAnimator.Playing = false;
        actor.aiAnimator.playing = false;
        fixture.StepBossRoutines(200, .05f);
        if (kind == "meduzi")
        {
            Check(fixture.activeEnemyDeaths.Count == 1 && !actor.gameObject.destroyed
                && actor.spriteAnimator.playAndDestroyCalls == 0 && controller.shatters == 0,
                "Meduzi death clip ending alone leaves the corpse intact");
            fixture.meduziCorpseTerminals.Add(MeduziId);
            fixture.StepBossRoutines(40, .05f);
            Check(actor.spriteAnimator.playAndDestroyCalls == 1 && actor.spriteAnimator.IsPlaying(actor.spriteAnimator.authored)
                && !actor.aiAnimator.enabled && !actor.specRigidbody.enabled && controller.shatters == 0,
                "Meduzi host terminal plays one burst without native replica Shatter");
            Check(fixture.retired == 0 && fixture.scheduled.Count == 1 && fixture.activeEnemyDeaths.Count == 1
                && !actor.gameObject.destroyed, "Meduzi still owns its active burst beyond the old .75s timeout");
            actor.gameObject.SetActive(false); // Animation completion / pool boundary, not a retirement call.
            fixture.StepBossRoutines(2, .05f);
        }
        Check(fixture.retired == 1 && actor.gameObject.destroyed,
            kind + " normal completion retires actual body once");
        Check(fixture.activeEnemyDeaths.Count == 0 && fixture.scheduled.Count == 0,
            kind + " normal completion releases owned coroutine");
        if (kind == "guide" || kind == "convict")
            Check(fixture.endings == 1, kind + " normal death still hands off to its ending exactly once");
        fixture.ClearOwnedDeaths();
        Check(fixture.stopped == 0, kind + " clear after completion cancels no finished coroutine");
    }

    public static int RunBossRetirement()
    {
        foreach (string kind in new[] { "rat", "meduzi", "bullet-king-watcher", "guide", "convict" })
        {
            ClearBossDuringPause(kind);
            CompleteBossNormally(kind);
        }
        Console.WriteLine("BOSS-DEATH-RETIREMENT checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
