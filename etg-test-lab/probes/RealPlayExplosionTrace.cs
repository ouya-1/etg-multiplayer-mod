using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool explosionResourcesStarted;
    private int explosionTraceCount;
    private readonly HashSet<string> explosionImages = new HashSet<string>();

    private void InstallProbeExplosionTrace(HarmonyLib.Harmony observation)
    {
        Type product = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        observation.Patch(HarmonyLib.AccessTools.Method(product, "QueueEnemyExplosionVisual"),
            postfix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeExplosionHost"));
        observation.Patch(HarmonyLib.AccessTools.Method(product, "PresentNativeExplosionVisual"),
            postfix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeExplosionClient"));
    }
    public static void ObserveProbeExplosionHost(object frame)
    { if (instance != null && instance.role == "A") instance.ObserveProbeExplosion(frame, "host", 0); }
    public static void ObserveProbeExplosionClient(object frame, float age)
    { if (instance != null && instance.role != "A") instance.ObserveProbeExplosion(frame, "client", age); }
    private void ObserveProbeExplosion(object frame, string side, float age)
    {
        try
        {
            if (trace == null || frame == null || explosionTraceCount++ >= 512) return;
            Type type = frame.GetType();
            Func<string, object> get = delegate(string name) { return type.GetField(name).GetValue(frame); };
            string guid = get("Enemy").ToString(), kind = get("Kind").ToString();
            Log("EXPLOSION NATIVE side=" + side + " seq=" + get("Sequence") + " target=" + get("Target")
                + " guid=" + guid + " kind=" + kind + " default=" + get("DefaultEffect")
                + " component=" + get("Component") + " room=" + get("RoomX") + "," + get("RoomY")
                + " pos=" + get("X") + "," + get("Y") + "," + get("Z") + " angle=" + get("Angle")
                + " fps=" + get("Fps") + " created=" + get("CreatedMs") + " sent=" + get("SentMs")
                + " age=" + age + " frame=" + Time.frameCount);
            if (kind == "4" || kind == "0" || explosionImages.Count >= 8) return;
            string key = guid + "-" + kind;
            if (explosionImages.Add(key)) CaptureProbeScreenshot(Path.Combine(output, "explosion-" + key + ".png"));
        }
        catch (Exception error) { Log("EXPLOSION observation error=" + error); }
    }
    private IEnumerator ObserveExplosionResources()
    {
        // Read the CURRENT database resources, not old scans. No spawning, OnTrigger,
        // damage, AI state, pool selection, RNG or native gameplay mutation.
        string[] names = { "GrenadeGuy", "DynamiteGuy", "DynaM80_Guy", "Bombshee", "RubberBulletMan",
            "FloatingEye", "HellFace", "BulletManMiner", "IceCubeGuy", "BulletManVest", "LeadMaiden", "LeadMaiden_Fridge" };
        HashSet<string> selected = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.path)
                || (!selected.Contains(entry.name) && !entry.name.StartsWith("Detonator_", StringComparison.Ordinal))) continue;
            try
            {
                AIActor actor = EnemyDatabase.GetOrLoadByGuid(entry.myGuid);
                if (actor == null) { Log("EXPLOSION RESOURCE missing=" + entry.name + " guid=" + entry.myGuid); continue; }
                List<string> behaviours = new List<string>();
                foreach (OnDeathBehavior b in actor.GetComponentsInChildren<OnDeathBehavior>(true))
                    behaviours.Add(b.GetType().Name + ":" + b.deathType + ":" + b.enabled);
                Log("EXPLOSION RESOURCE name=" + entry.name + " guid=" + entry.myGuid
                    + " deathBehaviours=" + string.Join(",", behaviours.ToArray())
                    + " shards=" + actor.GetComponentsInChildren<SpawnShardsOnDeath>(true).Length
                    + " helmet=" + actor.GetComponentsInChildren<HelmetController>(true).Length
                    + " deathEffect=" + (actor.healthHaver == null || actor.healthHaver.deathEffect == null ? "null" : actor.healthHaver.deathEffect.name));
                ExplodeOnDeath[] components = actor.GetComponentsInChildren<ExplodeOnDeath>(true);
                for (int i = 0; i < components.Length; i++)
                {
                    ExplodeOnDeath e = components[i];
                    KillOnRoomClear clear = actor.GetComponentInChildren<KillOnRoomClear>(true);
                    Log("EXPLOSION RESOURCE config guid=" + entry.myGuid + " component=" + i + " type=" + e.deathType
                        + " preDelay=" + e.preDeathDelay + " chain=" + e.LinearChainExplosion + " count=" + e.ChainNumExplosions
                        + " distance=" + e.ChainDistance + " duration=" + e.ChainDuration + " reverse=" + e.ChainIsReversed
                        + " meltSuppress=" + (clear == null ? "no-clear-component" : clear.preventExplodeOnDeath.ToString()));
                    ObserveExplosionData(entry.myGuid, i, "base", e.explosionData);
                    ObserveExplosionData(entry.myGuid, i, "chain", e.LinearChainExplosionData);
                    ObserveExplosionPrefab(entry.myGuid, i, "warning", e.ChainTargetSprite);
                }
            }
            catch (Exception error) { Log("EXPLOSION RESOURCE error name=" + entry.name + " " + error); }
            yield return null;
        }
        Log("EXPLOSION RESOURCE scan complete (configuration only, NOT branch acceptance)");
    }
    private void ObserveExplosionData(string guid, int index, string kind, ExplosionData data)
    {
        if (data == null) { Log("EXPLOSION RESOURCE data=null guid=" + guid + " kind=" + kind); return; }
        Log("EXPLOSION RESOURCE data guid=" + guid + " component=" + index + " kind=" + kind
            + " default=" + data.useDefaultExplosion + " freeze=" + data.isFreezeExplosion + " freezeRadius=" + data.freezeRadius);
        ObserveExplosionPrefab(guid, index, kind, data.effect);
        if (data.useDefaultExplosion && GameManager.Instance.Dungeon != null)
            ObserveExplosionPrefab(guid, index, kind + "-resolved-default", GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData.effect);
    }
    private void ObserveExplosionPrefab(string guid, int index, string kind, GameObject prefab)
    {
        List<string> types = new List<string>();
        if (prefab != null) foreach (MonoBehaviour b in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            types.Add(b == null ? "missing-script" : b.GetType().Name);
        MethodInfo safe = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("ExplosionVisualPrefabSafe", BindingFlags.Static | BindingFlags.NonPublic);
        bool allowed = prefab != null && safe != null && (bool)safe.Invoke(null, new object[] { prefab, 0 });
        Log("EXPLOSION RESOURCE prefab guid=" + guid + " component=" + index + " kind=" + kind
            + " prefab=" + (prefab == null ? "null" : prefab.name) + " safe=" + allowed + " types=" + string.Join(",", types.ToArray()));
    }
}
