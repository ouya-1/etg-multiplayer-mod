using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private int deathTraceFailures;
    private bool deathTraceError;

    private static MethodInfo[] ProbeDeathMethods()
    {
        return new MethodInfo[] {
            AccessTools.Method(typeof(AIActor), "HandleLootPinata"),
            AccessTools.Method(typeof(BossStatueDeathController), "OnDestroy"),
            AccessTools.Method(typeof(DraGunController), "OnDestroy")
        };
    }

    private void InstallProbeDeathTrace(Harmony harmony)
    {
        foreach (MethodInfo method in ProbeDeathMethods())
        {
            if (method == null) throw new InvalidOperationException("Native death diagnostic method missing");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeDeathEntry"),
                finalizer: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeDeathFailure"));
        }
        File.WriteAllText(Path.Combine(output, "death-failures.tsv"),
            "wallClock\tframe\tmethod\tbefore\texception\n");
    }

    private static string ProbeDeathSnapshot(Component component)
    {
        if (component == null) return "component=null-or-destroyed";
        Transform parent = component.transform.parent;
        string text = component.GetType().Name + "#" + component.GetInstanceID() + " name=" + component.name
            + " parent=" + (parent == null ? "null" : parent.name)
            + " position=" + component.transform.position + " active=" + component.gameObject.activeInHierarchy;
        Behaviour behaviour = component as Behaviour;
        if (behaviour != null) text += " enabled=" + behaviour.enabled;
        foreach (Component sibling in component.GetComponents<Component>())
            if (sibling != null) text += " component=" + sibling.GetType().Name;
        AIActor actor = component.GetComponent<AIActor>();
        if (actor == null) text += " actor=null";
        else
        {
            text += " guid=" + actor.EnemyGuid
                + " room=" + (actor.ParentRoom == null ? "null" : actor.ParentRoom.GetRoomName())
                + " health=" + (actor.healthHaver != null) + " body=" + (actor.specRigidbody != null);
            if (actor.healthHaver != null) text += " boss=" + actor.healthHaver.IsBoss;
            if (component is AIActor && actor.ParentRoom == null)
                text += " caller=" + new System.Diagnostics.StackTrace(1, false).ToString();
        }
        if (GameManager.HasInstance)
        {
            GameManager game = GameManager.Instance;
            text += " loading=" + game.IsLoadingLevel + " level=" + game.CurrentLevelOverrideState
                + " dungeon=" + (game.Dungeon != null) + " rewards=" + (game.RewardManager != null)
                + " bestPlayer=" + (game.BestActivePlayer != null);
        }
        else text += " game=null";
        return text;
    }

    private void ProbeDeathTraceError(Exception error)
    {
        if (deathTraceError) return;
        deathTraceError = true;
        try { File.WriteAllText(Path.Combine(output, "death-trace-error.txt"), error.ToString()); }
        catch { }
    }

    public static void ObserveProbeDeathEntry(Component __instance, out string __state)
    {
        __state = "unobserved";
        if (instance == null) return;
        try { __state = ProbeDeathSnapshot(__instance); }
        catch (Exception error)
        {
            __state = "snapshot-error:" + error.GetType().FullName;
            instance.ProbeDeathTraceError(error);
        }
    }

    public static Exception ObserveProbeDeathFailure(MethodBase __originalMethod, string __state, Exception __exception)
    {
        RealPlayProbe p = instance;
        if (__exception == null || p == null || p.deathTraceFailures >= 64) return __exception;
        try
        {
            // Keep the pre-call snapshot: destruction can invalidate the same Unity object before a finalizer.
            p.deathTraceFailures++;
            string method = __originalMethod == null ? "unknown" : __originalMethod.DeclaringType.FullName + "." + __originalMethod.Name;
            File.AppendAllText(Path.Combine(p.output, "death-failures.tsv"),
                DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture) + "\t" + Time.frameCount + "\t"
                + ObstacleTraceCell(method) + "\t" + ObstacleTraceCell(__state) + "\t"
                + ObstacleTraceCell(__exception.ToString()) + "\n");
        }
        catch (Exception error) { p.ProbeDeathTraceError(error); }
        return __exception;
    }
}
