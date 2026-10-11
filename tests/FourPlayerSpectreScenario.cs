using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private const string SpectreEnemyGuid = "56f5a0f2c1fc4bc78875aea617ee31ac";

    // The Spectre's native attack cycle (SpectreTeleportBehavior) is driven by
    // the game's own state machine on the host; only the readiness timers are
    // nudged so the cycle starts promptly.  Every process then verifies the
    // parts that need network replay: the haunt copies activating around the
    // networked main body, the gun/hand renderers switching off for the whole
    // cycle and back on at the end, and the shadow sprites.
    private IEnumerator RunSpectreScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");

        if (role == "A")
        {
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(SpectreEnemyGuid);
            Check(prefab != null, "the spectre prefab loads from the enemy database");
            if (failed) yield break;
            Vector2 spot = player.CenterPosition + Vector2.up * 5f + Vector2.right * 2f;
            IntVector2? cell = player.CurrentRoom.GetNearestAvailableCell(
                spot, prefab.Clearance, CellTypes.FLOOR);
            Check(cell.HasValue, "the host finds a clear cell for the spectre");
            if (failed) yield break;
            AIActor spectre = AIActor.Spawn(prefab, cell.Value, player.CurrentRoom, false,
                AIActor.AwakenAnimationType.Default, true);
            Check(spectre != null, "the host spawns a live spectre with native AI");
            if (failed) yield break;
            // autoEngage walks the native invisibleUntilAwaken flow; setting
            // State directly would skip the gun-renderer restore that the
            // awaken-animation completion performs (AIActor.Update).
            spectre.OverrideTarget = player.specRigidbody;
            SpectreTeleportBehavior behavior = FindSpectreAttack(spectre);
            Check(behavior != null, "the spawned spectre carries the native teleport behavior");
            if (behavior != null)
            {
                // Nudge ONLY the readiness timers; the cycle itself then runs
                // entirely through the game's own state machine.
                typeof(BasicAttackBehavior).GetField("m_cooldownTimer", Hidden).SetValue(behavior, 0f);
                if (spectre.behaviorSpeculator != null)
                {
                    spectre.behaviorSpeculator.AttackCooldown = 0f;
                    spectre.behaviorSpeculator.GlobalCooldown = 0f;
                }
            }
            Log("SPECTRE spawned at " + spectre.transform.position
                + " copies=" + (behavior != null && behavior.HauntCopies != null ? behavior.HauntCopies.Count : -1)
                + " shadowSupport=" + (behavior != null ? behavior.shadowSupport.ToString() : "?"));
            Mark("spectre-spawned");
        }
        yield return WaitFor("every process sees the host's spectre spawn marker", delegate
        {
            return File.Exists(Path.Combine(Path.Combine(root, "A"), "spectre-spawned.ok"));
        }, 20f);
        if (failed) yield break;
        if (role == "A")
        {
            yield return WaitFor("the spectre completes its native awaken animation", delegate
            {
                AIActor spawned = FindLocalSpectre();
                return spawned != null && spawned.HasBeenAwoken && SpectreGunVisible(spawned);
            }, 20f);
            if (failed) yield break;
        }

        AIActor spectreActor = null;
        yield return WaitFor("the spectre exists on this process", delegate
        {
            spectreActor = FindLocalSpectre();
            return spectreActor != null;
        }, 30f);
        if (failed) yield break;
        // Haunt bullets must not down a player mid-scenario on any machine.
        if (player.healthHaver != null) player.healthHaver.PreventAllDamage = true;

        bool gunHidden = false, copiesActive = false, copiesNear = false, shadowOn = false;
        float hauntSampledAt = 0f;
        float hauntDiagAt = 0f;
        int localCopies = -1, formationCount = -1;
        List<int> observed = new List<int>();
        yield return WaitFor("the haunt formation replays on this process", delegate
        {
            int phase = CurrentSpectrePhase(spectreActor);
            if (phase >= 0 && !observed.Contains(phase)) observed.Add(phase);
            if (Time.realtimeSinceStartup - hauntDiagAt > 1f)
            {
                hauntDiagAt = Time.realtimeSinceStartup;
                LogSpectreDiagnostics(spectreActor, phase);
            }
            if (phase < 3 || phase > 5) return false;
            SpectreTeleportBehavior behavior = FindSpectreAttack(spectreActor);
            if (behavior == null || behavior.HauntCopies == null) return false;
            hauntSampledAt = Time.realtimeSinceStartup;
            localCopies = behavior.HauntCopies.Count;
            formationCount = SpectreFormationCount(spectreActor);
            gunHidden = !SpectreGunVisible(spectreActor);
            int active = 0;
            float maxDistance = 0f;
            // The main body and a copy can sit on opposite sides of the orbit.
            float allowed = (behavior.HauntDistance > 0f ? behavior.HauntDistance : 5f) * 2f + 4f;
            foreach (AIAnimator copy in behavior.HauntCopies)
            {
                if (copy == null) continue;
                if (copy.gameObject.activeInHierarchy) active++;
                float distance = Vector2.Distance(copy.transform.position, spectreActor.transform.position);
                if (distance > maxDistance) maxDistance = distance;
            }
            copiesActive = active == behavior.HauntCopies.Count;
            copiesNear = maxDistance <= allowed;
            tk2dBaseSprite shadow = spectreActor.ShadowObject != null
                ? spectreActor.ShadowObject.GetComponent<tk2dBaseSprite>() : null;
            shadowOn = shadow != null && shadow.renderer != null && shadow.renderer.enabled;
            return gunHidden && copiesActive && copiesNear && shadowOn;
        }, 90f);
        if (failed) yield break;
        Check(gunHidden, "the spectre's gun and hand renderers switch off during the attack cycle");
        Check(copiesActive, "the haunt copies activate on this process (local copies=" + localCopies + ")");
        Check(formationCount == localCopies + 1,
            "the broadcast formation count matches the local prefab copies (" + formationCount + " vs " + (localCopies + 1) + ")");
        Check(copiesNear, "the haunt copies orbit the networked main body");
        Check(shadowOn, "the shadow renderers stay visible through the haunt phase");

        bool gunRestored = false, copiesIdle = false, shadowIdle = false;
        float diagnosticAt = 0f;
        yield return WaitFor("the attack cycle returns to idle on this process", delegate
        {
            int phase = CurrentSpectrePhase(spectreActor);
            if (phase >= 0 && !observed.Contains(phase)) observed.Add(phase);
            if (Time.realtimeSinceStartup - diagnosticAt > 2f)
            {
                diagnosticAt = Time.realtimeSinceStartup;
                LogSpectreDiagnostics(spectreActor, phase);
            }
            if (phase != 0) return false;
            gunRestored = SpectreGunVisible(spectreActor);
            SpectreTeleportBehavior behavior = FindSpectreAttack(spectreActor);
            int inactive = 0, total = 0;
            if (behavior != null && behavior.HauntCopies != null)
            {
                total = behavior.HauntCopies.Count;
                foreach (AIAnimator copy in behavior.HauntCopies)
                    if (copy == null || !copy.gameObject.activeSelf) inactive++;
            }
            copiesIdle = total > 0 && inactive == total;
            tk2dBaseSprite shadow = spectreActor.ShadowObject != null
                ? spectreActor.ShadowObject.GetComponent<tk2dBaseSprite>() : null;
            shadowIdle = shadow != null && shadow.renderer != null && shadow.renderer.enabled;
            return gunRestored && copiesIdle && shadowIdle;
        }, 60f);
        if (failed) yield break;
        Check(gunRestored, "the gun and hand renderers are restored after the cycle");
        Check(copiesIdle, "the haunt copies deactivate after the cycle");
        Check(shadowIdle, "the shadow renderers are visible again at idle");

        observed.Sort();
        StringBuilder phases = new StringBuilder();
        foreach (int phase in observed) phases.Append(phase).Append(',');
        Log("SPECTRE phases observed=" + phases.ToString().TrimEnd(',')
            + " hauntSampledAt=" + hauntSampledAt.ToString("0.0", CultureInfo.InvariantCulture)
            + " packets=" + Field<long>("spectrePhasesReceived")
            + " hauntPackets=" + Field<long>("spectreHauntPhasesReceived")
            + " ledger=" + Map("spectrePhaseLedger").Count);

        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "spectre.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tcopies\tformation\tgunHidden\tcopiesActive\tcopiesNear\tshadowOn\tgunRestored\tcopiesIdle\tshadowIdle\tpackets");
            file.WriteLine(role + "\t" + Field<byte>("mySlot") + "\t" + localCopies + "\t" + formationCount
                + "\t" + (gunHidden ? 1 : 0) + "\t" + (copiesActive ? 1 : 0) + "\t" + (copiesNear ? 1 : 0)
                + "\t" + (shadowOn ? 1 : 0) + "\t" + (gunRestored ? 1 : 0) + "\t" + (copiesIdle ? 1 : 0)
                + "\t" + (shadowIdle ? 1 : 0) + "\t" + Field<long>("spectrePhasesReceived"));
        }
        yield return Capture("spectre");
        yield return BossBarrier("spectre-complete");
    }

    private void LogSpectreDiagnostics(AIActor spectre, int phase)
    {
        try
        {
            SpectreTeleportBehavior behavior = FindSpectreAttack(spectre);
            if (behavior == null || spectre.behaviorSpeculator == null)
            {
                Log("SPECTRE DIAG phase=" + phase + " behaviorLost");
                return;
            }
            object active = typeof(BehaviorSpeculator).GetField("m_activeContinuousBehavior", Hidden)
                .GetValue(spectre.behaviorSpeculator);
            float cooldown = (float)typeof(BasicAttackBehavior).GetField("m_cooldownTimer", Hidden).GetValue(behavior);
            int inactive = 0, total = 0;
            if (behavior.HauntCopies != null)
            {
                total = behavior.HauntCopies.Count;
                foreach (AIAnimator copy in behavior.HauntCopies)
                    if (copy == null || !copy.gameObject.activeSelf) inactive++;
            }
            tk2dBaseSprite shadow = spectre.ShadowObject != null
                ? spectre.ShadowObject.GetComponent<tk2dBaseSprite>() : null;
            Log("SPECTRE DIAG phase=" + phase
                + " state=" + behavior.GetType().GetField("m_state", Hidden).GetValue(behavior)
                + " continuous=" + (active == null ? "none" : active.GetType().Name)
                + " cd=" + cooldown.ToString("0.0", CultureInfo.InvariantCulture)
                + " playingIn=" + spectre.aiAnimator.IsPlaying(behavior.teleportInAnim)
                + " playingOut=" + spectre.aiAnimator.IsPlaying(behavior.teleportOutAnim)
                + " gone=" + behavior.GoneTime + " haunt=" + behavior.HauntTime
                + " engaged=" + spectre.HasBeenEngaged + " target=" + (spectre.TargetRigidbody != null)
                + " gun=" + SpectreGunVisible(spectre) + " copiesIdle=" + inactive + "/" + total
                + " shadow=" + (shadow != null && shadow.renderer != null && shadow.renderer.enabled)
                + " hideOverrides=" + SpectreHideOverrideCount(spectre));
        }
        catch (Exception e) { Log("SPECTRE DIAG failed: " + e.Message); }
    }

    private static int SpectreHideOverrideCount(AIActor spectre)
    {
        try
        {
            AIShooter shooter = spectre.aiShooter;
            if (shooter == null) return -1;
            object hide = typeof(AIShooter).GetField("m_hideGunRenderers", Hidden).GetValue(shooter);
            if (hide == null) return -1;
            System.Collections.ICollection overrides =
                hide.GetType().GetField("m_overrides", Hidden).GetValue(hide) as System.Collections.ICollection;
            return overrides != null ? overrides.Count : -1;
        }
        catch { return -1; }
    }

    private static int spectreGunToggleLogs;
    private static int spectreStateLogs;

    public static void SpectreGunTogglePrefix(Gun __instance, bool value)
    {
        AIActor owner = __instance.GetComponentInParent<AIActor>();
        if (owner == null || owner.EnemyGuid != SpectreEnemyGuid) return;
        if (!value && spectreGunToggleLogs >= 20) return;
        spectreGunToggleLogs++;
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        SpectreTeleportBehavior behavior = FindSpectreAttack(owner);
        object state = behavior != null
            ? behavior.GetType().GetField("m_state", Hidden).GetValue(behavior) : null;
        test.Log("SPECTRE gun toggle value=" + value + " state=" + state + " frame=" + Time.frameCount);
    }

    public static void SpectreStateSetPrefix(object __instance, object value)
    {
        if (spectreStateLogs >= 80) return;
        try
        {
            FieldInfo actorField = typeof(BasicAttackBehavior).GetField("m_aiActor", Hidden);
            AIActor owner = actorField != null ? actorField.GetValue(__instance) as AIActor : null;
            if (owner == null || owner.EnemyGuid != SpectreEnemyGuid) return;
            object old = __instance.GetType().GetField("m_state", Hidden).GetValue(__instance);
            spectreStateLogs++;
            FourPlayerScenario test = activeScenario;
            if (test != null)
                test.Log("SPECTRE state " + old + " -> " + value + " frame=" + Time.frameCount);
        }
        catch { }
    }

    private static int spectreShooterToggleLogs;

    public static void SpectreShooterTogglePrefix(AIShooter __instance, bool value, string reason)
    {
        if (!value && spectreShooterToggleLogs >= 30) return;
        if (spectreShooterToggleLogs >= 120) return;
        AIActor owner = __instance != null ? __instance.aiActor : null;
        if (owner == null || owner.EnemyGuid != SpectreEnemyGuid) return;
        spectreShooterToggleLogs++;
        FourPlayerScenario test = activeScenario;
        if (test == null) return;
        test.Log("SPECTRE shooter toggle value=" + value + " reason=" + reason
            + " gun=" + (__instance.CurrentGun != null) + " frame=" + Time.frameCount);
    }

    private void InstallSpectreTestHooks()
    {
        Harmony spectreHooks = new Harmony("com.local.etg.multiplayer.fourtest.spectre");
        spectreHooks.Patch(typeof(Gun).GetMethod("ToggleRenderers"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("SpectreGunTogglePrefix")));
        spectreHooks.Patch(typeof(AIShooter).GetMethod("ToggleGunAndHandRenderers"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("SpectreShooterTogglePrefix")));
        PropertyInfo stateProperty = typeof(SpectreTeleportBehavior).GetProperty("State", Hidden);
        if (stateProperty != null)
            spectreHooks.Patch(stateProperty.GetSetMethod(true),
                prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("SpectreStateSetPrefix")));
    }

    // Host: the live enemy's native state machine.  Clients: the phase carried
    // by the network view of the dummy whose id matches the local object name.
    private int CurrentSpectrePhase(AIActor spectre)
    {
        if (spectre == null) return -1;
        if (role == "A")
        {
            SpectreTeleportBehavior behavior = FindSpectreAttack(spectre);
            if (behavior == null) return -1;
            FieldInfo field = typeof(SpectreTeleportBehavior).GetField("m_state", Hidden);
            object raw = field != null ? field.GetValue(behavior) : null;
            try { return raw == null ? -1 : Convert.ToInt32(raw); }
            catch { return -1; }
        }
        string name = spectre.gameObject.name;
        int separator = name.LastIndexOf('_');
        int id;
        if (separator < 0 || !int.TryParse(name.Substring(separator + 1), out id)) return -1;
        IDictionary views = Map("clientSpectreViews");
        object view;
        try { view = views[id]; } catch { return -1; }
        return view == null ? -1 : (byte)view.GetType().GetField("phase").GetValue(view);
    }

    private int SpectreFormationCount(AIActor spectre)
    {
        if (spectre == null) return -1;
        if (role == "A")
        {
            SpectreTeleportBehavior behavior = FindSpectreAttack(spectre);
            return behavior == null || behavior.HauntCopies == null
                ? -1 : behavior.HauntCopies.Count + 1;
        }
        string name = spectre.gameObject.name;
        int separator = name.LastIndexOf('_');
        int id;
        if (separator < 0 || !int.TryParse(name.Substring(separator + 1), out id)) return -1;
        IDictionary views = Map("clientSpectreViews");
        object view;
        try { view = views[id]; } catch { return -1; }
        return view == null ? -1 : (byte)view.GetType().GetField("count").GetValue(view);
    }

    private static bool SpectreGunVisible(AIActor spectre)
    {
        AIShooter shooter = spectre != null ? spectre.aiShooter : null;
        Gun gun = shooter != null ? shooter.CurrentGun : null;
        tk2dBaseSprite sprite = null;
        try { sprite = gun != null ? gun.GetSprite() : null; } catch { }
        return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
    }

    private AIActor FindLocalSpectre()
    {
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (actor == null || actor.EnemyGuid != SpectreEnemyGuid) continue;
            bool dummy = actor.gameObject.name.StartsWith("EtgmEnemy_");
            // Clients only trust the network dummy; the host only the live enemy.
            if (role == "A" == dummy) continue;
            return actor;
        }
        return null;
    }
}
