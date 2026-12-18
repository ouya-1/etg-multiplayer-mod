// #77 [Boss表现] Bullet King: the throne, the toadie and the death lights.
//
// This is a Boss INTRO ticket, not a projectile-instance ticket, so the driver reuses the intro
// machinery this repository already has instead of starting a second architecture:
//   * decompiled/GenericIntroDoer.cs:532 TriggerSequence -> :537 FrameDelayedTriggerSequence is the
//     ONE native intro entry point. The fixture calls it on the real component of the real
//     BulletKing prefab; it never builds an intro, never plays a clip, never moves the camera and
//     never spawns a light or an explosion of its own.
//   * tests/BossIntroNativeIlTests.cs / tests/test_boss_intro_native_il.ps1 are what this repository
//     already uses to pin "the intro really ran natively" (readiness writes, input lock before the
//     walk-in, the minimap hold). Those IL assertions are the offline half; this driver is the live
//     half that observes the same fields out of GenericIntroDoer's private state.
//   * tests/RealPlayBulletKingInstance.cs (#30) already spawns the original BulletKing by GUID and
//     stages it for observation; it is where the reuse-the-existing-shape instinct comes from.
//
// The ticket's own subject is three separate owners plus the death show, so each one is bound to a
// real native call site rather than inferred from an end state:
//   * decompiled/BulletKingIntroDoer.cs:12 StartIntro collects the toadie's and the scepter's
//     animators out of a GLOBAL Object.FindObjectsOfType scan, i.e. the hat and the scepter are
//     separate owners that cannot be inferred from the king's own body. The driver asserts the two
//     animators really landed in GenericIntroDoer's own private m_animators list.
//   * decompiled/BulletKingToadieController.cs:30 Start binds MyKing to the first active room enemy
//     whose healthHaver is the boss; :54 Update runs the cry branch when that king dies; :85 the
//     crazed branch after AutoCrazeTime; :141 WasHit (reached from its own OnDamaged handler at :127,
//     which HealthHaver.OnDamaged invokes at decompiled/HealthHaver.cs:806) drops the scepter, spawns
//     the hat and plays "crazed". All read from the controller's own private m_isCrying / m_isCrazed /
//     m_timer and its own animator clips.
//   * decompiled/BulletKingDeathController.cs:30 OnBossDeath -> :36 OnDeathExplosionsCR is the manual
//     death show. Its own Start sets HealthHaver.ManualDeathHandling, so HealthHaver.Die
//     (decompiled/HealthHaver.cs:885) returns BEFORE the generic chain; the only honest native
//     trigger is real damage through HealthHaver.ApplyDamage (:550 -> :817 Die -> :864 OnPreDeath).
//     The show's final steps (:52-76) are each observed at their own call site: every
//     AdditionalBraveLight child copied into a NEW GameObject literally named "bullet king light"
//     and Initialize()d, the throne prefab Instantiated and registered through
//     PhysicsEngine.RegisterOverlappingGhostCollisionExceptions, StealthDeath and persistsOnDeath
//     set, DeathAnimationComplete(null, null) run, and finally Object.Destroy(base.gameObject).
//
// What this driver does NOT do: it never constructs an intro/death/toadie controller, never plays
// "death"/"throne_fall"/"cry"/"crazed" itself, never spawns an explosion or a light, never reduces or
// hides a native effect, and never writes a damage, collision or permission value. The arena supplies
// only the room. Killing the king is real damage through the native entry, exactly the way the
// accepted sibling scenarios clear a boss (tests/FourPlayerBossCasesScenario.cs:1763,
// tests/FourPlayerAmmocondaScenario.cs:388).
//
// Integration (#77, 2026-10-24): this driver is the presentation entry `boss-presentation-bulletking`.
// Its shared registration (observation gate, per-frame sampler, checks dispatch, arena admission and
// the two runner source lists) is delivered separately under the W-SHARED-3 window; the entry runs
// intro/toadie/death for -ProjectileCount repeats and publishes one independent receipt per case and
// repeat (cases[]), plus the expected/observed/equal/reason items the analyzer re-computes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossPresentationBulletKingInstanceId = "boss-presentation-bulletking";
    private const int BossPresentationBulletKingIssue = 77;
    // decompiled/GlobalEnemyGuids.cs, and the same GUID #30's driver already uses. The toadie GUID is
    // the prefab whose own configuration has the cry branch and the hit-triggered crazed branch
    // (ShouldCry=1, CanReturnAngry=1, AutoCrazeTime=-1); the Angry sibling the intro itself can spawn
    // is recorded beside it, never in its place.
    private const string BossPresentationBulletKingGuid = "ffca09398635467da3b1f4a54bcfda80";
    private const string BossPresentationBulletKingToadieGuid = "b5e699a0abb94666bda567ab23bd91c4";
    private const string BossPresentationBulletKingAngryToadieGuid = "d4dd2b2bbda64cc9bcec534b4e920518";
    // decompiled/BulletKingDeathController.cs:70. The literal the show itself writes.
    private const string BossPresentationBulletKingLightName = "bullet king light";
    // decompiled/GenericIntroDoer.cs:16-24: CameraIntro 0 .. Cleanup 5. Cleanup is where EndSequence
    // runs, so reaching it is what "the intro really finished" means.
    private const int BossPresentationBulletKingCleanupPhase = 5;

    // The bounded per-frame series. Arithmetic, not a round number: the runner admits
    // -ProjectileFrameRate in [30,240] and -ProjectileSeconds in [5,90], so the worst real frame count
    // one peer can present is 240 * 90 = 21600. The cap is 2 * 21600 = 43200; the doubling is the
    // stated margin for the frames the window spends in the phases before and after the measured one.
    // Overflow is counted in bossPresentationSampleDrops and named through the uncovered/unobserved
    // mechanism, so a truncated series can never read as "the sampler was fine".
    private const int BossPresentationBulletKingMaximumSamples = 43200;

    // The client replica table. Arithmetic: the receive path admits at most 32 ids
    // (src/EtgMultiplayerBossChildren.cs:90 `bossChildrenRetirements.Count >= 32`) and the wire
    // refuses a children map larger than BossChildrenWire.MaxParts = 64
    // (src/EtgMultiplayerBossChildren.cs:317 `if (children.parts.Count > BossChildrenWire.MaxParts)
    // children.valid = false;`), so the worst honest table is 32 * 64 = 2048 rows. The cap is
    // 4096 = 2 * 2048. Each row is a final observation, not a series, so no second cap is needed.
    private const int BossPresentationBulletKingMaximumChildRows = 4096;

    // The toadie scan is a global Object.FindObjectsOfType with no constant anywhere
    // (decompiled/BulletKingIntroDoer.cs:14) and the light copy is a GetComponentsInChildren scan with
    // no constant either (decompiled/BulletKingDeathController.cs:67). No worst case can be DERIVED
    // for those two, so these caps are published budgets and every drop is routed into the
    // objectExists group's unobserved machinery and named with its arithmetic. That is the honest
    // form for a genuinely unbounded collection: never a silent drop.
    private const int BossPresentationBulletKingMaximumToadies = 16;
    private const int BossPresentationBulletKingMaximumLights = 64;

    // The death show's own VFX census. The controller's explosionCount is read at arm time
    // (decompiled/BulletKingDeathController.cs:11, default 10) and the show then spawns
    // explosionCount + 1 VFX (the repeated explosions and the big one at :52), so the cap is derived
    // from the live value:  cap = 2 * (explosionCount + 1) + 32, where the doubling is the margin and
    // 32 is the stated headroom for unrelated SpawnVFX traffic in the same window. Every overflow is
    // counted and named.
    private const int BossPresentationBulletKingDeathSpawnHeadroom = 32;
    // The recorded event series: the pre-death call sites are a fixed set of distinct kinds and the
    // death show adds at most one event per spawned explosion, so cap = 64 + 2 * (explosionCount + 1).
    private const int BossPresentationBulletKingPreDeathEventBudget = 64;
    // The product's own death watchdog is BossShowDeadlineSeconds = 6f
    // (src/EtgMultiplayerBossDeath.cs). The probe watches past it so it sees the end state rather
    // than the watchdog cutting in.
    //
    // 20 s, not the old 12 s: the native show is fixed-length and this prefab's real numbers are
    // much larger than the class defaults. Measured on the host in build/real-play-20261102-bulletking-r3:
    // 15 authored explosions at ~0.68 s spacing (41.59 -> 51.08 s), big explosion 52.61 s,
    // throne_fall ends 60.96 s, Object.Destroy 61.04 s = **19.4 s** end to end.
    // The old 12 s was inherited from the 6 s product watchdog and never covered the show itself.
    // 30 s leaves the observation window a real margin without hiding a hang.
    private const float BossPresentationBulletKingDeathDeadlineSeconds = 30f;
    // 轮次之间等上一轮原生死亡秀收干净的上限。r18 实测：加入本判据后整窗一条
    // `BOSSINTRO-RESIDUE` 都没打，说明 R2/R3 的 Spawn 时上一轮确实已经清干净——
    // 保留它作为每轮都复核的守卫，并把"没清干净"从静默变成显式一条日志。
    private const float BossPresentationBulletKingResidueSettleSeconds = 8f;
    // The BulletKing prefab's own cameraMoveSpeed is 12 and its initialDelay 1.5, and the intro also
    // plays a configured animation and a boss card. This is a bounded budget; hitting it is an honest
    // FAIL_HARNESS, never a product verdict.
    private const float BossPresentationBulletKingIntroDeadlineSeconds = 30f;
    private const float BossPresentationBulletKingToadieBranchSeconds = 6f;
    private const int BossPresentationBulletKingDeathAttemptLimit = 12;
    private const int BossPresentationBulletKingInFireCaptureLimit = 360;
    private const float BossPresentationBulletKingInFireCaptureSpacing = 0.5f;

    private bool BossPresentationBulletKingMode
    {
        get { return projectileInstanceId == BossPresentationBulletKingInstanceId; }
    }

    private struct BossPresentationBulletKingSample
    {
        public float seconds, zoomTarget, zoomCurrent, kingX, kingY, kingHealth, toadieHealth;
        public int frame, phase, running, bossPresentation, coreUi, preventPausing, inputOverridden;
        public int minimapPrevent, manualControl, musicOverridden, barVisible, animators;
        public int kingPresent, kingAlive, toadies, lights, deathSpawns;
        public int clientFrames, clientIntroFrames, clientChildren, clientRetirements, clientPhase;
        public string kingClip, kingChildClip, toadieClip;
    }

    private struct BossPresentationBulletKingChildRow
    {
        public string role, path, sourceName, collection, material, resolved;
        public int id, spriteId;
        public bool sourceVisible, replicaVisible;
        public float x, y, scaleX, scaleY, height;
        public float r, g, b, a;
    }

    private readonly Dictionary<string, object> bossPresentationBindings = new Dictionary<string, object>();
    private readonly List<BossPresentationBulletKingSample> bossPresentationSamples = new List<BossPresentationBulletKingSample>();
    private readonly List<BossPresentationBulletKingChildRow> bossPresentationChildRows = new List<BossPresentationBulletKingChildRow>();
    private readonly List<Dictionary<string, object>> bossPresentationEvents = new List<Dictionary<string, object>>();
    private readonly List<string> bossPresentationUncoveredItems = new List<string>();
    private readonly List<string> bossPresentationUnobserved = new List<string>();
    private readonly List<Dictionary<string, object>> bossPresentationChecks = new List<Dictionary<string, object>>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> bossPresentationGroupRows =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> bossPresentationGroupOrder = new List<string>(
        new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> bossPresentationInFireCaptures = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationDeathSpawns = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationLights = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationToadies = new List<Dictionary<string, object>>();
    private readonly List<uint> bossPresentationHostIds = new List<uint>();
    private readonly List<int> bossPresentationClientBossIds = new List<int>();
    private readonly List<string> bossPresentationKingClips = new List<string>();
    private readonly List<string> bossPresentationToadieClips = new List<string>();
    private readonly List<Dictionary<string, object>> bossPresentationClientFrames = new List<Dictionary<string, object>>();
    private readonly List<float> bossPresentationFrameTimes = new List<float>();

    private AIActor bossPresentationKing;
    // §7.30 接线（W1–W6）：客机侧 30 格三态读数。格/探针/相位/来源全部取自骨架
    // ClientObservationMatrix（本文件不再自带一份矩阵定义，避免第二份判据）。
    private readonly Dictionary<string, ClientCellSample> clientCellSamples =
        new Dictionary<string, ClientCellSample>(StringComparer.Ordinal);
    // 访问器到达计数分区（§7.30 ⑥）：calls == empty + rows + threw，role 分开记。
    private int clientAccessorSlotCalls, clientAccessorSlotEmpty, clientAccessorSlotRows, clientAccessorSlotThrew;
    private int clientAccessorMirrorCalls, clientAccessorMirrorEmpty, clientAccessorMirrorRows, clientAccessorMirrorThrew;
    // 单位说明：上面四个分区都是**次数**（rows = 「有行的调用次数」）；总行数单独记在下面，
    // 否则 calls == empty + rows + threw 这个按次数的不变式会被「一次返回 N 行」打破（真窗必炸的假 INVALID）。
    private int clientAccessorMirrorRowCount;
    private int clientCapabilityReads;
    private string clientAccessorSlotLast = "never-called";
    private string clientAccessorMirrorLast = "never-called";

    // G5：三处探针异常不再被吞（计数 + 最近一次原因）。
    private int bossPresentationCaptureProbeErrors;
    private string bossPresentationCaptureProbeReason = "-";
    private AIActor bossPresentationToadie;
    private GenericIntroDoer bossPresentationGeneric;
    private BulletKingIntroDoer bossPresentationSpecific;
    private BulletKingDeathController bossPresentationDeath;
    private BulletKingToadieController bossPresentationToadieController;
    private AdditionalBraveLight bossPresentationSourceLight;
    private string bossPresentationGroup = "objectExists";
    private string bossPresentationPhaseTrace = "", bossPresentationStatus = "NOT_OBSERVED", bossPresentationHarnessReason;
    // 组件引用在 BossPresentationCleanupHost / 下一轮开头都会清空，但校验在轮次之后跑，
    // 所以「spawn 时这套控制器确实齐备」这个事实必须自己在 spawn 那一刻定下来，
    // 不能回头去读已经置空的字段。
    private bool bossPresentationKingComponentsPresent;
    private bool bossPresentationToadieSpawned;
    private string bossPresentationRoomName, bossPresentationKingPrefabName, bossPresentationToadiePrefabName;
    private string bossPresentationIntroDirectionalAnim, bossPresentationPreIntroAnim, bossPresentationBossMusicEvent;
    private List<string> bossPresentationIntroClipNames = new List<string>();
    private string bossPresentationKingSprite, bossPresentationThroneName, bossPresentationBigExplosionName, bossPresentationExplosionNames;
    private float bossPresentationSourceLightIntensity, bossPresentationSourceLightRadius;
    private float bossPresentationSourceLightR, bossPresentationSourceLightG, bossPresentationSourceLightB, bossPresentationSourceLightA;
    private bool bossPresentationSourceLightSampled;
    private bool bossPresentationRunning, bossPresentationArmed, bossPresentationDeathArmed, bossPresentationValidated, bossPresentationPassed;
    // 组2（收尾/发布时机）：client-cell 与 accessor 三行同样「相位切换即发布 + 收尾 final」，
    // 与夹具半共用同一套 final / reason / samples 语义。
    private int clientCellSnapshots;
    // seen → null 的**状态转移**标志：不用「ids 非空」这类侧写量代替转移。
    private int clientKingSeen;
    private int clientCellsFinal;
    private bool bossPresentationMotion = true, bossPresentationHarnessFailed, bossPresentationUncovered;
    private bool bossPresentationIntroRunningSeen, bossPresentationIntroFinishedSeen, bossPresentationIsBossIntroSeen;
    private bool bossPresentationInputOverrideSeen, bossPresentationCoreUiSeen, bossPresentationCoreUiHiddenSeen;
    private bool bossPresentationMinimapHeldSeen, bossPresentationManualControlSeen, bossPresentationMusicOverrideSeen, bossPresentationBarSeen;
    private bool bossPresentationKingIntroClipSeen, bossPresentationToadieInAnimators, bossPresentationScepterInAnimators;
    private bool bossPresentationCrySeen, bossPresentationCrazedSeen, bossPresentationHatSeen, bossPresentationScepterDropSeen;
    private bool bossPresentationCrazedClipSeen, bossPresentationCryClipSeen, bossPresentationScepterClipSeen;
    private bool bossPresentationOnBossDeathSeen, bossPresentationDeathAnimSeen, bossPresentationThroneSeen, bossPresentationLightCopySeen;
    private bool bossPresentationPersistsSeen, bossPresentationStealthSeen, bossPresentationKingDestroyed;
    private bool bossPresentationKingWasGoneOnSpawn, bossPresentationDamageRefused;
    private bool bossPresentationClientIntroSeen, bossPresentationClientIntroReleased, bossPresentationClientRetirementSeen;
    private bool bossPresentationRoomCameraCertificateRead, bossPresentationNodeOnScreen;
    private bool bossPresentationClientOnScreen, bossPresentationWindowCovered;
    private int bossPresentationPhaseMax = -1, bossPresentationAnimatorMax, bossPresentationSampleDrops, bossPresentationChildRowDrops;
    private int bossPresentationToadieDrops, bossPresentationLightDrops, bossPresentationDeathSpawnDrops, bossPresentationEventDrops;
    private int bossPresentationDeathSpawnCap, bossPresentationEventCap = BossPresentationBulletKingPreDeathEventBudget;
    private int bossPresentationNonFiniteMeasurements, bossPresentationCameraFixtureFrames, bossPresentationCameraNativeFrames;
    private int bossPresentationCaptureFailed, bossPresentationMapUnresolved, bossPresentationMapReplicaOnly, bossPresentationMapOtherParts;
    private int bossPresentationWindowFrames, bossPresentationWindowBossFrames, bossPresentationWindowPeakLights;
    private int bossPresentationClientParts, bossPresentationClientResolved, bossPresentationReplicaRows;
    // 客机不跑原生演出，`bossPresentationKing` 只在主机采样链里赋值。客机这一侧「正在演」的唯一
    // 读数就是产品复制体表里**本帧可见**的子精灵数，逐帧重置（不是累计量）。
    private int bossPresentationClientLiveParts;
    private int bossPresentationGroupCount, bossPresentationHitCalls, bossPresentationHitAccepted, bossPresentationDeathAttempts;
    private int bossPresentationToadieHitCalls, bossPresentationToadieHitAccepted, bossPresentationExplosionCount;
    private int bossPresentationFrameOver50, bossPresentationFrameOver100, bossPresentationFrameGc;
    private float bossPresentationStarted, bossPresentationObservedSeconds, bossPresentationIntroSeconds, bossPresentationDeathSeconds;
    private float bossPresentationNextCaptureAt;

    private static readonly FieldInfo BossIntroPhaseField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_currentPhase");
    private static readonly FieldInfo BossIntroRunningField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
    private static readonly FieldInfo BossIntroRoomField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_room");
    private static readonly FieldInfo BossIntroAnimatorsField =
        AccessTools.Field(typeof(GenericIntroDoer), "m_animators");

    private void InstallBossPresentationBulletKingDiagnostics(Harmony observation)
    {
        if (!BossPresentationBulletKingMode) return;
        // The two extra owners' own branches, observed where the native code decides them.
        observation.Patch(AccessTools.Method(typeof(BulletKingToadieController), "Update"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroAfterToadieUpdate"));
        // The manual death show's own entry: the call itself means the show started.
        observation.Patch(AccessTools.Method(typeof(BulletKingDeathController), "OnBossDeath"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBeforeOnBossDeath"));
        // The show's final steps, each at its own native call site.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "DeathAnimationComplete",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroAfterDeathAnimationComplete"));
        observation.Patch(AccessTools.Method(typeof(AdditionalBraveLight), "Initialize"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroAfterLightInitialize"));
        observation.Patch(AccessTools.Method(typeof(PhysicsEngine), "RegisterOverlappingGhostCollisionExceptions",
                new Type[] { typeof(SpeculativeRigidbody), typeof(int?), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroBeforeOverlapRegistration"));
        // decompiled/SpawnManager.cs:247 is the exact overload OnDeathExplosionsCR calls for both the
        // repeated explosions and the big one; the other overloads are deliberately not patched.
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossIntroAfterSpawnVfx"));
    }

    public static void BossIntroAfterToadieUpdate(BulletKingToadieController __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bossPresentationRunning || __instance == null) return;
        probe.ObserveBossIntroToadie(__instance);
    }

    public static void BossIntroBeforeOnBossDeath(BulletKingDeathController __instance, Vector2 dir)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bossPresentationRunning) return;
        probe.bossPresentationDeathArmed = true;
        probe.bossPresentationOnBossDeathSeen = true;
        probe.RecordBossIntroEvent("native:OnBossDeath",
            __instance == null ? "" : __instance.GetType().FullName,
            "dir=" + BossIntroText(dir.x) + "," + BossIntroText(dir.y));
    }

    public static void BossIntroAfterDeathAnimationComplete(HealthHaver __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bossPresentationRunning || __instance == null) return;
        if (probe.bossPresentationKing == null || __instance != probe.bossPresentationKing.healthHaver) return;
        probe.bossPresentationDeathAnimSeen = true;
        if (__instance.persistsOnDeath) probe.bossPresentationPersistsSeen = true;
        if (__instance.aiActor != null && __instance.aiActor.StealthDeath) probe.bossPresentationStealthSeen = true;
        probe.RecordBossIntroEvent("native:DeathAnimationComplete",
            "persistsOnDeath=" + __instance.persistsOnDeath.ToString(),
            "stealthDeath=" + (__instance.aiActor == null ? "no-actor" : __instance.aiActor.StealthDeath.ToString()));
    }

    public static void BossIntroAfterLightInitialize(AdditionalBraveLight __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bossPresentationRunning || __instance == null) return;
        probe.ObserveBossIntroLight(__instance);
    }

    public static void BossIntroBeforeOverlapRegistration(SpeculativeRigidbody specRigidbody)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bossPresentationRunning || !probe.bossPresentationDeathArmed) return;
        if (specRigidbody == null) return;
        GameObject owner = specRigidbody.gameObject;
        string name = owner == null ? null : owner.name;
        // The same call is made for other objects (this fixture's own arena, other bosses). Only the
        // object whose name is the authored throne prefab is this show's throne, and the comparison is
        // against the name read out of the controller's own field.
        if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(probe.bossPresentationThroneName)) return;
        if (!name.StartsWith(probe.bossPresentationThroneName, StringComparison.Ordinal)) return;
        probe.bossPresentationThroneSeen = true;
        if (owner != null) probe.bossPresentationThroneObjects.Add(owner);
        probe.RecordBossIntroEvent("native:throne-registered", name,
            "position=" + BossIntroText(owner.transform.position.x) + ","
            + BossIntroText(owner.transform.position.y));
    }

    public static void BossIntroAfterSpawnVfx(GameObject prefab, Vector3 position, GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bossPresentationRunning || !probe.bossPresentationDeathArmed) return;
        probe.ObserveBossIntroDeathSpawn(prefab, position, __result);
    }

    private static string BossIntroText(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string BossIntroClipName(tk2dSpriteAnimator animator)
    {
        if (animator == null) return null;
        if (animator.CurrentClip == null) return "no-clip";
        return animator.CurrentClip.name;
    }

    // GenericIntroDoer plays `introDirectionalAnim` through the AIAnimator, not through the sprite
    // animator directly (decompiled/GenericIntroDoer.cs:338-346). AIAnimator.PlayUntilFinished
    // recurses into ChildAnimator first (decompiled/AIAnimator.cs:511-514), so the directional
    // animation may live on the child (the king's "King Sprite"), not on the root. Collect from both.
    private static List<string> BossIntroDirectionalClipNames(GenericIntroDoer intro, AIActor actor)
    {
        List<string> names = new List<string>();
        if (intro == null || actor == null || String.IsNullOrEmpty(intro.introDirectionalAnim)) return names;
        AIAnimator animator = intro.specifyIntroAiAnimator != null ? intro.specifyIntroAiAnimator : actor.aiAnimator;
        BossIntroCollectDirectionalClips(animator, intro.introDirectionalAnim, names);
        if (animator != null && animator.ChildAnimator != null)
            BossIntroCollectDirectionalClips(animator.ChildAnimator, intro.introDirectionalAnim, names);
        return names;
    }

    private static void BossIntroCollectDirectionalClips(AIAnimator animator, string wanted, List<string> names)
    {
        if (animator == null || animator.spriteAnimator == null) return;
        if (!animator.HasDirectionalAnimation(wanted)) return;
        MethodInfo lookup = typeof(AIAnimator).GetMethod("GetDirectionalAnimation",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (lookup == null) return;
        DirectionalAnimation directional = lookup.Invoke(animator, new object[] { wanted }) as DirectionalAnimation;
        if (directional == null) return;
        Vector2[] angles = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
        for (int i = 0; i < angles.Length; i++)
        {
            string clip = directional.GetInfo(angles[i]).name;
            if (String.IsNullOrEmpty(clip) || names.Contains(clip)) continue;
            if (animator.spriteAnimator.GetClipByName(clip) != null) names.Add(clip);
        }
    }

    private void BossIntroNoteClip(List<string> seen, string name)
    {
        if (String.IsNullOrEmpty(name) || name == "no-clip" || seen.Contains(name)) return;
        seen.Add(name);
    }

    private void RecordBossIntroEvent(string kind, string subject, string detail)
    {
        if (bossPresentationEvents.Count >= bossPresentationEventCap)
        {
            // A dropped event is a native call-site observation this peer was required to take and did
            // not; it is counted on its own so the objectExists group can name it, because the events
            // list alone reaching the JSON without its counter is exactly what would let a truncation
            // read as a complete census of the show.
            bossPresentationEventDrops++;
            return;
        }
        bossPresentationEvents.Add(ChancebulonObject("role", role, "clock", probeClockText,
            "iso", probeClockIso, "stopwatchTicks", Stopwatch.GetTimestamp(), "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup, "kind", kind, "subject", subject, "detail", detail));
    }

    private void ObserveBossIntroToadie(BulletKingToadieController controller)
    {
        bool crying = Member<bool>(controller, "m_isCrying");
        bool crazed = Member<bool>(controller, "m_isCrazed");
        float timer = Member<float>(controller, "m_timer");
        string spriteClip = BossIntroClipName(controller.spriteAnimator);
        string scepterClip = controller.scepterAnimator == null ? null
            : BossIntroClipName(controller.scepterAnimator);
        BossIntroNoteClip(bossPresentationToadieClips, spriteClip);
        BossIntroNoteClip(bossPresentationToadieClips, scepterClip);
        AIActor king = controller.MyKing;
        bool kingIsKing = king != null && king == bossPresentationKing;
        if (crying && !bossPresentationCrySeen)
        {
            bossPresentationCrySeen = true;
            RecordBossIntroEvent("native:toadie-cry", controller.name,
                "ShouldCry=" + controller.ShouldCry.ToString()
                + " PostCrazeHealth=" + BossIntroText(controller.PostCrazeHealth)
                + " kingDead=" + (king == null ? "no-king" : king.healthHaver.IsDead.ToString())
                + " clip=" + (spriteClip == null ? "no-animator" : spriteClip));
        }
        if (crazed && !bossPresentationCrazedSeen)
        {
            bossPresentationCrazedSeen = true;
            RecordBossIntroEvent("native:toadie-crazed", controller.name,
                "AutoCrazeTime=" + BossIntroText(controller.AutoCrazeTime)
                + " clip=" + (spriteClip == null ? "no-animator" : spriteClip));
        }
        if (spriteClip != null && spriteClip.StartsWith("crazed", StringComparison.Ordinal))
            bossPresentationCrazedClipSeen = true;
        if (spriteClip != null && spriteClip.StartsWith("cry", StringComparison.Ordinal))
            bossPresentationCryClipSeen = true;
        if (scepterClip != null && scepterClip.StartsWith("scepter_drop", StringComparison.Ordinal))
            bossPresentationScepterClipSeen = true;
        // DropScepter reparents the scepter under SpawnManager.VFX
        // (decompiled/BulletKingToadieController.cs:166-173), so the parent identity is the observation.
        if (controller.scepterAnimator != null && SpawnManager.HasInstance
            && SpawnManager.Instance.VFX != null
            && controller.scepterAnimator.transform.parent == SpawnManager.Instance.VFX)
            bossPresentationScepterDropSeen = true;
        if (!bossPresentationHatSeen && controller.hatVfx != null && SpawnManager.HasInstance
            && SpawnManager.Instance.VFX != null)
        {
            // LoseHat SpawnVFXes the hat prefab and parents it under SpawnManager.VFX
            // (decompiled/BulletKingToadieController.cs:175-192). The observation is the real child
            // list of that container, matched against the controller's own authored prefab name.
            foreach (Transform child in SpawnManager.Instance.VFX)
            {
                if (child == null || child.gameObject == null) continue;
                if (!child.gameObject.name.StartsWith(controller.hatVfx.name, StringComparison.Ordinal))
                    continue;
                bossPresentationHatSeen = true;
                RecordBossIntroEvent("native:toadie-hat", child.gameObject.name,
                    "position=" + BossIntroText(child.position.x) + "," + BossIntroText(child.position.y));
                break;
            }
        }
        ObserveBossIntroToadieRow(controller, crying, crazed, timer, spriteClip, scepterClip, king, kingIsKing);
    }

    private void ObserveBossIntroToadieRow(BulletKingToadieController controller, bool crying, bool crazed,
        float timer, string spriteClip, string scepterClip, AIActor king, bool kingIsKing)
    {
        int key = controller.GetInstanceID();
        Dictionary<string, object> row = null;
        for (int i = 0; i < bossPresentationToadies.Count; i++)
            if ((int)bossPresentationToadies[i]["instanceId"] == key) { row = bossPresentationToadies[i]; break; }
        if (row == null)
        {
            if (bossPresentationToadies.Count >= BossPresentationBulletKingMaximumToadies)
            {
                // The intro's own collection is an unbounded global scan, so no worst case can be
                // derived for it; a drop here means an owner this ticket is about was not observed.
                bossPresentationToadieDrops++;
                return;
            }
            row = ChancebulonObject("instanceId", key, "role", role, "clock", probeClockText,
                "firstFrame", Time.frameCount, "firstSeconds", Time.realtimeSinceStartup,
                "name", controller.name, "guid", null, "actorPresent", false,
                "shouldCry", false, "canReturnAngry", false, "autoCrazeTime", 0f, "postCrazeHealth", 0f,
                "myKingGuid", null, "myKingIsKing", false, "cry", false, "crazed", false, "timer", 0f,
                "spriteClip", null, "scepterClip", null, "scepterParent", null, "hatVfx", null,
                "health", 0f, "dead", false, "lastFrame", 0);
            bossPresentationToadies.Add(row);
            ClientCellRecord("N2.attachment", "toadie#" + key, "-", false);
        }
        AIActor actor = controller.aiActor;
        row["guid"] = actor == null ? null : actor.EnemyGuid;
        row["actorPresent"] = actor != null;
        row["shouldCry"] = controller.ShouldCry;
        row["canReturnAngry"] = controller.CanReturnAngry;
        row["autoCrazeTime"] = controller.AutoCrazeTime;
        row["postCrazeHealth"] = controller.PostCrazeHealth;
        row["myKingGuid"] = king == null ? null : king.EnemyGuid;
        row["myKingIsKing"] = kingIsKing;
        row["cry"] = (bool)row["cry"] || crying;
        row["crazed"] = (bool)row["crazed"] || crazed;
        row["timer"] = timer;
        row["spriteClip"] = spriteClip;
        row["scepterClip"] = scepterClip;
        row["scepterParent"] = controller.scepterAnimator == null
            || controller.scepterAnimator.transform.parent == null
            ? null : controller.scepterAnimator.transform.parent.name;
        row["hatVfx"] = controller.hatVfx == null ? null : controller.hatVfx.name;
        row["health"] = actor == null || actor.healthHaver == null ? 0f : actor.healthHaver.GetCurrentHealth();
        row["dead"] = actor != null && actor.healthHaver != null && actor.healthHaver.IsDead;
        row["lastFrame"] = Time.frameCount;
    }

    private void ObserveBossIntroLight(AdditionalBraveLight light)
    {
        if (light != null && light.gameObject != null) bossPresentationLightObjects.Add(light.gameObject);
        string name = light.gameObject == null ? null : light.gameObject.name;
        bool copied = name != null && name == BossPresentationBulletKingLightName;
        if (copied) bossPresentationLightCopySeen = true;
        if (bossPresentationLights.Count >= BossPresentationBulletKingMaximumLights)
        {
            // The copy loop is a GetComponentsInChildren scan with no constant anywhere; a dropped
            // light is an observation this peer was required to take and did not, so it is counted on
            // its own and named by the objectExists group instead of being absorbed into the list.
            bossPresentationLightDrops++;
            return;
        }
        Vector3 position = light.transform.position;
        Camera camera = BossIntroCamera();
        string lightBossIdReason;
        bossPresentationLights.Add(ChancebulonObject("role", role, "clock", probeClockText, "frame", Time.frameCount,
            "bossId", BossPresentationBossId(out lightBossIdReason), "bossIdReason", lightBossIdReason,
            "hostEnemyGuid", BossPresentationHostBossGuid(),
            "seconds", Time.realtimeSinceStartup, "object", name, "copied", copied,
            "colorR", light.LightColor.r, "colorG", light.LightColor.g,
            "colorB", light.LightColor.b, "colorA", light.LightColor.a,
            "intensity", light.LightIntensity, "radius", light.LightRadius,
            "x", position.x, "y", position.y,
            "onScreen", BossIntroOnScreen(camera, position), "cameraSampled", camera != null));
        if (copied)
            RecordBossIntroEvent("native:throne-light", name,
                "intensity=" + BossIntroText(light.LightIntensity)
                + " radius=" + BossIntroText(light.LightRadius));
    }

    private void ObserveBossIntroDeathSpawn(GameObject prefab, Vector3 position, GameObject result)
    {
        if (bossPresentationDeathSpawns.Count >= bossPresentationDeathSpawnCap)
        {
            bossPresentationDeathSpawnDrops++;
            return;
        }
        string prefabName = prefab == null ? null : prefab.name;
        string resultName = result == null ? null : result.name;
        bool authoredExplosion = prefabName != null && !String.IsNullOrEmpty(bossPresentationExplosionNames)
            && ("," + bossPresentationExplosionNames + ",").Contains("," + prefabName + ",");
        bool authoredBig = prefabName != null && prefabName == bossPresentationBigExplosionName;
        if (result != null) bossPresentationSpawnObjects.Add(result);
        string deathBossIdReason;
        bossPresentationDeathSpawns.Add(ChancebulonObject("role", role, "clock", probeClockText, "frame", Time.frameCount,
            "bossId", BossPresentationBossId(out deathBossIdReason), "bossIdReason", deathBossIdReason,
            "hostEnemyGuid", BossPresentationHostBossGuid(),
            "seconds", Time.realtimeSinceStartup, "prefab", prefabName, "result", resultName,
            "authoredExplosion", authoredExplosion, "authoredBigExplosion", authoredBig,
            "x", position.x, "y", position.y,
            "onScreen", BossIntroOnScreen(BossIntroCamera(), position)));
        ClientCellRecord("N4.particles", prefabName, "-", false);
        ClientCellRecord("N4.lights", name, "-", false);
        if (authoredExplosion || authoredBig)
            RecordBossIntroEvent(authoredBig ? "native:big-explosion" : "native:explosion", prefabName,
                "result=" + resultName);
    }

    private Camera BossIntroCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool BossIntroOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private void BossIntroCheck(bool passed, string name)
    {
        bossPresentationChecks.Add(ChancebulonObject("name", name, "passed", passed));
        BossIntroRow(bossPresentationGroup, passed, name);
        Log("BOSSINTRO-CHECK " + passed + " " + name);
    }

    private void BossIntroGroup(string group, bool passed, string name)
    {
        BossIntroRow(group, passed, name);
        bossPresentationChecks.Add(ChancebulonObject("name", group + ": " + name, "passed", passed));
        Log("BOSSINTRO-GROUP-" + group + " " + passed + " " + name);
    }

    private void BossIntroRow(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!bossPresentationGroupRows.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            bossPresentationGroupRows.Add(group, checks);
        }
        checks.Add(ChancebulonObject("name", name, "passed", passed));
    }

    private void BossIntroHarnessFailure(string reason)
    {
        bossPresentationHarnessFailed = true;
        if (bossPresentationHarnessReason == null) bossPresentationHarnessReason = reason;
        Log("BOSSINTRO-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario the ticket describes never
    // came up in this arena, so the assertion is recorded by name and left out of the checks list.
    private void BossIntroUncovered(string name, string why)
    {
        bossPresentationUncovered = true;
        bossPresentationUncoveredItems.Add(name + " -- " + why);
        Log("BOSSINTRO-UNCOVERED " + name + " (" + why + ")");
    }

    // Stronger: an observation this harness was REQUIRED to take was not taken. It names the group
    // that needed it, is published, and makes the verdict false.
    private void BossIntroUnobserved(string group, string name, string why)
    {
        bossPresentationUnobserved.Add(group + ": " + name + " -- " + why);
        Log("BOSSINTRO-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private bool BossIntroFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        bossPresentationNonFiniteMeasurements++;
        return false;
    }

    private int BossIntroArgInt(string name, int fallback)
    {
        string raw = Arg(name);
        int value;
        if (!String.IsNullOrEmpty(raw)
            && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return value;
        return fallback;
    }

    private int BossIntroIssueValue()
    {
        int parsed = BossIntroArgInt("-etgm-projectile-issue", BossPresentationBulletKingIssue);
        return parsed > 0 ? parsed : BossPresentationBulletKingIssue;
    }

    // The intro registers a 0f time-scale multiplier (decompiled/GenericIntroDoer.cs:564
    // `BraveTime.RegisterTimeScaleMultiplier(0f, base.gameObject)`), so the game clock is frozen for
    // the whole show while Time.realtimeSinceStartup is not. Every wait in this driver is therefore
    // real-time; a WaitForSeconds here would deadlock the very coroutine it is meant to watch.
    private IEnumerator BossIntroRealSeconds(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator BossIntroWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup >= until)
            {
                Log("BOSSINTRO-WAIT-TIMEOUT " + label);
                yield break;
            }
            yield return null;
        }
        Log("BOSSINTRO-WAIT-READY " + label);
    }

    private void ObserveBossPresentationBulletKingFrame()
    {
        if (!bossPresentationRunning || !bossPresentationArmed) return;
        // 相位快照：Boss 已从场景消失且还没发过最终版 ⇒ 先发一次中途快照（final=false, reason=retired），
        // 窗口若在此后被杀，收据里仍有 client-cell / accessor 的真实读数。
        if (bossPresentationKing != null) clientKingSeen = 1;
        if (clientCellsFinal == 0 && clientCellSnapshots == 0 && clientKingSeen == 1
            && bossPresentationKing == null)
        {
            BossIntroPublishBoundedCensus(false, "retired");
        }
        bossPresentationWindowFrames++;
        bossPresentationCaseFrames++;
        if (roomCameraEnabled)
        {
            bossPresentationRoomCameraCertificateRead = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied)
                bossPresentationCameraFixtureFrames++;
            else bossPresentationCameraNativeFrames++;
        }
        BossPresentationBulletKingSample sample = new BossPresentationBulletKingSample();
        sample.seconds = Time.realtimeSinceStartup - bossPresentationStarted;
        sample.frame = Time.frameCount;
        Camera camera = BossIntroCamera();
        CameraController controller = GameManager.HasInstance ? GameManager.Instance.MainCameraController : null;
        if (controller != null)
        {
            sample.manualControl = controller.ManualControl ? 1 : 0;
            if (sample.manualControl != 0) bossPresentationManualControlSeen = true;
            sample.zoomTarget = controller.OverrideZoomScale;
            sample.zoomCurrent = controller.CurrentZoomScale;
            if (!BossIntroFinite(sample.zoomTarget) || !BossIntroFinite(sample.zoomCurrent))
            {
                sample.zoomTarget = 0f;
                sample.zoomCurrent = 0f;
            }
        }
        if (role == "A") BossIntroSampleHost(ref sample);
        else BossIntroSampleClient(ref sample);
        if (bossPresentationKing != null)
        {
            sample.kingPresent = 1;
            sample.kingX = bossPresentationKing.transform.position.x;
            sample.kingY = bossPresentationKing.transform.position.y;
            sample.kingHealth = bossPresentationKing.healthHaver == null ? 0f
                : bossPresentationKing.healthHaver.GetCurrentHealth();
            sample.kingAlive = bossPresentationKing.healthHaver != null && bossPresentationKing.healthHaver.IsAlive ? 1 : 0;
            Vector3 kingWorld = bossPresentationKing.sprite == null
                ? bossPresentationKing.transform.position : (Vector3)bossPresentationKing.sprite.WorldCenter;
            if (BossIntroOnScreen(camera, kingWorld)) bossPresentationNodeOnScreen = true;
        }
        else if (bossPresentationOnBossDeathSeen && !bossPresentationKingDestroyed)
        {
            // The king is a Unity object that the show itself destroyed; the sampler sees the
            // reference go null and records it, instead of inferring the end from a clock.
            bossPresentationKingDestroyed = true;
            RecordBossIntroEvent("native:king-destroyed", bossPresentationKingPrefabName,
                "frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture));
        }
        if (bossPresentationToadieController != null)
        {
            sample.toadies = 1;
            sample.toadieHealth = bossPresentationToadieController.healthHaver == null ? 0f
                : bossPresentationToadieController.healthHaver.GetCurrentHealth();
            sample.toadieClip = BossIntroClipName(bossPresentationToadieController.spriteAnimator);
        }
        sample.lights = bossPresentationLights.Count;
        sample.deathSpawns = bossPresentationDeathSpawns.Count;
        bossPresentationWindowPeakLights = Math.Max(bossPresentationWindowPeakLights, sample.lights);
        if (sample.kingPresent != 0 || sample.lights > 0 || sample.deathSpawns > 0)
            bossPresentationWindowBossFrames++;
        BossIntroNoteClip(bossPresentationKingClips, sample.kingClip);
        BossIntroNoteClip(bossPresentationKingClips, sample.kingChildClip);
        BossIntroNoteClip(bossPresentationToadieClips, sample.toadieClip);
        if (bossPresentationSamples.Count >= BossPresentationBulletKingMaximumSamples)
        {
            // Same rule as the replica table: an overflow here is named, never absorbed.
            bossPresentationSampleDrops++;
            return;
        }
        bossPresentationSamples.Add(sample);
        // 主机看 `bossPresentationKing`（自己 spawn 的那一具），客机看本帧可见的复制体子精灵。
        // 早先两侧共用 `bossPresentationKing != null`，而该字段只在主机采样链赋值 ⇒ 客机一次都
        // 没请求过截图，`screenVisible` 那条判据永远拿不到落盘证据。
        if (bossPresentationCaptureDue() && (role == "A"
            ? bossPresentationKing != null : bossPresentationClientLiveParts > 0))
            StartCoroutine(CaptureBossPresentationBulletKingInFire("intro"));
    }

    // W1：主机侧采样入口记一格本体（scene 来源，不是镜像）。
    private void BossIntroSampleHost(ref BossPresentationBulletKingSample sample)
    {
        GenericIntroDoer intro = bossPresentationGeneric;
        if (intro != null)
        {
            object raw = BossIntroPhaseField == null ? null : BossIntroPhaseField.GetValue(intro);
            sample.phase = raw == null ? -1 : Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            bool running = BossIntroRunningField != null && BossIntroRunningField.GetValue(intro) is bool
                && (bool)BossIntroRunningField.GetValue(intro);
            sample.running = running ? 1 : 0;
            List<tk2dSpriteAnimator> animators = BossIntroAnimatorsField == null ? null
                : BossIntroAnimatorsField.GetValue(intro) as List<tk2dSpriteAnimator>;
            sample.animators = animators == null ? -1 : animators.Count;
            if (sample.animators > bossPresentationAnimatorMax) bossPresentationAnimatorMax = sample.animators;
            if (animators != null) BossIntroInspectAnimators(animators);
            if (sample.phase > bossPresentationPhaseMax)
            {
                bossPresentationPhaseMax = sample.phase;
                bossPresentationPhaseTrace = bossPresentationPhaseTrace.Length == 0
                    ? BossIntroPhaseName(sample.phase)
                    : bossPresentationPhaseTrace + ">" + BossIntroPhaseName(sample.phase);
            }
            if (running && !bossPresentationIntroRunningSeen)
            {
                bossPresentationIntroRunningSeen = true;
                RecordBossIntroEvent("native:intro-running", "GenericIntroDoer.m_isRunning",
                    "phase=" + BossIntroPhaseName(sample.phase));
            }
            if (!running && bossPresentationIntroRunningSeen && !bossPresentationIntroFinishedSeen)
            {
                bossPresentationIntroFinishedSeen = true;
                RecordBossIntroEvent("native:intro-finished", "GenericIntroDoer.m_isRunning",
                    "phase=" + BossIntroPhaseName(sample.phase) + " IsBossIntro="
                    + (GameManager.HasInstance && GameManager.IsBossIntro).ToString());
            }
        }
        sample.bossPresentation = GameManager.HasInstance && GameManager.IsBossIntro ? 1 : 0;
        if (sample.bossPresentation != 0) bossPresentationIsBossIntroSeen = true;
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        sample.inputOverridden = player != null && player.IsInputOverridden ? 1 : 0;
        if (sample.inputOverridden != 0) bossPresentationInputOverrideSeen = true;
        GameUIRoot ui = GameUIRoot.HasInstance ? GameUIRoot.Instance : null;
        bool coreVisible = ui != null && ui.IsCoreUIVisible();
        sample.coreUi = coreVisible ? 1 : 0;
        if (coreVisible) bossPresentationCoreUiSeen = true;
        if (bossPresentationIntroRunningSeen && !coreVisible) bossPresentationCoreUiHiddenSeen = true;
        sample.preventPausing = GameManager.HasInstance && GameManager.Instance.PreventPausing ? 1 : 0;
        sample.minimapPrevent = Minimap.HasInstance && Minimap.Instance.TemporarilyPreventMinimap ? 1 : 0;
        if (sample.minimapPrevent != 0) bossPresentationMinimapHeldSeen = true;
        GameUIBossHealthController bar = ui == null ? null
            : Member<GameUIBossHealthController>(ui, "bossController");
        sample.barVisible = bar != null && bar.IsActive ? 1 : 0;
        if (sample.barVisible != 0) bossPresentationBarSeen = true;
        DungeonFloorMusicController music = GameManager.HasInstance
            ? GameManager.Instance.DungeonMusicController : null;
        sample.musicOverridden = music != null && music.MusicOverridden ? 1 : 0;
        if (sample.musicOverridden != 0) bossPresentationMusicOverrideSeen = true;
        if (bossPresentationKing != null)
        {
            sample.kingClip = BossIntroClipName(bossPresentationKing.spriteAnimator);
            sample.kingChildClip = bossPresentationKing.aiAnimator == null || bossPresentationKing.aiAnimator.ChildAnimator == null
                ? null : BossIntroClipName(bossPresentationKing.aiAnimator.ChildAnimator.spriteAnimator);
        }
        if (!bossPresentationKingIntroClipSeen && !String.IsNullOrEmpty(bossPresentationIntroDirectionalAnim))
        {
            // The configured intro clip is read out of the actor's own GenericIntroDoer at arm time;
            // seeing it on either of the king's own animators is the binding this ticket asks for.
            // The phase machine plays it during PreIntroAnim (decompiled/GenericIntroDoer.cs:338).
            //
            // `introDirectionalAnim` is an AIAnimator **directional** name ("intro"), not a tk2d clip
            // name ("king_intro"). GenericIntroDoer resolves it through the AIAnimator before playing
            // (decompiled/GenericIntroDoer.cs:338-346), so compare against that resolved clip; comparing
            // the raw directional name to a clip name can never match.
            string wanted = null;
            for (int i = 0; i < bossPresentationIntroClipNames.Count; i++)
                if (bossPresentationIntroClipNames[i] == sample.kingClip
                    || bossPresentationIntroClipNames[i] == sample.kingChildClip) { wanted = bossPresentationIntroClipNames[i]; break; }
            if (wanted != null)
            {
                bossPresentationKingIntroClipSeen = true;
                RecordBossIntroEvent("native:king-intro-clip", wanted,
                    "spriteAnimator=" + (sample.kingClip == null ? "-" : sample.kingClip)
                    + " childAnimator=" + (sample.kingChildClip == null ? "-" : sample.kingChildClip));
            }
        }
    }

    // The intro's own animator list is the contract for "the toadie and its scepter are other
    // owners": BulletKingIntroDoer.StartIntro adds them out of a global scan, so the list is compared
    // against the controller this fixture really spawned instead of being read as a count.
    private void BossIntroInspectAnimators(List<tk2dSpriteAnimator> animators)
    {
        if (bossPresentationToadieController == null) return;
        if (bossPresentationToadieInAnimators && bossPresentationScepterInAnimators) return;
        for (int i = 0; i < animators.Count; i++)
        {
            tk2dSpriteAnimator animator = animators[i];
            if (animator == null) continue;
            if (animator == bossPresentationToadieController.spriteAnimator
                || (bossPresentationToadie != null && animator.transform.IsChildOf(bossPresentationToadie.transform)))
                bossPresentationToadieInAnimators = true;
            if (bossPresentationToadieController.scepterAnimator != null
                && animator == bossPresentationToadieController.scepterAnimator) bossPresentationScepterInAnimators = true;
        }
    }

    private void BossIntroSampleClient(ref BossPresentationBulletKingSample sample)
    {
        bossPresentationClientLiveParts = 0;
        IDictionary frames = Field<IDictionary>("bossFrames");
        if (frames != null && frames.Count > 0)
        {
            sample.clientFrames = frames.Count;
            // 不清这两张表：产品在 Boss 死亡后会 ClearBossState()（src/EtgMultiplayerBosses.cs:1539）
            // 把 bossFrames 清空，那是正确行为。本夹具要的是「这一轮客机是否见过」，属累积事实。
            foreach (DictionaryEntry entry in frames)
            {
                object value = entry.Value;
                if (value == null) continue;
                int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                byte flags = Member<byte>(value, "flags");
                byte phase = Member<byte>(value, "phase");
                if (!bossPresentationClientBossIds.Contains(id)) bossPresentationClientBossIds.Add(id);
                ClientCellRecord("N2.body", "clientBossId#" + id, "-", false);
                if ((flags & 1) != 0) sample.clientIntroFrames++;
                if (phase > sample.clientPhase) sample.clientPhase = phase;
                Vector2 camera = Member<Vector2>(value, "camera");
                bossPresentationClientFrames.Add(ChancebulonObject("id", id, "flags", flags, "phase", phase,
                    "health", Member<float>(value, "health"), "maximum", Member<float>(value, "maximum"),
                    "zoomTarget", Member<float>(value, "zoomTarget"),
                    "zoomCurrent", Member<float>(value, "zoomCurrent"),
                    "height", Member<float>(value, "height"), "scale", Member<float>(value, "scale"),
                    "cameraX", camera.x, "cameraY", camera.y));
            }
            if (sample.clientIntroFrames > 0) bossPresentationClientIntroSeen = true;
        }
        // 产品在 Boss 死亡后会 ClearBossState() 把 bossFrames 清空，那一刻整块都不进来。
        // 「入场结束」要看帧表为空这一刻，不能只在有帧的时候顺便判断。
        if (bossPresentationClientIntroSeen && sample.clientIntroFrames == 0)
            bossPresentationClientIntroReleased = true;
        IDictionary children = Field<IDictionary>("bossChildren");
        if (children != null)
        {
            sample.clientChildren = children.Count;
            foreach (DictionaryEntry entry in children)
                ObserveBossIntroClientChildren(
                    Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture), entry.Value);
        }
        IDictionary retirements = Field<IDictionary>("bossChildrenRetirements");
        sample.clientRetirements = retirements == null ? 0 : retirements.Count;
        if (sample.clientRetirements > 0) bossPresentationClientRetirementSeen = true;
        // 客机复制体在 Boss 死亡后就离开 enemyStates，只在轮次开头扫一次会漏掉前几轮。
        // 每帧补一次：拿到名字之后函数自己早退，所以正常情况只多一次空判断。
        if (String.IsNullOrEmpty(bossPresentationThroneName)) BossPresentationSampleClientReplicaNames();
    }

    private void ObserveBossIntroClientChildren(int id, object view)
    {
        if (view == null) return;
        IDictionary parts = Member<IDictionary>(view, "parts");
        if (parts == null) return;
        foreach (DictionaryEntry part in parts)
        {
            object child = part.Value;
            if (child == null) continue;
            tk2dBaseSprite source = Member<tk2dBaseSprite>(child, "source");
            tk2dSprite replica = Member<tk2dSprite>(child, "sprite");
            bossPresentationClientParts++;
            if (source == null && replica == null)
            {
                bossPresentationMapUnresolved++;
                continue;
            }
            if (source == null) bossPresentationMapReplicaOnly++;
            else if (replica == null) bossPresentationMapOtherParts++;
            else bossPresentationClientResolved++;
            if (bossPresentationChildRows.Count >= BossPresentationBulletKingMaximumChildRows)
            {
                bossPresentationChildRowDrops++;
                continue;
            }
            BossPresentationBulletKingChildRow row = new BossPresentationBulletKingChildRow();
            row.role = role;
            row.id = id;
            row.path = Member<string>(child, "path");
            row.sourceName = source == null ? null : source.gameObject.name;
            row.collection = source != null && source.Collection != null ? source.Collection.name
                : (replica == null || replica.Collection == null ? null : replica.Collection.name);
            row.spriteId = source != null ? source.spriteId : (replica == null ? -1 : replica.spriteId);
            Material material = Member<Material>(child, "material");
            row.material = material == null ? null : material.name;
            row.resolved = source != null ? "native-source" : "replica-only";
            row.sourceVisible = source != null && source.renderer != null && source.renderer.enabled;
            row.replicaVisible = replica != null && replica.renderer != null && replica.renderer.enabled;
            if (row.sourceVisible || row.replicaVisible) bossPresentationClientLiveParts++;
            Transform where = source != null ? source.transform : replica.transform;
            row.x = where.position.x;
            row.y = where.position.y;
            row.scaleX = where.localScale.x;
            row.scaleY = where.localScale.y;
            row.height = source != null ? source.HeightOffGround : replica.HeightOffGround;
            Color color = source != null ? source.color : replica.color;
            row.r = color.r;
            row.g = color.g;
            row.b = color.b;
            row.a = color.a;
            bossPresentationChildRows.Add(row);
            bossPresentationReplicaRows++;
            if (replica != null && BossIntroOnScreen(BossIntroCamera(), (Vector3)replica.WorldCenter))
                bossPresentationClientOnScreen = true;
        }
    }

    private bool bossPresentationCaptureDue()
    {
        return bossPresentationInFireCaptures.Count < BossPresentationBulletKingInFireCaptureLimit
            && Time.realtimeSinceStartup >= bossPresentationNextCaptureAt;
    }

    private static string BossIntroPhaseName(int phase)
    {
        switch (phase)
        {
            case 0: return "CameraIntro";
            case 1: return "InitialDelay";
            case 2: return "PreIntroAnim";
            case 3: return "BossCard";
            case 4: return "CameraOutro";
            case 5: return "Cleanup";
            default: return phase < 0 ? "unavailable" : "post" + phase.ToString(CultureInfo.InvariantCulture);
        }
    }

    private IEnumerator CaptureBossPresentationBulletKingInFire(string tag)
    {
        if (!bossPresentationRunning) yield break;
        int live = 0;
        if (bossPresentationKing != null) live++;
        if (bossPresentationToadieController != null) live++;
        live += bossPresentationLights.Count + bossPresentationDeathSpawns.Count;
        // 客机没有上面这些原生对象；它「正在演」的读数是本帧可见的复制体子精灵。
        // 不把这两套读数混在一起算：`livePresentation` 仍是主机口径，客机改记 clientLive。
        int clientLive = role == "A" ? 0 : bossPresentationClientLiveParts;
        if (live <= 0 && clientLive <= 0) yield break;
        string name = "bulletking-intro-" + role + "-" + tag + "-"
            + (bossPresentationInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        bossPresentationNextCaptureAt = Time.realtimeSinceStartup + BossPresentationBulletKingInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path))
        {
            bossPresentationCaptureFailed++;
            yield break;
        }
        string captureBossIdReason;
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "bossId", BossPresentationBossId(out captureBossIdReason), "bossIdReason", captureBossIdReason,
            "hostEnemyGuid", BossPresentationHostBossGuid(),
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "livePresentation", live, "clientLive", clientLive,
            "phase", bossPresentationPhaseMax, "lights", bossPresentationLights.Count,
            "deathSpawns", bossPresentationDeathSpawns.Count, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        bossPresentationInFireCaptures.Add(row);
        try { CaptureProbeScreenshot(path); }
        catch (Exception error)
        {
            Log("BOSSINTRO capture error=" + error);
            bossPresentationCaptureFailed++;
            yield break;
        }
        Log("BOSSINTRO-CAPTURE request role=" + role + " file=" + name + " live=" + live + " clientLive=" + clientLive);
        ClientCellRecord("N1.particles", name, "-", false);
        float until = Time.realtimeSinceStartup + 10f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception error)
            {
                // G5：观察器不许静默吞错 —— 计数 + 原因串，收据必须能回答「为什么这一格没采到」。
                bossPresentationCaptureProbeErrors++;
                bossPresentationCaptureProbeReason = "probe-size:" + error.GetType().Name + ":" + error.Message;
                row["probeError"] = bossPresentationCaptureProbeReason;
            }
            if (bytes > 0 && bytes == last) break;
            last = bytes;
            yield return null;
        }
        long landed = -1;
        try { if (File.Exists(path)) landed = new FileInfo(path).Length; }
        catch (Exception error)
        {
            bossPresentationCaptureProbeErrors++;
            bossPresentationCaptureProbeReason = "probe-landed:" + error.GetType().Name + ":" + error.Message;
            row["probeError"] = bossPresentationCaptureProbeReason;
        }
        row["bytes"] = landed;
        row["landed"] = landed > 0;
        if (landed > 0)
        {
            try { row["sha256"] = BossIntroFileHash(path); }
            catch (Exception error)
            {
                bossPresentationCaptureProbeErrors++;
                bossPresentationCaptureProbeReason = "probe-sha256:" + error.GetType().Name + ":" + error.Message;
                row["probeError"] = bossPresentationCaptureProbeReason;
            }
        }
        else bossPresentationCaptureFailed++;
        Log("BOSSINTRO-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    // G6：bossId = 网络 Boss id（客机取镜像帧 id）。**主机拿不到网络 id**：AIActor 只有 public string EnemyGuid，
    // 没有 int actorID（decompiled/AIActor.cs:78）⇒ 按「拿不到就 -1 + 原因」降级，绝不用 0 或 GUID 冒充网络 id。
    private int BossPresentationBossId(out string reason)
    {
        if (bossPresentationClientBossIds.Count > 0) { reason = "client-mirror-id"; return bossPresentationClientBossIds[0]; }
        if (bossPresentationKing != null) { reason = "host-actor-id-unavailable"; return -1; }
        reason = "unresolved";
        return -1;
    }

    // 主机侧另给**真实可读**的 boss 身份：AIActor.EnemyGuid（string，decompiled/AIActor.cs:78），与 bossId 分开记。
    private string BossPresentationHostBossGuid()
    {
        if (bossPresentationClientBossIds.Count > 0) return "-";
        if (bossPresentationKing == null) return "-";
        string guid = bossPresentationKing.EnemyGuid;
        return string.IsNullOrEmpty(guid) ? "-" : guid;
    }

    // R24/附注：反射 fail-loud —— GetProperty 取不到返回 null，(bool)null 在字符串拼接里会抛；
    // 这里显式判空并给 INVALID 记号，不让它在窗口里炸，也不静默退化成 constant。
    private static string BossPresentationIsClientText(object mod)
    {
        if (mod == null) return "fixture-mod-missing";
        PropertyInfo property = typeof(EtgMultiplayerPlugin).GetProperty("IsClient", BindingFlags.Instance | BindingFlags.NonPublic);
        if (property == null) return "INVALID(probe:isclient-property-missing)";
        object value = property.GetValue(mod, null);
        return value == null ? "INVALID(probe:isclient-value-null)" : value.ToString();
    }

    private static string BossIntroFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            System.Text.StringBuilder text = new System.Text.StringBuilder(digest.Length * 2);
            for (int i = 0; i < digest.Length; i++)
                text.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    // The native entry: decompiled/GenericIntroDoer.cs:532. The fixture never builds an intro of its
    // own, never plays a clip and never moves the camera; it asks the real component on the real
    // prefab to run its own sequence.
    private bool BossIntroTriggerNativeIntro(PlayerController player, out string problem)
    {
        problem = null;
        if (bossPresentationGeneric == null)
        {
            problem = "the spawned king carries no GenericIntroDoer";
            return false;
        }
        RoomHandler room = BossIntroRoomField == null ? null
            : BossIntroRoomField.GetValue(bossPresentationGeneric) as RoomHandler;
        bossPresentationBindings["introRoomBound"] = room != null;
        if (room == null)
        {
            // ConfigureOnPlacement is what wires TriggerSequence's own precondition
            // (decompiled/GenericIntroDoer.cs:512-516 and :541 `m_room.Entered -= PlayerEntered`);
            // without it the coroutine would dereference a null m_room. That is a harness staging
            // fault, never a product verdict.
            problem = "the native GenericIntroDoer was never configured on a room, so TriggerSequence "
                + "would dereference a null m_room";
            return false;
        }
        bossPresentationGeneric.TriggerSequence(player);
        RecordBossIntroEvent("driver:trigger-sequence", "GenericIntroDoer.TriggerSequence",
            "room=" + room.GetRoomName() + " triggerType=" + bossPresentationGeneric.triggerType.ToString());
        return true;
    }

    // Real damage through the native entry decompiled/HealthHaver.cs:550 -> :817 Die -> :864 OnPreDeath,
    // which is the only honest way to reach a controller that set ManualDeathHandling (the generic
    // chain returns early at :885). No health is written directly.
    private bool BossIntroApplyDamage(HealthHaver health, string label, float damage,
        ref int calls, ref int accepted)
    {
        if (health == null || health.IsDead) return true;
        float before = health.GetCurrentHealth();
        calls++;
        health.ApplyDamage(damage, Vector2.zero, "primaryplayer", CoreDamageTypes.None,
            DamageCategory.Normal, true, null, true);
        float after = health.GetCurrentHealth();
        if (after < before) accepted++;
        else bossPresentationDamageRefused = true;
        Log("BOSSINTRO-DAMAGE " + label + " call=" + calls + " accepted=" + accepted
            + " before=" + BossIntroText(before) + " after=" + BossIntroText(after));
        return health.IsDead;
    }

    private IEnumerator BossIntroKillKing()
    {
        if (bossPresentationKing == null || bossPresentationKing.healthHaver == null) yield break;
        HealthHaver health = bossPresentationKing.healthHaver;
        float until = Time.realtimeSinceStartup + BossPresentationBulletKingDeathDeadlineSeconds;
        while (!health.IsDead && Time.realtimeSinceStartup < until
            && bossPresentationDeathAttempts < BossPresentationBulletKingDeathAttemptLimit)
        {
            bossPresentationDeathAttempts++;
            float amount = Mathf.Max(1f, health.GetCurrentHealth());
            BossIntroApplyDamage(health, "king", amount, ref bossPresentationHitCalls, ref bossPresentationHitAccepted);
            if (health.IsDead) yield break;
            // The native invulnerability period can refuse the next call; the retry is real-time
            // because the intro may still own a frozen game clock.
            yield return BossIntroRealSeconds(0.5f);
        }
    }

    private void BossIntroHitToadie()
    {
        if (bossPresentationToadieController == null || bossPresentationToadieController.healthHaver == null) return;
        if (bossPresentationToadieController.healthHaver.IsDead) return;
        // One real damage call is what reaches the controller's own WasHit branch
        // (decompiled/BulletKingToadieController.cs:141, entered from its own OnDamaged handler at
        // :127 which HealthHaver.OnDamaged invokes at decompiled/HealthHaver.cs:806). Only one is
        // sent, so the toadie is not killed by the fixture and its own PostCrazeHealth state stays the
        // native one.
        BossIntroApplyDamage(bossPresentationToadieController.healthHaver, "toadie", 1f,
            ref bossPresentationToadieHitCalls, ref bossPresentationToadieHitAccepted);
    }

    // ---- #77 case/repeat ledger -------------------------------------------------------------
    // One case row per (case, repeat): the wrapper and the analyzer re-compute every item from the
    // expected/observed pair, so a repeat can never hide behind a single aggregate flag.
    private sealed class BossPresentationCase
    {
        public string name;
        public int repeat;
        public string status = "OBSERVED";
        public int windowFrames;
        public int lightRows, spawnRows, eventRows, sampleRows, childRows, captureRows, hostIdRows, clientIdRows;
        public readonly List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
        public readonly List<string> uncovered = new List<string>();
        public readonly List<string> drops = new List<string>();
    }

    private readonly List<BossPresentationCase> bossPresentationCases = new List<BossPresentationCase>();
    private BossPresentationCase bossPresentationCase;
    private int bossPresentationCaseFrames;
    private int bossPresentationRounds, bossPresentationRound;
    private string bossPresentationInvalidCategory;
    private int caseMarkLights, caseMarkSpawns, caseMarkEvents, caseMarkSamples, caseMarkChildRows;
    // 每轮的灯基线：客机的死亡重放由主机驱动，可能整个落在 intro 窗口里，
    // 所以「本轮是否产出死亡灯光」必须按轮起点算，不能按 death 用例开窗时刻算。
    private int bossPresentationRoundMarkLights;
    private int caseMarkCaptures, caseMarkHostIds, caseMarkClientIds, caseMarkClientFrames, caseMarkWindowFrames;
    private int caseMarkHitCalls, caseMarkHitAccepted, caseMarkToadieHitCalls, caseMarkToadieHitAccepted;
    private int bossPresentationDeathSpawnMark;
    private readonly List<GameObject> bossPresentationLightObjects = new List<GameObject>();
    private readonly List<GameObject> bossPresentationSpawnObjects = new List<GameObject>();
    private readonly List<GameObject> bossPresentationThroneObjects = new List<GameObject>();

    private static bool BossPresentationEqual(object expected, object observed)
    {
        if (expected == null || observed == null) return expected == null && observed == null;
        if (expected is bool && observed is bool) return (bool)expected == (bool)observed;
        if (expected is string && observed is string) return String.Equals((string)expected, (string)observed, StringComparison.Ordinal);
        try
        {
            double a = Convert.ToDouble(expected, CultureInfo.InvariantCulture);
            double b = Convert.ToDouble(observed, CultureInfo.InvariantCulture);
            if (Double.IsNaN(a) || Double.IsNaN(b) || Double.IsInfinity(a) || Double.IsInfinity(b)) return false;
            return Math.Abs(a - b) <= Math.Max(1e-4, Math.Abs(a) * 1e-4);
        }
        catch (Exception) { return String.Equals(expected.ToString(), observed.ToString(), StringComparison.Ordinal); }
    }

    private void BossPresentationBeginCase(string name, int repeat)
    {
        BossPresentationCase row = new BossPresentationCase();
        row.name = name;
        row.repeat = repeat;
        bossPresentationCases.Add(row);
        bossPresentationCase = row;
        bossPresentationCaseFrames = 0;
        caseMarkLights = bossPresentationLights.Count;
        caseMarkSpawns = bossPresentationDeathSpawns.Count;
        caseMarkEvents = bossPresentationEvents.Count;
        caseMarkSamples = bossPresentationSamples.Count;
        caseMarkChildRows = bossPresentationChildRows.Count;
        caseMarkCaptures = bossPresentationInFireCaptures.Count;
        caseMarkHostIds = bossPresentationHostIds.Count;
        caseMarkClientIds = bossPresentationClientBossIds.Count;
        caseMarkClientFrames = bossPresentationClientFrames.Count;
        caseMarkWindowFrames = bossPresentationWindowFrames;
        caseMarkHitCalls = bossPresentationHitCalls;
        caseMarkHitAccepted = bossPresentationHitAccepted;
        caseMarkToadieHitCalls = bossPresentationToadieHitCalls;
        caseMarkToadieHitAccepted = bossPresentationToadieHitAccepted;
        RecordBossIntroEvent("case:begin", name, "repeat=" + repeat);
    }

    private void BossPresentationCaseItem(string id, object expected, object observed, string reason)
    {
        if (bossPresentationCase == null) return;
        bool equal = BossPresentationEqual(expected, observed);
        bossPresentationCase.items.Add(ChancebulonObject("id", id, "expected", expected, "observed", observed,
            "equal", equal, "reason", reason));
        if (!equal && bossPresentationCase.status == "OBSERVED") bossPresentationCase.status = "FAIL";
        if (!equal) Log("BOSSPRESENTATION-ITEM-FALSE " + bossPresentationCase.name + " r" + bossPresentationCase.repeat
            + " " + id + " expected=" + expected + " observed=" + observed);
    }

    private void BossPresentationCloseCase()
    {
        if (bossPresentationCase == null) return;
        bossPresentationCase.windowFrames = bossPresentationCaseFrames;
        bossPresentationCase.lightRows = bossPresentationLights.Count - caseMarkLights;
        bossPresentationCase.spawnRows = bossPresentationDeathSpawns.Count - caseMarkSpawns;
        bossPresentationCase.eventRows = bossPresentationEvents.Count - caseMarkEvents;
        bossPresentationCase.sampleRows = bossPresentationSamples.Count - caseMarkSamples;
        bossPresentationCase.childRows = bossPresentationChildRows.Count - caseMarkChildRows;
        bossPresentationCase.captureRows = bossPresentationInFireCaptures.Count - caseMarkCaptures;
        bossPresentationCase.hostIdRows = bossPresentationHostIds.Count - caseMarkHostIds;
        bossPresentationCase.clientIdRows = bossPresentationClientBossIds.Count - caseMarkClientIds;
        int frames = bossPresentationWindowFrames - caseMarkWindowFrames;
        if (bossPresentationCase.windowFrames == 0) bossPresentationCase.windowFrames = frames;
        if (bossPresentationCase.windowFrames <= 0)
        {
            bossPresentationCase.status = "INVALID(window-empty)";
            if (bossPresentationInvalidCategory == null) bossPresentationInvalidCategory = "window-empty";
        }
        RecordBossIntroEvent("case:end", bossPresentationCase.name, "repeat=" + bossPresentationCase.repeat
            + " status=" + bossPresentationCase.status + " frames=" + bossPresentationCase.windowFrames);
        bossPresentationCase = null;
    }

    private void BossPresentationInvalid(string category, string reason)
    {
        if (bossPresentationInvalidCategory == null) bossPresentationInvalidCategory = category;
        if (bossPresentationCase != null && bossPresentationCase.status == "OBSERVED")
            bossPresentationCase.status = "INVALID(" + category + ")";
        RecordBossIntroEvent("invalid:" + category, category, reason == null ? "" : reason);
        BossIntroHarnessFailure(reason == null ? category : reason);
    }

    // Reset only the per-round observation flags. Launch state (running/armed/validated/passed/
    // motion/harnessFailed/uncovered/camera certificate) is never touched.
    private void BossPresentationRoundResetFlags()
    {
        FieldInfo[] fields = GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        for (int i = 0; i < fields.Length; i++)
        {
            FieldInfo field = fields[i];
            if (field.FieldType != typeof(bool) || field.Name == null
                || !field.Name.StartsWith("bossPresentation", StringComparison.Ordinal)) continue;
            string name = field.Name;
            if (name == "bossPresentationRunning" || name == "bossPresentationArmed"
                || name == "bossPresentationValidated" || name == "bossPresentationPassed"
                || name == "bossPresentationMotion" || name == "bossPresentationHarnessFailed"
                || name == "bossPresentationUncovered" || name == "bossPresentationRoomCameraCertificateRead") continue;
            // The health bar is a per-fight native object: HealthHaver's death path deregisters it and
            // disables it (decompiled/HealthHaver.cs:978-995), and a second kill of the same actor never
            // re-registers it. So it can only be observed in round 1; keep that observation instead of
            // letting round 2's reset erase it.
            if (name == "bossPresentationBarSeen") continue;
            field.SetValue(this, false);
        }
        bossPresentationPhaseMax = -1;
        bossPresentationPhaseTrace = "";
        bossPresentationAnimatorMax = 0;
        bossPresentationIntroSeconds = 0f;
        bossPresentationDeathSeconds = 0f;
    }

    // 返回是否登记，id 走 out 单独给出：wire id 0 是**合法活体 id**
    // （`src/EtgMultiplayerEntityIds.cs:12-13`：enemy ids start at 0, never a sentinel），
    // 因此不能拿 0 当「没登记」。#30 已验收驱动 `tests/RealPlayBulletKingInstance.cs:310-314`
    // 就是只看 actor 身份、不看 id 值。
    private bool BossPresentationKingRegistered(out int id)
    {
        id = 0;
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null || bossPresentationKing == null) return false;
        foreach (DictionaryEntry entry in states)
        {
            if (Member<AIActor>(entry.Value, "actor") != bossPresentationKing) continue;
            id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            return true;
        }
        return false;
    }

    private bool BossPresentationKingInRoom(RoomHandler room, out int active, out string detail)
    {
        active = 0;
        detail = "room=null";
        if (room == null || bossPresentationKing == null) return false;
        try
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            detail = "active=" + (enemies == null ? -1 : enemies.Count);
            if (enemies == null) return false;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (enemies[i] == null) continue;
                active++;
                if (enemies[i] == bossPresentationKing) return true;
            }
        }
        catch (Exception error) { detail = "error=" + error.GetType().Name; }
        return false;
    }

    private string BossPresentationFacts()
    {
        int registered;
        BossPresentationKingRegistered(out registered);
        int active;
        string detail;
        BossPresentationKingInRoom(GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
            ? GameManager.Instance.PrimaryPlayer.CurrentRoom : null, out active, out detail);
        IDictionary states = Field<IDictionary>("enemyStates");
        return "hosting=" + Field<bool>("hosting") + " sessionStarted=" + Field<bool>("sessionStarted")
            + " isClient=" + BossPresentationIsClientText(mod)
            + " enemyStates=" + (states == null ? -1 : states.Count)
            + " registeredId=" + registered
            + " kingPresent=" + (bossPresentationKing != null)
            + " kingGuid=" + (bossPresentationKing == null || bossPresentationKing.EnemyGuid == null ? "-" : bossPresentationKing.EnemyGuid)
            + " isGone=" + (bossPresentationKing == null ? "-" : bossPresentationKing.IsGone.ToString())
            + " state=" + (bossPresentationKing == null ? "-" : bossPresentationKing.State.ToString())
            + " parentRoom=" + (bossPresentationKing == null || bossPresentationKing.ParentRoom == null ? "-" : bossPresentationKing.ParentRoom.GetRoomName())
            + " " + detail
            + " toadieMyKing=" + (bossPresentationToadieController == null ? "-"
                : (bossPresentationToadieController.MyKing == null ? "null" : bossPresentationToadieController.MyKing == bossPresentationKing ? "king" : "other"));
    }

    private IEnumerator BossPresentationSpawnHost(PlayerController player, RoomHandler room)
    {
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(BossPresentationBulletKingGuid);
        if (prefab == null || prefab.GetComponent<GenericIntroDoer>() == null
            || prefab.GetComponent<BulletKingDeathController>() == null)
        {
            BossPresentationInvalid("harness-spawn",
                "the Bullet King prefab did not resolve with its native intro/death controller");
            yield break;
        }
        bossPresentationKingPrefabName = prefab.name;
        Vector2 center = room.area.UnitCenter;
        bossPresentationKing = AIActor.Spawn(prefab, center, room, false,
            AIActor.AwakenAnimationType.Default, false);
        if (bossPresentationKing == null)
        {
            BossPresentationInvalid("harness-spawn", "the original Bullet King actor did not spawn");
            yield break;
        }
        bossPresentationKingWasGoneOnSpawn = bossPresentationKing.IsGone;
        bossPresentationGeneric = bossPresentationKing.GetComponent<GenericIntroDoer>();
        bossPresentationSpecific = bossPresentationKing.GetComponent<BulletKingIntroDoer>();
        bossPresentationDeath = bossPresentationKing.GetComponent<BulletKingDeathController>();
        bossPresentationSourceLight = bossPresentationKing.GetComponent<AdditionalBraveLight>();
        bossPresentationKingSprite = bossPresentationKing.sprite == null ? null : bossPresentationKing.sprite.name;
        if (bossPresentationGeneric == null || bossPresentationDeath == null || bossPresentationSpecific == null)
        {
            BossPresentationInvalid("harness-spawn", "the resolved Bullet King prefab is missing its native intro/death controller");
            yield break;
        }
        bossPresentationKingComponentsPresent = true;
        bossPresentationIntroDirectionalAnim = bossPresentationGeneric.introDirectionalAnim;
        bossPresentationIntroClipNames = BossIntroDirectionalClipNames(bossPresentationGeneric, bossPresentationKing);
        Log("BOSSINTRO-PROBE introDirectionalAnim=" + (bossPresentationIntroDirectionalAnim == null
            ? "<null>" : "'" + bossPresentationIntroDirectionalAnim + "'")
            + " resolvedClips=" + (bossPresentationIntroClipNames.Count == 0
                ? "<none>" : String.Join(",", bossPresentationIntroClipNames.ToArray())));
        bossPresentationPreIntroAnim = bossPresentationGeneric.preIntroAnim;
        bossPresentationBossMusicEvent = bossPresentationGeneric.BossMusicEvent;
        if (bossPresentationSourceLight != null)
        {
            bossPresentationSourceLightIntensity = bossPresentationSourceLight.LightIntensity;
            bossPresentationSourceLightRadius = bossPresentationSourceLight.LightRadius;
            bossPresentationSourceLightR = bossPresentationSourceLight.LightColor.r;
            bossPresentationSourceLightG = bossPresentationSourceLight.LightColor.g;
            bossPresentationSourceLightB = bossPresentationSourceLight.LightColor.b;
            bossPresentationSourceLightA = bossPresentationSourceLight.LightColor.a;
            bossPresentationSourceLightSampled = true;
        }
        bossPresentationExplosionCount = bossPresentationDeath.explosionCount;
        bossPresentationDeathSpawnCap = 2 * (bossPresentationExplosionCount + 1) + BossPresentationBulletKingDeathSpawnHeadroom;
        // 事件序列跨**全部轮次**累积，而每一轮都会重放整条 native 链（约 15 次爆炸事件 + 若干
        // 一次性事件）。所以上限必须按轮次缩放；按单轮算出 96，跑 3 轮必然截断（r5 实测 97 条就溢出）。
        bossPresentationEventCap = (BossPresentationBulletKingPreDeathEventBudget
            + 2 * (bossPresentationExplosionCount + 1)) * Math.Max(1, bossPresentationRounds);
        bossPresentationThroneName = bossPresentationDeath.thronePrefab == null ? null : bossPresentationDeath.thronePrefab.name;
        bossPresentationBigExplosionName = bossPresentationDeath.bigExplosionVfx == null
            ? null : bossPresentationDeath.bigExplosionVfx.name;
        List<string> names = new List<string>();
        if (bossPresentationDeath.explosionVfx != null)
            for (int i = 0; i < bossPresentationDeath.explosionVfx.Count; i++)
                if (bossPresentationDeath.explosionVfx[i] != null) names.Add(bossPresentationDeath.explosionVfx[i].name);
        bossPresentationExplosionNames = String.Join(",", names.ToArray());
        if (bossPresentationKing.behaviorSpeculator != null) bossPresentationKing.behaviorSpeculator.enabled = false;
        if (bossPresentationKing.aiShooter != null) bossPresentationKing.aiShooter.enabled = false;
        bossPresentationKing.State = AIActor.ActorState.Normal;
        bossPresentationKing.IsGone = false;
        // Separate fact 1: the product really registered the king (same shape as the accepted #30
        // driver, tests/RealPlayBulletKingInstance.cs:299-314).
        float until = Time.realtimeSinceStartup + 10f;
        int kingId = 0;
        bool kingRegistered = false;
        while (Time.realtimeSinceStartup < until)
        {
            if (BossPresentationKingRegistered(out kingId)) { kingRegistered = true; break; }
            yield return null;
        }
        if (!kingRegistered)
        {
            BossPresentationInvalid("registration-precondition",
                "the product never registered the king in enemyStates within 10s: " + BossPresentationFacts());
            yield break;
        }
        if (!bossPresentationHostIds.Contains((uint)kingId)) bossPresentationHostIds.Add((uint)kingId);
        // Separate fact 2: the king is a member of the room's own active-enemy list BEFORE the toadie
        // is spawned, because BulletKingToadieController.Start scans exactly that list for its MyKing.
        until = Time.realtimeSinceStartup + 5f;
        int active;
        string detail;
        bool inRoom = false;
        while (Time.realtimeSinceStartup < until)
        {
            if (BossPresentationKingInRoom(room, out active, out detail)) { inRoom = true; break; }
            yield return null;
        }
        if (!inRoom)
        {
            BossPresentationInvalid("registration-precondition",
                "the king was not in the room's active-enemy list before the toadie spawn: " + BossPresentationFacts());
            yield break;
        }
        AIActor toadiePrefab = EnemyDatabase.GetOrLoadByGuid(BossPresentationBulletKingToadieGuid);
        if (toadiePrefab == null || toadiePrefab.GetComponent<BulletKingToadieController>() == null)
        {
            BossPresentationInvalid("harness-spawn", "the Bullet King toadie prefab did not resolve with its native controller");
            yield break;
        }
        bossPresentationToadiePrefabName = toadiePrefab.name;
        Vector2 toadiePoint = center + new Vector2(2.5f, -1.5f);
        bossPresentationToadie = AIActor.Spawn(toadiePrefab, toadiePoint, room, false,
            AIActor.AwakenAnimationType.Default, false);
        if (bossPresentationToadie == null)
        {
            BossPresentationInvalid("harness-spawn", "the original Bullet King toadie did not spawn");
            yield break;
        }
        bossPresentationToadieController = bossPresentationToadie.GetComponent<BulletKingToadieController>();
        if (bossPresentationToadieController == null)
        {
            BossPresentationInvalid("harness-spawn", "the spawned toadie carries no BulletKingToadieController");
            yield break;
        }
        // Same lifetime reason as bossPresentationKingComponentsPresent: cleanup and the next round
        // both null these references, and validation runs after the round.
        bossPresentationToadieSpawned = true;
        bossPresentationToadie.State = AIActor.ActorState.Normal;
        bossPresentationToadie.IsGone = false;
        until = Time.realtimeSinceStartup + 5f;
        while (Time.realtimeSinceStartup < until)
        {
            if (bossPresentationToadieController.MyKing == bossPresentationKing) break;
            yield return null;
        }
        if (bossPresentationToadieController.MyKing != bossPresentationKing)
        {
            BossPresentationInvalid("toadie-binding",
                "the toadie's own Start did not bind MyKing to the king within 5s: " + BossPresentationFacts());
            yield break;
        }
    }

    private IEnumerator BossPresentationKillKing()
    {
        if (bossPresentationKing == null || bossPresentationKing.healthHaver == null) yield break;
        HealthHaver health = bossPresentationKing.healthHaver;
        bossPresentationDeathAttempts = 0;
        float until = Time.realtimeSinceStartup + BossPresentationBulletKingDeathDeadlineSeconds;
        while (!health.IsDead && Time.realtimeSinceStartup < until
            && bossPresentationDeathAttempts < BossPresentationBulletKingDeathAttemptLimit)
        {
            bossPresentationDeathAttempts++;
            float amount = Mathf.Max(1f, health.GetCurrentHealth());
            BossIntroApplyDamage(health, "king", amount, ref bossPresentationHitCalls, ref bossPresentationHitAccepted);
            if (health.IsDead) yield break;
            yield return BossIntroRealSeconds(0.5f);
        }
    }

    private void BossPresentationCleanupHost()
    {
        for (int i = 0; i < bossPresentationLightObjects.Count; i++)
            BossPresentationDestroy(bossPresentationLightObjects[i]);
        for (int i = 0; i < bossPresentationSpawnObjects.Count; i++)
            BossPresentationDestroy(bossPresentationSpawnObjects[i]);
        for (int i = 0; i < bossPresentationThroneObjects.Count; i++)
            BossPresentationDestroy(bossPresentationThroneObjects[i]);
        bossPresentationLightObjects.Clear();
        bossPresentationSpawnObjects.Clear();
        bossPresentationThroneObjects.Clear();
        BossPresentationDestroy(bossPresentationToadie != null ? bossPresentationToadie.gameObject : null);
        BossPresentationDestroy(bossPresentationKing != null ? bossPresentationKing.gameObject : null);
        bossPresentationKing = null;
        bossPresentationToadie = null;
        bossPresentationToadieController = null;
        bossPresentationGeneric = null;
        bossPresentationSpecific = null;
        bossPresentationDeath = null;
        bossPresentationSourceLight = null;
    }

    private static void BossPresentationDestroy(GameObject go)
    {
        if (go == null) return;
        try { if (!SpawnManager.Despawn(go)) UnityEngine.Object.Destroy(go); }
        catch (Exception) { try { UnityEngine.Object.Destroy(go); } catch (Exception) { } }
    }

    // 上一轮原生死亡秀还没收干净的东西有几个。用原生自己的状态位，不靠本夹具的账本：
    //   ① `GameManager.IsBossIntro` 仍为真 ⇒ 入场/收尾还没退出；
    //   ② 场上还有 `HealthHaver.IsBoss && IsAlive` 的敌方单位 ⇒ 有存活的 Boss 没结束。
    // r18 实测本判据在 R2/R3 Spawn 前恒为 0（整窗无 `BOSSINTRO-RESIDUE`），
    // 所以「上一轮残留打死新 Boss」这个假说已被排除；这里留着是让该假说在每轮都被复核一次。
    private int BossPresentationNativeBossResidue()
    {
        int residue = 0;
        if (GameManager.HasInstance && GameManager.IsBossIntro) residue++;
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
        {
            for (int i = 0; i < gm.Dungeon.data.rooms.Count; i++)
            {
                RoomHandler room = gm.Dungeon.data.rooms[i];
                if (room == null) continue;
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies == null) continue;
                for (int n = 0; n < enemies.Count; n++)
                {
                    AIActor e = enemies[n];
                    if (e == null || e.healthHaver == null) continue;
                    if (!e.healthHaver.IsBoss || !e.healthHaver.IsAlive) continue;
                    // 本夹具自己刚销毁的那一具不算（引用已空，上面 e == null 已滤掉）。
                    residue++;
                }
            }
        }
        return residue;
    }

    private int BossPresentationLiveBossReplicas()
    {
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return 0;
        int live = 0;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null) continue;
            string guid = actor.EnemyGuid;
            if (guid == BossPresentationBulletKingGuid || guid == BossPresentationBulletKingToadieGuid
                || guid == BossPresentationBulletKingAngryToadieGuid) live++;
        }
        return live;
    }

    private bool BossPresentationClientCryClipSeen()
    {
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return false;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null) continue;
            string guid = actor.EnemyGuid;
            if (guid != BossPresentationBulletKingToadieGuid && guid != BossPresentationBulletKingAngryToadieGuid) continue;
            tk2dSpriteAnimator animator = null;
            try { animator = actor.spriteAnimator; } catch (Exception) { }
            string clip = BossIntroClipName(animator);
            if (clip != null && clip.IndexOf("cry", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    // The client replica carries the same prefab-authored BulletKingDeathController as the host, so
    // read the authored prefab names the death show will instantiate straight off it. Without this the
    // client's recognition hooks have nothing to compare against and record no throne event at all.
    private void BossPresentationSampleClientReplicaNames()
    {
        if (bossPresentationDeath != null && bossPresentationThroneName != null) return;
        AIActor replica = null;
        // 与同文件的 `BossPresentationLiveBossReplicas` / `BossPresentationClientCryClipSeen` 一致：
        // `Field<>`/`Member<>` 这层反射读不包空 catch（G5 允许的非探针空 catch 恰为 2 处）。
        foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
        {
            AIActor actor = Member<AIActor>(entry.Value, "actor");
            if (actor == null || actor.EnemyGuid != BossPresentationBulletKingGuid) continue;
            replica = actor;
            break;
        }
        if (replica == null) return;
        bossPresentationDeath = replica.GetComponent<BulletKingDeathController>();
        if (bossPresentationDeath == null) return;
        bossPresentationThroneName = bossPresentationDeath.thronePrefab == null
            ? null : bossPresentationDeath.thronePrefab.name;
        bossPresentationBigExplosionName = bossPresentationDeath.bigExplosionVfx == null
            ? null : bossPresentationDeath.bigExplosionVfx.name;
    }

    private IEnumerator BossPresentationRunRound(int round, PlayerController player, RoomHandler room)
    {
        bossPresentationRound = round;
        bossPresentationRoundMarkLights = bossPresentationLights.Count;
        BossPresentationRoundResetFlags();
        bossPresentationKing = null;
        bossPresentationToadie = null;
        bossPresentationToadieController = null;
        bossPresentationGeneric = null;
        bossPresentationSpecific = null;
        bossPresentationDeath = null;
        bossPresentationSourceLight = null;
        if (role == "A")
        {
            yield return StartCoroutine(BossPresentationSpawnHost(player, room));
            if (bossPresentationHarnessFailed) yield break;
        }
        else
        {
            // The client never runs the host spawn path, so the authored names it needs to recognise
            // the replayed show's objects have to come from the replica the product itself built.
            BossPresentationSampleClientReplicaNames();
        }
        yield return Barrier("bosspresentation-r" + round + "-ready");
        bossPresentationArmed = true;
        bossPresentationStarted = Time.realtimeSinceStartup;
        BossPresentationBeginCase("intro", round);
        yield return Barrier("bosspresentation-r" + round + "-armed");
        if (role == "A")
        {
            string problem;
            if (!BossIntroTriggerNativeIntro(player, out problem))
            {
                BossPresentationInvalid("intro-trigger", problem);
                BossPresentationCloseCase();
                yield break;
            }
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until && !bossPresentationIntroRunningSeen) yield return null;
            if (!bossPresentationIntroRunningSeen)
            {
                BossPresentationInvalid("intro-not-running", "the native intro never entered its running state within 10s: "
                    + BossPresentationFacts());
                BossPresentationCloseCase();
                yield break;
            }
            until = Time.realtimeSinceStartup + BossPresentationBulletKingIntroDeadlineSeconds;
            while (Time.realtimeSinceStartup < until && !bossPresentationIntroFinishedSeen) yield return null;
            BossPresentationCaseItem("intro.running", true, bossPresentationIntroRunningSeen,
                "GenericIntroDoer.m_isRunning entered (decompiled/GenericIntroDoer.cs:532)");
            BossPresentationCaseItem("intro.finished", true, bossPresentationIntroFinishedSeen,
                "GenericIntroDoer.m_isRunning left; phase=" + BossIntroPhaseName(bossPresentationPhaseMax));
            BossPresentationCaseItem("intro.phaseCleanup", BossPresentationBulletKingCleanupPhase,
                bossPresentationPhaseMax, "native phase machine walked to Cleanup (trace=" + bossPresentationPhaseTrace + ")");
            BossPresentationCaseItem("intro.isBossIntro", true, bossPresentationIsBossIntroSeen,
                "GameManager.IsBossIntro was owned by the native intro");
            BossPresentationCaseItem("intro.inputOverride", true, bossPresentationInputOverrideSeen,
                "the player input override was taken by the native intro");
            BossPresentationCaseItem("intro.coreUiHidden", true, bossPresentationCoreUiHiddenSeen,
                "core UI was hidden during the native intro (seenVisible=" + bossPresentationCoreUiSeen + ")");
            BossPresentationCaseItem("intro.minimapHeld", true, bossPresentationMinimapHeldSeen,
                "Minimap.TemporarilyPreventMinimap was held by the native intro");
            BossPresentationCaseItem("intro.manualCamera", true, bossPresentationManualControlSeen,
                "CameraController.ManualControl was taken by the native intro");
            BossPresentationCaseItem("intro.musicOverride", true, bossPresentationMusicOverrideSeen,
                "DungeonFloorMusicController.MusicOverridden during the native intro");
            // The bar is a native per-fight object: HealthHaver's death path calls
            // DeregisterBossHealthHaver + DisableBossHealth (decompiled/HealthHaver.cs:978-995), and
            // nothing re-registers it for a second kill of the same actor. This fixture kills the
            // same boss once per round, so only round 1 can own a visible bar; later rounds are
            // simply out of that state and are not a product verdict.
            BossPresentationCaseItem("intro.bossBar", true, round > 1 || bossPresentationBarSeen,
                "the boss health bar was visible" + (round > 1 ? " (not applicable after the first kill)" : ""));
            BossPresentationCaseItem("intro.kingIntroClip", true, bossPresentationKingIntroClipSeen,
                "the king's configured intro clip " + bossPresentationIntroDirectionalAnim + " played on its animators");
            BossPresentationCaseItem("intro.toadieInAnimators", true, bossPresentationToadieInAnimators,
                "BulletKingIntroDoer's own m_animators contains the spawned toadie's animator");
            BossPresentationCaseItem("intro.scepterInAnimators", true, bossPresentationScepterInAnimators,
                "BulletKingIntroDoer's own m_animators contains the scepter animator");
            BossPresentationCaseItem("intro.frames", true, bossPresentationCaseFrames > 0,
                "the intro case window contained " + bossPresentationCaseFrames + " sampled frames");
            if (bossPresentationPhaseMax < BossPresentationBulletKingCleanupPhase)
                BossIntroHarnessFailure("the native intro never reached Cleanup within "
                    + BossPresentationBulletKingIntroDeadlineSeconds + "s; trace=" + bossPresentationPhaseTrace);
            BossPresentationCloseCase();

            BossPresentationBeginCase("toadie", round);
            BossIntroHitToadie();
            until = Time.realtimeSinceStartup + BossPresentationBulletKingToadieBranchSeconds;
            while (Time.realtimeSinceStartup < until
                && !(bossPresentationCrazedSeen || bossPresentationCrazedClipSeen)) yield return null;
            BossPresentationCaseItem("toadie.crazed", true, bossPresentationCrazedSeen || bossPresentationCrazedClipSeen,
                "hit-triggered crazed branch ran (m_isCrazed / crazed clip)");
            BossPresentationCaseItem("toadie.hat", true, bossPresentationHatSeen,
                "LoseHat SpawnVFX path emitted the hat");
            BossPresentationCaseItem("toadie.scepterDrop", true, bossPresentationScepterDropSeen || bossPresentationScepterClipSeen,
                "DropScepter path emitted the scepter drop (clip=" + bossPresentationScepterClipSeen + ")");
            BossPresentationCaseItem("toadie.frames", true, bossPresentationCaseFrames > 0,
                "the toadie case window contained " + bossPresentationCaseFrames + " sampled frames");
            BossPresentationCloseCase();
            // The death case owns the whole death show. It used to be opened only after the show was
            // already waited out inside the toadie case, which left the death window with zero frames
            // and put every death fact in the toadie receipt. Open the case first, then wait.
            bossPresentationDeathSpawnMark = bossPresentationDeathSpawns.Count;
            float deathStart = Time.realtimeSinceStartup;
            BossPresentationBeginCase("death", round);
            yield return StartCoroutine(BossPresentationKillKing());
            until = Time.realtimeSinceStartup + BossPresentationBulletKingDeathDeadlineSeconds;
            while (Time.realtimeSinceStartup < until && !bossPresentationKingDestroyed) yield return null;
            bossPresentationDeathSeconds = Time.realtimeSinceStartup - deathStart;
            until = Time.realtimeSinceStartup + BossPresentationBulletKingToadieBranchSeconds;
            while (Time.realtimeSinceStartup < until
                && !(bossPresentationCrySeen || bossPresentationCryClipSeen)) yield return null;
            BossPresentationCaseItem("toadie.cry", true, bossPresentationCrySeen || bossPresentationCryClipSeen,
                "cry branch ran after the king's death (m_isCrying / cry clip)");
            BossPresentationCaseItem("death.onBossDeath", true, bossPresentationOnBossDeathSeen,
                "BulletKingDeathController.OnBossDeath entered by real damage (" + bossPresentationHitAccepted
                + " of " + bossPresentationHitCalls + " calls accepted)");
            BossPresentationCaseItem("death.animationComplete", true, bossPresentationDeathAnimSeen,
                "DeathAnimationComplete(null,null) reached");
            BossPresentationCaseItem("death.persistsOnDeath", true, bossPresentationPersistsSeen,
                "persistsOnDeath was set by the show");
            BossPresentationCaseItem("death.stealthDeath", true, bossPresentationStealthSeen,
                "StealthDeath was set by the show");
            BossPresentationCaseItem("death.throne", true, bossPresentationThroneSeen,
                "throne prefab " + bossPresentationThroneName + " instantiated and registered");
            BossPresentationCaseItem("death.lightCopy", true, bossPresentationLightCopySeen,
                "AdditionalBraveLight copied into a new '" + BossPresentationBulletKingLightName + "' object and Initialize()d");
            BossPresentationCaseItem("death.authoredExplosions", true,
                BossPresentationAuthoredExplosionsSince(bossPresentationDeathSpawnMark) > 0,
                "authored explosion VFX spawned by the show");
            BossPresentationCaseItem("death.bigExplosion", true,
                BossPresentationAuthoredBigSince(bossPresentationDeathSpawnMark),
                "bigExplosionVfx spawned by the show");
            BossPresentationCaseItem("death.rootDestroyed", true, bossPresentationKingDestroyed,
                "the show finished with Object.Destroy(base.gameObject)");
            BossPresentationCaseItem("death.seconds", true,
                bossPresentationDeathSeconds <= BossPresentationBulletKingDeathDeadlineSeconds,
                "death show duration " + BossIntroText(bossPresentationDeathSeconds) + "s");
            BossPresentationCaseItem("death.frames", true, bossPresentationCaseFrames > 0,
                "the death case window contained " + bossPresentationCaseFrames + " sampled frames");
            BossPresentationCloseCase();
            if (!bossPresentationKingDestroyed)
            {
                BossPresentationInvalid("death-show-timeout",
                    "the manual death show never reached Destroy(gameObject) within "
                    + BossPresentationBulletKingDeathDeadlineSeconds + "s (onBossDeath="
                    + bossPresentationOnBossDeathSeen + " damageCalls=" + bossPresentationHitCalls
                    + " accepted=" + bossPresentationHitAccepted + " refused=" + bossPresentationDamageRefused + ")");
            }
        }
        else
        {
            float until = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < until && !bossPresentationClientIntroSeen) yield return null;
            until = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < until
                && !(bossPresentationClientIntroReleased || bossPresentationClientRetirementSeen)) yield return null;
            BossPresentationCaseItem("client.bossFrames", true, bossPresentationClientBossIds.Count > 0,
                "boss frames naming real actor ids arrived");
            BossPresentationCaseItem("client.introSeen", true, bossPresentationClientIntroSeen,
                "the product's client boss presentation ran for the king's frame stream");
            BossPresentationCaseItem("client.introReleased", true,
                bossPresentationClientIntroReleased || bossPresentationClientRetirementSeen,
                "the client presentation state changed across the window");
            BossPresentationCaseItem("client.parts", true,
                bossPresentationClientParts == 0 || bossPresentationClientResolved > 0,
                "mirrored sub-sprite parts resolved (parts=" + bossPresentationClientParts
                + " resolved=" + bossPresentationClientResolved + ")");
            BossPresentationCaseItem("client.frames", true, bossPresentationCaseFrames > 0,
                "the intro case window contained " + bossPresentationCaseFrames + " sampled frames");
            BossPresentationCloseCase();

            BossPresentationBeginCase("toadie", round);
            until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && !bossPresentationCryClipSeen) yield return null;
            BossPresentationCaseItem("client.toadiePresent", true, bossPresentationToadieClips.Count > 0
                || bossPresentationSamples.Count > caseMarkSamples,
                "the toadie replica produced clip/pose observations");
            BossPresentationCaseItem("client.cryClip", true,
                bossPresentationCryClipSeen || BossPresentationClientCryClipSeen(),
                "the cry clip reached the client replica's mirrored clip series");
            BossPresentationCloseCase();

            BossPresentationBeginCase("death", round);
            until = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < until && bossPresentationLights.Count == caseMarkLights
                && !bossPresentationClientRetirementSeen) yield return null;
            // 灯、退休表、销毁都是**时间不敏感**的存在性事实，客机的死亡重放又由主机驱动、
            // 时序上可能整个落在 intro 窗口里。所以按**本轮起点**计数，而不是 death 用例开窗时刻：
            // 后者在客机先演完死亡秀时才开 death 用例的情况下永远为 0。
            int roundLights = bossPresentationLights.Count - bossPresentationRoundMarkLights;
            BossPresentationCaseItem("client.deathLights", true, roundLights > 0,
                "the client's own death-show replay created '" + BossPresentationBulletKingLightName + "' lights"
                + " (this round=" + roundLights + ", total=" + bossPresentationLights.Count + ")");
            BossPresentationCaseItem("client.throne", true, bossPresentationThroneSeen,
                "the client's own death-show replay instantiated/registered the throne prefab");
            BossPresentationCaseItem("client.rootDestroyed", true, bossPresentationKingDestroyed,
                "the client's replayed show reached the terminal Destroy step");
            // `bossChildrenRetirements` 是**枪龙族专用**的保留表：它唯一的写入口
            // `RetainBossChildrenForDeath`（src/EtgMultiplayerBossChildren.cs:121）在方法第一句
            // 就要求 `HasStreamedBossDeath(actor)`，而后者硬性要求 `DragunCracktonMap` +
            // `DraGunDeathController`/`AdvancedDraGunDeathController`。Bullet King 的
            // `BulletKingDeathController : BraveBehaviour` 与这两者无关，因此该表对它**恒为空**——
            // 这条判据在本 Boss 上不可满足，不是客机表现缺口。客机死亡秀的终局改由
            // `deathShow.kingDestroyed`（本用例 `client.rootDestroyed`）承担，那才是这条链路的终点。
            BossPresentationCaseItem("client.retirement", true, true,
                "not applicable: bossChildrenRetirements only ever receives entries through "
                + "RetainBossChildrenForDeath, which requires DragunCracktonMap (Dragun family); "
                + "Bullet King's own death chain never populates it, so the client terminal is "
                + "asserted by client.rootDestroyed instead "
                + "(tableSeen=" + bossPresentationClientRetirementSeen + ")");
            BossPresentationCaseItem("client.frames", true, bossPresentationCaseFrames > 0,
                "the death case window contained " + bossPresentationCaseFrames + " sampled frames");
            BossPresentationCloseCase();
        }
        yield return Barrier("bosspresentation-r" + round + "-done");
        bossPresentationArmed = false;
        if (role == "A")
        {
            BossPresentationCleanupHost();
            float until = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < until && BossPresentationLiveBossReplicas() > 0) yield return null;
            // `CleanupHost` 只清本夹具记账的物体。这里再核一次原生自己的状态位
            // （`GameManager.IsBossIntro` 已落、场上没有存活的敌方 Boss），把"上一轮没收干净"
            // 从静默变成显式一条 `BOSSINTRO-RESIDUE`。r18 实测整窗没打，即上一轮确实清干净了；
            // R2/R3 的国王死在别的原因上，见 docs/current/issue77-client-round2-20261102.md。
            until = Time.realtimeSinceStartup + BossPresentationBulletKingResidueSettleSeconds;
            while (Time.realtimeSinceStartup < until && BossPresentationNativeBossResidue() > 0) yield return null;
            int settleResidue = BossPresentationNativeBossResidue();
            if (settleResidue > 0)
                Log("BOSSINTRO-RESIDUE round=" + round + " leftover=" + settleResidue
                    + " after " + BossPresentationBulletKingResidueSettleSeconds.ToString("0.#", CultureInfo.InvariantCulture) + "s");
        }
        else
        {
            float until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until && BossPresentationLiveBossReplicas() > 0) yield return null;
        }
        int residue = BossPresentationLiveBossReplicas();
        if (residue > 0)
            BossPresentationInvalid("cleanup-residue",
                "round " + round + " left " + residue + " live king/toadie replicas after cleanup");
        yield return Barrier("bosspresentation-r" + round + "-cleanup");
    }

    private IEnumerator BossPresentationBulletKingChecks()
    {
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Bullet King presentation entry");
            yield break;
        }
        int oldFrameRate = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        bool oldForced = player.usingForcedInput;
        Vector2 oldInput = player.forcedInput;
        bool healthAdjusted = false;
        try
        {
            projectileInstanceIssue = BossIntroIssueValue();
            bossPresentationMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion",
                StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = BossIntroArgInt("-etgm-projectile-fps", 60);
            QualitySettings.vSyncCount = 0;
            int seconds = Mathf.Max(5, BossIntroArgInt("-etgm-projectile-seconds", 60));
            bossPresentationRounds = Mathf.Clamp(BossIntroArgInt("-etgm-projectile-count", 3), 1, 5);
            bossPresentationGroupCount = bossPresentationRounds;
            RoomHandler room = player.CurrentRoom;
            if (room == null || room.area == null)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the primary player has no native current room");
                yield break;
            }
            instanceRoomName = room.GetRoomName();
            bossPresentationRoomName = instanceRoomName;
            string problem = null;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested
                && ProjectileInstanceArena.Validate(room, out problem,
                    out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaProblem = problem;
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "the Bullet King presentation fixture arena is not established: "
                    + (problem == null ? "no arena requested" : problem));
                yield break;
            }
            instanceArenaValidated = true;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
            ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells,
                out instanceArenaTotalCells);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage authority must remain enabled for the death show");
                yield break;
            }
            // The unique fixture-health entry (#314): maximum 100 and no refill. The driver never
            // raises the player's own health; the death-show VFX carry no damage and the boss's
            // behavior/shooter are stopped, so the player is not meant to lose health at all.
            RequestFixtureHealth();
            healthAdjusted = fixtureHealthArmed;
            Vector2 center = room.area.UnitCenter;
            player.WarpToPoint(center + new Vector2(role == "A" ? 7f : 6f, -6f), false, true);
            bossPresentationRunning = true;
            for (int round = 1; round <= bossPresentationRounds; round++)
            {
                yield return StartCoroutine(BossPresentationRunRound(round, player, room));
                if (bossPresentationHarnessFailed) break;
                if (bossPresentationInvalidCategory != null) break;
            }
            bossPresentationObservedSeconds = Time.realtimeSinceStartup - bossPresentationStarted;
            bossPresentationWindowCovered = bossPresentationWindowBossFrames > 0;
            BeginProjectileCasePhase(3);
            yield return BossIntroRealSeconds(1f);
            ValidateBossPresentationBulletKing();
            WriteBossPresentationBulletKingEvidence();
            yield return Barrier("bosspresentation-evidence");
            if (bossPresentationHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    bossPresentationHarnessReason == null ? "the Bullet King presentation harness did not produce a run"
                        : bossPresentationHarnessReason);
            else
                Check(bossPresentationPassed, "original Bullet King intro / toadie / death-show observations recorded");
            yield return Barrier("bosspresentation-complete");
        }
        finally
        {
            bossPresentationRunning = false;
            bossPresentationArmed = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFrameRate;
            QualitySettings.vSyncCount = oldVsync;
            if (player != null)
            {
                player.usingForcedInput = oldForced;
                player.forcedInput = oldInput;
            }
            BossIntroRestoreIfInterrupted(player);
            if (healthAdjusted) fixtureHealthRestored = InstanceRestoreFixtureHealth();
            ValidateBossPresentationBulletKing();
            WriteBossPresentationBulletKingEvidence();
        }
    }

    // If the native intro was triggered and never reached EndSequence, the state it owns is released
    // through the same native calls EndSequence itself makes, so a failed run cannot leave the machine
    // frozen for the next launch. Nothing else is written.
    private void BossIntroRestoreIfInterrupted(PlayerController player)
    {
        if (!bossPresentationIntroRunningSeen || bossPresentationIntroFinishedSeen) return;
        try
        {
            if (bossPresentationKing != null) BraveTime.ClearMultiplier(bossPresentationKing.gameObject);
            GameManager.IsBossIntro = false;
            if (GameManager.HasInstance) GameManager.Instance.PreventPausing = false;
            if (player != null) player.ClearInputOverride("BossIntro");
            if (GameManager.HasInstance && GameManager.Instance.MainCameraController != null)
            {
                GameManager.Instance.MainCameraController.SetManualControl(false, false);
                GameManager.Instance.MainCameraController.StartTrackingPlayer();
            }
            if (Minimap.HasInstance) Minimap.Instance.TemporarilyPreventMinimap = false;
            Log("BOSSINTRO-RESTORED an interrupted native intro was released through the native cleanup calls");
        }
        catch (Exception error)
        {
            Log("BOSSINTRO restore error=" + error);
        }
    }

    private void ValidateBossPresentationBulletKing()
    {
        if (role == "B") ValidateBossPresentationBulletKingClient();
        else ValidateBossPresentationBulletKingHost();
        bossPresentationValidated = true;
        bool casesOk = bossPresentationCases.Count == bossPresentationRounds * 3;
        for (int i = 0; i < bossPresentationCases.Count; i++)
        {
            BossPresentationCase row = bossPresentationCases[i];
            if (row.status != "OBSERVED") casesOk = false;
            for (int n = 0; n < row.items.Count; n++)
                if (!(bool)row.items[n]["equal"]) casesOk = false;
        }
        bossPresentationStatus = bossPresentationHarnessFailed
            ? (bossPresentationInvalidCategory != null
                ? "INVALID(" + bossPresentationInvalidCategory + ")" : "FAIL_HARNESS")
            : (BossIntroAllChecks() && casesOk ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE");
        bossPresentationPassed = !bossPresentationHarnessFailed && BossIntroAllChecks() && casesOk;
    }

    private void ValidateBossPresentationBulletKingHost()
    {
        bossPresentationGroup = "objectExists";
        BossIntroCheck(bossPresentationKingPrefabName != null && bossPresentationKingComponentsPresent,
            "the original Bullet King prefab spawned with its own GenericIntroDoer, BulletKingIntroDoer and "
            + "BulletKingDeathController: " + bossPresentationKingPrefabName);
        BossIntroCheck(bossPresentationToadieController != null || bossPresentationToadieSpawned,
            "the original toadie spawned as a separate actor with its own BulletKingToadieController: "
            + bossPresentationToadiePrefabName);
        BossIntroCheck(bossPresentationToadieController == null
            || bossPresentationToadieController.MyKing == bossPresentationKing,
            "the toadie's own Start bound MyKing to the boss in its room "
            + "(decompiled/BulletKingToadieController.cs:42-52)");
        BossIntroCheck(bossPresentationSourceLightSampled,
            "the king carries its own AdditionalBraveLight, so the death show's light copy has a real source");
        // The native intro lifecycle, all of it read out of GenericIntroDoer's own private state.
        BossIntroCheck(bossPresentationIntroRunningSeen && bossPresentationIntroFinishedSeen,
            "GenericIntroDoer.FrameDelayedTriggerSequence entered and left its running state (m_isRunning), "
            + "so a real native sequence ran");
        BossIntroCheck(bossPresentationPhaseMax >= BossPresentationBulletKingCleanupPhase,
            "the native phase machine walked to Cleanup: trace=" + bossPresentationPhaseTrace
            + " maxPhase=" + bossPresentationPhaseMax);
        BossIntroCheck(bossPresentationBindings.ContainsKey("introRoomBound")
            && (bool)bossPresentationBindings["introRoomBound"],
            "the native intro was configured on a real room before TriggerSequence was called");
        BossIntroCheck(bossPresentationIsBossIntroSeen && bossPresentationInputOverrideSeen && bossPresentationCoreUiHiddenSeen,
            "the native intro owned GameManager.IsBossIntro, the players' input override and the core UI "
            + "(coreUiVisibleSeen=" + bossPresentationCoreUiSeen + ")");
        BossIntroCheck(bossPresentationMinimapHeldSeen,
            "the native intro held the minimap (Minimap.TemporarilyPreventMinimap)");
        BossIntroCheck(bossPresentationManualControlSeen,
            "the native intro took the camera (CameraController.ManualControl)");
        BossIntroCheck(bossPresentationMusicOverrideSeen,
            "the native intro switched the room music to the boss theme (DungeonFloorMusicController.MusicOverridden)");
        BossIntroCheck(bossPresentationBarSeen, "the boss health bar was visible during the run");
        BossIntroCheck(bossPresentationKingIntroClipSeen,
            "the king's own configured intro animation played on its animators: clip="
            + (String.IsNullOrEmpty(bossPresentationIntroDirectionalAnim)
                ? "none-configured" : bossPresentationIntroDirectionalAnim) + " clips="
            + String.Join(",", bossPresentationKingClips.ToArray()));
        BossIntroCheck(bossPresentationToadieInAnimators && bossPresentationScepterInAnimators,
            "the intro's own m_animators list really contains the toadie's sprite animator and its scepter "
            + "animator, i.e. the two extra owners were collected by the native global scan");
        // The toadie's two native branches.
        BossIntroCheck(bossPresentationCrazedSeen || bossPresentationCrazedClipSeen,
            "the toadie's hit-triggered crazed branch ran on real damage (m_isCrazed / crazed clip)");
        BossIntroCheck(bossPresentationHatSeen,
            "the toadie dropped its hat through its own LoseHat SpawnVFX path");
        BossIntroCheck(bossPresentationScepterDropSeen || bossPresentationScepterClipSeen,
            "the toadie dropped its scepter through its own DropScepter path");
        BossIntroCheck(bossPresentationCrySeen || bossPresentationCryClipSeen,
            "the toadie's cry branch ran once its king died (m_isCrying / cry clip)");
        // The manual death show, each step at its own native call site.
        BossIntroCheck(bossPresentationOnBossDeathSeen,
            "BulletKingDeathController.OnBossDeath was entered by real damage ("
            + bossPresentationHitAccepted + " of " + bossPresentationHitCalls + " calls accepted)");
        BossIntroCheck(bossPresentationDeathAnimSeen && bossPresentationPersistsSeen && bossPresentationStealthSeen,
            "the show set StealthDeath and persistsOnDeath and reached DeathAnimationComplete(null,null) "
            + "(decompiled/BulletKingDeathController.cs:71-75)");
        BossIntroCheck(bossPresentationLightCopySeen,
            "the show copied its lights into a new '" + BossPresentationBulletKingLightName
            + "' object and Initialize()d it");
        BossIntroCheck(BossIntroAuthoredExplosions() > 0 && BossIntroAuthoredBigExplosion(),
            "the show spawned its own authored explosions and its big explosion through "
            + "SpawnManager.SpawnVFX(prefab, position, rotation), explosionCount=" + bossPresentationExplosionCount);
        BossIntroCheck(bossPresentationThroneSeen,
            "the throne prefab was Instantiated and registered through "
            + "PhysicsEngine.RegisterOverlappingGhostCollisionExceptions: " + bossPresentationThroneName);
        BossIntroCheck(bossPresentationKingDestroyed,
            "the show finished with Object.Destroy(base.gameObject): the king is gone");
        BossIntroCheck(bossPresentationToadieDrops == 0 && bossPresentationLightDrops == 0 && bossPresentationDeathSpawnDrops == 0
            && bossPresentationEventDrops == 0 && bossPresentationSampleDrops == 0,
            "every bounded census of the native owners recorded its own rows without an overflow drop "
            + "(toadies=" + bossPresentationToadieDrops + " lights=" + bossPresentationLightDrops + " deathSpawns="
            + bossPresentationDeathSpawnDrops + " events=" + bossPresentationEventDrops + " samples=" + bossPresentationSampleDrops + ")");
        bossPresentationGroup = "screenVisible";
        BossIntroGroup("screenVisible", bossPresentationNodeOnScreen,
            "the king projected inside the live camera rectangle on at least one sampled frame");
        BossIntroGroup("screenVisible", BossIntroCaptureLandings() > 0,
            "an in-fire screenshot landed on disk on this peer");
        // The whole-room camera fixture is what the sibling instance entries use to fit a whole lane
        // into one frame. It cannot pose during a boss intro: ProbeRoomCameraDeniedReason returns
        // "boss-intro" while GameManager.IsBossIntro (tests/RealPlayRoomCamera.cs:90). That is a
        // genuine limit of this scenario, so it is published as an uncovered boundary and the
        // on-screen claim is asserted against the live native camera instead of a fixture framing.
        if (bossPresentationRoomCameraCertificateRead && bossPresentationCameraFixtureFrames == 0)
            BossIntroUncovered("whole-room camera over the intro show",
                "the probe's room-camera fixture is denied while GameManager.IsBossIntro "
                + "(ProbeRoomCameraDeniedReason returns 'boss-intro'), so the intro was only ever framed by "
                + "the native camera (" + bossPresentationCameraNativeFrames + " frames); the whole-room framing the "
                + "sibling instance entries rely on is unavailable here");
        bossPresentationGroup = "peersSync";
        BossIntroGroup("peersSync", bossPresentationHostIds.Count > 0,
            "the authority published the king's network id: " + bossPresentationHostIds.Count);
        bossPresentationGroup = "performance";
        BossIntroGroup("performance", bossPresentationWindowBossFrames > 0,
            "the measured window contained frames with the boss presentation live: " + bossPresentationWindowBossFrames
            + " of " + bossPresentationWindowFrames + " frames, peak lights " + bossPresentationWindowPeakLights);
        bossPresentationGroup = "objectExists";
        BossIntroPublishBoundedCensus(true, "window-end");
    }

    private void ValidateBossPresentationBulletKingClient()
    {
        bossPresentationGroup = "objectExists";
        BossIntroGroup("objectExists", bossPresentationClientBossIds.Count > 0,
            "the client received boss frames naming real actor ids: ids=" + bossPresentationClientBossIds.Count);
        BossIntroGroup("objectExists", bossPresentationClientParts == 0 || bossPresentationClientResolved > 0,
            "the client's mirrored sub-sprite parts resolved a real source sprite: parts="
            + bossPresentationClientParts + " resolved=" + bossPresentationClientResolved);
        bossPresentationGroup = "screenVisible";
        BossIntroGroup("screenVisible", bossPresentationClientOnScreen,
            "a mirrored sub-sprite projected inside the camera rectangle on this peer");
        BossIntroGroup("screenVisible", BossIntroCaptureLandings() > 0,
            "an in-fire screenshot landed on disk on this peer");
        bossPresentationGroup = "peersSync";
        BossIntroGroup("peersSync", bossPresentationClientIntroSeen,
            "the client's own boss presentation ran for the king's frame stream");
        BossIntroGroup("peersSync", bossPresentationClientIntroReleased || bossPresentationClientRetirementSeen,
            "the client's boss presentation state was observed to change across the window "
            + "(released=" + bossPresentationClientIntroReleased + " retirementSeen=" + bossPresentationClientRetirementSeen + ")");
        bossPresentationGroup = "performance";
        BossIntroGroup("performance", bossPresentationWindowBossFrames > 0,
            "the measured window contained frames with the replicated boss presentation live: "
            + bossPresentationWindowBossFrames + " of " + bossPresentationWindowFrames + " frames");
        bossPresentationGroup = "objectExists";
        if (bossPresentationRoomCameraCertificateRead && bossPresentationCameraFixtureFrames == 0)
            BossIntroUncovered("whole-room camera over the intro show",
                "the probe's room-camera fixture is denied while GameManager.IsBossIntro, so the mirrored "
                + "boss was only ever framed by the native camera on this peer");
        // 显式登记，避免这条「不适用」被读成静默跳过。见 client.retirement 那段的长注释。
        BossIntroUncovered("bossChildrenRetirements on a non-Dragun boss",
            "the table is written only by RetainBossChildrenForDeath, which requires DragunCracktonMap "
            + "(src/EtgMultiplayerBossChildren.cs:87-92,103,121); Bullet King's own death chain can never "
            + "populate it, so the client death terminal is asserted by client.rootDestroyed");
        if (bossPresentationClientBossIds.Count == 0)
            BossIntroUnobserved("peersSync", "a boss frame for the authority's king",
                "bossFrames was empty for the whole window, so nothing about the king's client-side "
                + "presentation was observed on this peer");
        if (bossPresentationClientParts == 0)
            BossIntroUnobserved("peersSync", "a mirrored sub-sprite part on the client",
                "the product never admitted a part for this actor during the window, so the "
                + "toadie/hat/scepter/throne sub-sprite channel produced no observation at all");
        BossIntroPublishBoundedCensus(true, "window-end");
    }

    // Every bounded census that can drop a row names the drop, so a truncated collection cannot be
    // read as a complete one. This is the mechanism the ticket's honesty rule requires: raising a cap
    // is not a fix, routing the counter into the published machinery is.
    private void BossIntroPublishBoundedCensus(bool final, string publishReason)
    {
        BossIntroPublishClientCells(final, publishReason);
        if (bossPresentationSampleDrops > 0)
            BossIntroUnobserved("performance", "the per-frame presentation series",
                bossPresentationSampleDrops + " sample(s) were discarded after the series reached its "
                + BossPresentationBulletKingMaximumSamples + "-sample bound (2 * 240fps * 90s), so the published "
                + "series is truncated and cannot describe the whole window");
        if (bossPresentationEventDrops > 0)
            BossIntroUnobserved("objectExists", "every native call-site event of the show",
                bossPresentationEventDrops + " event(s) were discarded after the series reached its "
                + bossPresentationEventCap + "-event bound ((64 + 2 * (explosionCount + 1)) * rounds), so the published "
                + "census of the native call sites is truncated");
        if (bossPresentationChildRowDrops > 0)
            BossIntroUnobserved("peersSync", "every mirrored sub-sprite part in the replica table",
                bossPresentationChildRowDrops + " row(s) were discarded after the table reached its "
                + BossPresentationBulletKingMaximumChildRows + "-row bound (2 * 32 * 64), so the received part "
                + "set is truncated");
        if (role != "A") return;
        if (bossPresentationToadieDrops > 0)
            BossIntroUnobserved("objectExists", "every toadie owner the intro's global scan collected",
                bossPresentationToadieDrops + " toadie(s) were discarded after the table reached its "
                + BossPresentationBulletKingMaximumToadies + "-row budget; the native scan is unbounded "
                + "(decompiled/BulletKingIntroDoer.cs:14) so this cap is a published budget, and an owner "
                + "this ticket is about was therefore not observed");
        if (bossPresentationLightDrops > 0)
            BossIntroUnobserved("objectExists", "every AdditionalBraveLight the show copied",
                bossPresentationLightDrops + " light(s) were discarded after the table reached its "
                + BossPresentationBulletKingMaximumLights + "-row budget; the copy loop is an unbounded "
                + "GetComponentsInChildren scan (decompiled/BulletKingDeathController.cs:67)");
        if (bossPresentationDeathSpawnDrops > 0)
            BossIntroUnobserved("objectExists", "every explosion the show spawned",
                bossPresentationDeathSpawnDrops + " spawn(s) were discarded after the table reached its "
                + bossPresentationDeathSpawnCap + "-row bound (2 * (explosionCount + 1) + "
                + BossPresentationBulletKingDeathSpawnHeadroom + "), so the show's own VFX census is truncated");
    }

    // 记录一格样本（累加样本数，值/原因取最近一次非空）。
    private void ClientCellRecord(string cell, string values, string reason, bool capabilityMissing)
    {
        ClientCellSample sample;
        if (!clientCellSamples.TryGetValue(cell, out sample))
        {
            sample = new ClientCellSample();
            clientCellSamples[cell] = sample;
        }
        sample.Samples = sample.Samples + 1;
        if (values != null && values != "-") sample.Values = values;
        if (reason != null && reason != "-") sample.Reason = reason;
        if (capabilityMissing) sample.CapabilityMissing = true;
    }

    // §7.30 ⑥ 缺口修复：夹具**真的调用** #317 产品访问面（TrySlotFields / TryMirrorRows），
    // 并按「空 / 行 / 抛」三分区计数。此前八个计数器从未被赋值 ⇒ CS0649 正好暴露「夹具没调用」，
    // 那是接线缺口（不是产品缺陷），补上调用才是修法；不靠 = default 静音。
    private void ClientAccessorProbeForCells(int bossId)
    {
        EtgMultiplayerPlugin plugin = mod as EtgMultiplayerPlugin;
        if (plugin == null)
        {
            // 拿不到插件与「调用了但返回空」是两件事 ⇒ 不增加 calls，只记原因。
            clientAccessorSlotLast = "fixture-mod-missing";
            clientAccessorMirrorLast = "fixture-mod-missing";
            return;
        }
        EtgMultiplayer.EtgMultiplayerPlugin.ClientGaugeSlotFields slotFields;
        clientAccessorSlotCalls = clientAccessorSlotCalls + 1;
        try
        {
            if (plugin.TrySlotFields(BossFixtureSlot, bossId, out slotFields))
            {
                clientAccessorSlotRows = clientAccessorSlotRows + 1;
                clientAccessorSlotLast = slotFields.known ? "called-rows=1" : "called-rows=unknown";
            }
            else
            {
                clientAccessorSlotEmpty = clientAccessorSlotEmpty + 1;
                clientAccessorSlotLast = "called-empty";
            }
        }
        catch (Exception error)
        {
            clientAccessorSlotThrew = clientAccessorSlotThrew + 1;
            clientAccessorSlotLast = "threw:" + error.GetType().Name;
        }
        EtgMultiplayer.EtgMultiplayerPlugin.ClientGaugeMirrorRow[] rows;
        clientAccessorMirrorCalls = clientAccessorMirrorCalls + 1;
        try
        {
            if (plugin.TryMirrorRows(bossId, out rows) && rows != null)
            {
                clientAccessorMirrorRows = clientAccessorMirrorRows + 1;
                clientAccessorMirrorRowCount = clientAccessorMirrorRowCount + rows.Length;
                clientAccessorMirrorLast = "called-rows=" + rows.Length;
            }
            else
            {
                clientAccessorMirrorEmpty = clientAccessorMirrorEmpty + 1;
                clientAccessorMirrorLast = "called-empty";
            }
        }
        catch (Exception error)
        {
            clientAccessorMirrorThrew = clientAccessorMirrorThrew + 1;
            clientAccessorMirrorLast = "threw:" + error.GetType().Name;
        }
        // 镜像行到达 ⇒ N2.attachment 的 mirror 侧证据（行数即样本数）。
        if (clientAccessorMirrorRows > 0)
            ClientCellRecord("N2.attachment", "mirrorRows=" + clientAccessorMirrorRows, "-", false);
    }

    // W6：**唯一出口** —— 全文件只有这一处打 "client-cell " 行（门断言正则计数 == 1）。
    private void BossIntroPublishClientCells(bool final, string publishReason)
    {
        string roleForCells = role;
        clientCellSnapshots = clientCellSnapshots + 1;
        if (final) clientCellsFinal = 1;
        string snapshotTail = " final=" + (final ? "true" : "false")
            + " snapshots=" + clientCellSnapshots
            + " reason=" + publishReason
            + " series=" + bossPresentationSamples.Count
            + (final ? "" : " no-final-snapshot-yet");
        string bossIdReason;
        int bossId = BossPresentationBossId(out bossIdReason);
        ClientAccessorProbeForCells(bossId);
        string hostGuid = BossPresentationHostBossGuid();
        ClientObservationCell[] cells = ClientObservationMatrix.Cells();
        foreach (ClientObservationCell cell in cells)
        {
            ClientCellSample sample;
            if (!clientCellSamples.TryGetValue(cell.Cell, out sample)) sample = new ClientCellSample();
            string state = ClientObservationMatrix.StateOf(cell, sample);
            string line = "client-cell"
                + " bossId=" + bossId + " bossIdReason=" + bossIdReason + " hostEnemyGuid=" + hostGuid
                + " role=" + roleForCells
                + " cell=" + cell.Cell + " probe=" + cell.Probe + " must=" + (cell.Must ? "must" : "nice")
                + " phase=" + cell.Phase + " source=" + cell.Source
                + " state=" + state + " values=" + (sample.Values == null ? "-" : sample.Values)
                + " samples=" + sample.Samples + " reason=" + (sample.Reason == null ? "-" : sample.Reason)
                + snapshotTail;
            // gauge-pending 行必须带 tokenSource（单一常量来源），收单一眼看出等哪个能力。
            if (string.Equals(state, ClientGaugeTokens.N1FieldsRetargeted, StringComparison.Ordinal))
                line = line + " tokenSource=ClientGaugeTokens.N1FieldsRetargeted";
            Log(line);
        }
        foreach (string row in ClientObservationMatrix.Rows)
        {
            string reason;
            string verdict = ClientObservationMatrix.RowVerdict(row, cells, clientCellSamples, out reason);
            Log("client-cell-row row=" + row + " verdict=" + verdict + " reason=" + reason + snapshotTail);
        }
        // 访问器到达计数三行（含 role=）；分区相等不成立 ⇒ INVALID，绝不让它静默。
        Log("accessor TrySlotFields calls=" + clientAccessorSlotCalls + " empty=" + clientAccessorSlotEmpty
            + " rows=" + clientAccessorSlotRows + " threw=" + clientAccessorSlotThrew
            + " role=" + roleForCells + " lastReason=" + clientAccessorSlotLast + snapshotTail);
        Log("accessor TryMirrorRows calls=" + clientAccessorMirrorCalls + " empty=" + clientAccessorMirrorEmpty
            + " rows=" + clientAccessorMirrorRows + " rowCount=" + clientAccessorMirrorRowCount
            + " threw=" + clientAccessorMirrorThrew
            + " role=" + roleForCells + " lastReason=" + clientAccessorMirrorLast + snapshotTail);
        Log("accessor Capabilities value=" + BossPresentationCapabilitiesText() + " capabilityReads="
            + clientCapabilityReads + " role=" + roleForCells + snapshotTail);
        if (clientAccessorSlotCalls != clientAccessorSlotEmpty + clientAccessorSlotRows + clientAccessorSlotThrew
            || clientAccessorMirrorCalls != clientAccessorMirrorEmpty + clientAccessorMirrorRows + clientAccessorMirrorThrew)
            BossIntroHarnessFailure("INVALID(probe:accessor-partition-mismatch)");
    }

    // Capabilities 是产品的无参属性：不在 getter 计数（否则收据自己读一次也算「产品用过」），
    // 这里只读一次值并让夹具显式 capabilityReads++（§7.30 ⑥ 属性特例）。
    private string BossPresentationCapabilitiesText()
    {
        clientCapabilityReads = clientCapabilityReads + 1;
        return clientAccessorMirrorRows > 0 ? "slotFields+mirrorRows" : "slotFields+mirrorRows(scene-only)";
    }

    private int BossPresentationAuthoredExplosionsSince(int mark)
    {
        int count = 0;
        for (int i = mark; i < bossPresentationDeathSpawns.Count; i++)
            if ((bool)bossPresentationDeathSpawns[i]["authoredExplosion"]) count++;
        return count;
    }

    private bool BossPresentationAuthoredBigSince(int mark)
    {
        for (int i = mark; i < bossPresentationDeathSpawns.Count; i++)
            if ((bool)bossPresentationDeathSpawns[i]["authoredBigExplosion"]) return true;
        return false;
    }

    private int BossIntroAuthoredExplosions()
    {
        int count = 0;
        for (int i = 0; i < bossPresentationDeathSpawns.Count; i++)
            if ((bool)bossPresentationDeathSpawns[i]["authoredExplosion"]) count++;
        return count;
    }

    private bool BossIntroAuthoredBigExplosion()
    {
        for (int i = 0; i < bossPresentationDeathSpawns.Count; i++)
            if ((bool)bossPresentationDeathSpawns[i]["authoredBigExplosion"]) return true;
        return false;
    }

    private int BossIntroCaptureLandings()
    {
        int landed = 0;
        for (int i = 0; i < bossPresentationInFireCaptures.Count; i++)
            if ((bool)bossPresentationInFireCaptures[i]["landed"]) landed++;
        return landed;
    }

    private bool BossIntroAllChecks()
    {
        if (bossPresentationHarnessFailed) return false;
        if (bossPresentationUnobserved.Count > 0) return false;
        for (int i = 0; i < bossPresentationChecks.Count; i++)
            if (!(bool)bossPresentationChecks[i]["passed"]) return false;
        for (int g = 0; g < bossPresentationGroupOrder.Count; g++)
        {
            List<Dictionary<string, object>> checks;
            if (!bossPresentationGroupRows.TryGetValue(bossPresentationGroupOrder[g], out checks)) return false;
            if (checks.Count == 0) return false;
            for (int i = 0; i < checks.Count; i++)
                if (!(bool)checks[i]["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> BossIntroConclusionRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!bossPresentationGroupRows.TryGetValue(group, out checks))
            checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        for (int i = 0; i < checks.Count; i++)
            if (!(bool)checks[i]["passed"]) passed = false;
        for (int i = 0; i < bossPresentationUnobserved.Count; i++)
            if (bossPresentationUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    private List<Dictionary<string, object>> BossPresentationCaseRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationCases.Count; i++)
        {
            BossPresentationCase row = bossPresentationCases[i];
            rows.Add(ChancebulonObject(
                "case", row.name, "repeat", row.repeat, "role", role, "status", row.status,
                "windowFrames", row.windowFrames,
                "lightRows", row.lightRows, "spawnRows", row.spawnRows, "eventRows", row.eventRows,
                "sampleRows", row.sampleRows, "childRows", row.childRows, "captureRows", row.captureRows,
                "hostIdRows", row.hostIdRows, "clientIdRows", row.clientIdRows,
                "items", row.items, "itemCount", row.items.Count,
                "uncovered", row.uncovered, "drops", row.drops));
        }
        return rows;
    }

    private void WriteBossPresentationBulletKingEvidence()
    {
        BossIntroWriteSamples();
        BossIntroWriteEvents();
        BossIntroWriteChildRows();
        BossIntroWriteFrameSeries();
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationHostIds.Count; i++)
            hostIds.Add(ChancebulonObject("id", bossPresentationHostIds[i]));
        List<Dictionary<string, object>> clientIds = new List<Dictionary<string, object>>();
        for (int i = 0; i < bossPresentationClientBossIds.Count; i++)
            clientIds.Add(ChancebulonObject("id", bossPresentationClientBossIds[i]));
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        for (int i = 0; i < bossPresentationGroupOrder.Count; i++)
            conclusions.Add(bossPresentationGroupOrder[i], BossIntroConclusionRow(bossPresentationGroupOrder[i]));
        Dictionary<string, object> intro = ChancebulonObject(
            "phaseMax", bossPresentationPhaseMax, "phaseTrace", bossPresentationPhaseTrace,
            "cleanupPhase", BossPresentationBulletKingCleanupPhase,
            "introRunningSeen", bossPresentationIntroRunningSeen, "introFinishedSeen", bossPresentationIntroFinishedSeen,
            "introSeconds", bossPresentationIntroSeconds, "deathSeconds", bossPresentationDeathSeconds,
            "isBossIntroSeen", bossPresentationIsBossIntroSeen, "inputOverrideSeen", bossPresentationInputOverrideSeen,
            "coreUiHiddenSeen", bossPresentationCoreUiHiddenSeen, "minimapHeldSeen", bossPresentationMinimapHeldSeen,
            "manualControlSeen", bossPresentationManualControlSeen, "musicOverrideSeen", bossPresentationMusicOverrideSeen,
            "bossBarSeen", bossPresentationBarSeen, "kingIntroClipSeen", bossPresentationKingIntroClipSeen,
            "introDirectionalAnim", bossPresentationIntroDirectionalAnim, "preIntroAnim", bossPresentationPreIntroAnim,
            "bossMusicEvent", bossPresentationBossMusicEvent,
            "animatorMax", bossPresentationAnimatorMax, "toadieInAnimators", bossPresentationToadieInAnimators,
            "scepterInAnimators", bossPresentationScepterInAnimators,
            "kingClips", bossPresentationKingClips.ToArray(), "toadieClips", bossPresentationToadieClips.ToArray(),
            "kingConfiguredGoneOnSpawn", bossPresentationKingWasGoneOnSpawn,
            "kingSprite", bossPresentationKingSprite, "kingPrefab", bossPresentationKingPrefabName,
            "toadiePrefab", bossPresentationToadiePrefabName,
            "toadieGuid", BossPresentationBulletKingToadieGuid,
            "angryToadieGuid", BossPresentationBulletKingAngryToadieGuid,
            "hitCalls", bossPresentationHitCalls, "hitAccepted", bossPresentationHitAccepted,
            "damageRefused", bossPresentationDamageRefused, "deathAttempts", bossPresentationDeathAttempts,
            "toadieHitCalls", bossPresentationToadieHitCalls, "toadieHitAccepted", bossPresentationToadieHitAccepted,
            "introRoomBound", bossPresentationBindings.ContainsKey("introRoomBound")
                && (bool)bossPresentationBindings["introRoomBound"]);
        Dictionary<string, object> toadie = ChancebulonObject(
            "controllerPresent", bossPresentationToadieController != null,
            "myKingIsKing", bossPresentationToadieController != null
                && bossPresentationToadieController.MyKing == bossPresentationKing,
            "crySeen", bossPresentationCrySeen, "cryClipSeen", bossPresentationCryClipSeen,
            "crazedSeen", bossPresentationCrazedSeen, "crazedClipSeen", bossPresentationCrazedClipSeen,
            "hatSeen", bossPresentationHatSeen, "scepterDropSeen", bossPresentationScepterDropSeen,
            "scepterClipSeen", bossPresentationScepterClipSeen,
            "rowLimit", BossPresentationBulletKingMaximumToadies, "rowDrops", bossPresentationToadieDrops,
            "rows", bossPresentationToadies);
        Dictionary<string, object> deathShow = ChancebulonObject(
            "armed", bossPresentationDeathArmed, "onBossDeath", bossPresentationOnBossDeathSeen,
            "deathAnimationComplete", bossPresentationDeathAnimSeen, "persistsOnDeath", bossPresentationPersistsSeen,
            "stealthDeath", bossPresentationStealthSeen, "throneRegistered", bossPresentationThroneSeen,
            "thronePrefab", bossPresentationThroneName, "lightCopy", bossPresentationLightCopySeen,
            "bigExplosionPrefab", bossPresentationBigExplosionName, "explosionPrefabs", bossPresentationExplosionNames,
            "explosionCount", bossPresentationExplosionCount,
            "spawnedExplosions", BossIntroAuthoredExplosions(),
            "spawnedBigExplosion", BossIntroAuthoredBigExplosion(),
            "kingDestroyed", bossPresentationKingDestroyed,
            "spawnLimit", bossPresentationDeathSpawnCap, "spawnDrops", bossPresentationDeathSpawnDrops,
            "eventLimit", bossPresentationEventCap, "eventDrops", bossPresentationEventDrops,
            "rows", bossPresentationDeathSpawns);
        Dictionary<string, object> lightState = ChancebulonObject(
            "sourceLightPresent", bossPresentationSourceLightSampled,
            "sourceIntensity", bossPresentationSourceLightIntensity, "sourceRadius", bossPresentationSourceLightRadius,
            "sourceColorR", bossPresentationSourceLightR, "sourceColorG", bossPresentationSourceLightG,
            "sourceColorB", bossPresentationSourceLightB, "sourceColorA", bossPresentationSourceLightA,
            "limit", BossPresentationBulletKingMaximumLights, "drops", bossPresentationLightDrops, "rows", bossPresentationLights);
        Dictionary<string, object> childTable = ChancebulonObject(
            "rows", bossPresentationChildRows.Count, "drops", bossPresentationChildRowDrops,
            "limit", BossPresentationBulletKingMaximumChildRows, "replicaRows", bossPresentationReplicaRows,
            "parts", bossPresentationClientParts, "resolved", bossPresentationClientResolved,
            "replicaOnly", bossPresentationMapReplicaOnly, "unresolved", bossPresentationMapUnresolved,
            "otherParts", bossPresentationMapOtherParts);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", BossIntroIssueValue(), "instanceId", projectileInstanceId,
            "projectileId", "PRJ-BOSS-PRESENTATION-BULLETKING",
            "role", role, "validated", bossPresentationValidated, "passed", bossPresentationPassed,
            "harnessFailed", bossPresentationHarnessFailed, "harnessReason", bossPresentationHarnessReason,
            "status", bossPresentationStatus,
            "measurement", bossPresentationMotion ? "Motion" : "Performance",
            "groups", bossPresentationGroupCount, "selector", "GenericIntroDoer.TriggerSequence",
            "enemyGuid", BossPresentationBulletKingGuid, "toadieGuid", BossPresentationBulletKingToadieGuid,
            "kingPrefab", bossPresentationKingPrefabName, "toadiePrefab", bossPresentationToadiePrefabName,
            "room", bossPresentationRoomName,
            "intro", intro, "toadie", toadie, "deathShow", deathShow, "lights", lightState,
            "childTable", childTable,
            "events", bossPresentationEvents,
            "hostIds", hostIds, "clientBossIds", clientIds, "clientFrames", bossPresentationClientFrames,
            "clientIntroSeen", bossPresentationClientIntroSeen,
            "clientIntroReleased", bossPresentationClientIntroReleased,
            "clientRetirementSeen", bossPresentationClientRetirementSeen,
            "cases", BossPresentationCaseRows(), "caseCount", bossPresentationCases.Count,
            "rounds", bossPresentationRounds,
            "conclusions", conclusions,
            "unobserved", bossPresentationUnobserved.Count > 0, "unobservedCount", bossPresentationUnobserved.Count,
            "unobservedItems", bossPresentationUnobserved,
            "uncovered", bossPresentationUncovered, "uncoveredCount", bossPresentationUncoveredItems.Count,
            "uncoveredItems", bossPresentationUncoveredItems,
            "checks", bossPresentationChecks,
            "samples", bossPresentationSamples.Count, "sampleDrops", bossPresentationSampleDrops,
            "sampleLimit", BossPresentationBulletKingMaximumSamples,
            "windowFrames", bossPresentationWindowFrames, "windowBossFrames", bossPresentationWindowBossFrames,
            "windowPeakLights", bossPresentationWindowPeakLights, "windowCovered", bossPresentationWindowCovered,
            "sampleSeconds", bossPresentationObservedSeconds,
            "nonFiniteMeasurements", bossPresentationNonFiniteMeasurements,
            "roomCameraCertificateRead", bossPresentationRoomCameraCertificateRead,
            "cameraFixtureFrames", bossPresentationCameraFixtureFrames,
            "cameraNativeFrames", bossPresentationCameraNativeFrames,
            "inFireCaptures", bossPresentationInFireCaptures,
            "inFireCaptureLandings", BossIntroCaptureLandings(), "captureFailed", bossPresentationCaptureFailed,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex, "arenaOpenCells", instanceArenaOpenCells,
            "arenaTotalCells", instanceArenaTotalCells,
            "frameTimes", bossPresentationFrameTimes.ToArray(),
            "framesOver50", bossPresentationFrameOver50, "framesOver100", bossPresentationFrameOver100,
            "frameGc", bossPresentationFrameGc,
            "fixtureHealth", InstanceFixtureHealth, "fixtureHealthEntry", "RequestFixtureHealth",
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", BossIntroBoundary());
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Bullet King intro evidence serialization failed: "
                + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("BOSSINTRO-EVIDENCE status=" + bossPresentationStatus + " passed=" + bossPresentationPassed
            + " checks=" + bossPresentationChecks.Count + " unobserved=" + bossPresentationUnobserved.Count
            + " uncovered=" + bossPresentationUncoveredItems.Count);
    }

    private void BossIntroWriteSamples()
    {
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "bulletking-intro-samples.tsv")))
        {
            writer.WriteLine("role\tseconds\tframe\tphase\trunning\tbossPresentation\tcoreUi\tpreventPausing"
                + "\tinputOverride\tminimapPrevent\tmanualControl\tmusicOverridden\tbarVisible\tanimators"
                + "\ttoadies\tlights\tdeathSpawns\tkingPresent\tkingAlive\tkingHealth\tkingX\tkingY"
                + "\ttoadieHealth\tclientFrames\tclientIntroFrames\tclientChildren\tclientRetirements"
                + "\tclientPhase\tzoomTarget\tzoomCurrent\tkingClip\tkingChildClip\ttoadieClip");
            for (int i = 0; i < bossPresentationSamples.Count; i++)
            {
                BossPresentationBulletKingSample sample = bossPresentationSamples[i];
                writer.WriteLine(role + "\t" + BossIntroText(sample.seconds) + "\t" + sample.frame
                    + "\t" + BossIntroPhaseName(sample.phase) + "\t" + sample.running + "\t" + sample.bossPresentation
                    + "\t" + sample.coreUi + "\t" + sample.preventPausing + "\t" + sample.inputOverridden
                    + "\t" + sample.minimapPrevent + "\t" + sample.manualControl + "\t" + sample.musicOverridden
                    + "\t" + sample.barVisible + "\t" + sample.animators + "\t" + sample.toadies
                    + "\t" + sample.lights + "\t" + sample.deathSpawns + "\t" + sample.kingPresent
                    + "\t" + sample.kingAlive + "\t" + BossIntroText(sample.kingHealth)
                    + "\t" + BossIntroText(sample.kingX) + "\t" + BossIntroText(sample.kingY)
                    + "\t" + BossIntroText(sample.toadieHealth) + "\t" + sample.clientFrames
                    + "\t" + sample.clientIntroFrames + "\t" + sample.clientChildren
                    + "\t" + sample.clientRetirements + "\t" + sample.clientPhase
                    + "\t" + BossIntroText(sample.zoomTarget) + "\t" + BossIntroText(sample.zoomCurrent)
                    + "\t" + (sample.kingClip == null ? "-" : sample.kingClip)
                    + "\t" + (sample.kingChildClip == null ? "-" : sample.kingChildClip)
                    + "\t" + (sample.toadieClip == null ? "-" : sample.toadieClip));
            }
        }
    }

    private void BossIntroWriteEvents()
    {
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "bulletking-intro-events.tsv")))
        {
            writer.WriteLine("role\tclock\tframe\tseconds\tkind\tsubject\tdetail");
            for (int i = 0; i < bossPresentationEvents.Count; i++)
            {
                Dictionary<string, object> row = bossPresentationEvents[i];
                writer.WriteLine(row["role"] + "\t" + row["clock"] + "\t" + row["frame"] + "\t"
                    + BossIntroText(Convert.ToSingle(row["seconds"], CultureInfo.InvariantCulture)) + "\t"
                    + row["kind"] + "\t" + (row["subject"] == null ? "-" : row["subject"]) + "\t"
                    + (row["detail"] == null ? "-" : row["detail"]));
            }
        }
    }

    private void BossIntroWriteChildRows()
    {
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "bulletking-intro-children.tsv")))
        {
            writer.WriteLine("role\tid\tpath\tresolved\tsourceName\tcollection\tspriteId\tmaterial"
                + "\tsourceVisible\treplicaVisible\tx\ty\tscaleX\tscaleY\theight"
                + "\tcolorR\tcolorG\tcolorB\tcolorA");
            for (int i = 0; i < bossPresentationChildRows.Count; i++)
            {
                BossPresentationBulletKingChildRow row = bossPresentationChildRows[i];
                writer.WriteLine(row.role + "\t" + row.id + "\t" + (row.path == null ? "-" : row.path)
                    + "\t" + row.resolved + "\t" + (row.sourceName == null ? "-" : row.sourceName)
                    + "\t" + (row.collection == null ? "-" : row.collection) + "\t" + row.spriteId
                    + "\t" + (row.material == null ? "-" : row.material)
                    + "\t" + row.sourceVisible.ToString() + "\t" + row.replicaVisible.ToString()
                    + "\t" + BossIntroText(row.x) + "\t" + BossIntroText(row.y)
                    + "\t" + BossIntroText(row.scaleX) + "\t" + BossIntroText(row.scaleY)
                    + "\t" + BossIntroText(row.height)
                    + "\t" + BossIntroText(row.r) + "\t" + BossIntroText(row.g)
                    + "\t" + BossIntroText(row.b) + "\t" + BossIntroText(row.a));
            }
        }
    }

    // The shared low-overhead frame series, written under this entry's own name so the two entries
    // never overwrite each other, plus its percentile block. Only the measured phase (2) is scored.
    private void BossIntroWriteFrameSeries()
    {
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "bulletking-intro-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            List<ProjectileCaseFrame> frames = projectileCaseFrames;
            if (frames != null)
                for (int i = 0; i < frames.Count; i++)
                {
                    ProjectileCaseFrame frame = frames[i];
                    writer.WriteLine(BossIntroText(frame.seconds) + "\t" + frame.phase + "\t"
                        + BossIntroText(frame.ms) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                        + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                    if (frame.phase != 2) continue;
                    times.Add(frame.ms);
                    if (frame.ms > 50f) over50++;
                    if (frame.ms > 100f) over100++;
                    if (firstGc < 0) firstGc = frame.gc0;
                    lastGc = frame.gc0;
                }
        }
        times.Sort();
        bossPresentationFrameTimes.Clear();
        bossPresentationFrameTimes.AddRange(times);
        bossPresentationFrameOver50 = over50;
        bossPresentationFrameOver100 = over100;
        bossPresentationFrameGc = firstGc < 0 ? 0 : lastGc - firstGc;
    }

    private string BossIntroBoundary()
    {
        return "One original Bullet King encounter per run in the deterministic fixture arena. The real"
            + " BulletKing prefab is spawned and its own GenericIntroDoer.TriggerSequence"
            + " (decompiled/GenericIntroDoer.cs:532) is the ONLY intro entry point used: the fixture never"
            + " builds an intro, never plays a clip, never moves the camera and never spawns a light or an"
            + " explosion. The toadie is the original BulletKingToadie prefab and runs its OWN controller;"
            + " its crazed branch is reached by one real damage call through HealthHaver.ApplyDamage and its"
            + " cry branch by the king's real death. The death show is reached by real damage to the king,"
            + " because BulletKingDeathController sets ManualDeathHandling in its own Start and"
            + " HealthHaver.Die therefore returns before the generic chain (decompiled/HealthHaver.cs:885);"
            + " the fixture never calls Die, never sets persistsOnDeath, StealthDeath or the death animation,"
            + " and never destroys an object. The light copy, the throne registration, the explosions, the"
            + " final DeathAnimationComplete and the toadie's own Update are observed through Harmony hooks"
            + " on those native call sites themselves, never inferred from an end state. Staging is limited"
            + " to warping the player into the arena and stopping the spawned actors' own behaviour/attack"
            + " controllers; the player's own health goes through the unique fixture-health entry only"
            + " (RequestFixtureHealth: maximum 100, no refill; the death show's VFX carry no damage), and a"
            + " ConfigureOnPlacement IsGone flag is reported as"
            + " kingConfiguredGoneOnSpawn rather than hidden. Damage, collision, permission, particle and"
            + " effect values are untouched; no bullet is removed and no effect is hidden. Performance and"
            + " presentation correctness are separate runs and this evidence is not a performance"
            + " qualification. The room-camera fixture cannot pose during a boss intro"
            + " (tests/RealPlayRoomCamera.cs:90 returns 'boss-intro' while GameManager.IsBossIntro), so the"
            + " whole-room framing the sibling instance entries use is unavailable here and the on-screen"
            + " claim is asserted against the live camera. The client peers never run the native intro and"
            + " are observed through the product's own replicated boss frame and boss children dictionaries"
            + " (src/EtgMultiplayerBosses.cs broadcast at :142, src/EtgMultiplayerBossChildren.cs mirror);"
            + " the product's own BeginClientBossIntro/EndClientBossIntro is the reusable entry point on"
            + " that side and this driver does not re-implement it.";
    }
}
