using System;
using EtgMultiplayer;

public static class EnemyVfxDyingClockTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    public static int Main()
    {
        UnityEngine.Time.unscaledTime = 100f;
        BraveTime.ScaledTimeSinceStartup = 20f;
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        AIActor actor = new AIActor();
        plugin.NoteEnemyVfxDying(0, actor);
        Check(plugin.EnemyVfxDyingBodyFor(0) == actor, "zero id is valid");
        Check(plugin.EnemyVfxDyingIdFor(actor) == 0, "reverse lookup accepts zero");
        UnityEngine.Time.unscaledTime += 17f;
        BraveTime.ScaledTimeSinceStartup += 0.17f;
        Check(plugin.EnemyVfxDyingBodyFor(0) == actor, "ChanceBulletMan frame 2 at 12fps survives 0.01 time scale");
        Check(plugin.EnemyVfxDyingIdFor(actor) == 0, "host still classifies delayed death VFX");
        plugin.PruneEnemyVfxDying();
        Check(plugin.EnemyVfxDyingBodyFor(0) == actor, "maintenance preserves slow death");
        UnityEngine.Time.unscaledTime += 120f;
        Check(plugin.EnemyVfxDyingBodyFor(0) == actor, "paused death keeps replay target");
        Check(plugin.EnemyVfxDyingIdFor(actor) == 0, "paused death keeps capture identity");
        plugin.PruneEnemyVfxDying();
        Check(plugin.EnemyVfxDyingBodyFor(0) == actor, "paused maintenance preserves owner");
        BraveTime.ScaledTimeSinceStartup = 28f;
        Check(plugin.EnemyVfxDyingBodyFor(0) == actor, "existing exact expiry boundary preserved");
        plugin.PruneEnemyVfxDying();
        Check(plugin.EnemyVfxDyingIdFor(actor) == 0, "exact boundary survives prune");
        BraveTime.ScaledTimeSinceStartup = 28.01f;
        Check(plugin.EnemyVfxDyingBodyFor(0) == null, "lookup expires after eight game seconds");
        Check(plugin.EnemyVfxDyingIdFor(actor) == -1, "reverse lookup expires after eight game seconds");
        plugin.PruneEnemyVfxDying();
        Check(plugin.Count == 0, "expired body removed");
        plugin.NoteEnemyVfxDying(3, actor);
        plugin.DestroyActorForTest(3);
        plugin.PruneEnemyVfxDying();
        Check(plugin.Count == 0, "destroyed body removed while clock is stopped");
        AIActor advanced = new AIActor { EnemyGuid = "05b8afe0b6cc4fffa9dc6036fa24c8ec" };
        foreach (string name in new[] { "roar_shake", "death_small_shake", "death_big_shake", "death_slow_shake" })
            advanced.aiAnimator.OtherScreenShake.Add(new AIAnimator.NamedScreenShake { name = name });
        advanced.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name = "hand_poof_left" });
        plugin.liveActor = advanced;
        plugin.liveId = 12;
        AIActor owner;
        int chain;
        bool dying;
        string skip;
        Check(plugin.EnemyVfxClassify(advanced.aiAnimator, EnemyVfxWire.Play, "hand_poof_left", false,
            out owner, out chain, out dying, out skip) == -1 && skip == "excluded",
            "Advanced DraGun intro pool remains excluded");
        Check(plugin.EnemyVfxClassify(advanced.aiAnimator, EnemyVfxWire.Play, "roar_shake", false,
            out owner, out chain, out dying, out skip) == 12 && !dying,
            "death opening shake resolves before removal");
        AIActor ordinaryDragun = new AIActor { EnemyGuid = "465da2bb086a4a88a803f79fe3a27677" };
        Check(EtgMultiplayerPlugin.EnemyVfxExcluded(ordinaryDragun, "heart_burst"), "ordinary DraGun remains on its dedicated route");
        plugin.liveActor = null;
        plugin.liveId = -1;
        BraveTime.ScaledTimeSinceStartup = 50f;
        plugin.NoteEnemyVfxDying(12, advanced);
        BraveTime.ScaledTimeSinceStartup = 65f;
        foreach (string name in new[] { "death_small_shake", "death_big_shake", "death_slow_shake" })
            Check(plugin.EnemyVfxClassify(advanced.aiAnimator, EnemyVfxWire.Play, name, false,
                out owner, out chain, out dying, out skip) == 12 && dying && skip == null,
                "late death shake resolves through the dying owner table: " + name);
        Check(plugin.EnemyVfxDyingBodyFor(12) == advanced, "late death shake still has a replay body");
        BraveTime.ScaledTimeSinceStartup = 68f;
        Check(plugin.EnemyVfxDyingIdFor(advanced) == 12, "Advanced DraGun keeps the full staged death window");
        BraveTime.ScaledTimeSinceStartup = 68.01f;
        Check(plugin.EnemyVfxDyingIdFor(advanced) == -1, "Advanced DraGun window expires after eighteen game seconds");
        plugin.PruneEnemyVfxDying();
        plugin.NoteEnemyVfxDying(-1, actor);
        plugin.NoteEnemyVfxDying(65536, actor);
        plugin.NoteEnemyVfxDying(1, null);
        Check(plugin.Count == 0, "existing entry boundary preserved");
        for (int index = 0; index < 256; index++)
        {
            BraveTime.ScaledTimeSinceStartup = 30f + index * 0.001f;
            plugin.NoteEnemyVfxDying(index, new AIActor());
        }
        Check(plugin.Count == 256, "original capacity filled");
        BraveTime.ScaledTimeSinceStartup = 30.5f;
        plugin.NoteEnemyVfxDying(300, actor);
        Check(plugin.Count == 256, "capacity stays bounded under paused wall clock");
        Check(plugin.EnemyVfxDyingBodyFor(0) == null, "oldest game-time entry evicted");
        Check(plugin.EnemyVfxDyingBodyFor(1) != null, "next oldest entry retained");
        Check(plugin.EnemyVfxDyingBodyFor(300) == actor, "new entry retained");
        BraveTime.ScaledTimeSinceStartup = 50f;
        plugin.PruneEnemyVfxDying();
        Check(plugin.Count == 0, "all expired entries removed after game resumes");
        UnityEngine.Time.unscaledTime = 1000f;
        BraveTime.ScaledTimeSinceStartup = 1000f;
        plugin.NoteEnemyVfxDying(9, actor);
        UnityEngine.Time.unscaledTime += 7f;
        BraveTime.ScaledTimeSinceStartup += 7f;
        Check(plugin.EnemyVfxDyingBodyFor(9) == actor, "normal speed within lifetime");
        UnityEngine.Time.unscaledTime += 2f;
        BraveTime.ScaledTimeSinceStartup += 2f;
        plugin.PruneEnemyVfxDying();
        Check(plugin.Count == 0, "normal speed lifetime unchanged");
        Console.WriteLine("Enemy VFX dying clock: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}

public sealed class AIActor
{
    public string EnemyGuid;
    public AIAnimator aiAnimator = new AIAnimator();
    public AIActor() { aiAnimator.aiActor = this; }
}
public sealed class AIAnimator
{
    public sealed class NamedVFXPool { public string name; }
    public sealed class NamedScreenShake { public string name; }
    public AIActor aiActor;
    public AIAnimator ChildAnimator = null;
    public System.Collections.Generic.List<NamedVFXPool> OtherVFX = new System.Collections.Generic.List<NamedVFXPool>();
    public System.Collections.Generic.List<NamedScreenShake> OtherScreenShake = new System.Collections.Generic.List<NamedScreenShake>();
    public T GetComponentInParent<T>() where T : class { return aiActor as T; }
}
public static class EnemyVfxWire { public const byte KillAll = 3; public const byte Play = 1; public const int ChainMax = 7; }
public static class BraveTime { public static float ScaledTimeSinceStartup; }
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
