using System;
using System.Collections;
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
    private bool IsClient = true, guideReplayHooksInstalled = true, convictReplayHooksInstalled = true;
    private long guideDeathShows, guideReplayCompletions, guideEndingRefusals;
    private long convictDeathShows, convictReplayCompletions, convictEndingRefusals;
    private int endings;
    private void StartGuideEndingReplay(GuidePastController controller) { endings++; }
    private void StartConvictEndingReplay(ConvictPastController controller, Vector3 position) { endings++; }

    private void BeginBossForTest(string kind, AIActor actor, Component controller, int token)
    {
        if (kind == "rat") BeginRatForTest(actor, token);
        else if (kind == "meduzi") ReplayMeduziDeathShow(actor, controller, token);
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
        fixture.StepBossRoutines(200, .05f);
        Check(fixture.retired == 0 && fixture.stopped == 1,
            kind + " resumed scheduler cannot execute cleared retirement");
        Check(controller.shatters == 0 && actor.transform.position.x == pausedAt.x
            && actor.transform.position.y == pausedAt.y,
            kind + " resumed scheduler cannot shatter or move cleared body");
        Check(fixture.endings == 0 && Pixelator.Instance.fades == 0,
            kind + " cleared death cannot start a later ending or fade");

        var replacement = new AIActor();
        replacement.spriteAnimator.Playing = true;
        fixture.BeginBossForTest(kind, replacement, controller, token);
        fixture.StepBossRoutines(1, 0f);
        Check(!replacement.gameObject.destroyed && fixture.activeEnemyDeaths.Count == 1,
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
        fixture.BeginBossForTest(kind, actor, controller, actor.gameObject.GetInstanceID());
        actor.spriteAnimator.Playing = false;
        actor.aiAnimator.playing = false;
        fixture.StepBossRoutines(200, .05f);
        Check(fixture.retired == 1 && actor.gameObject.destroyed,
            kind + " normal completion retires actual body once");
        Check(fixture.activeEnemyDeaths.Count == 0 && fixture.scheduled.Count == 0,
            kind + " normal completion releases owned coroutine");
        if (kind == "meduzi") Check(controller.shatters == 1, "existing Meduzi replay shatters once");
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
