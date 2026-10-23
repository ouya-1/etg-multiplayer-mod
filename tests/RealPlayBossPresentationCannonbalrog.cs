// #86: Cannonbalrog (加农巴尔罗格) presentation entry, driven and observed on one time base.
//
// The ticket's three acceptance groups and where each lives in the native prefab/runtime:
//   * three smoke systems  the authored "Smoke Particles" main system (intro emission ramp + combat),
//     its child-driven "Trail ParticleSystem" (body trail), and "Room Smoke Particles" (Mergo only).
//     decompiled/GiantPowderSkullIntroDoer.cs:77-100 ramps main from 0 to the prefab's own rate over 6 s
//     and :86 disables the trail until EndIntro (:74 re-enables it); decompiled/PowderSkullParticleController.cs:35-54
//     moves main particles with the body and turns the trail rotation child by facing octant;
//     decompiled/GiantPowderSkullMergoBehavior.cs:246-293 emits room smoke only while fading/firing.
//     Product channel: 0xBD CannonbalrogSmokeWire carries exactly these three systems
//     (src/EtgMultiplayerCannonbalrogSmokeWire.cs:11), sampled by src/EtgMultiplayerCannonbalrogSmokeCapture.cs:83-136
//     and applied by src/EtgMultiplayerCannonbalrogSmokeVisual.cs:83-128.
//   * Mergo black room     decompiled/GiantPowderSkullMergoBehavior.cs:92 BecomeTerrifyingDarkRoom,
//     :124-127 ToggleRenderers(false) + room system renderer on, :130-165 restore, :191/:208 EndTerrifyingDarkRoom.
//     Product channels: boss frame bit2 = actor body renderer (src/EtgMultiplayerBosses.cs:200 encode,
//     :463-464 apply); 0xB8 room lighting samples every native step including the terminal one
//     (src/EtgMultiplayerRoomLighting.cs:58-129, src/EtgMultiplayerLightingEnumerator.cs:24-50) and the
//     client writes room.IsDarkAndTerrifying / the light values (src/EtgMultiplayerRoomLightingVisual.cs:67-80);
//     a client that still sits in a dark room when the authority says cleared replays only the owed
//     END_TERRIFYING_AND_DARK action (src/EtgMultiplayerRoomDarkness.cs:7-25, src/EtgMultiplayerRooms.cs:786).
//   * independent eyes     src/EtgMultiplayerBossChildren.cs:168-190 maps ONLY the two authored eyes
//     ("left eye"/"right eye" in Boss_Giant_Powderskull_Collection) and :429-430 publishes their renderer
//     flag; the eye flash/loop VFX pools are the 4/5 kinds of src/EtgMultiplayerBeholsterChargeWire.cs:9.
//
// The driver never constructs a prefab substitute, never plays an intro/death clip itself, never emits a
// particle, never sets a renderer the native code did not set, and never changes damage, collision or
// permission values. The single damage call is the real HealthHaver.ApplyDamage entry. Everything the
// client reports is read from the client's own replica objects.
//
// Mergo staging: the behavior itself, its own timers, the dark room, the room smoke and the renderer
// toggles are the original's. The driver only makes the live BehaviorSpeculator reach it inside a bounded
// window by zeroing that behavior's cooldown and parking every other attack behavior's cooldown; the list
// is restored after the case and every parked value is published (behaviorStaging).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class RealPlayProbe
{
    private const string BpCbInstanceId = "boss-presentation-cannonbalrog";
    private const int BpCbIssue = 86;
    private const string BpCbGuid = "5e0af7f7d9de4755a68d2fd3bbc15df4";
    private const string BpCbTestId = "boss-presentation/cannonbalrog-normal";
    private const string BpCbProjectileId = "PRJ-BOSS-PRESENTATION-CANNONBALROG";
    private const string BpCbEyeCollection = "Boss_Giant_Powderskull_Collection";
    private const string BpCbSmokeRootPrefix = "EtgmCannonbalrogSmoke_";

    // Bounds, each derived: the runner admits -ProjectileFrameRate in [30,240] and -ProjectileSeconds in
    // [5,90] (tests/run_real_play_probe.ps1 params), so one peer can present at most 21600 frames in the
    // measured window; the doubling is the stated margin for the frames before/after the scored case.
    private const int BpCbMaxSamples = 43200;

    private static readonly string[] BpCbCaseNames = { "intro", "combat", "mergo", "clear" };

    private static readonly FieldInfo BpCbIntroRunningField = AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BpCbMergoStateField = AccessTools.Field(typeof(GiantPowderSkullMergoBehavior), "m_state");
    private static readonly FieldInfo BpCbMergoTimerField = AccessTools.Field(typeof(GiantPowderSkullMergoBehavior), "m_timer");
    private static readonly FieldInfo BpCbSpeculatorAttackCooldownField = AccessTools.Field(typeof(BehaviorSpeculator), "m_attackCooldownTimer");

    private sealed class BpCbRow
    {
        public int frame;
        public float seconds;
        public string phase;
        public int bodyOn, shadowOn, eyeLeftOn, eyeRightOn;
        public int mainCount, trailCount, roomCount;
        public int mainVis, trailVis, roomVis;
        public int mainEmission, trailEmission;
        public float mainRate, trailRate;
        public int dark;
        public float ambient, lightRadius;
        public int mergoState;
        public int replica;
    }

    private sealed class BpCbStagedBehavior
    {
        public string type;
        public float oldCooldown;
        public FieldInfo field;
        public object target;
    }

    private bool bpCbRunning, bpCbSampling, bpCbHarnessFailed, bpCbFinished, bpCbEvidenceWritten;
    private string bpCbHarnessReason, bpCbPhase = "setup";
    private float bpCbStartedAt, bpCbCaseStartedAt;
    private RoomHandler bpCbRoom;
    private PlayerController bpCbPlayer;
    private AIActor bpCbActor;
    private AIActor bpCbReplicaActor;
    private GenericIntroDoer bpCbIntro;
    private BehaviorSpeculator bpCbSpeculator;
    private GiantPowderSkullMergoBehavior bpCbMergo;
    private ParticleSystem bpCbMain, bpCbTrail, bpCbRoomSmoke;
    private ParticleSystemRenderer bpCbMainRenderer, bpCbTrailRenderer, bpCbRoomRenderer;
    private tk2dBaseSprite bpCbEyeLeft, bpCbEyeRight;
    private tk2dBaseSprite bpCbReplicaEyeLeft, bpCbReplicaEyeRight;
    private ParticleSystem bpCbReplicaMain, bpCbReplicaTrail, bpCbReplicaRoom;
    private GameObject bpCbReplicaSmokeRoot;
    private float bpCbReplicaScanAt;
    private string bpCbMatchedEntry;
    private int bpCbScanScanned, bpCbScanMatches, bpCbScanWrongGuid;
    private int bpCbMainCapacity = -1, bpCbTrailCapacity = -1, bpCbRoomCapacity = -1;
    private int bpCbSampleDrops;

    private readonly List<BpCbRow> bpCbHostRows = new List<BpCbRow>();
    private readonly List<BpCbRow> bpCbClientRows = new List<BpCbRow>();
    private readonly List<Dictionary<string, object>> bpCbChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bpCbUncovered = new List<string>();
    private readonly List<string> bpCbUnobserved = new List<string>();
    private readonly List<Dictionary<string, object>> bpCbStaging = new List<Dictionary<string, object>>();
    private readonly List<BpCbStagedBehavior> bpCbStaged = new List<BpCbStagedBehavior>();
    private readonly Dictionary<string, Dictionary<string, object>> bpCbCaseCells = new Dictionary<string, Dictionary<string, object>>();
    private readonly List<string> bpCbCaseOrder = new List<string>();

    private bool bpCbIntroStarted, bpCbIntroCompleted;
    private int bpCbIntroTriggerFrame = -1, bpCbIntroEndFrame = -1;
    private float bpCbIntroTriggerSeconds = -1f, bpCbIntroEndSeconds = -1f;
    private float bpCbIntroRateFirst = -1f, bpCbIntroRateLast = -1f, bpCbIntroRateMin = -1f, bpCbIntroRateMax = -1f;
    private int bpCbIntroRateSamples, bpCbIntroRateDrops, bpCbIntroBodyHiddenFrames, bpCbIntroMainVisibleFrames;
    private int bpCbIntroTrailOffFrames, bpCbIntroClientMainPeak, bpCbIntroClientMainVisibleFrames, bpCbIntroClientTrailPeak;

    private int bpCbHostMainPeak, bpCbHostTrailPeak, bpCbHostRoomPeak;
    private int bpCbHostMainVisibleFrames, bpCbHostTrailVisibleFrames, bpCbHostRoomVisibleFrames;
    private int bpCbHostEyeBothFrames;
    private float bpCbHostMainRateMax;
    private int bpCbHostTrailEmissionOnFrames;
    private int bpCbClientMainPeak, bpCbClientTrailPeak, bpCbClientRoomPeak;
    private int bpCbClientMainVisibleFrames, bpCbClientTrailVisibleFrames, bpCbClientRoomVisibleFrames;
    private int bpCbClientEyeBothFrames;
    private string bpCbHostEyeLeftId = "", bpCbHostEyeRightId = "", bpCbClientEyeLeftId = "", bpCbClientEyeRightId = "";

    private bool bpCbHostDarkSeen, bpCbHostDarkEnded, bpCbClientDarkSeen, bpCbClientDarkEnded;
    private int bpCbHostBodyOffDarkFrames, bpCbHostShadowOffDarkFrames, bpCbHostEyesOffDarkFrames;
    private int bpCbClientBodyOffDarkFrames, bpCbClientEyesOffDarkFrames;
    private int bpCbHostRoomVisibleDarkFrames, bpCbClientRoomVisibleDarkFrames;
    private float bpCbHostMainRateMaxDark, bpCbHostTrailRateMaxDark;
    private int bpCbMergoStatesSeen;
    private int bpCbHostMainEmissionOffDarkFrames, bpCbHostTrailEmissionOffDarkFrames;
    private float bpCbMergoStartSeconds = -1f, bpCbMergoEndSeconds = -1f;
    private int bpCbHostRestoredBodyFrames, bpCbHostRestoredEyeFrames, bpCbHostRestoredSmokeFrames;
    private int bpCbClientRestoredBodyFrames, bpCbClientRestoredEyeFrames, bpCbClientRestoredSmokeFrames;

    private bool bpCbKilled, bpCbHostActorDead, bpCbHostEntityRetired;
    private bool bpCbClearHostDarkFalse, bpCbClearClientDarkFalse, bpCbClearHostNoEnemies, bpCbClearClientNoEnemies;
    private bool bpCbClearClientSmokeGone, bpCbClearClientEyesGone, bpCbClearClientReplicaGone;
    private int bpCbClearDarkFrames, bpCbClearClientDarkFrames;
    private int bpCbNetEnemies = -1, bpCbNetFlags = -1;
    private float bpCbBaselineAmbient, bpCbBaselineRadius;
    private bool bpCbBaselineLight;

    private bool BossPresentationCannonbalrogMode
    {
        get { return projectileInstanceId == BpCbInstanceId; }
    }

    // ---------------------------------------------------------------- entry
    private IEnumerator BossPresentationCannonbalrogChecks()
    {
        bpCbRunning = true;
        bpCbFinished = false;
        bpCbStartedAt = Time.realtimeSinceStartup;
        bpCbPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (bpCbPlayer == null || bpCbPlayer.healthHaver == null || bpCbPlayer.CurrentRoom == null
            || bpCbPlayer.CurrentRoom.area == null)
        {
            BpCbHarness("no primary player or current room");
            BpCbWriteEvidence();
            bpCbRunning = false;
            yield break;
        }
        bpCbRoom = bpCbPlayer.CurrentRoom;
        BpCbReadCases();
        int oldFps = Application.targetFrameRate;
        int oldVsync = QualitySettings.vSyncCount;
        try { Application.targetFrameRate = 60; QualitySettings.vSyncCount = 0; } catch (Exception) { }
        RequestFixtureHealth();
        if (bpCbPlayer.healthHaver.GetMaxHealth() != 100f)
            BpCbHarness("fixture health did not reach its own 100 ceiling");
        try
        {
            bpCbBaselineAmbient = RenderSettings.ambientIntensity;
            if (GameManager.Instance != null && GameManager.Instance.Dungeon != null)
                bpCbBaselineRadius = GameManager.Instance.Dungeon.PlayerLightRadius;
            bpCbBaselineLight = true;
        }
        catch (Exception) { bpCbBaselineLight = false; }
        instanceArenaRequested = ProjectileInstanceArena.Enabled;
        if (instanceArenaRequested)
        {
            string problem;
            instanceArenaIdentityOk = ProjectileInstanceArena.Validate(bpCbRoom, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(bpCbRoom);
            if (!instanceArenaIdentityOk) BpCbHarness("fixture arena is not established: " + (problem ?? "unknown"));
        }
        if (bpCbHarnessFailed)
        {
            BpCbWriteEvidence();
            try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
            bpCbRunning = false;
            yield break;
        }
        Vector2 center = bpCbRoom.area.UnitCenter;
        try { bpCbPlayer.WarpToPoint(center + new Vector2(0f, -8f), false, true); } catch (Exception) { }
        if (role == "A")
        {
            yield return BpCbSpawnHost();
            if (bpCbHarnessFailed)
            {
                BpCbWriteEvidence();
                try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
                bpCbRunning = false;
                yield break;
            }
        }
        yield return BpCbStageBarrier("ready");
        for (int i = 0; i < bpCbCaseOrder.Count; i++)
        {
            string name = bpCbCaseOrder[i];
            if (name == "intro") yield return BpCbCaseIntro();
            else if (name == "combat") yield return BpCbCaseCombat();
            else if (name == "mergo") yield return BpCbCaseMergo();
            else if (name == "clear") yield return BpCbCaseClear();
            if (bpCbHarnessFailed) break;
        }
        bpCbSampling = false;
        if (!bpCbHarnessFailed) yield return BpCbStageBarrier("done");
        BpCbWriteEvidence();
        try { Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync; } catch (Exception) { }
        bpCbFinished = true;
        bpCbRunning = false;
    }

    private void BpCbReadCases()
    {
        bpCbCaseOrder.Clear();
        string requested = Arg("-etgm-boss-presentation-cases");
        if (String.IsNullOrEmpty(requested) || requested == "all")
        {
            for (int i = 0; i < BpCbCaseNames.Length; i++) bpCbCaseOrder.Add(BpCbCaseNames[i]);
            return;
        }
        string[] parts = requested.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string name = parts[i].Trim();
            if (name.Length == 0) continue;
            bool known = false;
            for (int k = 0; k < BpCbCaseNames.Length; k++) if (BpCbCaseNames[k] == name) known = true;
            if (!known) { BpCbHarness("unknown case '" + name + "'"); return; }
            if (!bpCbCaseOrder.Contains(name)) bpCbCaseOrder.Add(name);
        }
        if (bpCbCaseOrder.Count == 0) BpCbHarness("no case selected");
    }

    // ---------------------------------------------------------------- host spawn and binding
    private IEnumerator BpCbSpawnHost()
    {
        AIActor prefab;
        string problem;
        if (!BpCbDiscoverPrefab(out prefab, out problem))
        {
            BpCbHarness(problem);
            yield break;
        }
        Vector2 center = bpCbRoom.area.UnitCenter;
        try
        {
            bpCbActor = AIActor.Spawn(prefab, center + new Vector2(0f, 2f), bpCbRoom, false,
                AIActor.AwakenAnimationType.Default, false);
        }
        catch (Exception error)
        {
            BpCbHarness("the matched original Cannonbalrog actor could not be spawned: " + error.GetType().Name);
            yield break;
        }
        if (bpCbActor == null)
        {
            BpCbHarness("the matched original Cannonbalrog actor could not be spawned");
            yield break;
        }
        bpCbIntro = bpCbActor.GetComponent<GenericIntroDoer>();
        bpCbSpeculator = bpCbActor.GetComponent<BehaviorSpeculator>();
        if (bpCbActor.healthHaver == null || bpCbIntro == null || bpCbSpeculator == null
            || bpCbActor.sprite == null || bpCbActor.aiAnimator == null)
        {
            BpCbHarness("the spawned actor lost its body/intro/behavior resources");
            yield break;
        }
        if (!BpCbBindSmokeSystems() || !BpCbBindEyes())
        {
            BpCbHarness("the spawned actor's authored smoke systems or eyes changed shape");
            yield break;
        }
        bpCbMergo = BpCbFindMergo(bpCbSpeculator.AttackBehaviors);
        if (bpCbMergo == null) BpCbHarness("the spawned actor carries no GiantPowderSkullMergoBehavior attack behavior");
        try { bpCbActor.PlayerTarget = bpCbPlayer; } catch (Exception) { }
        yield return BpCbWaitFor("actor-registered", delegate {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states == null) return false;
            foreach (DictionaryEntry entry in states)
                if (Member<AIActor>(entry.Value, "actor") == bpCbActor) return true;
            return false;
        }, 10f);
    }

    private bool BpCbDiscoverPrefab(out AIActor prefab, out string problem)
    {
        prefab = null;
        problem = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available";
            return false;
        }
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            bpCbScanScanned++;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            if (candidate.EnemyGuid != BpCbGuid) { bpCbScanWrongGuid++; continue; }
            if (candidate.healthHaver == null || !candidate.healthHaver.IsBoss) continue;
            if (candidate.GetComponent<GenericIntroDoer>() == null) continue;
            if (candidate.GetComponent<GiantPowderSkullIntroDoer>() == null) continue;
            if (candidate.GetComponentInChildren<PowderSkullParticleController>() == null) continue;
            BehaviorSpeculator speculator = candidate.GetComponent<BehaviorSpeculator>();
            if (speculator == null || BpCbFindMergo(speculator.AttackBehaviors) == null) continue;
            if (candidate.sprite == null || candidate.aiAnimator == null) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, candidate));
        }
        bpCbScanMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "no EnemyDatabase prefab carries the authored Cannonbalrog GUID with a boss health haver,"
                + " GenericIntroDoer, GiantPowderSkullIntroDoer, PowderSkullParticleController and a"
                + " GiantPowderSkullMergoBehavior; scanned=" + bpCbScanScanned + " wrongGuid=" + bpCbScanWrongGuid;
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        prefab = candidates[0].Value;
        bpCbMatchedEntry = candidates[0].Key;
        return true;
    }

    private bool BpCbBindSmokeSystems()
    {
        Transform main = bpCbActor.transform.Find("Smoke Particles");
        if (main == null) return false;
        Transform rotation = main.Find("Trail Particles");
        if (rotation == null) return false;
        Transform trail = rotation.Find("Trail ParticleSystem");
        Transform room = bpCbActor.transform.Find("Room Smoke Particles");
        if (trail == null || room == null) return false;
        bpCbMain = main.GetComponent<ParticleSystem>();
        bpCbTrail = trail.GetComponent<ParticleSystem>();
        bpCbRoomSmoke = room.GetComponent<ParticleSystem>();
        if (bpCbMain == null || bpCbTrail == null || bpCbRoomSmoke == null) return false;
        bpCbMainRenderer = main.GetComponent<ParticleSystemRenderer>();
        bpCbTrailRenderer = trail.GetComponent<ParticleSystemRenderer>();
        bpCbRoomRenderer = room.GetComponent<ParticleSystemRenderer>();
        if (bpCbMainRenderer == null || bpCbTrailRenderer == null || bpCbRoomRenderer == null) return false;
        bpCbMainCapacity = bpCbMain.main.maxParticles;
        bpCbTrailCapacity = bpCbTrail.main.maxParticles;
        bpCbRoomCapacity = bpCbRoomSmoke.main.maxParticles;
        return bpCbMainCapacity == 5000 && bpCbTrailCapacity == 1000 && bpCbRoomCapacity == 5000;
    }

    private bool BpCbBindEyes()
    {
        return BpCbFindEyes(bpCbActor, out bpCbEyeLeft, out bpCbEyeRight);
    }

    private static bool BpCbFindEyes(AIActor actor, out tk2dBaseSprite left, out tk2dBaseSprite right)
    {
        left = null;
        right = null;
        if (actor == null) return false;
        tk2dBaseSprite[] sprites = actor.GetComponentsInChildren<tk2dBaseSprite>(true);
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dBaseSprite sprite = sprites[i];
            if (sprite == null || sprite == actor.sprite || sprite.IsOutlineSprite) continue;
            if (sprite.transform.parent != actor.transform) continue;
            if (sprite.Collection == null || sprite.Collection.name != BpCbEyeCollection) continue;
            if (sprite.transform.name == "left eye") left = sprite;
            else if (sprite.transform.name == "right eye") right = sprite;
        }
        return left != null && right != null;
    }

    private static GiantPowderSkullMergoBehavior BpCbFindMergo(List<AttackBehaviorBase> behaviors)
    {
        if (behaviors == null) return null;
        for (int i = 0; i < behaviors.Count; i++)
        {
            GiantPowderSkullMergoBehavior mergo = BpCbFindMergo(behaviors[i]);
            if (mergo != null) return mergo;
        }
        return null;
    }

    private static GiantPowderSkullMergoBehavior BpCbFindMergo(AttackBehaviorBase behavior)
    {
        if (behavior == null) return null;
        GiantPowderSkullMergoBehavior mergo = behavior as GiantPowderSkullMergoBehavior;
        if (mergo != null) return mergo;
        AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
        if (group == null || group.AttackBehaviors == null) return null;
        for (int i = 0; i < group.AttackBehaviors.Count; i++)
        {
            if (group.AttackBehaviors[i] == null) continue;
            mergo = BpCbFindMergo(group.AttackBehaviors[i].Behavior);
            if (mergo != null) return mergo;
        }
        return null;
    }

    // ---------------------------------------------------------------- cases
    private IEnumerator BpCbCaseIntro()
    {
        bpCbPhase = "intro";
        bpCbCaseStartedAt = Time.realtimeSinceStartup;
        BpCbResetAccumulators();
        bpCbSampling = true;
        if (role == "A")
        {
            bpCbIntroTriggerFrame = Time.frameCount;
            bpCbIntroTriggerSeconds = Time.realtimeSinceStartup - bpCbStartedAt;
            try { bpCbIntro.TriggerSequence(bpCbPlayer); }
            catch (Exception error) { BpCbHarness("GenericIntroDoer.TriggerSequence failed: " + error.GetType().Name); }
            yield return BpCbWaitFor("intro-running", delegate { return BpCbIntroRunning(); }, 10f);
            if (BpCbIntroRunning()) bpCbIntroStarted = true;
            yield return BpCbWaitFor("intro-finished", delegate { return !BpCbIntroRunning(); }, 45f);
            if (!BpCbIntroRunning())
            {
                bpCbIntroCompleted = true;
                bpCbIntroEndFrame = Time.frameCount;
                bpCbIntroEndSeconds = Time.realtimeSinceStartup - bpCbStartedAt;
            }
            yield return BpCbWaitFor("intro-settle", delegate { return BpCbCaseClock() >= 1f; }, 5f);
        }
        else
        {
            yield return BpCbWaitFor("intro-settle-client", delegate { return BpCbCaseClock() >= 9f; }, 12f);
        }
        yield return BpCbStageBarrier("intro");
        yield return BpCbCapture("intro");
        bpCbSampling = false;
        BpCbValidateIntro();
    }

    private float BpCbCaseClock() { return Time.realtimeSinceStartup - bpCbCaseStartedAt; }

    private IEnumerator BpCbCaseCombat()
    {
        bpCbPhase = "combat";
        bpCbCaseStartedAt = Time.realtimeSinceStartup;
        BpCbResetAccumulators();
        bpCbSampling = true;
        if (role == "A")
        {
            yield return BpCbWaitFor("combat-smoke", delegate {
                return bpCbHostMainPeak > 0 && bpCbHostTrailPeak > 0
                    && bpCbHostEyeBothFrames > 0 && bpCbHostMainRateMax > 0f;
            }, 18f);
            yield return BpCbWaitFor("combat-settle", delegate { return BpCbCaseClock() >= 2f; }, 4f);
        }
        else
        {
            yield return BpCbWaitFor("combat-client", delegate { return BpCbCaseClock() >= 4f; }, 25f);
        }
        yield return BpCbStageBarrier("combat");
        yield return BpCbCapture("combat");
        bpCbSampling = false;
        BpCbValidateCombat();
    }

    private IEnumerator BpCbCaseMergo()
    {
        bpCbPhase = "mergo";
        bpCbCaseStartedAt = Time.realtimeSinceStartup;
        BpCbResetAccumulators();
        bpCbSampling = true;
        if (role == "A")
        {
            BpCbStageMergo();
            float until = Time.realtimeSinceStartup + 25f;
            while (!bpCbHostDarkSeen && Time.realtimeSinceStartup < until)
            {
                if (bpCbMergo != null)
                {
                    BpCbSetFloat(BpCbMergoTimerField, bpCbMergo, 0f);
                    BpCbSetFloat(BpCbCooldownField(bpCbMergo.GetType()), bpCbMergo, 0f);
                }
                if (bpCbSpeculator != null) BpCbSetFloat(BpCbSpeculatorAttackCooldownField, bpCbSpeculator, 0f);
                yield return null;
            }
            if (!bpCbHostDarkSeen)
                BpCbUnobserved("hostMergo", "the Mergo black room",
                    "the black room did not start inside the 25 s staging window");
            until = Time.realtimeSinceStartup + 40f;
            while (bpCbHostDarkSeen && !bpCbHostDarkEnded && Time.realtimeSinceStartup < until)
                yield return null;
            if (bpCbHostDarkSeen && !bpCbHostDarkEnded)
                BpCbUnobserved("hostMergo", "the black room restore",
                    "the native room darkness never ended inside 40 s");
            yield return BpCbWaitFor("mergo-restore", delegate {
                return bpCbHostRestoredBodyFrames > 0 && bpCbHostRestoredEyeFrames > 0
                    && bpCbHostRestoredSmokeFrames > 0;
            }, 8f);
            BpCbRestoreMergo();
        }
        else
        {
            yield return BpCbWaitFor("mergo-client-window", delegate { return BpCbCaseClock() >= 12f; }, 45f);
        }
        yield return BpCbStageBarrier("mergo");
        yield return BpCbCapture("mergo");
        bpCbSampling = false;
        BpCbValidateMergo();
    }

    private IEnumerator BpCbCaseClear()
    {
        bpCbPhase = "clear";
        bpCbCaseStartedAt = Time.realtimeSinceStartup;
        BpCbResetAccumulators();
        bpCbSampling = true;
        if (role == "A")
        {
            yield return BpCbWaitFor("clear-prep", delegate { return BpCbCaseClock() >= 1f; }, 3f);
            if (bpCbActor != null && bpCbActor.healthHaver != null && !bpCbActor.healthHaver.IsDead)
            {
                try
                {
                    float amount = bpCbActor.healthHaver.GetCurrentHealth() + bpCbActor.healthHaver.Armor + 100000f;
                    bpCbActor.healthHaver.ApplyDamage(amount, Vector2.right, "etgm-cannonbalrog-presentation",
                        CoreDamageTypes.None, DamageCategory.Unstoppable, true);
                    bpCbKilled = true;
                }
                catch (Exception error) { BpCbHarness("real HealthHaver.ApplyDamage failed: " + error.GetType().Name); }
            }
            yield return BpCbWaitFor("clear-death", delegate {
                return bpCbActor == null || bpCbActor.healthHaver == null || bpCbActor.healthHaver.IsDead;
            }, 15f);
            yield return BpCbWaitFor("clear-dark", delegate { return bpCbRoom == null || !bpCbRoom.IsDarkAndTerrifying; }, 10f);
            yield return BpCbWaitFor("clear-enemies", delegate {
                return bpCbRoom == null || bpCbRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) == 0;
            }, 15f);
        }
        else
        {
            yield return BpCbWaitFor("clear-client-dark", delegate {
                return bpCbRoom == null || !bpCbRoom.IsDarkAndTerrifying;
            }, 20f);
            yield return BpCbWaitFor("clear-client-state", delegate { return BpCbNetworkEnemies() == 0; }, 20f);
        }
        yield return BpCbStageBarrier("clear");
        yield return BpCbCapture("clear");
        bpCbSampling = false;
        BpCbValidateClear();
    }

    // ---------------------------------------------------------------- Mergo staging
    private static FieldInfo BpCbCooldownField(Type type)
    {
        for (Type current = type; current != null; current = current.BaseType)
        {
            FieldInfo field = current.GetField("m_cooldownTimer",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null) return field;
        }
        return null;
    }

    private static void BpCbSetFloat(FieldInfo field, object target, float value)
    {
        if (field == null || target == null) return;
        try { field.SetValue(target, value); } catch (Exception) { }
    }

    private void BpCbStageMergo()
    {
        bpCbStaged.Clear();
        bpCbStaging.Clear();
        if (bpCbSpeculator == null || bpCbSpeculator.AttackBehaviors == null) return;
        BpCbStageBehaviorList(bpCbSpeculator.AttackBehaviors, bpCbMergo);
        BpCbSetFloat(BpCbSpeculatorAttackCooldownField, bpCbSpeculator, 0f);
        BpCbSetFloat(BpCbCooldownField(typeof(GiantPowderSkullMergoBehavior)), bpCbMergo, 0f);
    }

    private void BpCbStageBehaviorList(List<AttackBehaviorBase> behaviors, GiantPowderSkullMergoBehavior keep)
    {
        for (int i = 0; i < behaviors.Count; i++)
        {
            AttackBehaviorBase behavior = behaviors[i];
            if (behavior == null) continue;
            AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
            if (group != null)
            {
                if (group.AttackBehaviors == null) continue;
                for (int k = 0; k < group.AttackBehaviors.Count; k++)
                    if (group.AttackBehaviors[k] != null)
                        BpCbStageSingle(group.AttackBehaviors[k].Behavior, keep);
                if (!object.ReferenceEquals(group, keep)) BpCbParkCooldown(group);
                continue;
            }
            BpCbStageSingle(behavior, keep);
        }
    }

    private void BpCbStageSingle(AttackBehaviorBase behavior, GiantPowderSkullMergoBehavior keep)
    {
        if (behavior == null || behavior == keep) return;
        AttackBehaviorGroup nested = behavior as AttackBehaviorGroup;
        if (nested != null)
        {
            if (nested.AttackBehaviors != null)
                for (int i = 0; i < nested.AttackBehaviors.Count; i++)
                    if (nested.AttackBehaviors[i] != null)
                        BpCbStageSingle(nested.AttackBehaviors[i].Behavior, keep);
            BpCbParkCooldown(nested);
            return;
        }
        BpCbParkCooldown(behavior);
    }

    private void BpCbParkCooldown(BehaviorBase behavior)
    {
        if (behavior == null) return;
        FieldInfo field = BpCbCooldownField(behavior.GetType());
        if (field == null) return;
        float old = 0f;
        try { old = Convert.ToSingle(field.GetValue(behavior), CultureInfo.InvariantCulture); } catch (Exception) { }
        BpCbStagedBehavior row = new BpCbStagedBehavior();
        row.type = behavior.GetType().Name;
        row.oldCooldown = old;
        row.field = field;
        row.target = behavior;
        bpCbStaged.Add(row);
        BpCbSetFloat(field, behavior, 9999f);
        bpCbStaging.Add(ChancebulonObject("type", row.type, "oldCooldown", old, "parked", 9999f));
    }

    private void BpCbRestoreMergo()
    {
        int restored = 0;
        for (int i = 0; i < bpCbStaged.Count; i++)
        {
            BpCbStagedBehavior row = bpCbStaged[i];
            if (row.field == null || row.target == null) continue;
            try { row.field.SetValue(row.target, row.oldCooldown); restored++; } catch (Exception) { }
        }
        bpCbStaged.Clear();
        bpCbStaging.Add(ChancebulonObject("type", "GiantPowderSkullMergoBehavior", "cooldownZeroed", true,
            "speculatorAttackCooldownZeroed", true, "restoredRows", restored));
    }

    // ---------------------------------------------------------------- waits, barriers, captures
    private IEnumerator BpCbWaitFor(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                BpCbUnobserved("harness", label, "bounded wait expired after "
                    + seconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator BpCbStageBarrier(string label)
    {
        string line = role + "\t" + label + "\t" + Time.frameCount + "\t"
            + Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture) + "\n";
        File.AppendAllText(Path.Combine(output, "cannonbalrog-stages.tsv"), line);
        Log("CANNONBALROG-STAGE " + role + " " + label + " frame=" + Time.frameCount);
        yield return Barrier(label);
    }

    private IEnumerator BpCbCapture(string name)
    {
        yield return WaitForPhotoFrame("cannonbalrog-" + name);
        try { CaptureProbeScreenshot(Path.Combine(output, "cannonbalrog-" + name + ".png")); }
        catch (Exception error) { BpCbUnobserved("harness", "screenshot " + name, error.GetType().Name); }
    }

    // ---------------------------------------------------------------- per-frame sampling
    private void ObserveBossPresentationCannonbalrogFrame()
    {
        if (!bpCbRunning) return;
        if (role == "A") BpCbSampleHost();
        else BpCbSampleClient();
    }

    private void BpCbSampleHost()
    {
        BpCbRow row = new BpCbRow();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup - bpCbStartedAt;
        row.phase = bpCbPhase;
        row.replica = 0;
        row.mergoState = -1;
        row.mainRate = -1f;
        row.trailRate = -1f;
        if (bpCbActor != null)
        {
            row.bodyOn = BpCbBodyOn() ? 1 : 0;
            row.shadowOn = BpCbShadowOn() ? 1 : 0;
            row.eyeLeftOn = BpCbSpriteOn(bpCbEyeLeft) ? 1 : 0;
            row.eyeRightOn = BpCbSpriteOn(bpCbEyeRight) ? 1 : 0;
            int ignoredEmission;
            float ignoredRate;
            BpCbFillSystem(bpCbMain, bpCbMainRenderer, out row.mainCount, out row.mainVis, out row.mainEmission, out row.mainRate);
            BpCbFillSystem(bpCbTrail, bpCbTrailRenderer, out row.trailCount, out row.trailVis, out row.trailEmission, out row.trailRate);
            BpCbFillSystem(bpCbRoomSmoke, bpCbRoomRenderer, out row.roomCount, out row.roomVis, out ignoredEmission, out ignoredRate);
            row.mergoState = BpCbMergoState();
        }
        row.dark = bpCbRoom != null && bpCbRoom.IsDarkAndTerrifying ? 1 : 0;
        try { row.ambient = RenderSettings.ambientIntensity; } catch (Exception) { row.ambient = -1f; }
        try
        {
            row.lightRadius = GameManager.Instance != null && GameManager.Instance.Dungeon != null
                ? GameManager.Instance.Dungeon.PlayerLightRadius : -1f;
        }
        catch (Exception) { row.lightRadius = -1f; }
        if (bpCbHostRows.Count < BpCbMaxSamples) bpCbHostRows.Add(row);
        else bpCbSampleDrops++;
        if (!bpCbSampling) return;
        if (bpCbPhase == "intro") BpCbAccumulateIntroHost(row);
        else if (bpCbPhase == "combat") BpCbAccumulateCombatHost(row);
        else if (bpCbPhase == "mergo") BpCbAccumulateMergoHost(row);
        else if (bpCbPhase == "clear") BpCbAccumulateClearHost(row);
    }

    private void BpCbSampleClient()
    {
        BpCbRow row = new BpCbRow();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup - bpCbStartedAt;
        row.phase = bpCbPhase;
        row.mergoState = -1;
        row.mainRate = -1f;
        row.trailRate = -1f;
        if (bpCbReplicaActor == null) BpCbResolveReplica();
        row.replica = bpCbReplicaActor != null ? 1 : 0;
        if (bpCbReplicaActor != null)
        {
            row.bodyOn = bpCbReplicaActor.sprite != null && bpCbReplicaActor.sprite.renderer != null
                && bpCbReplicaActor.sprite.renderer.enabled ? 1 : 0;
            row.eyeLeftOn = BpCbSpriteOn(bpCbReplicaEyeLeft) ? 1 : 0;
            row.eyeRightOn = BpCbSpriteOn(bpCbReplicaEyeRight) ? 1 : 0;
        }
        if (bpCbReplicaSmokeRoot == null) BpCbResolveReplicaSmoke();
        int ignoredEmission;
        float ignoredRate;
        BpCbFillSystem(bpCbReplicaMain, null, out row.mainCount, out row.mainVis, out ignoredEmission, out ignoredRate);
        BpCbFillSystem(bpCbReplicaTrail, null, out row.trailCount, out row.trailVis, out ignoredEmission, out ignoredRate);
        BpCbFillSystem(bpCbReplicaRoom, null, out row.roomCount, out row.roomVis, out ignoredEmission, out ignoredRate);
        row.dark = bpCbRoom != null && bpCbRoom.IsDarkAndTerrifying ? 1 : 0;
        try { row.ambient = RenderSettings.ambientIntensity; } catch (Exception) { row.ambient = -1f; }
        try
        {
            row.lightRadius = GameManager.Instance != null && GameManager.Instance.Dungeon != null
                ? GameManager.Instance.Dungeon.PlayerLightRadius : -1f;
        }
        catch (Exception) { row.lightRadius = -1f; }
        if (bpCbClientRows.Count < BpCbMaxSamples) bpCbClientRows.Add(row);
        else bpCbSampleDrops++;
        if (!bpCbSampling) return;
        if (bpCbPhase == "intro") BpCbAccumulateIntroClient(row);
        else if (bpCbPhase == "combat") BpCbAccumulateCombatClient(row);
        else if (bpCbPhase == "mergo") BpCbAccumulateMergoClient(row);
        else if (bpCbPhase == "clear") BpCbAccumulateClearClient(row);
    }

    private static void BpCbFillSystem(ParticleSystem system, ParticleSystemRenderer renderer,
        out int count, out int visible, out int emission, out float rate)
    {
        count = 0; visible = 0; emission = 0; rate = -1f;
        if (system == null) return;
        try
        {
            bool on = system.gameObject.activeInHierarchy && (renderer == null || renderer.enabled);
            visible = on ? 1 : 0;
            count = on ? system.particleCount : 0;
            emission = system.emission.enabled ? 1 : 0;
            rate = system.emission.rate.constant;
        }
        catch (Exception) { count = 0; visible = 0; emission = 0; rate = -1f; }
    }

    private bool BpCbBodyOn()
    {
        return bpCbActor != null && bpCbActor.sprite != null && bpCbActor.sprite.renderer != null
            && bpCbActor.sprite.renderer.enabled;
    }

    private bool BpCbShadowOn()
    {
        if (bpCbActor == null || bpCbActor.ShadowObject == null) return false;
        tk2dSprite shadow = bpCbActor.ShadowObject.GetComponent<tk2dSprite>();
        return shadow != null && shadow.renderer != null && shadow.renderer.enabled;
    }

    private static bool BpCbSpriteOn(tk2dBaseSprite sprite)
    {
        return sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject.activeInHierarchy;
    }

    private int BpCbMergoState()
    {
        if (bpCbMergo == null || BpCbMergoStateField == null) return -1;
        try { return Convert.ToInt32(BpCbMergoStateField.GetValue(bpCbMergo), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private bool BpCbIntroRunning()
    {
        if (bpCbIntro == null || BpCbIntroRunningField == null) return false;
        try { return Convert.ToBoolean(BpCbIntroRunningField.GetValue(bpCbIntro), CultureInfo.InvariantCulture); }
        catch (Exception) { return false; }
    }

    // ---------------------------------------------------------------- accumulators
    private void BpCbResetAccumulators()
    {
        bpCbHostMainPeak = 0; bpCbHostTrailPeak = 0; bpCbHostRoomPeak = 0;
        bpCbHostMainVisibleFrames = 0; bpCbHostTrailVisibleFrames = 0; bpCbHostRoomVisibleFrames = 0;
        bpCbHostEyeBothFrames = 0;
        bpCbHostMainRateMax = 0f; bpCbHostTrailEmissionOnFrames = 0;
        bpCbClientMainPeak = 0; bpCbClientTrailPeak = 0; bpCbClientRoomPeak = 0;
        bpCbClientMainVisibleFrames = 0; bpCbClientTrailVisibleFrames = 0; bpCbClientRoomVisibleFrames = 0;
        bpCbClientEyeBothFrames = 0;
        bpCbIntroRateSamples = 0; bpCbIntroRateDrops = 0; bpCbIntroRateFirst = -1f; bpCbIntroRateLast = -1f;
        bpCbIntroRateMin = -1f; bpCbIntroRateMax = -1f;
        bpCbIntroBodyHiddenFrames = 0; bpCbIntroMainVisibleFrames = 0; bpCbIntroTrailOffFrames = 0;
        bpCbIntroClientMainPeak = 0; bpCbIntroClientMainVisibleFrames = 0; bpCbIntroClientTrailPeak = 0;
        bpCbHostBodyOffDarkFrames = 0; bpCbHostShadowOffDarkFrames = 0; bpCbHostEyesOffDarkFrames = 0;
        bpCbClientBodyOffDarkFrames = 0; bpCbClientEyesOffDarkFrames = 0;
        bpCbHostRoomVisibleDarkFrames = 0; bpCbClientRoomVisibleDarkFrames = 0;
        bpCbHostMainRateMaxDark = 0f; bpCbHostTrailRateMaxDark = 0f;
        bpCbHostMainEmissionOffDarkFrames = 0; bpCbHostTrailEmissionOffDarkFrames = 0;
        bpCbMergoStatesSeen = 0;
        bpCbHostRestoredBodyFrames = 0; bpCbHostRestoredEyeFrames = 0; bpCbHostRestoredSmokeFrames = 0;
        bpCbClientRestoredBodyFrames = 0; bpCbClientRestoredEyeFrames = 0; bpCbClientRestoredSmokeFrames = 0;
        bpCbClearDarkFrames = 0; bpCbClearClientDarkFrames = 0;
        if (bpCbPhase != "mergo")
        {
            bpCbHostDarkSeen = false; bpCbHostDarkEnded = false;
            bpCbClientDarkSeen = false; bpCbClientDarkEnded = false;
        }
    }

    private void BpCbAccumulateIntroHost(BpCbRow row)
    {
        if (!BpCbIntroRunning()) return;
        if (row.mainRate >= 0f)
        {
            if (bpCbIntroRateSamples == 0) bpCbIntroRateFirst = row.mainRate;
            else if (row.mainRate + 0.0001f < bpCbIntroRateLast) bpCbIntroRateDrops++;
            bpCbIntroRateLast = row.mainRate;
            if (bpCbIntroRateMin < 0f || row.mainRate < bpCbIntroRateMin) bpCbIntroRateMin = row.mainRate;
            if (row.mainRate > bpCbIntroRateMax) bpCbIntroRateMax = row.mainRate;
            bpCbIntroRateSamples++;
        }
        if (row.mainVis == 1 && row.bodyOn == 0) bpCbIntroBodyHiddenFrames++;
        if (row.mainVis == 1) bpCbIntroMainVisibleFrames++;
        if (row.trailEmission == 0) bpCbIntroTrailOffFrames++;
    }

    private void BpCbAccumulateIntroClient(BpCbRow row)
    {
        if (row.mainCount > bpCbIntroClientMainPeak) bpCbIntroClientMainPeak = row.mainCount;
        if (row.mainVis == 1 && row.mainCount > 0) bpCbIntroClientMainVisibleFrames++;
        if (row.trailCount > bpCbIntroClientTrailPeak) bpCbIntroClientTrailPeak = row.trailCount;
    }

    private void BpCbAccumulateCombatHost(BpCbRow row)
    {
        if (row.mainCount > bpCbHostMainPeak) bpCbHostMainPeak = row.mainCount;
        if (row.trailCount > bpCbHostTrailPeak) bpCbHostTrailPeak = row.trailCount;
        if (row.roomCount > bpCbHostRoomPeak) bpCbHostRoomPeak = row.roomCount;
        if (row.mainVis == 1) bpCbHostMainVisibleFrames++;
        if (row.trailVis == 1) bpCbHostTrailVisibleFrames++;
        if (row.roomVis == 1) bpCbHostRoomVisibleFrames++;
        if (row.mainRate > bpCbHostMainRateMax) bpCbHostMainRateMax = row.mainRate;
        if (row.trailEmission == 1) bpCbHostTrailEmissionOnFrames++;
        if (row.eyeLeftOn == 1 && row.eyeRightOn == 1) bpCbHostEyeBothFrames++;
        bpCbHostEyeLeftId = BpCbSpriteId(bpCbEyeLeft);
        bpCbHostEyeRightId = BpCbSpriteId(bpCbEyeRight);
    }

    private void BpCbAccumulateCombatClient(BpCbRow row)
    {
        if (row.mainCount > bpCbClientMainPeak) bpCbClientMainPeak = row.mainCount;
        if (row.trailCount > bpCbClientTrailPeak) bpCbClientTrailPeak = row.trailCount;
        if (row.roomCount > bpCbClientRoomPeak) bpCbClientRoomPeak = row.roomCount;
        if (row.mainVis == 1) bpCbClientMainVisibleFrames++;
        if (row.trailVis == 1) bpCbClientTrailVisibleFrames++;
        if (row.roomVis == 1) bpCbClientRoomVisibleFrames++;
        if (row.eyeLeftOn == 1 && row.eyeRightOn == 1) bpCbClientEyeBothFrames++;
        bpCbClientEyeLeftId = BpCbSpriteId(bpCbReplicaEyeLeft);
        bpCbClientEyeRightId = BpCbSpriteId(bpCbReplicaEyeRight);
    }

    private void BpCbAccumulateMergoHost(BpCbRow row)
    {
        if (row.mergoState >= 0) bpCbMergoStatesSeen |= 1 << row.mergoState;
        if (row.dark == 1)
        {
            if (!bpCbHostDarkSeen)
            {
                bpCbHostDarkSeen = true;
                bpCbMergoStartSeconds = row.seconds;
            }
            if (row.bodyOn == 0) bpCbHostBodyOffDarkFrames++;
            if (row.shadowOn == 0) bpCbHostShadowOffDarkFrames++;
            if (row.eyeLeftOn == 0 && row.eyeRightOn == 0) bpCbHostEyesOffDarkFrames++;
            if (row.roomVis == 1) bpCbHostRoomVisibleDarkFrames++;
            if (row.roomCount > bpCbHostRoomPeak) bpCbHostRoomPeak = row.roomCount;
            if (row.mainEmission == 0) bpCbHostMainEmissionOffDarkFrames++;
            if (row.trailEmission == 0) bpCbHostTrailEmissionOffDarkFrames++;
            if (row.mainRate > bpCbHostMainRateMaxDark) bpCbHostMainRateMaxDark = row.mainRate;
            if (row.trailRate > bpCbHostTrailRateMaxDark) bpCbHostTrailRateMaxDark = row.trailRate;
        }
        else if (bpCbHostDarkSeen)
        {
            bpCbHostDarkEnded = true;
            if (row.bodyOn == 1) bpCbHostRestoredBodyFrames++;
            if (row.eyeLeftOn == 1 && row.eyeRightOn == 1) bpCbHostRestoredEyeFrames++;
            if (row.mainRate > 0f && row.roomVis == 0) bpCbHostRestoredSmokeFrames++;
        }
    }

    private void BpCbAccumulateMergoClient(BpCbRow row)
    {
        if (row.dark == 1)
        {
            if (!bpCbClientDarkSeen) bpCbClientDarkSeen = true;
            if (row.bodyOn == 0) bpCbClientBodyOffDarkFrames++;
            if (row.eyeLeftOn == 0 && row.eyeRightOn == 0) bpCbClientEyesOffDarkFrames++;
            if (row.roomVis == 1) bpCbClientRoomVisibleDarkFrames++;
            if (row.roomCount > bpCbClientRoomPeak) bpCbClientRoomPeak = row.roomCount;
        }
        else if (bpCbClientDarkSeen)
        {
            bpCbClientDarkEnded = true;
            if (row.bodyOn == 1) bpCbClientRestoredBodyFrames++;
            if (row.eyeLeftOn == 1 && row.eyeRightOn == 1) bpCbClientRestoredEyeFrames++;
            if (row.mainCount > 0 || row.trailCount > 0) bpCbClientRestoredSmokeFrames++;
        }
    }

    private void BpCbAccumulateClearHost(BpCbRow row)
    {
        if (row.dark == 1) bpCbClearDarkFrames++;
        if (bpCbActor != null && bpCbActor.healthHaver != null && bpCbActor.healthHaver.IsDead) bpCbHostActorDead = true;
        if (bpCbActor == null || bpCbActor.gameObject == null || !bpCbActor.gameObject.activeInHierarchy)
            bpCbHostEntityRetired = true;
    }

    private void BpCbAccumulateClearClient(BpCbRow row)
    {
        if (row.dark == 1) bpCbClearClientDarkFrames++;
    }

    // ---------------------------------------------------------------- replica resolution (client)
    private void BpCbResolveReplica()
    {
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null || actor.EnemyGuid != BpCbGuid || actor.IsGone) continue;
            bpCbReplicaActor = actor;
            BpCbFindEyes(actor, out bpCbReplicaEyeLeft, out bpCbReplicaEyeRight);
            return;
        }
    }

    private void BpCbResolveReplicaSmoke()
    {
        float now = Time.realtimeSinceStartup;
        if (now < bpCbReplicaScanAt) return;
        bpCbReplicaScanAt = now + 0.5f;
        GameObject found = null;
        try
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.IsValid())
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                    if (roots[i] != null && roots[i].name.StartsWith(BpCbSmokeRootPrefix, StringComparison.Ordinal))
                    { found = roots[i]; break; }
            }
        }
        catch (Exception) { return; }
        if (found == null) return;
        bpCbReplicaSmokeRoot = found;
        bpCbReplicaMain = null; bpCbReplicaTrail = null; bpCbReplicaRoom = null;
        ParticleSystem[] systems = found.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            string name = systems[i].gameObject.name;
            if (name.IndexOf("Room Smoke", StringComparison.Ordinal) >= 0) bpCbReplicaRoom = systems[i];
            else if (name.IndexOf("Trail", StringComparison.Ordinal) >= 0) bpCbReplicaTrail = systems[i];
            else if (bpCbReplicaMain == null) bpCbReplicaMain = systems[i];
        }
    }

    private static string BpCbSpriteId(tk2dBaseSprite sprite)
    {
        if (sprite == null) return "";
        try { return sprite.spriteId.ToString(CultureInfo.InvariantCulture); } catch (Exception) { return ""; }
    }

    private int BpCbNetworkEnemies()
    {
        IDictionary rooms = Field<IDictionary>("networkRooms");
        if (rooms == null || bpCbRoom == null) return -2;
        try
        {
            MethodInfo key = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NetworkRoomKey");
            if (key == null) return -2;
            object[] args = new object[] { bpCbRoom.area.basePosition };
            object target = key.IsStatic ? null : mod;
            int value = Convert.ToInt32(key.Invoke(target, args), CultureInfo.InvariantCulture);
            if (!rooms.Contains(value)) return -2;
            object state = rooms[value];
            if (state == null) return -2;
            bpCbNetFlags = Member<byte>(state, "flags");
            bpCbNetEnemies = Member<int>(state, "enemies");
            return bpCbNetEnemies;
        }
        catch (Exception) { return -2; }
    }

    // ---------------------------------------------------------------- validation
    private void BpCbValidateIntro()
    {
        bool host = role == "A";
        bpCbCaseCells["intro"] = ChancebulonObject(
            "triggerFrame", bpCbIntroTriggerFrame, "triggerSeconds", bpCbIntroTriggerSeconds,
            "runningSeen", bpCbIntroStarted, "completed", bpCbIntroCompleted,
            "endFrame", bpCbIntroEndFrame, "endSeconds", bpCbIntroEndSeconds,
            "rateSamples", bpCbIntroRateSamples, "rateFirst", bpCbIntroRateFirst,
            "rateMin", bpCbIntroRateMin, "rateMax", bpCbIntroRateMax, "rateLast", bpCbIntroRateLast,
            "rateDrops", bpCbIntroRateDrops, "bodyHiddenMainVisibleFrames", bpCbIntroBodyHiddenFrames,
            "mainVisibleFrames", bpCbIntroMainVisibleFrames, "trailOffFrames", bpCbIntroTrailOffFrames,
            "clientMainPeak", bpCbIntroClientMainPeak, "clientMainVisibleFrames", bpCbIntroClientMainVisibleFrames,
            "clientTrailPeak", bpCbIntroClientTrailPeak);
        if (host)
        {
            BpCbCheck("hostIntro", bpCbIntroTriggerFrame >= 0, "GenericIntroDoer.TriggerSequence was entered");
            BpCbCheck("hostIntro", bpCbIntroCompleted, "the native entrance ran to completion (m_isRunning false)");
            bool ramp = bpCbIntroRateSamples >= 3 && bpCbIntroRateFirst >= 0f && bpCbIntroRateMax > 0f
                && bpCbIntroRateFirst < bpCbIntroRateMax * 0.5f && bpCbIntroRateLast >= bpCbIntroRateMax * 0.9f
                && bpCbIntroRateDrops == 0;
            BpCbCheck("hostIntro", ramp, "the main smoke emission ramped from near zero to the authored rate: first="
                + BpCbNum(bpCbIntroRateFirst) + " last=" + BpCbNum(bpCbIntroRateLast) + " max="
                + BpCbNum(bpCbIntroRateMax) + " samples=" + bpCbIntroRateSamples + " drops=" + bpCbIntroRateDrops);
            BpCbCheck("hostIntro", bpCbIntroBodyHiddenFrames > 0,
                "the main smoke renderer was on while the body renderers were hidden: "
                + bpCbIntroBodyHiddenFrames + " frame(s)");
            BpCbCheck("hostIntro", bpCbIntroTrailOffFrames > 0,
                "the trail system emission stayed off through the entrance: " + bpCbIntroTrailOffFrames + " frame(s)");
        }
        else
        {
            BpCbCheck("clientIntro", bpCbIntroClientMainPeak > 0 && bpCbIntroClientMainVisibleFrames > 0,
                "the client replica main smoke carried particles: peak=" + bpCbIntroClientMainPeak
                + " visibleFrames=" + bpCbIntroClientMainVisibleFrames);
            BpCbCheck("clientIntro", bpCbIntroClientTrailPeak == 0,
                "the client replica trail stayed empty through the entrance: peak=" + bpCbIntroClientTrailPeak);
            if (bpCbIntroClientMainPeak == 0)
                BpCbUnobserved("clientIntro", "replicated entrance smoke",
                    "no 0xBD frame put particles in the replica main system inside the entrance window");
        }
    }

    private void BpCbValidateCombat()
    {
        bool host = role == "A";
        bpCbCaseCells["combat"] = ChancebulonObject(
            "hostMainPeak", bpCbHostMainPeak, "hostMainVisibleFrames", bpCbHostMainVisibleFrames,
            "hostMainRateMax", bpCbHostMainRateMax, "hostTrailPeak", bpCbHostTrailPeak,
            "hostTrailVisibleFrames", bpCbHostTrailVisibleFrames, "hostTrailEmissionOnFrames", bpCbHostTrailEmissionOnFrames,
            "hostEyeBothFrames", bpCbHostEyeBothFrames, "hostEyeLeftId", bpCbHostEyeLeftId,
            "hostEyeRightId", bpCbHostEyeRightId, "clientMainPeak", bpCbClientMainPeak,
            "clientMainVisibleFrames", bpCbClientMainVisibleFrames, "clientTrailPeak", bpCbClientTrailPeak,
            "clientTrailVisibleFrames", bpCbClientTrailVisibleFrames, "clientEyeBothFrames", bpCbClientEyeBothFrames,
            "clientEyeLeftId", bpCbClientEyeLeftId, "clientEyeRightId", bpCbClientEyeRightId);
        if (host)
        {
            BpCbCheck("hostCombat", bpCbHostMainPeak > 0 && bpCbHostMainVisibleFrames > 0 && bpCbHostMainRateMax > 0f,
                "the main smoke system emitted visible particles in combat: peak=" + bpCbHostMainPeak
                + " visibleFrames=" + bpCbHostMainVisibleFrames + " rate=" + BpCbNum(bpCbHostMainRateMax));
            BpCbCheck("hostCombat", bpCbHostTrailPeak > 0 && bpCbHostTrailVisibleFrames > 0
                && bpCbHostTrailEmissionOnFrames > 0,
                "the trail system emitted visible particles in combat: peak=" + bpCbHostTrailPeak
                + " visibleFrames=" + bpCbHostTrailVisibleFrames + " emissionOnFrames=" + bpCbHostTrailEmissionOnFrames);
            if (bpCbHostTrailPeak == 0)
                BpCbUnobserved("hostCombat", "the body trail smoke",
                    "no sampled frame in the combat window carried trail particles");
            BpCbCheck("hostCombat", bpCbHostEyeBothFrames > 0 && bpCbHostEyeLeftId.Length > 0
                && bpCbHostEyeRightId.Length > 0,
                "both authored eyes were visible at the same time: frames=" + bpCbHostEyeBothFrames
                + " ids=" + bpCbHostEyeLeftId + "/" + bpCbHostEyeRightId);
        }
        else
        {
            BpCbCheck("clientCombat", bpCbClientMainPeak > 0 && bpCbClientMainVisibleFrames > 0,
                "the client replica main smoke carried visible particles: peak=" + bpCbClientMainPeak
                + " visibleFrames=" + bpCbClientMainVisibleFrames);
            BpCbCheck("clientCombat", bpCbClientTrailPeak > 0 && bpCbClientTrailVisibleFrames > 0,
                "the client replica trail carried visible particles: peak=" + bpCbClientTrailPeak
                + " visibleFrames=" + bpCbClientTrailVisibleFrames);
            BpCbCheck("clientCombat", bpCbClientEyeBothFrames > 0 && bpCbClientEyeLeftId.Length > 0
                && bpCbClientEyeRightId.Length > 0,
                "both replica eyes were visible at the same time: frames=" + bpCbClientEyeBothFrames
                + " ids=" + bpCbClientEyeLeftId + "/" + bpCbClientEyeRightId);
        }
    }

    private void BpCbValidateMergo()
    {
        bool host = role == "A";
        bpCbCaseCells["mergo"] = ChancebulonObject(
            "hostDarkSeen", bpCbHostDarkSeen, "hostDarkEnded", bpCbHostDarkEnded,
            "mergoStartSeconds", bpCbMergoStartSeconds, "mergoEndSeconds", bpCbMergoEndSeconds,
            "mergoStatesMask", bpCbMergoStatesSeen, "bodyOffDarkFrames", bpCbHostBodyOffDarkFrames,
            "shadowOffDarkFrames", bpCbHostShadowOffDarkFrames, "eyesOffDarkFrames", bpCbHostEyesOffDarkFrames,
            "mainEmissionOffDarkFrames", bpCbHostMainEmissionOffDarkFrames,
            "trailEmissionOffDarkFrames", bpCbHostTrailEmissionOffDarkFrames,
            "mainRateMaxDark", bpCbHostMainRateMaxDark, "trailRateMaxDark", bpCbHostTrailRateMaxDark,
            "roomVisibleDarkFrames", bpCbHostRoomVisibleDarkFrames, "roomPeakDark", bpCbHostRoomPeak,
            "restoredBodyFrames", bpCbHostRestoredBodyFrames, "restoredEyeFrames", bpCbHostRestoredEyeFrames,
            "restoredSmokeFrames", bpCbHostRestoredSmokeFrames, "clientDarkSeen", bpCbClientDarkSeen,
            "clientDarkEnded", bpCbClientDarkEnded, "clientBodyOffDarkFrames", bpCbClientBodyOffDarkFrames,
            "clientEyesOffDarkFrames", bpCbClientEyesOffDarkFrames,
            "clientRoomVisibleDarkFrames", bpCbClientRoomVisibleDarkFrames, "clientRoomPeakDark", bpCbClientRoomPeak,
            "clientRestoredBodyFrames", bpCbClientRestoredBodyFrames,
            "clientRestoredEyeFrames", bpCbClientRestoredEyeFrames,
            "clientRestoredSmokeFrames", bpCbClientRestoredSmokeFrames,
            "baselineAmbient", bpCbBaselineAmbient, "baselineRadius", bpCbBaselineRadius);
        if (host)
        {
            BpCbCheck("hostMergo", bpCbHostDarkSeen, "the native Mergo black room started (room.IsDarkAndTerrifying)");
            BpCbCheck("hostMergo", (bpCbMergoStatesSeen & 7) == 7,
                "Mergo's own states covered Fading/OutAnim/Firing: mask=" + bpCbMergoStatesSeen);
            BpCbCheck("hostMergo", bpCbHostBodyOffDarkFrames > 0 && bpCbHostShadowOffDarkFrames > 0,
                "the boss body and shadow renderers were off inside the black room: body="
                + bpCbHostBodyOffDarkFrames + " shadow=" + bpCbHostShadowOffDarkFrames);
            BpCbCheck("hostMergo", bpCbHostEyesOffDarkFrames > 0,
                "both eyes were hidden with the body inside the black room: " + bpCbHostEyesOffDarkFrames + " frame(s)");
            BpCbCheck("hostMergo", bpCbHostMainEmissionOffDarkFrames > 0 && bpCbHostTrailEmissionOffDarkFrames > 0
                && bpCbHostMainRateMaxDark == 0f && bpCbHostTrailRateMaxDark == 0f,
                "main and trail emission were off inside the black room: mainOff=" + bpCbHostMainEmissionOffDarkFrames
                + " trailOff=" + bpCbHostTrailEmissionOffDarkFrames + " rateMax="
                + BpCbNum(bpCbHostMainRateMaxDark) + "/" + BpCbNum(bpCbHostTrailRateMaxDark));
            BpCbCheck("hostMergo", bpCbHostRoomVisibleDarkFrames > 0 && bpCbHostRoomPeak > 0,
                "the room smoke system was visible with particles inside the black room: frames="
                + bpCbHostRoomVisibleDarkFrames + " peak=" + bpCbHostRoomPeak);
            BpCbCheck("hostMergo", bpCbHostDarkEnded, "the black room ended (restore)");
            BpCbCheck("hostMergo", bpCbHostRestoredBodyFrames > 0 && bpCbHostRestoredEyeFrames > 0
                && bpCbHostRestoredSmokeFrames > 0,
                "body, eyes and smoke were restored after the black room: body=" + bpCbHostRestoredBodyFrames
                + " eyes=" + bpCbHostRestoredEyeFrames + " smoke=" + bpCbHostRestoredSmokeFrames);
        }
        else
        {
            BpCbCheck("clientMergo", bpCbClientDarkSeen, "the client room really went dark (received dark flag)");
            BpCbCheck("clientMergo", bpCbClientBodyOffDarkFrames > 0,
                "the client replica body was hidden inside the black room: " + bpCbClientBodyOffDarkFrames + " frame(s)");
            BpCbCheck("clientMergo", bpCbClientEyesOffDarkFrames > 0,
                "the client replica eyes were hidden inside the black room: " + bpCbClientEyesOffDarkFrames + " frame(s)");
            BpCbCheck("clientMergo", bpCbClientRoomVisibleDarkFrames > 0 && bpCbClientRoomPeak > 0,
                "the client replica room smoke was visible with particles: frames=" + bpCbClientRoomVisibleDarkFrames
                + " peak=" + bpCbClientRoomPeak);
            BpCbCheck("clientMergo", bpCbClientDarkEnded, "the client room darkness was restored");
            BpCbCheck("clientMergo", bpCbClientRestoredBodyFrames > 0 && bpCbClientRestoredEyeFrames > 0
                && bpCbClientRestoredSmokeFrames > 0,
                "the client replica body, eyes and smoke were restored: body=" + bpCbClientRestoredBodyFrames
                + " eyes=" + bpCbClientRestoredEyeFrames + " smoke=" + bpCbClientRestoredSmokeFrames);
        }
    }

    private void BpCbValidateClear()
    {
        bpCbClearHostDarkFalse = bpCbRoom == null || !bpCbRoom.IsDarkAndTerrifying;
        bpCbClearHostNoEnemies = bpCbRoom == null
            || bpCbRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) == 0;
        if (bpCbActor != null && bpCbActor.healthHaver != null) bpCbHostActorDead = bpCbActor.healthHaver.IsDead;
        bpCbHostEntityRetired = bpCbActor == null || bpCbActor.gameObject == null
            || !bpCbActor.gameObject.activeInHierarchy;
        bpCbClearClientDarkFalse = bpCbRoom == null || !bpCbRoom.IsDarkAndTerrifying;
        int enemies = BpCbNetworkEnemies();
        bpCbClearClientNoEnemies = enemies == 0;
        bool replicaGone = bpCbReplicaActor == null || bpCbReplicaActor.IsGone;
        bpCbClearClientReplicaGone = replicaGone;
        bpCbClearClientEyesGone = replicaGone
            || (!BpCbSpriteOn(bpCbReplicaEyeLeft) && !BpCbSpriteOn(bpCbReplicaEyeRight));
        bool smokeGone = true;
        try
        {
            if (bpCbReplicaSmokeRoot != null)
            {
                ParticleSystem[] systems = bpCbReplicaSmokeRoot.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                    if (systems[i].gameObject.activeInHierarchy && systems[i].particleCount > 0) smokeGone = false;
            }
        }
        catch (Exception) { }
        bpCbClearClientSmokeGone = smokeGone;
        bpCbCaseCells["clear"] = ChancebulonObject(
            "killed", bpCbKilled, "hostActorDead", bpCbHostActorDead,
            "hostDarkFalse", bpCbClearHostDarkFalse, "hostDarkFramesInClear", bpCbClearDarkFrames,
            "hostNoEnemies", bpCbClearHostNoEnemies, "hostEntityRetired", bpCbHostEntityRetired,
            "clientDarkFalse", bpCbClearClientDarkFalse, "clientDarkFramesInClear", bpCbClearClientDarkFrames,
            "clientNoEnemies", bpCbClearClientNoEnemies, "clientNetEnemies", bpCbNetEnemies,
            "clientNetFlags", bpCbNetFlags, "clientSmokeGone", bpCbClearClientSmokeGone,
            "clientEyesGone", bpCbClearClientEyesGone, "clientReplicaGone", bpCbClearClientReplicaGone);
        if (role == "A")
        {
            BpCbCheck("clear", bpCbKilled && bpCbHostActorDead, "the boss died through the real HealthHaver.ApplyDamage entry");
            BpCbCheck("clear", bpCbClearHostDarkFalse && bpCbClearDarkFrames == 0,
                "the authority room holds no black room after the clear: dark=" + bpCbClearHostDarkFalse
                + " darkFrames=" + bpCbClearDarkFrames);
            BpCbCheck("clear", bpCbClearHostNoEnemies, "the authority room has no active enemies after the clear");
            BpCbCheck("clear", bpCbHostEntityRetired, "the boss entity was retired");
        }
        else
        {
            BpCbCheck("clear", bpCbClearClientDarkFalse && bpCbClearClientDarkFrames == 0,
                "the client room holds no black room after the clear: dark=" + bpCbClearClientDarkFalse
                + " darkFrames=" + bpCbClearClientDarkFrames);
            BpCbCheck("clear", bpCbClearClientNoEnemies,
                "the authoritative clear state reached the client: enemies=" + bpCbNetEnemies
                + " flags=" + bpCbNetFlags);
            if (bpCbNetEnemies < 0)
                BpCbUnobserved("clear", "the authoritative room state",
                    "the client's networkRooms table had no entry for this room");
            BpCbCheck("clear", bpCbClearClientSmokeGone, "no replica smoke remained after the clear");
            BpCbCheck("clear", bpCbClearClientEyesGone, "no replica eye remained visible after the clear");
        }
    }

    // ---------------------------------------------------------------- checks and notes
    private void BpCbCheck(string group, bool passed, string name)
    {
        bpCbChecks.Add(ChancebulonObject("name", name, "group", group, "passed", passed));
        Log("CANNONBALROG-CHECK " + passed + " " + group + ": " + name);
    }

    private void BpCbUnobserved(string group, string name, string why)
    {
        bpCbUnobserved.Add(group + ": " + name + " -- " + why);
        Log("CANNONBALROG-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void BpCbUncovered(string name, string why)
    {
        bpCbUncovered.Add(name + " -- " + why);
        Log("CANNONBALROG-UNCOVERED " + name + " (" + why + ")");
    }

    private void BpCbHarness(string reason)
    {
        if (bpCbHarnessFailed) return;
        bpCbHarnessFailed = true;
        bpCbHarnessReason = reason;
        BpCbCheck("harness", false, "harness: " + reason);
        Log("CANNONBALROG-HARNESS-FAILURE " + reason);
    }

    private static string BpCbNum(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- evidence
    private void BpCbWriteEvidence()
    {
        if (bpCbEvidenceWritten) return;
        bpCbEvidenceWritten = true;
        try
        {
            // The ticket's own boundaries this fixture cannot reach, published so the evidence says
            // what was NOT covered instead of implying the whole ticket was.
            BpCbUncovered("UNCOVERED(product-gap:client-boss-intro-gull-only)",
                "src/EtgMultiplayerBosses.cs:199-233 replays an entrance sprite only behind gull != null and"
                + " :588/:791 are Gatling-Gull-only helpers; this fixture judges only the 0x70 bit2 body"
                + " visibility on the client and never asserts the missing entrance overlay/phase");
            BpCbUncovered("the room Entered -> TriggerSequence route into the entrance",
                "the fixture arena is an ENTRANCE-category room with no native boss trigger zone, so the"
                + " original sequence is entered by an explicit, recorded TriggerSequence call");
            BpCbUncovered("independent lighting, screen-shake and post-processing cells",
                "the ticket's N2-N5 lighting/screen cells are U/U and reference no Cannonbalrog-specific source");
            BpCbUncovered("Steam and four-peer remote runs", "this fixture runs two local peers only; #15 tracks the rest");
            BpCbUncovered("packet-loss injected dark-room reconcile",
                "the client fallback that would replay END_TERRIFYING_AND_DARK on an authoritative clear is not"
                + " exercised by dropping the 0xB8 terminal frame; no packet-loss injection is part of this fixture");
            BpCbUncovered("the eye flash/loop VFX counters",
                "the eye attack behaviors are left to the live FSM; when no eye attack fires in the window the"
                + " 4/5 VFX kinds are not asserted (the independent eye sprites are asserted instead)");
            bool passed = !bpCbHarnessFailed;
            for (int i = 0; i < bpCbChecks.Count; i++)
                if (!Convert.ToBoolean(bpCbChecks[i]["passed"], CultureInfo.InvariantCulture)) passed = false;
            string status = bpCbHarnessFailed ? "FAIL_HARNESS"
                : (passed && bpCbCaseOrder.Count > 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE");
            Directory.CreateDirectory(Path.Combine(output, "receipts"));
            for (int i = 0; i < bpCbCaseOrder.Count; i++) BpCbWriteReceipt(bpCbCaseOrder[i], status);
            BpCbWriteRows(role == "A" ? bpCbHostRows : bpCbClientRows,
                role == "A" ? "cannonbalrog-host-frames.tsv" : "cannonbalrog-client-frames.tsv");
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BpCbIssue, "testId", BpCbTestId, "instanceId", projectileInstanceId,
                "projectileId", BpCbProjectileId, "role", role, "status", status, "passed", passed,
                "harnessFailed", bpCbHarnessFailed, "harnessReason", bpCbHarnessReason,
                "measurement", BpCbMeasurement(), "productSha256", BpCbEnv("ETGM_CANDIDATE_SHA"),
                "productPath", BpCbEnv("ETGM_CANDIDATE_PATH"),
                "argv", BpCbArgv(), "casesRequested", bpCbCaseOrder,
                "matchedEntry", bpCbMatchedEntry, "scanScanned", bpCbScanScanned,
                "scanWrongGuid", bpCbScanWrongGuid, "scanMatches", bpCbScanMatches,
                "smokeMainCapacity", bpCbMainCapacity, "smokeTrailCapacity", bpCbTrailCapacity,
                "smokeRoomCapacity", bpCbRoomCapacity,
                "hostEyeLeftId", bpCbHostEyeLeftId, "hostEyeRightId", bpCbHostEyeRightId,
                "clientEyeLeftId", bpCbClientEyeLeftId, "clientEyeRightId", bpCbClientEyeRightId,
                "behaviorStaging", bpCbStaging,
                "hostRows", bpCbHostRows.Count, "clientRows", bpCbClientRows.Count,
                "rowsDropped", bpCbSampleDrops, "rowLimit", BpCbMaxSamples,
                "fixtureHealth", 100f, "fixtureHealthNoRefill", true,
                "baselineLightCaptured", bpCbBaselineLight,
                "baselineAmbient", bpCbBaselineAmbient, "baselineRadius", bpCbBaselineRadius,
                "caseCells", bpCbCaseCells, "checks", bpCbChecks,
                "uncovered", bpCbUncovered, "unobserved", bpCbUnobserved,
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "boundary", "One original Cannonbalrog body per run. The entrance is entered through the"
                    + " original GenericIntroDoer.TriggerSequence (explicit, recorded; the arena is an ENTRANCE"
                    + " room with no boss trigger zone). The Mergo black room is the original behavior driven by"
                    + " the live BehaviorSpeculator after the driver zeroed its cooldown and parked every other"
                    + " attack behavior's cooldown (restored after the case, all values published). No prefab is"
                    + " substituted, no particle is emitted by the driver, no renderer is set by hand, damage,"
                    + " collision and permission values are untouched, and the client numbers are its own replica"
                    + " objects. renderer.enabled is Unity's component flag and is never presented as proof that a"
                    + " pixel reached the screen.");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Cannonbalrog evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "cannonbalrog-evidence.json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        }
        catch (Exception error) { Log("CANNONBALROG-EVIDENCE-FAILED " + error); }
    }

    private void BpCbWriteReceipt(string name, string status)
    {
        List<object> caseChecks = new List<object>();
        for (int i = 0; i < bpCbChecks.Count; i++)
        {
            string group = Convert.ToString(bpCbChecks[i]["group"], CultureInfo.InvariantCulture);
            if (group != "harness" && !BpCbGroupsForCase(name).Contains(group)) continue;
            caseChecks.Add(bpCbChecks[i]);
        }
        Dictionary<string, object> cells;
        if (!bpCbCaseCells.TryGetValue(name, out cells)) cells = new Dictionary<string, object>();
        bool passed = !bpCbHarnessFailed;
        for (int i = 0; i < caseChecks.Count; i++)
            if (!Convert.ToBoolean(((Dictionary<string, object>)caseChecks[i])["passed"], CultureInfo.InvariantCulture))
                passed = false;
        Dictionary<string, object> receipt = ChancebulonObject(
            "schema", 1, "issue", BpCbIssue, "testId", BpCbTestId, "instanceId", projectileInstanceId,
            "role", role, "case", name, "status", status, "passed", passed,
            "measurement", BpCbMeasurement(), "productSha256", BpCbEnv("ETGM_CANDIDATE_SHA"),
            "argv", BpCbArgv(), "cells", cells, "checks", caseChecks,
            "uncovered", bpCbUncovered, "unobserved", bpCbUnobserved,
            "fixtureHealth", 100f, "fixtureHealthNoRefill", true);
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(receipt, out data);
        if (result.Failed) throw new InvalidDataException("Cannonbalrog receipt serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(Path.Combine(output, "receipts"), "receipt-" + name + ".json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static List<string> BpCbGroupsForCase(string name)
    {
        List<string> groups = new List<string>();
        if (name == "intro") { groups.Add("hostIntro"); groups.Add("clientIntro"); }
        else if (name == "combat") { groups.Add("hostCombat"); groups.Add("clientCombat"); }
        else if (name == "mergo") { groups.Add("hostMergo"); groups.Add("clientMergo"); }
        else if (name == "clear") groups.Add("clear");
        return groups;
    }

    private void BpCbWriteRows(List<BpCbRow> rows, string file)
    {
        StringBuilder text = new StringBuilder();
        text.Append("role\tframe\tseconds\tphase\tbodyOn\tshadowOn\teyeLeftOn\teyeRightOn\tmainCount\ttrailCount\troomCount\tmainVis\ttrailVis\troomVis\tmainEmission\ttrailEmission\tmainRate\ttrailRate\tdark\tambient\tlightRadius\tmergoState\treplica\n");
        for (int i = 0; i < rows.Count; i++)
        {
            BpCbRow row = rows[i];
            text.Append(role).Append('\t').Append(row.frame).Append('\t')
                .Append(row.seconds.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.phase ?? "").Append('\t').Append(row.bodyOn).Append('\t').Append(row.shadowOn).Append('\t')
                .Append(row.eyeLeftOn).Append('\t').Append(row.eyeRightOn).Append('\t')
                .Append(row.mainCount).Append('\t').Append(row.trailCount).Append('\t').Append(row.roomCount).Append('\t')
                .Append(row.mainVis).Append('\t').Append(row.trailVis).Append('\t').Append(row.roomVis).Append('\t')
                .Append(row.mainEmission).Append('\t').Append(row.trailEmission).Append('\t')
                .Append(row.mainRate.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.trailRate.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.dark).Append('\t').Append(row.ambient.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.lightRadius.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.mergoState).Append('\t').Append(row.replica).Append('\n');
        }
        File.WriteAllText(Path.Combine(output, file), text.ToString());
    }

    private string BpCbMeasurement()
    {
        string value = Arg("-etgm-projectile-observation");
        return String.IsNullOrEmpty(value) ? "Motion" : value;
    }

    private string BpCbArgv()
    {
        string[] args = Environment.GetCommandLineArgs();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < args.Length; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(args[i]);
        }
        return text.ToString();
    }

    private static string BpCbEnv(string name)
    {
        string value = Environment.GetEnvironmentVariable(name);
        return value == null ? "" : value;
    }
}
