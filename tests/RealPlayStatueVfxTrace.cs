using System;
using System.IO;
using UnityEngine;
using HarmonyLib;

public sealed partial class RealPlayProbe
{
    private int statueAttackEvents;
    private float statueEyeProbeAt;
    private bool statueEyePicture;
    private Dungeonator.RoomHandler statueObserveRoom;
    private bool statueObserveRoomMatches;
    private readonly float[] statueObserveUntil = new float[5];
    private float statueObserveSeconds = -1;
    private bool HoldFireForStatueObservation()
    {
        if (statueObserveSeconds < 0)
        {
            float seconds;
            statueObserveSeconds = float.TryParse(Environment.GetEnvironmentVariable("ETGM_PROBE_STATUE_OBSERVE_SECONDS"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds)
                ? Mathf.Clamp(seconds, 0, 120) : 0;
        }
        if (statueObserveSeconds <= 0 || combatPlayer == null || combatPlayer.CurrentRoom == null) return false;
        Dungeonator.RoomHandler room = combatPlayer.CurrentRoom;
        if (room != statueObserveRoom)
        {
            statueObserveRoom = room; statueObserveRoomMatches = false;
            foreach (BossStatuesIntroDoer intro in room.GetComponentsAbsoluteInRoom<BossStatuesIntroDoer>())
                if (intro != null) { statueObserveRoomMatches = true; break; }
        }
        if (!statueObserveRoomMatches) return false;
        int count = CombatEnemies(room).Count;
        if (count < 1 || count > 4) return false;
        if (statueObserveUntil[count] == 0)
        {
            statueObserveUntil[count] = Time.realtimeSinceStartup + statueObserveSeconds;
            Log("STATUE OBSERVE release trigger for natural attacks alive=" + count + " seconds=" + statueObserveSeconds
                + " (movement continues; no health/AI/attack mutation)");
        }
        return Time.realtimeSinceStartup < statueObserveUntil[count];
    }
    private void InstallProbeStatueVfxTrace(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(VfxController), "PlayVfx"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeStatueNamedVfx"));
        harmony.Patch(AccessTools.Method(typeof(BossStatueController), "FakeFireVFX"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeStatueFakeFire"));
        harmony.Patch(AccessTools.Method(typeof(BossStatueController), "LevelUp"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeStatueLevelUp"));
    }
    public static void ObserveProbeStatueNamedVfx(VfxController __instance, string name)
    {
        if (instance == null || __instance == null || __instance.GetComponent<BossStatuesController>() == null) return;
        instance.RecordStatueAttack("named-vfx=" + name, __instance.gameObject);
        VFXPool pool = __instance.GetVfx(name);
        if (pool != null) pool.ForEach(delegate(GameObject go) {
            if (go == null || !go.activeInHierarchy) return;
            instance.Log("STATUE ATTACK retained=" + go.name + " pos=" + go.transform.position
                + " sprites=" + go.GetComponentsInChildren<tk2dBaseSprite>(true).Length
                + " trails=" + go.GetComponentsInChildren<TrailRenderer>(true).Length);
        });
    }
    public static void ObserveProbeStatueFakeFire(BossStatueController __instance)
    { if (instance != null && __instance != null) instance.RecordStatueAttack("fake-fire", __instance.gameObject); }
    public static void ObserveProbeStatueLevelUp(BossStatueController __instance)
    { if (instance != null && __instance != null) instance.RecordStatueAttack("level-up-begin", __instance.gameObject); }
    private void RecordStatueAttack(string kind, GameObject source)
    {
        if (trace == null || statueAttackEvents++ >= 64) return;
        Log("STATUE ATTACK " + kind + " source=" + source.name + " pos=" + source.transform.position + " frame=" + Time.frameCount);
        if (statueAttackEvents <= 8) CaptureProbeScreenshot(Path.Combine(output, "statue-attack-event-" + statueAttackEvents + ".png"));
    }
    private void ObserveStatueEyeMoment()
    {
        if (statueEyePicture || Time.unscaledTime < statueEyeProbeAt || trace == null || GameManager.Instance.IsFoyer) return;
        statueEyeProbeAt = Time.unscaledTime + 0.1f;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || player.CurrentRoom == null || player.CurrentRoom.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) return;
        BossStatuesIntroDoer[] intros = UnityEngine.Object.FindObjectsOfType<BossStatuesIntroDoer>();
        if (intros.Length == 0) return;
        bool active = false;
        foreach (BossStatuesIntroDoer intro in intros)
        {
            if (intro == null || intro.eyeVfx == null) continue;
            intro.eyeVfx.ForEach(delegate(GameObject go) {
                if (go != null && go.activeInHierarchy)
                {
                    active = true;
                    if (!statueEyePicture) Log("STATUE EYE native=" + go.name + " pos=" + go.transform.position + " frame=" + Time.frameCount);
                }
            });
        }
        if (role != "A")
            foreach (tk2dSprite sprite in UnityEngine.Object.FindObjectsOfType<tk2dSprite>())
                if (sprite != null && sprite.name.StartsWith("EtgmStatueEye_", StringComparison.Ordinal) && sprite.renderer.enabled)
                {
                    active = true;
                    if (!statueEyePicture) Log("STATUE EYE replica=" + sprite.name + " pos=" + sprite.transform.position + " frame=" + Time.frameCount);
                }
        if (active && !statueEyePicture)
        {
            statueEyePicture = true;
            CaptureProbeScreenshot(Path.Combine(output, "statue-eye-first-visible.png"));
        }
    }
}
