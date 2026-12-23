// tests/RealPlayBossPresentationGull.cs
// #80 [Boss表现待核] 加特林鸥 Gatling Gull：入场羽毛、落地与群鸦退场。
//
// 只做一件事：在一个可重复、参数化的双端小场景里，直接触发 Gatling Gull 的原生入场
// （GatlingGullIntroDoer.TriggerSequence）、原生死亡（HealthHaver.ApplyDamage）和原生群鸦退场
// （GatlingGullOutroDoer.TriggerSequence，BossKillCam.cs:132-136 用的同一入口；原版 kill cam 若已触发则不重复调用，来源记录为 native-killcam/explicit），
// 按票面矩阵 N1/N2/N4/N5 的适用格，用同一时间基准比较：
//   主机原生触发 -> 网络生产 -> 接收 -> 客机实际呈现 -> 终止。
//
// 边界：
//   * 不改 src/、不改 wire/Revision、不改产品时间轴；本文件只读活体原件与产品自己的复制表。
//   * 主机侧证据只来自活的原生对象（相位机/gullAnimator/gunObject/影子/羽毛 prefab/尸体/群鸦），
//     客机侧证据只来自产品自己的 bossIntro*/gullOutro* 表和本端实际可见对象。
//   * 原生房间 Entered -> TriggerSequence 路线不在本夹具（arena 无 boss 触发区），入场为显式且
//     记录的 TriggerSequence；房间触发路线属 #298 域，本文件不伪造 Entered。
//   * 共享夹具血量上限 100、掉血不补；不写 ETGM_FIXTURE_HEALTH、不直接改角色血量。
//   * 已知产品缺口（不改，只登记）：客机相位 9 落地震屏未重放；客机 Gull 脚本直发 PostEvent/
//     入场音乐不在产品 authored-audio 四 callsite 内。两者以 UNCOVERED(product-gap:...) 发布。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string GullInstanceId = "bossintro-gull";
    private const int GullIssue = 80;
    private const string GullProjectileId = "PRJ-BOSS-PRESENTATION-GULL-NORMAL";
    private const int GullPhaseLimit = 15;              // native phases 0..14
    private const int GullLandingShakePhase = 9;
    private const int GullFeatherPhase = 11;
    private const int GullCardPhase = 12;
    private const int GullEndPhase = 14;
    private const int GullExpectedCrows = 100;
    private const int GullExpectedFeathers = 15;         // native default, re-read from the live prefab
    private const float GullIntroWaitSeconds = 45f;
    private const float GullCorpseWaitSeconds = 8f;
    private const float GullOutroWaitSeconds = 25f;
    private const int GullMaximumAudioRows = 128;
    private const int GullMaximumSpawnRows = 256;
    private const int GullMaximumShakeRows = 64;
    private const int GullMaximumSnapshotRows = 160;
    private const int GullMaximumCrowRows = 160;
    private const int GullMaximumClientCrowSamples = 160;
    private const int GullMaximumCapture = 12;
    private const int GullMaximumAttachmentRows = 64;
    private const float GullCaptureSpacing = 1.5f;
    private const float GullFeatherRadius = 8f;

    private bool GullMode { get { return projectileInstanceId == GullInstanceId; } }

    // ------------------------------------------------------------------ state

    private bool gullRunning;
    private string gullMeasurement = "Performance";
    private bool gullHarnessFailed;
    private string gullHarnessReason;
    private bool gullValidated, gullPassed;
    private float gullArmedAt;
    private float gullWindowSeconds = 90f;
    private PlayerController gullPlayer;
    private RoomHandler gullRoom;
    private int gullArenaRoomIndex, gullArenaPrototypeIndex;
    private bool gullArenaOk;

    // discovery, role A
    private AIActor gullPrefab;
    private AIActor gullActor;
    private GatlingGullIntroDoer gullIntro;
    private string gullEntry, gullGuid, gullPrefabName;
    private string gullFeatherVfxName, gullFeatherDebrisName;
    private int gullExpectedFeathers = GullExpectedFeathers;
    private string gullPortraitSettings, gullLandingShake, gullFeatherShake;
    private int gullBankScanned, gullBankMatches, gullBankNoIntro, gullBankNoHealth, gullBankNotBoss,
        gullBankNoResources, gullBankNoCorpse;
    private readonly List<string> gullBankScan = new List<string>();
    private int gullIntroWireId = -1;

    // intro, host
    private bool gullIntroTriggered;
    private int gullIntroTriggerFrame = -1;
    private float gullIntroTriggerSeconds = -1f;
    private bool gullConnectedRoomsBypassed;
    private bool gullConnectedRestored = true;
    private bool gullWalkInPositionsSupplied;
    private Vector2 gullWalkInPrimarySpot, gullWalkInSecondarySpot;
    private System.Collections.IList gullConnectedList;
    private readonly List<RoomHandler> gullSavedRooms = new List<RoomHandler>();
    private int gullConnectedRoomsCount = -1;
    private bool gullIntroRunningSeen;
    private int gullIntroEndFrame = -1;
    private float gullIntroEndSeconds = -1f;
    private int gullPhaseMax = -1;
    private int gullUnknownPhase;
    private int gullPhaseRowsDropped;
    private readonly Dictionary<int, Dictionary<string, object>> gullPhaseRows =
        new Dictionary<int, Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> gullAttachmentRows =
        new List<Dictionary<string, object>>();
    private int gullAttachmentRowsDropped;
    private readonly List<Dictionary<string, object>> gullAudioRows = new List<Dictionary<string, object>>();
    private int gullAudioRowsDropped;
    private readonly List<Dictionary<string, object>> gullSpawnRows = new List<Dictionary<string, object>>();
    private int gullSpawnRowsDropped;
    private readonly List<Dictionary<string, object>> gullShakeRows = new List<Dictionary<string, object>>();
    private int gullShakeRowsDropped;
    private readonly List<Dictionary<string, object>> gullSnapshotRows = new List<Dictionary<string, object>>();
    private int gullSnapshotRowsDropped;
    private float gullNextSnapshotAt;
    private int gullIntroRunningFrames, gullClientIntroFrames;
    private int gullPortraitHostFrames, gullPortraitClientFrames;
    private int gullCameraFixtureFrames;
    private bool gullPortraitHostSeen, gullPortraitClientSeen;

    // intro, client
    private int gullClientPhaseSeen = -1;
    private int gullClientAttachmentRows;
    private int gullClientMaxIntroSprite = -1, gullClientMaxGunSprite = -1, gullClientMaxShadowSprite = -1;
    private int gullClientIntroEnabledFrames, gullClientGunEnabledFrames, gullClientShadowEnabledFrames;
    private float gullClientCameraDeltaMax;
    private int gullClientBossFrames, gullClientPhaseFrames;

    // death + outro, host
    private bool gullDeathSeen, gullDeathViaHealthHaver;
    private int gullDeathFrame = -1;
    private float gullDeathSeconds = -1f;
    private GameObject gullCorpse;
    private GatlingGullOutroDoer gullOutro;
    private bool gullCorpseSeen, gullOutroPresent;
    private bool gullOutroTriggered;
    // The original kill cam (BossKillCam.EndSequence) may already have run TriggerSequence before the
    // fixture reaches the corpse; the source is recorded instead of assuming the arena has no kill cam.
    private bool gullOutroTriggerExplicit, gullOutroTriggeredByNative;
    private string gullOutroTriggerSource;
    private int gullOutroScanCorpses;
    private int gullOutroTriggerFrame = -1;
    private float gullOutroTriggerSeconds = -1f;
    private int gullCrowSpawned;
    private readonly List<Dictionary<string, object>> gullCrowRows = new List<Dictionary<string, object>>();
    private int gullCrowRowsDropped;
    private readonly List<Dictionary<string, object>> gullShrinkRows = new List<Dictionary<string, object>>();
    private int gullShrinkRowsDropped;
    private bool gullOutroBodyHidden, gullOutroShadowDestroyed, gullOutroCrowsEscaped, gullOutroEnded;
    private int gullOutroEndFrame = -1;
    private float gullOutroEndSeconds = -1f;
    private bool gullOutroAudioSeen;
    private int gullCrowPeak;

    // outro, client (product replica tables only)
    private int gullClientOutroFrames, gullClientOutroErrors;
    private int gullClientBirdsPeak, gullClientBirdsFinal;
    private int gullClientReplicaSamples;
    private float gullClientCrowDeltaMax;
    private bool gullClientBodyHidden, gullClientShadowHidden, gullClientLifetimeEnded;
    private int gullClientLifetimeEndFrame = -1;
    private float gullClientLifetimeEndSeconds = -1f;
    private readonly List<Dictionary<string, object>> gullClientCrowSamples = new List<Dictionary<string, object>>();
    private int gullClientCrowSamplesDropped;

    // captures
    private readonly List<Dictionary<string, object>> gullCaptures = new List<Dictionary<string, object>>();
    private int gullCaptureFailed;
    private bool gullCapturesTruncated;
    private float gullNextCaptureAt;

    // conclusions
    private readonly List<string> gullGroupOrder = new List<string> {
        "objectExists", "screenVisible", "peersSync", "performance" };
    private readonly Dictionary<string, List<Dictionary<string, object>>> gullGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<Dictionary<string, object>> gullChecks = new List<Dictionary<string, object>>();
    private readonly List<string> gullUnobserved = new List<string>();
    private readonly List<string> gullUncovered = new List<string>();

    // ------------------------------------------------------------------ A-family guard (#80)

    // One lifecycle, one snapshot store: the late checks read these instead of a destroyed object.
    private readonly BossPresentationProbeGuard.ProbeLifecycle gullLifecycle =
        new BossPresentationProbeGuard.ProbeLifecycle();
    private readonly BossPresentationProbeGuard.PollFault gullPollFault =
        new BossPresentationProbeGuard.PollFault { RetireAfter = 1 };
    private readonly BossPresentationProbeGuard.PollFault gullFrameFault =
        new BossPresentationProbeGuard.PollFault();
    private readonly List<Dictionary<string, object>> gullHookRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> gullWriteReadRows = new List<Dictionary<string, object>>();
    private readonly List<string> gullWriteReadInvalid = new List<string>();
    private HealthHaver gullHealthHaver;
    private ScreenShakeSettings gullLandingSettings, gullFeatherSettings;
    private bool gullPrefabBound, gullActorBound, gullIntroBound, gullActorIsBoss;
    private int gullActorSnapshotFrame = -1;
    private int gullDeathRequestFrame = -1;
    private string gullDeathFrameSource;
    private int gullGullAudioRows, gullPriorityAudioRows;
    private int gullHostOutroSourcesPeak = -1;
    private bool gullHostCorpseBoundSeen;
    private bool gullClientActorSeen;

    // ------------------------------------------------------------------ cached native fields

    private static readonly FieldInfo GullIntroRunningField = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_isRunning");
    private static readonly FieldInfo GullIntroPhaseField = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_currentPhase");
    private static readonly FieldInfo GullIntroGunField = AccessTools.Field(typeof(GatlingGullIntroDoer), "gunObject");
    private static readonly FieldInfo GullIntroShadowAnimatorField = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_shadowAnimator");
    private static readonly FieldInfo GullIntroShadowTransformField = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_shadowTransform");
    private static readonly FieldInfo GullIntroFeathersSystemField = AccessTools.Field(typeof(GatlingGullIntroDoer), "feathersSystem");
    private static readonly FieldInfo GullIntroWaitingCardField = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_waitingForBossCard");
    private static readonly FieldInfo GullOutroCrowsField = AccessTools.Field(typeof(GatlingGullOutroDoer), "m_extantCrows");

    // ------------------------------------------------------------------ install

    private void InstallBossPresentationGullDiagnostics(Harmony observation)
    {
        if (!GullMode) return;
        // A-family fix (#80): the w2 window lost the whole block to one bad patch
        // ("GULL instrumentation FAILED HarmonyException: IL Compile Error", A|B/realplay.log:11).
        // Every hook is resolved and installed on its own; a failure is published in the receipt and
        // the remaining channels still record. Argument injection uses positional __0/__1 names and a
        // raw __args array for the foreign AkSoundEngine signature, never an assumed parameter name.
        gullHookRows.Clear();
        Action<string> hookLog = new Action<string>(Log);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "post-event", typeof(AkSoundEngine), "PostEvent",
            new Type[] { typeof(string), typeof(GameObject) }, typeof(RealPlayProbe), "GullBeforePostEvent", null,
            gullHookRows, hookLog);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "spawn-vfx", typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }, typeof(RealPlayProbe),
            null, "GullAfterSpawnVfx", gullHookRows, hookLog);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "spawn-debris", typeof(SpawnManager), "SpawnDebris",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }, typeof(RealPlayProbe),
            null, "GullAfterSpawnDebris", gullHookRows, hookLog);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "screen-shake", typeof(CameraController), "DoScreenShake",
            new Type[] { typeof(ScreenShakeSettings), typeof(Vector2?), typeof(bool) }, typeof(RealPlayProbe),
            "GullBeforeScreenShake", null, gullHookRows, hookLog);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "health-die", typeof(HealthHaver), "Die",
            new Type[] { typeof(Vector2) }, typeof(RealPlayProbe), "GullBeforeDie", null, gullHookRows, hookLog);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "force-death", typeof(AIActor), "ForceDeath",
            new Type[] { typeof(Vector2), typeof(bool) }, typeof(RealPlayProbe), "GullBeforeForceDeath", null,
            gullHookRows, hookLog);
        BossPresentationProbeGuard.TryHook(observation, "GULL-HOOK", "boss-portrait", typeof(GameUIBossHealthController),
            "TriggerBossPortraitCR", new Type[] { typeof(PortraitSlideSettings) }, typeof(RealPlayProbe),
            "GullBeforePortrait", null, gullHookRows, hookLog);
        Log("GULL instrumentation hooks=" + gullHookRows.Count + " failed="
            + BossPresentationProbeGuard.HookFailures(gullHookRows));
    }

    public static void GullBeforePostEvent(object[] __args)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning || __args == null || __args.Length < 1) return;
        probe.RecordGullAudio(__args[0] as string);
    }

    public static void GullAfterSpawnVfx(GameObject __0, Vector3 __1)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning || __0 == null) return;
        probe.RecordGullSpawn(__0, __1, "vfx");
    }

    public static void GullAfterSpawnDebris(GameObject __0, Vector3 __1)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning || __0 == null) return;
        probe.RecordGullSpawn(__0, __1, "debris");
    }

    public static void GullBeforeScreenShake(ScreenShakeSettings __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning) return;
        probe.RecordGullShake(__0);
    }

    public static void GullBeforeDie(HealthHaver __instance, Vector2 __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning || __instance == null) return;
        probe.RecordGullDie(__instance, "HealthHaver.Die");
    }

    public static void GullBeforeForceDeath(AIActor __instance, Vector2 __0, bool __1)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning || __instance == null) return;
        probe.RecordGullDie(__instance.healthHaver, "AIActor.ForceDeath");
        probe.RecordGullDeathCorpseFlag(__instance, __1);
    }

    public static void GullBeforePortrait(PortraitSlideSettings __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.GullMode || !probe.gullRunning) return;
        if (probe.role == "A") probe.gullPortraitHostSeen = true; else probe.gullPortraitClientSeen = true;
    }

    // ------------------------------------------------------------------ recorders

    private void RecordGullAudio(string eventName)
    {
        if (string.IsNullOrEmpty(eventName)) return;
        // The flags are set before the row budget so a full table can never hide the one event the
        // ticket asks for. Gull/boss events may overrun the budget; unrelated events may not.
        bool outro = eventName.IndexOf("Gull_Outro", StringComparison.OrdinalIgnoreCase) >= 0;
        bool priority = outro
            || eventName.IndexOf("Gull", StringComparison.OrdinalIgnoreCase) >= 0
            || eventName.IndexOf("boss_intro", StringComparison.OrdinalIgnoreCase) >= 0
            || eventName.IndexOf("Boss_Theme", StringComparison.OrdinalIgnoreCase) >= 0;
        if (outro) gullOutroAudioSeen = true;
        if (priority) { gullPriorityAudioRows++; gullGullAudioRows++; }
        int limit = priority ? GullMaximumAudioRows + 64 : GullMaximumAudioRows;
        if (gullAudioRows.Count >= limit) { gullAudioRowsDropped++; return; }
        gullAudioRows.Add(ChancebulonObject("event", eventName, "role", role, "frame", Time.frameCount,
            "seconds", SecondsSinceArm(), "phase", GullCurrentPhase(), "priority", priority));
        Log("GULL-AUDIO role=" + role + " event=" + eventName + " frame=" + Time.frameCount
            + " phase=" + GullCurrentPhase() + " priority=" + priority);
    }

    private void RecordGullSpawn(GameObject prefab, Vector3 position, string kind)
    {
        if (gullSpawnRows.Count >= GullMaximumSpawnRows) { gullSpawnRowsDropped++; return; }
        string name = prefab.name ?? "";
        string match = "other";
        // #80: the expected prefab names come from this peer's own GatlingGullIntroDoer instance --
        // discovered from the prefab on A, captured from the client replica on B. Matching by name is
        // the only cross-peer identity available (the prefab GameObjects are per-process clones).
        if (gullFeatherVfxName != null && name.StartsWith(gullFeatherVfxName, StringComparison.Ordinal)) match = "feathers";
        else if (gullFeatherDebrisName != null && name.StartsWith(gullFeatherDebrisName, StringComparison.Ordinal)) match = "debris";
        if (match == "other")
        {
            if (name.IndexOf("feather", StringComparison.OrdinalIgnoreCase) >= 0) match = kind == "debris" ? "debris" : "feathers";
        }
        gullSpawnRows.Add(ChancebulonObject("role", role, "kind", kind, "prefab", name, "match", match,
            "frame", Time.frameCount, "seconds", SecondsSinceArm(), "phase", GullCurrentPhase(),
            "x", position.x, "y", position.y));
        if (match == "feathers") gullFeatherSpawnCount++;
        if (match == "debris") gullDebrisSpawnCount++;
        Log("GULL-SPAWN role=" + role + " kind=" + kind + " match=" + match + " prefab=" + name
            + " phase=" + GullCurrentPhase());
    }
    private int gullFeatherSpawnCount, gullDebrisSpawnCount;

    private void RecordGullShake(ScreenShakeSettings shakesettings)
    {
        // A-family fix (#80): the settings references are captured while the doer is alive; the
        // identity string is the fallback when the live reference is already gone. The two flags are
        // set before the row budget so a full table can never hide the landing/feather shake facts.
        string name = GullShakeIdentity(shakesettings);
        string matched = "other";
        // #80: the references are captured per peer -- from the authority doer on A, from the client
        // replica's own doer on B. The product replays with the replica's own instance, so the same
        // in-peer reference comparison proves the client shook with the landing/feather settings.
        if (ReferenceEquals(shakesettings, gullLandingSettings)) matched = "landing";
        else if (ReferenceEquals(shakesettings, gullFeatherSettings)) matched = "feather";
        else if (gullLandingSettings == null && gullLandingShake != null && name == gullLandingShake) matched = "landing";
        else if (gullFeatherSettings == null && gullFeatherShake != null && name == gullFeatherShake) matched = "feather";
        if (matched == "landing") gullLandingShakeSeen = true;
        if (matched == "feather") gullFeatherShakeSeen = true;
        if (gullShakeRows.Count >= GullMaximumShakeRows) { gullShakeRowsDropped++; return; }
        gullShakeRows.Add(ChancebulonObject("role", role, "settings", name, "matched", matched,
            "frame", Time.frameCount, "seconds", SecondsSinceArm(), "phase", GullCurrentPhase()));
        Log("GULL-SCREENSHAKE role=" + role + " settings=" + name + " matched=" + matched
            + " phase=" + GullCurrentPhase());
    }
    private bool gullLandingShakeSeen, gullFeatherShakeSeen;

    private void RecordGullDie(HealthHaver haver, string path)
    {
        // A-family fix (#80): compare against the haver captured at spawn. Reading gullActor here is
        // exactly the destroyed-object read that left deathFrame=-1 in w2 while the kill cam ran.
        if (gullDeathSeen || haver == null) return;
        if (!BossPresentationProbeGuard.Alive(haver)) return;
        if (!ReferenceEquals(haver, gullHealthHaver)) return;
        gullDeathSeen = true;
        gullDeathViaHealthHaver = path == "HealthHaver.Die" || path == "HealthHaver.IsDead";
        gullDeathFrame = Time.frameCount;
        gullDeathSeconds = SecondsSinceArm();
        gullDeathFrameSource = path;
        Log("GULL-DEATH path=" + path + " role=" + role + " frame=" + gullDeathFrame
            + " seconds=" + gullDeathSeconds.ToString("R", CultureInfo.InvariantCulture));
    }

    private void RecordGullDeathCorpseFlag(AIActor actor, bool allowCorpse)
    {
        if (gullActor == null || !ReferenceEquals(actor, gullActor)) return;
        gullDeathAllowCorpse = allowCorpse;
    }
    private bool gullDeathAllowCorpse;

    // ------------------------------------------------------------------ discovery (role A)

    private bool DiscoverGullPrefab(out string problem)
    {
        problem = null;
        gullBankScan.Clear();
        gullPrefab = null;
        if (!EnemyDatabase.HasInstance) { problem = "EnemyDatabase is not available."; return false; }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        int scanned = 0, noIntro = 0, noHealth = 0, notBoss = 0, noResources = 0, noCorpse = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            GatlingGullIntroDoer intro = prefab.GetComponent<GatlingGullIntroDoer>();
            if (intro == null) { noIntro++; continue; }
            if (prefab.healthHaver == null) { noHealth++; continue; }
            if (!prefab.healthHaver.IsBoss) { notBoss++; continue; }
            // GameActor.HasShadow is the prefab-time proxy for the runtime ShadowObject that the
            // original's own lines dereference (sibling #81 records the same #80 finding at
            // tests/BossIntroBlobulordInstance.cs:1552-1558).
            if (prefab.sprite == null || !prefab.HasShadow || prefab.specRigidbody == null
                || intro.feathersVFX == null || intro.feathersDebris == null || intro.numFeathersToSpawn <= 0
                || intro.portraitSlideSettings == null) { noResources++; continue; }
            GameObject corpse = prefab.CorpseObject;
            if (corpse == null || corpse.GetComponent<GatlingGullOutroDoer>() == null)
            { noCorpse++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (gullBankScan.Count < 8) gullBankScan.Add(entry.name);
        }
        gullBankScanned = scanned;
        gullBankMatches = candidates.Count;
        gullBankNoIntro = noIntro;
        gullBankNoHealth = noHealth;
        gullBankNotBoss = notBoss;
        gullBankNoResources = noResources;
        gullBankNoCorpse = noCorpse;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries a GatlingGullIntroDoer on a boss health haver with a"
                + " sprite, HasShadow, specRigidbody, feathersVFX/feathersDebris, numFeathersToSpawn and"
                + " portraitSlideSettings, with a CorpseObject carrying GatlingGullOutroDoer"
                + " (scanned=" + scanned + " noIntro=" + noIntro + " noHealth=" + noHealth
                + " notBoss=" + notBoss + " noResources=" + noResources + " noCorpse=" + noCorpse + ").";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        { return String.CompareOrdinal(left.Key, right.Key); });
        gullEntry = candidates[0].Key;
        gullPrefab = candidates[0].Value;
        gullPrefabName = gullPrefab.name;
        gullGuid = gullPrefab.EnemyGuid;
        gullFeatherVfxName = gullPrefab.GetComponent<GatlingGullIntroDoer>().feathersVFX.name;
        gullFeatherDebrisName = gullPrefab.GetComponent<GatlingGullIntroDoer>().feathersDebris.name;
        gullExpectedFeathers = gullPrefab.GetComponent<GatlingGullIntroDoer>().numFeathersToSpawn;
        PortraitSlideSettings portrait = gullPrefab.GetComponent<GatlingGullIntroDoer>().portraitSlideSettings;
        gullPortraitSettings = portrait == null ? "null" : (portrait.bossNameString ?? "unnamed");
        gullLandingShake = GullShakeIdentity(gullPrefab.GetComponent<GatlingGullIntroDoer>().landingShakeSettings);
        gullFeatherShake = GullShakeIdentity(gullPrefab.GetComponent<GatlingGullIntroDoer>().featherShakeSettings);
        gullPrefabBound = true;
        Log("GULL-DISCOVERY entry=" + gullEntry + " guid=" + gullGuid + " prefab=" + gullPrefabName
            + " featherVfx=" + gullFeatherVfxName + " debris=" + gullFeatherDebrisName
            + " featherCount=" + gullExpectedFeathers + " matches=" + candidates.Count);
        return true;
    }

    // ------------------------------------------------------------------ per-frame observer

    private int GullCurrentPhase()
    {
        if (role == "A")
        {
            if (gullIntro == null || GullIntroPhaseField == null) return -1;
            try { return Convert.ToInt32(GullIntroPhaseField.GetValue(gullIntro), CultureInfo.InvariantCulture); }
            catch (Exception) { return -1; }
        }
        return gullClientPhaseSeen;
    }

    private float SecondsSinceArm()
    {
        return gullArmedAt <= 0f ? -1f : Time.realtimeSinceStartup - gullArmedAt;
    }

    private void ObserveBossPresentationGullFrame()
    {
        if (!gullRunning || !GullMode) return;
        float now = Time.realtimeSinceStartup;
        // A-family fix (#80): a probe read that outlives its object must never throw out of LateUpdate
        // (that is exactly how the #82 window lost its whole run). The fault is recorded and published;
        // this observer keeps polling because its reads are already individually guarded.
        BossPresentationProbeGuard.TryPoll(role == "A" ? "host-frame" : "client-frame", delegate
        {
            if (role == "A") ObserveGullHostFrame(now); else ObserveGullClientFrame(now);
            if (now >= gullNextSnapshotAt)
            {
                gullNextSnapshotAt = now + 1f;
                SnapshotGull(now);
            }
        }, gullFrameFault);
    }

    private void ObserveGullHostFrame(float now)
    {
        if (gullIntro != null)
        {
            bool running = false;
            try { running = Convert.ToBoolean(GullIntroRunningField.GetValue(gullIntro), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            if (running) { gullIntroRunningFrames++; gullIntroRunningSeen = true; }
            int phase = GullCurrentPhase();
            if (phase >= 0 && phase <= GullEndPhase)
            {
                if (phase > gullPhaseMax) gullPhaseMax = phase;
                Dictionary<string, object> row;
                if (!gullPhaseRows.TryGetValue(phase, out row))
                {
                    if (gullPhaseRows.Count >= GullPhaseLimit) { gullPhaseRowsDropped++; }
                    else
                    {
                        row = ChancebulonObject("phase", phase, "role", "A", "frames", 0,
                            "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                            "firstSeconds", SecondsSinceArm(), "lastSeconds", SecondsSinceArm(),
                            "firstSprite", -1, "lastSprite", -1,
                            "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                            "firstHeight", 0f, "lastHeight", 0f,
                            "gunFrames", 0, "shadowFrames", 0, "introEnabledFrames", 0);
                        gullPhaseRows.Add(phase, row);
                    }
                }
                if (row != null)
                {
                    row["frames"] = (int)row["frames"] + 1;
                    row["lastFrame"] = Time.frameCount;
                    row["lastSeconds"] = SecondsSinceArm();
                    tk2dBaseSprite introSprite = GullHostIntroSprite();
                    tk2dSprite gunSprite = GullHostGunSprite();
                    tk2dBaseSprite shadowSprite = GullHostShadowSprite();
                    tk2dSprite introHeightSprite = introSprite as tk2dSprite;
                    if (introSprite != null)
                    {
                        if ((int)row["firstSprite"] < 0) row["firstSprite"] = introSprite.spriteId;
                        row["lastSprite"] = introSprite.spriteId;
                        if ((float)row["firstX"] == 0f && (float)row["firstY"] == 0f)
                        {
                            row["firstX"] = introSprite.transform.position.x;
                            row["firstY"] = introSprite.transform.position.y;
                        }
                        row["lastX"] = introSprite.transform.position.x;
                        row["lastY"] = introSprite.transform.position.y;
                        if (introHeightSprite != null)
                        {
                            if ((float)row["firstHeight"] == 0f) row["firstHeight"] = introHeightSprite.HeightOffGround;
                            row["lastHeight"] = introHeightSprite.HeightOffGround;
                        }
                        if (introSprite.renderer != null && introSprite.renderer.enabled)
                            row["introEnabledFrames"] = (int)row["introEnabledFrames"] + 1;
                        if (gunSprite != null && gunSprite.renderer != null && gunSprite.renderer.enabled)
                            row["gunFrames"] = (int)row["gunFrames"] + 1;
                        if (shadowSprite != null && shadowSprite.renderer != null && shadowSprite.renderer.enabled)
                            row["shadowFrames"] = (int)row["shadowFrames"] + 1;
                        if (gullAttachmentRows.Count < GullMaximumAttachmentRows && phase != gullAttachmentPhase)
                        {
                            gullAttachmentPhase = phase;
                            gullAttachmentRows.Add(GullAttachmentRow(phase));
                        }
                    }
                }
            }
            else if (running && phase > GullEndPhase) gullUnknownPhase++;
            if (gullIntroRunningSeen && !running && gullIntroEndFrame < 0 && gullPhaseMax >= GullCardPhase)
            {
                gullIntroEndFrame = Time.frameCount;
                gullIntroEndSeconds = SecondsSinceArm();
            }
        }
        // A-family fix (#80) item 1: the death frame is filled even when the HealthHaver.Die prefix
        // never ran. The fixture's only damage entry is HealthHaver.ApplyDamage, so an IsDead (or a
        // destroyed haver) after the request proves the real death chain ran; the source is published.
        if (gullActorBound && gullActor == null && !gullLifecycle.Retired)
            gullLifecycle.Retire("actor-destroyed");
        if (gullDeathRequested && !gullDeathSeen)
        {
            bool dead = false;
            if (gullHealthHaver != null)
            {
                try { dead = gullHealthHaver.IsDead; }
                catch (Exception) { dead = true; }
            }
            if (dead) RecordGullDie(gullHealthHaver, "HealthHaver.IsDead");
            // Last resort when the haver is already fake-null: the fixture's only damage entry in this
            // arena is HealthHaver.ApplyDamage, so an actor retired after that request did run the real
            // death chain. The source string says the frame is the request frame, not a live sample.
            if (!gullDeathSeen && gullActor == null && gullDeathRequestFrame >= 0)
            {
                gullDeathSeen = true;
                gullDeathViaHealthHaver = true;
                gullDeathFrame = gullDeathRequestFrame;
                gullDeathSeconds = SecondsSinceArm();
                gullDeathFrameSource = "ApplyDamage-request;actor-retired";
                Log("GULL-DEATH path=fallback role=" + role + " frame=" + gullDeathFrame);
            }
        }
        if (gullDeathSeen && gullOutro == null) FindGullCorpse();
        // A-family fix (#80): the product drains gullOutroSources when the outro finishes, so the
        // late peersSync check read 0 in w2 even though 100 crows had been produced. The product's
        // own tables are sampled here, while the outro is alive, and the checks read the peak.
        int sources = GullHostOutroSources();
        if (sources > gullHostOutroSourcesPeak) gullHostOutroSourcesPeak = sources;
        if (GullHostCorpseBound()) gullHostCorpseBoundSeen = true;
        ObserveGullOutroHost(now);
    }
    private int gullAttachmentPhase = -1;

    private void ObserveGullClientFrame(float now)
    {
        // A-family fix (#80): the product retires the replicated actor after the outro, so the late
        // objectExists check read null even though the client had owned the replica. Recorded here,
        // while the product's own enemy table still holds it.
        if (GullClientActor() != null) gullClientActorSeen = true;
        System.Collections.IDictionary phases = Field<System.Collections.IDictionary>("bossIntroPhaseSeen");
        System.Collections.IDictionary sprites = Field<System.Collections.IDictionary>("bossIntroSprites");
        System.Collections.IDictionary guns = Field<System.Collections.IDictionary>("bossIntroGuns");
        int id = GullClientWireId(phases);
        int phase = -1;
        if (id >= 0 && phases != null && phases.Contains(id))
            phase = Convert.ToInt32(phases[id], CultureInfo.InvariantCulture);
        if (phase >= 0)
        {
            gullClientPhaseFrames++;
            if (phase > gullClientPhaseSeen) gullClientPhaseSeen = phase;
            bool clientIntro = GullClientIntroFlag();
            if (clientIntro) { gullClientIntroFrames++; gullClientIntroSeen = true; }
            AIActor nativeReplica = GullClientActor();
            if (nativeReplica != null)
            {
                GatlingGullIntroDoer replicaIntro = nativeReplica.GetComponent<GatlingGullIntroDoer>();
                if (replicaIntro != null && GullIntroRunningField != null)
                {
                    try
                    {
                        if (Convert.ToBoolean(GullIntroRunningField.GetValue(replicaIntro), CultureInfo.InvariantCulture))
                            gullClientNativeRunningFrames++;
                    }
                    catch (Exception) { }
                }
            }
            tk2dSprite introSprite = GullClientSprite(sprites, id);
            tk2dSprite gunSprite = GullClientSprite(guns, id);
            tk2dSprite shadowSprite = GullClientShadow();
            if (introSprite != null)
            {
                if (introSprite.spriteId > gullClientMaxIntroSprite) gullClientMaxIntroSprite = introSprite.spriteId;
                if (introSprite.renderer != null && introSprite.renderer.enabled) gullClientIntroEnabledFrames++;
            }
            if (gunSprite != null)
            {
                if (gunSprite.spriteId > gullClientMaxGunSprite) gullClientMaxGunSprite = gunSprite.spriteId;
                if (gunSprite.renderer != null && gunSprite.renderer.enabled) gullClientGunEnabledFrames++;
            }
            if (shadowSprite != null)
            {
                if (shadowSprite.spriteId > gullClientMaxShadowSprite) gullClientMaxShadowSprite = shadowSprite.spriteId;
                if (shadowSprite.renderer != null && shadowSprite.renderer.enabled) gullClientShadowEnabledFrames++;
            }
            gullClientBossFrames++;
        }
        ObserveGullOutroClient(now);
    }

    // ------------------------------------------------------------------ host helpers

    private tk2dBaseSprite GullHostIntroSprite()
    {
        if (gullIntro == null || gullIntro.gullAnimator == null) return null;
        return gullIntro.gullAnimator.Sprite;
    }

    private tk2dSprite GullHostGunSprite()
    {
        if (gullIntro == null || GullIntroGunField == null) return null;
        try
        {
            GameObject gun = GullIntroGunField.GetValue(gullIntro) as GameObject;
            return gun == null ? null : gun.GetComponent<tk2dSprite>();
        }
        catch (Exception) { return null; }
    }

    private tk2dBaseSprite GullHostShadowSprite()
    {
        if (gullIntro == null) return null;
        try
        {
            tk2dSpriteAnimator animator = GullIntroShadowAnimatorField == null ? null
                : GullIntroShadowAnimatorField.GetValue(gullIntro) as tk2dSpriteAnimator;
            if (animator != null) return animator.Sprite;
            Transform shadow = GullIntroShadowTransformField == null ? null
                : GullIntroShadowTransformField.GetValue(gullIntro) as Transform;
            return shadow == null ? null : shadow.GetComponent<tk2dSprite>();
        }
        catch (Exception) { return null; }
    }

    private static string GullShakeIdentity(ScreenShakeSettings settings)
    {
        if (settings == null) return "null";
        return "mag=" + settings.magnitude.ToString("R", CultureInfo.InvariantCulture)
            + "/speed=" + settings.speed.ToString("R", CultureInfo.InvariantCulture)
            + "/time=" + settings.time.ToString("R", CultureInfo.InvariantCulture)
            + "/falloff=" + settings.falloff.ToString("R", CultureInfo.InvariantCulture)
            + "/vibration=" + (int)settings.vibrationType;
    }

    private static tk2dSprite GullShadowSprite(GameObject corpse)
    {
        if (corpse == null) return null;
        for (int i = 0; i < corpse.transform.childCount; i++)
        {
            GameObject child = corpse.transform.GetChild(i).gameObject;
            if (child.name.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) < 0) continue;
            tk2dSprite sprite = child.GetComponent<tk2dSprite>();
            if (sprite != null) return sprite;
        }
        return null;
    }

    private Dictionary<string, object> GullAttachmentRow(int phase)
    {
        tk2dBaseSprite introSprite = GullHostIntroSprite();
        tk2dSprite gunSprite = GullHostGunSprite();
        tk2dBaseSprite shadowSprite = GullHostShadowSprite();
        return ChancebulonObject("phase", phase, "role", role,
            "introSprite", introSprite == null ? -1 : introSprite.spriteId,
            "introEnabled", introSprite != null && introSprite.renderer != null && introSprite.renderer.enabled,
            "gunSprite", gunSprite == null ? -1 : gunSprite.spriteId,
            "gunEnabled", gunSprite != null && gunSprite.renderer != null && gunSprite.renderer.enabled,
            "shadowSprite", shadowSprite == null ? -1 : shadowSprite.spriteId,
            "shadowEnabled", shadowSprite != null && shadowSprite.renderer != null && shadowSprite.renderer.enabled,
            "frame", Time.frameCount, "seconds", SecondsSinceArm());
    }

    // ------------------------------------------------------------------ client helpers

    private int GullClientWireId(System.Collections.IDictionary phases)
    {
        if (gullIntroWireId >= 0) return gullIntroWireId;
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) return -1;
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            object actor = Member<object>(state, "actor");
            AIActor aiActor = actor as AIActor;
            if (aiActor == null || aiActor.GetComponent<GatlingGullIntroDoer>() == null) continue;
            gullIntroWireId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            break;
        }
        if (gullIntroWireId < 0 && phases != null && phases.Count == 1)
            foreach (DictionaryEntry entry in phases) gullIntroWireId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
        return gullIntroWireId;
    }

    private static tk2dSprite GullClientSprite(System.Collections.IDictionary table, int id)
    {
        if (table == null || id < 0 || !table.Contains(id)) return null;
        return table[id] as tk2dSprite;
    }

    private tk2dSprite GullClientShadow()
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null || gullIntroWireId < 0 || !states.Contains(gullIntroWireId)) return null;
        object state = states[gullIntroWireId];
        object actor = Member<object>(state, "actor");
        AIActor aiActor = actor as AIActor;
        if (aiActor == null || aiActor.ShadowObject == null) return null;
        return aiActor.ShadowObject.GetComponent<tk2dSprite>();
    }

    private bool GullClientIntroFlag()
    {
        object value = Field<object>("clientBossIntro");
        return value != null && Convert.ToBoolean(value);
    }

    // ------------------------------------------------------------------ outro helpers

    private void FindGullCorpse()
    {
        // The real death chain destroys the AIActor's GameObject. A liveness guard on gullActor would be
        // true through Unity's fake-null from that frame on, which is exactly what made the first native
        // window stop before it ever scanned AllCorpses: the corpse is independent of the dead actor.
        int scanned = 0;
        try
        {
            List<GameObject> corpses = StaticReferenceManager.AllCorpses;
            for (int i = 0; corpses != null && i < corpses.Count; i++)
            {
                GameObject corpse = corpses[i];
                if (corpse == null) continue;
                scanned++;
                GatlingGullOutroDoer outro = null;
                try { outro = corpse.GetComponent<GatlingGullOutroDoer>(); }
                catch (Exception) { continue; }
                if (outro == null) continue;
                gullCorpse = corpse;
                gullOutro = outro;
                gullCorpseSeen = true;
                gullOutroPresent = true;
                gullCorpseName = corpse.name;
                gullOutroScanCorpses = scanned;
                gullOutroTriggeredByNative = GullOutroHasCrows(outro);
                Log("GULL-CORPSE name=" + gullCorpseName + " frame=" + Time.frameCount
                    + " scanned=" + scanned + " nativeTriggered=" + gullOutroTriggeredByNative);
                return;
            }
        }
        catch (Exception) { }
        gullOutroScanCorpses = scanned;
    }

    private static bool GullOutroHasCrows(GatlingGullOutroDoer outro)
    {
        if (outro == null) return false;
        try
        {
            FieldInfo field = GullOutroCrowsField;
            if (field == null)
                field = typeof(GatlingGullOutroDoer).GetField("m_extantCrows",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return false;
            return field.GetValue(outro) as List<GatlingGullCrowController> != null;
        }
        catch (Exception) { return false; }
    }

    private void ObserveGullOutroHost(float now)
    {
        if (gullOutro == null) return;
        List<GatlingGullCrowController> crows = null;
        try
        {
            crows = GullOutroCrowsField == null ? null
                : GullOutroCrowsField.GetValue(gullOutro) as List<GatlingGullCrowController>;
        }
        catch (Exception) { }
        if (crows == null) return;
        if (gullCrowSpawned == 0 && crows.Count > 0)
        {
            gullCrowSpawned = crows.Count;
            if (gullCrowSpawned > gullCrowPeak) gullCrowPeak = gullCrowSpawned;
            for (int i = 0; i < crows.Count && i < GullMaximumCrowRows; i++)
            {
                GatlingGullCrowController crow = crows[i];
                if (crow == null) continue;
                gullCrowRows.Add(ChancebulonObject("id", i, "role", "A",
                    "x", crow.transform.position.x, "y", crow.transform.position.y,
                    "height", crow.sprite == null ? 0f : crow.sprite.HeightOffGround,
                    "targetHeight", crow.CurrentTargetHeight,
                    "destroyOnArrival", crow.destroyOnArrival,
                    "frame", Time.frameCount, "seconds", SecondsSinceArm()));
            }
            Log("GULL-CROWS spawned=" + crows.Count + " frame=" + Time.frameCount);
        }
        if (crows.Count > gullCrowPeak) gullCrowPeak = crows.Count;
        int alive = 0, escaped = 0;
        for (int i = 0; i < crows.Count; i++)
        {
            GatlingGullCrowController crow = crows[i];
            if (crow == null) continue;
            alive++;
            if (crow.destroyOnArrival) escaped++;
        }
        if (escaped > 0) gullOutroCrowsEscaped = true;
        if (gullCorpse != null)
        {
            tk2dSprite body = gullCorpse.GetComponent<tk2dSprite>();
            if (body != null && body.renderer != null && !body.renderer.enabled) gullOutroBodyHidden = true;
            if (body != null && gullShrinkRows.Count < 4096)
            {
                Dictionary<string, object> shrink = ChancebulonObject("frame", Time.frameCount,
                    "seconds", SecondsSinceArm(), "scale", body.scale.y,
                    "sprite", body.spriteId);
                gullShrinkRows.Add(shrink);
            }
        }
        if (!gullOutroEnded && gullOutroCrowsEscaped && alive == 0)
        {
            gullOutroEnded = true;
            gullOutroEndFrame = Time.frameCount;
            gullOutroEndSeconds = SecondsSinceArm();
            gullOutroShadowDestroyed = GullShadowSprite(gullCorpse) == null;
            // A-family fix (#80): finalized is written here, once, by the single lifecycle writer.
            gullLifecycle.Finalize("outro-ended");
            Log("GULL-OUTRO-END host frame=" + gullOutroEndFrame + " seconds="
                + gullOutroEndSeconds.ToString("R", CultureInfo.InvariantCulture)
                + " finalized=" + gullLifecycle.Finalized);
        }
    }

    private void ObserveGullOutroClient(float now)
    {
        // A-family fix (#80) item 4: the product counters are the only source for "accepted frames".
        // They are read before the replica table can drain, and "frames" and "accepted" are the same
        // number: w2 copied gullOutroFrames into gullClientOutroFrames only after both peersSync
        // checks had run, so the receipt held 390 next to "accepted 0".
        object frames = Field<object>("gullOutroFrames");
        if (frames != null)
        {
            int accepted = Convert.ToInt32(frames, CultureInfo.InvariantCulture);
            if (accepted > gullClientOutroFrames) gullClientOutroFrames = accepted;
        }
        gullClientOutroFramesByProduct = gullClientOutroFrames;
        object errors = Field<object>("gullOutroErrors");
        if (errors != null)
        {
            int observed = Convert.ToInt32(errors, CultureInfo.InvariantCulture);
            if (observed > gullClientOutroErrors) gullClientOutroErrors = observed;
        }
        // gullOutroFinished is a HashSet<int>: it implements IEnumerable but NOT the non-generic
        // ICollection, so the w2 cast to System.Collections.ICollection was always null and the
        // product's finished flag could never be observed (lifetimeEnded=false in the same receipt).
        object finished = Field<object>("gullOutroFinished");
        if (GullCollectionCount(finished) > 0) MarkGullClientOutroEnded("product-finished-flag");
        System.Collections.IDictionary replicas = Field<System.Collections.IDictionary>("gullOutroReplicas");
        if (replicas == null || replicas.Count == 0)
        {
            if (gullClientOutroFrames > 0) MarkGullClientOutroEnded("replica-table-drained");
            return;
        }
        BossPresentationProbeGuard.TryPoll("client-outro-replicas", delegate
        {
            foreach (DictionaryEntry entry in replicas)
            {
                object replica = entry.Value;
                if (replica == null) continue;
                System.Collections.IDictionary birds = Member<System.Collections.IDictionary>(replica, "birds");
                tk2dSprite body = Member<tk2dSprite>(replica, "body");
                tk2dSprite shadow = Member<tk2dSprite>(replica, "shadow");
                int count = birds == null ? 0 : birds.Count;
                if (count > gullClientBirdsPeak)
                {
                    gullClientBirdsPeak = count;
                    if (gullClientCrowSamples.Count < GullMaximumClientCrowSamples)
                    {
                        List<Dictionary<string, object>> positions = new List<Dictionary<string, object>>();
                        DictionaryEntry first = new DictionaryEntry();
                        bool haveFirst = false;
                        foreach (DictionaryEntry bird in birds)
                        {
                            if (!haveFirst) { first = bird; haveFirst = true; }
                            tk2dSprite sprite = bird.Value as tk2dSprite;
                            if (sprite == null) continue;
                            if (positions.Count < GullMaximumCrowRows)
                                positions.Add(ChancebulonObject("slot", Convert.ToInt32(bird.Key, CultureInfo.InvariantCulture),
                                    "x", sprite.transform.position.x, "y", sprite.transform.position.y));
                        }
                        gullClientCrowSamples.Add(ChancebulonObject("frame", Time.frameCount,
                            "seconds", SecondsSinceArm(), "birds", count,
                            "bodyEnabled", body != null && body.renderer != null && body.renderer.enabled,
                            "shadowEnabled", shadow != null && shadow.renderer != null && shadow.renderer.enabled,
                            "positions", positions.ToArray()));
                        if (haveFirst) { }
                    }
                    else gullClientCrowSamplesDropped++;
                    gullClientBirdsPeakFrame = Time.frameCount;
                }
                if (body != null && body.renderer != null && !body.renderer.enabled) gullClientBodyHidden = true;
                if (shadow != null && shadow.renderer != null && !shadow.renderer.enabled) gullClientShadowHidden = true;
                if (count > gullClientBirdsFinal) gullClientBirdsFinal = count;
            }
        }, gullPollFault);
    }

    private void MarkGullClientOutroEnded(string source)
    {
        gullLifecycle.Finalize(source);
        if (gullClientLifetimeEnded) return;
        gullClientLifetimeEnded = true;
        gullClientLifetimeEndFrame = Time.frameCount;
        gullClientLifetimeEndSeconds = SecondsSinceArm();
        Log("GULL-OUTRO-END client frame=" + gullClientLifetimeEndFrame + " source=" + source
            + " accepted=" + gullClientOutroFrames);
    }
    private int gullClientBirdsPeakFrame = -1;
    private int gullClientOutroFramesByProduct;

    // ------------------------------------------------------------------ snapshots

    private void SnapshotGull(float now)
    {
        if (gullSnapshotRows.Count >= GullMaximumSnapshotRows) { gullSnapshotRowsDropped++; return; }
        GameManager gm = GameManager.Instance;
        CameraController camera = gm == null ? null : gm.MainCameraController;
        int bossBar = 0;
        try
        {
            if (GameUIRoot.Instance != null && GameUIRoot.Instance.bossController != null
                && GameUIRoot.Instance.bossController.IsActive) bossBar = 1;
        }
        catch (Exception) { }
        bool minimapPrevented = false;
        try { if (Minimap.Instance != null) minimapPrevented = Minimap.Instance.TemporarilyPreventMinimap; }
        catch (Exception) { }
        gullSnapshotRows.Add(ChancebulonObject("role", role, "frame", Time.frameCount,
            "seconds", SecondsSinceArm(), "phase", GullCurrentPhase(),
            "introFlag", gm != null && GameManager.IsBossIntro,
            "preventPausing", gm != null && gm.PreventPausing,
            "minimapPrevented", minimapPrevented,
            "bossBarActive", bossBar,
            "cameraX", camera == null ? 0f : camera.OverridePosition.x,
            "cameraY", camera == null ? 0f : camera.OverridePosition.y,
            "zoomTarget", camera == null ? 0f : camera.OverrideZoomScale,
            "zoomCurrent", camera == null ? 0f : camera.CurrentZoomScale,
            "clientIntro", GullClientIntroFlag(),
            "health", gullActor != null && gullActor.healthHaver != null ? gullActor.healthHaver.GetCurrentHealth() : -1f));
        if (roomCameraEnabled && roomCameraApplied != null && camera == roomCameraApplied) gullCameraFixtureFrames++;
    }

    // ------------------------------------------------------------------ capture

    private bool GullCaptureAllowed()
    {
        return gullCaptures.Count < GullMaximumCapture && Time.realtimeSinceStartup >= gullNextCaptureAt;
    }

    private IEnumerator GullCapture(string tag)
    {
        if (!GullCaptureAllowed())
        {
            if (gullCaptures.Count >= GullMaximumCapture && !gullCapturesTruncated)
            {
                gullCapturesTruncated = true;
                Log("GULL-CAPTURE truncated tag=" + tag + " frame=" + Time.frameCount);
            }
            yield break;
        }
        string name = "gull-" + role + "-" + tag + "-"
            + (gullCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        string path = Path.Combine(output, name);
        gullNextCaptureAt = Time.realtimeSinceStartup + GullCaptureSpacing;
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestSeconds", SecondsSinceArm(),
            "phase", GullCurrentPhase(), "bytes", -1L, "sha256", null, "landed", false);
        gullCaptures.Add(row);
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("GULL-CAPTURE error=" + error); gullCaptureFailed++; yield break; }
        float until = Time.realtimeSinceStartup + 8f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception) { }
            if (bytes > 0 && bytes == last) break;
            last = bytes;
            yield return null;
        }
        long landed = -1;
        try { if (File.Exists(path)) landed = new FileInfo(path).Length; }
        catch (Exception) { }
        row["bytes"] = landed;
        row["landed"] = landed > 0;
        if (landed > 0)
        {
            try { row["sha256"] = GullFileHash(path); }
            catch (Exception) { }
        }
        else gullCaptureFailed++;
        Log("GULL-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string GullFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            System.Text.StringBuilder text = new System.Text.StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    // ------------------------------------------------------------------ checks

    private IEnumerator BossPresentationGullChecks()
    {
        projectileInstanceIssue = GullIssue;
        // The runner forwards this switch lower-cased (run_real_play_probe.ps1:943); the receipt must
        // still publish the canonical axis name the wrapper and analyzer compare against.
        string requestedMeasurement = Arg("-etgm-projectile-observation");
        if (String.Equals(requestedMeasurement, "Motion", StringComparison.OrdinalIgnoreCase)) gullMeasurement = "Motion";
        else if (String.Equals(requestedMeasurement, "Performance", StringComparison.OrdinalIgnoreCase)) gullMeasurement = "Performance";
        int requestedSeconds;
        if (int.TryParse(Arg("-etgm-projectile-seconds"), NumberStyles.Integer, CultureInfo.InvariantCulture,
                out requestedSeconds) && requestedSeconds >= 15)
            gullWindowSeconds = requestedSeconds > 90 ? 90f : requestedSeconds;
        gullPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        bool healthAdjusted = false;
        try
        {
            InstanceFatal(gullPlayer != null && gullPlayer.healthHaver != null && gullPlayer.specRigidbody != null
                && gullPlayer.CurrentRoom != null && gullPlayer.CurrentRoom.area != null, "NOT_OBSERVED",
                "gull presentation has a native local player and room");
            gullRoom = gullPlayer.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            int roomIndex = -1, prototypeIndex = -1;
            gullArenaOk = instanceArenaRequested && ProjectileInstanceArena.Validate(gullRoom, out arenaProblem,
                out roomIndex, out prototypeIndex);
            instanceArenaIdentityOk = gullArenaOk;
            instanceArenaProblem = arenaProblem;
            instanceArenaRoomIndex = roomIndex;
            instanceArenaPrototypeIndex = prototypeIndex;
            instanceArenaEntrance = gullArenaOk && ProjectileInstanceArena.IsGeneratedEntrance(gullRoom);
            instanceArenaIdentity = gullArenaOk
                ? ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype) : "-";
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            InstanceFatal(gullArenaOk, "FAIL_ARENA",
                "gull presentation runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            InstanceFatal(instanceArenaEntrance, "FAIL_ARENA",
                "gull presentation runs in the generated entrance room");

            RequestFixtureHealth();
            healthAdjusted = true;
            gullHealthBefore = gullPlayer.healthHaver.GetCurrentHealth();
            InstanceFatal(gullHealthBefore > 0f && !gullPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "gull presentation local player keeps normal damage authority");

            Vector2 center = gullRoom.area.UnitCenter;
            Vector2 spot = center + new Vector2(role == "A" ? -5f : 5f, -2f);
            gullPlayer.WarpToPoint(spot, false, true);
            float settleUntil = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < settleUntil
                && (gullPlayer.IsFalling || Vector2.Distance(gullPlayer.specRigidbody.UnitCenter, spot) > 1.5f))
                yield return null;
            yield return new WaitForSeconds(0.5f);
            Log("GULL-POSITION role=" + role + " spot=" + Vec(spot) + " player=" + Vec(gullPlayer.specRigidbody.UnitCenter));
            yield return Barrier("gull-position");

            gullRunning = true;
            gullArmedAt = Time.realtimeSinceStartup;
            gullNextSnapshotAt = gullArmedAt + 1f;
            gullNextCaptureAt = gullArmedAt;
            BeginProjectileCasePhase(1);
            gullHostBossSequenceStart = GullCounter("bossSequence");
            gullHostOutroSequenceStart = GullCounter("gullOutroSequence");

            if (role == "A")
            {
                string problem;
                bool found = DiscoverGullPrefab(out problem);
                InstanceFatal(found, "NOT_OBSERVED", "gull prefab resolves from the live EnemyDatabase: "
                    + (problem ?? "bound"));
                gullActor = AIActor.Spawn(gullPrefab, center, gullRoom, false,
                    AIActor.AwakenAnimationType.Default, false);
                InstanceFatal(gullActor != null && gullActor.healthHaver != null, "NOT_OBSERVED",
                    "gull boss actor spawned in the fixture arena");
                gullActorName = gullActor.name;
                gullActor.State = AIActor.ActorState.Normal;
                gullActor.IsGone = false;
                gullIntro = gullActor.GetComponent<GatlingGullIntroDoer>();
                InstanceFatal(gullIntro != null, "NOT_OBSERVED", "spawned actor carries GatlingGullIntroDoer");
                // A-family fix (#80) item 5: prefab/actor/IntroDoer/IsBoss are captured here, while
                // every one of them is alive, and the checks read these snapshots. The w2 checks read
                // them after the death chain destroyed the actor, so Unity's fake-null made a spawned,
                // boss-flagged, IntroDoer-carrying actor report bound=False and IsBoss=false.
                gullActorBound = gullActor != null;
                gullIntroBound = gullIntro != null;
                gullHealthHaver = gullActor == null ? null : gullActor.healthHaver;
                gullActorIsBoss = gullHealthHaver != null && gullHealthHaver.IsBoss;
                gullActorSnapshotFrame = Time.frameCount;
                if (gullIntro != null)
                {
                    gullLandingSettings = gullIntro.landingShakeSettings;
                    gullFeatherSettings = gullIntro.featherShakeSettings;
                }
                Log("GULL-ACTOR name=" + gullActorName + " guid=" + gullActor.EnemyGuid
                    + " boss=" + gullActorIsBoss + " max=" + gullActor.healthHaver.GetMaxHealth()
                    + " snapshotFrame=" + gullActorSnapshotFrame);
                float registerUntil = Time.realtimeSinceStartup + 8f;
                while (!GullHostWireRegistered() && Time.realtimeSinceStartup < registerUntil) yield return null;
                InstanceFatal(GullHostWireRegistered(), "NOT_OBSERVED",
                    "gull actor entered the product's own enemy wire table");
                gullIntroWireId = GullHostWireId();
            }
            else
            {
                float replicaUntil = Time.realtimeSinceStartup + 25f;
                while (GullClientActor() == null && Time.realtimeSinceStartup < replicaUntil) yield return null;
                AIActor replica = GullClientActor();
                InstanceFatal(replica != null, "NOT_OBSERVED",
                    "client replica of the gull boss exists in the product's own enemy table");
                gullClientActorSeen = replica != null;
                // #80: the replica carries its own GatlingGullIntroDoer instance. Capture its shake
                // settings, feather prefabs and feather count so the client-side replay can be judged
                // against the very same instances (ShakeSettings/ScreenShakeSettings are plain
                // [Serializable] classes: each peer holds its own deserialized copy).
                if (replica != null)
                {
                    GatlingGullIntroDoer clientIntro = replica.GetComponent<GatlingGullIntroDoer>();
                    if (clientIntro != null)
                    {
                        gullLandingSettings = clientIntro.landingShakeSettings;
                        gullFeatherSettings = clientIntro.featherShakeSettings;
                        gullLandingShake = GullShakeIdentity(gullLandingSettings);
                        gullFeatherShake = GullShakeIdentity(gullFeatherSettings);
                        if (clientIntro.feathersVFX != null) gullFeatherVfxName = clientIntro.feathersVFX.name;
                        if (clientIntro.feathersDebris != null) gullFeatherDebrisName = clientIntro.feathersDebris.name;
                        gullExpectedFeathers = clientIntro.numFeathersToSpawn;
                        gullClientReplayBound = true;
                        Log("GULL-CLIENT-REPLAY bound landing=" + gullLandingShake + " feather=" + gullFeatherShake
                            + " vfx=" + (gullFeatherVfxName ?? "-") + " debris=" + (gullFeatherDebrisName ?? "-")
                            + " feathers=" + gullExpectedFeathers);
                    }
                }
                gullIntroWireId = GullClientWireId(Field<System.Collections.IDictionary>("bossIntroPhaseSeen"));
            }
            yield return Barrier("gull-spawned");

            if (role == "A")
            {
                // The original's own public entry: ConfigureOnPlacement is what the native placement calls
                // (decompiled/GatlingGullIntroDoer.cs:68-72); the arena is an ENTRANCE room with no boss
                // trigger zone, so the sequence is entered explicitly and published as triggerExplicit.
                gullIntro.ConfigureOnPlacement(gullRoom);
                // HandlePlayerWalkIn returns before it fills m_idealStartingPositions when the room has no
                // connected neighbour, and TeleportCoopPlayers then dereferences it in phase 1
                // (decompiled/GatlingGullIntroDoer.cs:91-94, 144, 615). The arena has no real exits, so the
                // two coop landing spots are supplied here and published; no room graph is fabricated.
                try
                {
                    FieldInfo idealField = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_idealStartingPositions");
                    if (idealField != null)
                    {
                        Vector2[] ideal = new Vector2[2];
                        ideal[0] = center + new Vector2(-3f, -3f);
                        ideal[1] = center + new Vector2(3f, -3f);
                        idealField.SetValue(gullIntro, ideal);
                        gullWalkInPositionsSupplied = true;
                        gullWalkInPrimarySpot = ideal[0];
                        gullWalkInSecondarySpot = ideal[1];
                    }
                }
                catch (Exception error) { Log("GULL walk-in positions FAILED " + error.GetType().Name); }
                // HandlePlayerWalkIn dereferences the first connected room's exit definition before the
                // arena's generated exits exist (decompiled/GatlingGullIntroDoer.cs:83-101). The original
                // route is the room's own Entered event; this fixture enters the sequence explicitly and
                // bypasses the walk-in helper by temporarily emptying the arena's own connected-room list,
                // then restoring exactly the same instances. The bypass is published, never hidden.
                try
                {
                    FieldInfo roomsField = AccessTools.Field(typeof(RoomHandler), "connectedRooms");
                    if (roomsField != null)
                    {
                        gullConnectedList = roomsField.GetValue(gullRoom) as System.Collections.IList;
                        if (gullConnectedList != null)
                        {
                            foreach (object item in gullConnectedList)
                            {
                                RoomHandler room = item as RoomHandler;
                                if (room != null) gullSavedRooms.Add(room);
                            }
                            gullConnectedRoomsCount = gullSavedRooms.Count;
                            if (gullSavedRooms.Count > 0)
                            {
                                gullConnectedList.Clear();
                                gullConnectedRoomsBypassed = true;
                                gullConnectedRestored = false;
                            }
                        }
                    }
                }
                catch (Exception error) { Log("GULL connectedRooms bypass FAILED " + error.GetType().Name); }
                bool clear = !GameManager.Instance.PreventPausing;
                InstanceFatal(clear, "NOT_OBSERVED", "GameManager.PreventPausing is clear before the explicit trigger");
                gullIntro.TriggerSequence(gullPlayer);
                GullRestoreConnectedRooms();
                gullIntroTriggered = true;
                gullIntroTriggerFrame = Time.frameCount;
                gullIntroTriggerSeconds = SecondsSinceArm();
                Log("GULL-INTRO-TRIGGER frame=" + gullIntroTriggerFrame + " seconds="
                    + gullIntroTriggerSeconds.ToString("R", CultureInfo.InvariantCulture)
                    + " connectedRooms=" + gullConnectedRoomsCount);
                System.Collections.IDictionary running = Field<System.Collections.IDictionary>("bossIntroPhaseSeen");
                if (running != null) Log("GULL-INTRO product phase table entries=" + running.Count);
                BeginProjectileCasePhase(2);
            }
            yield return Barrier("gull-intro-triggered");
            if (role == "B") BeginProjectileCasePhase(2);

            float introUntil = Time.realtimeSinceStartup + GullIntroWaitSeconds;
            int introHeartbeat = 0;
            while (Time.realtimeSinceStartup < introUntil)
            {
                bool done;
                if (role == "A")
                {
                    done = gullIntroEndFrame >= 0 || !gullIntroRunningSeen && gullPhaseMax >= GullEndPhase;
                    if (!done)
                    {
                        int phase = GullCurrentPhase();
                        if (phase >= GullLandingShakePhase && !gullLandingCaptureDone)
                        { gullLandingCaptureDone = true; yield return GullCapture("landing"); continue; }
                        if (phase >= GullFeatherPhase && !gullFeatherCaptureDone)
                        { gullFeatherCaptureDone = true; yield return GullCapture("feathers"); continue; }
                        if (phase >= GullCardPhase && !gullCardCaptureDone)
                        { gullCardCaptureDone = true; yield return GullCapture("card"); continue; }
                    }
                }
                else
                {
                    done = gullClientIntroSeen && !GullClientIntroFlag() && gullClientPhaseSeen >= GullCardPhase;
                    if (!done && gullClientPhaseSeen >= GullLandingShakePhase && !gullLandingCaptureDone)
                    { gullLandingCaptureDone = true; yield return GullCapture("landing"); continue; }
                    if (!done && gullClientPhaseSeen >= GullFeatherPhase && !gullFeatherCaptureDone)
                    { gullFeatherCaptureDone = true; yield return GullCapture("feathers"); continue; }
                    if (!done && gullClientPhaseSeen >= GullCardPhase && !gullCardCaptureDone)
                    { gullCardCaptureDone = true; yield return GullCapture("card"); continue; }
                }
                if (done) break;
                if (++introHeartbeat % 300 == 0)
                    Log("GULL-INTRO-WAIT role=" + role + " seconds="
                        + (Time.realtimeSinceStartup - gullArmedAt).ToString("F1", CultureInfo.InvariantCulture)
                        + " phase=" + GullCurrentPhase());
                yield return null;
            }
            if (role == "A" && gullIntroEndFrame < 0 && gullPhaseMax >= GullEndPhase)
            {
                gullIntroEndFrame = Time.frameCount;
                gullIntroEndSeconds = SecondsSinceArm();
            }
            yield return Barrier("gull-intro-ended");

            if (role == "A") { yield return GullCapture("intro-end"); }
            // Minimal combat reading: the boss is alive and the bars/health are up; attacks and their
            // trajectories belong to #57/#58 and are not judged here.
            gullCombatStartFrame = Time.frameCount;
            for (int i = 0; i < 30; i++) { RecordGullCombat(); yield return null; }
            yield return Barrier("gull-combat");

            if (role == "A")
            {
                InstanceFatal(gullActor != null && gullActor.healthHaver != null, "NOT_OBSERVED",
                    "gull boss still exists when the death step starts");
                float max = gullActor.healthHaver.GetMaxHealth();
                float damage = max + gullActor.healthHaver.GetCurrentHealth() + 1000f;
                gullDeathRequested = true;
                gullDeathRequestFrame = Time.frameCount;
                gullActor.healthHaver.ApplyDamage(damage, Vector2.zero, "realplay-gull-presentation",
                    CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
                Log("GULL-KILL damage=" + damage.ToString("R", CultureInfo.InvariantCulture)
                    + " max=" + max.ToString("R", CultureInfo.InvariantCulture));
            }
            float deathUntil = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < deathUntil)
            {
                if (role == "A" ? (gullDeathSeen && gullCorpse != null) : GullClientBossDead()) break;
                yield return null;
            }
            if (role == "A" && gullCorpse == null) FindGullCorpse();
            yield return Barrier("gull-killed");

            if (role == "A")
            {
                // The original kill cam starts on the boss death and ends a few seconds later; it triggers
                // the very same doer (decompiled/BossKillCam.cs:132-136). Wait for it when it is running so
                // the fixture never calls TriggerSequence a second time after the original already did.
                float camUntil = Time.realtimeSinceStartup + 20f;
                float camGraceUntil = Time.realtimeSinceStartup + 2f;
                while (Time.realtimeSinceStartup < camUntil)
                {
                    if (GullOutroHasCrows(gullOutro)) { gullOutroTriggeredByNative = true; break; }
                    // Give the original kill cam two seconds to start even when the flag is still false,
                    // so a delayed kill cam cannot be raced by an explicit TriggerSequence.
                    if (!BossKillCam.BossDeathCamRunning && Time.realtimeSinceStartup >= camGraceUntil) break;
                    yield return null;
                }
                if (GullOutroHasCrows(gullOutro)) gullOutroTriggeredByNative = true;
            }

            if (role == "A")
            {
                yield return GullCapture("death");
                InstanceFatal(gullOutro != null, "NOT_OBSERVED",
                    "the corpse must carry GatlingGullOutroDoer after the real death chain (corpse="
                    + (gullCorpseName ?? "<none>") + " scanned=" + gullOutroScanCorpses + ")");
                if (gullOutroTriggeredByNative)
                {
                    // The original kill cam already entered the doer: record that path and do not call it
                    // again (a second TriggerSequence would spawn another 100 crows and replay the audio).
                    gullOutroTriggerSource = "native-killcam";
                    gullOutroTriggered = true;
                    gullOutroTriggerFrame = -1;
                    gullOutroTriggerSeconds = SecondsSinceArm();
                    Log("GULL-OUTRO-NATIVE-TRIGGER frame=" + Time.frameCount);
                }
                else
                {
                    // The original's own outro entry point: BossKillCam.EndSequence calls exactly this
                    // (decompiled/BossKillCam.cs:132-136). When the kill cam did not run in this arena the
                    // fixture enters it explicitly and publishes the source instead of inferring it.
                    gullOutro.TriggerSequence();
                    gullOutroTriggerSource = "explicit";
                    gullOutroTriggerExplicit = true;
                    gullOutroTriggered = true;
                    gullOutroTriggerFrame = Time.frameCount;
                    gullOutroTriggerSeconds = SecondsSinceArm();
                    Log("GULL-OUTRO-TRIGGER frame=" + gullOutroTriggerFrame);
                }
            }
            yield return Barrier("gull-outro-triggered");

            float outroUntil = Time.realtimeSinceStartup + GullOutroWaitSeconds;
            int outroHeartbeat = 0;
            bool crowsCapture = false, escapeCapture = false;
            while (Time.realtimeSinceStartup < outroUntil)
            {
                bool done = role == "A" ? gullOutroEnded : gullClientLifetimeEnded || GullClientOutroDrained();
                if (!done && role == "A" && gullCrowSpawned > 0 && !crowsCapture)
                { crowsCapture = true; yield return GullCapture("crows"); continue; }
                if (!done && role == "B" && gullClientBirdsPeak > 0 && !crowsCapture)
                { crowsCapture = true; yield return GullCapture("crows"); continue; }
                if (!done && role == "A" && gullOutroCrowsEscaped && !escapeCapture)
                { escapeCapture = true; yield return GullCapture("escape"); continue; }
                if (!done && role == "B" && gullClientLifetimeEnded && !escapeCapture)
                { escapeCapture = true; yield return GullCapture("escape"); continue; }
                if (done) break;
                if (++outroHeartbeat % 300 == 0)
                    Log("GULL-OUTRO-WAIT role=" + role + " seconds="
                        + (Time.realtimeSinceStartup - gullArmedAt).ToString("F1", CultureInfo.InvariantCulture)
                        + " crows=" + (role == "A" ? gullCrowSpawned : gullClientBirdsPeak));
                yield return null;
            }
            yield return Barrier("gull-outro-ended");
            if (role == "A" && gullOutroEnded) yield return GullCapture("outro-end");

            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(2f);
            BeginProjectileCasePhase(0);

            if (role == "A" && gullActor != null && !gullActor.healthHaver.IsDead)
                InstanceCheck(false, "the boss really died through the native HealthHaver chain", "FAIL_NATIVE");
            ValidateGullPresentation();
            WriteGullPresentationEvidence(instanceStatus);
            yield return Barrier("gull-evidence");
            WriteGullPresentationEvidence(instanceStatus);
            Log("GULL checks role=" + role + " failures=" + instanceFailures.ToString(CultureInfo.InvariantCulture)
                + " first=" + (instanceFirstFailure == null ? "-" : instanceFirstFailure));
            yield return Barrier("gull-complete");
        }
        finally
        {
            try
            {
                gullRunning = false;
                GullRestoreConnectedRooms();
                if (gullActor != null)
                {
                    UnityEngine.Object.Destroy(gullActor.gameObject);
                    gullActor = null;
                }
                if (gullCorpse != null)
                {
                    UnityEngine.Object.Destroy(gullCorpse);
                    gullCorpse = null;
                }
                for (int i = 0; i < 4; i++)
                {
                    GatlingGullCrowController[] crows = UnityEngine.Object.FindObjectsOfType<GatlingGullCrowController>();
                    if (crows == null || crows.Length == 0) break;
                    for (int n = 0; n < crows.Length; n++)
                        if (crows[n] != null) UnityEngine.Object.Destroy(crows[n].gameObject);
                }
                if (healthAdjusted && fixtureHealthArmed) fixtureHealthRestored = InstanceRestoreFixtureHealth();
                if (instanceStatus == null)
                    instanceStatus = instanceFailures == 0 ? "OBSERVED_REVIEW_REQUIRED" : "FAIL_OR_INTERRUPTED";
                WriteGullPresentationEvidence(instanceStatus);
            }
            catch (Exception error) { Log("GULL cleanup FAILED " + error.GetType().Name + ": " + error.Message); }
        }
    }

    private void GullRestoreConnectedRooms()
    {
        if (gullConnectedRestored || gullConnectedList == null) return;
        try
        {
            for (int i = 0; i < gullSavedRooms.Count; i++)
                if (gullSavedRooms[i] != null) gullConnectedList.Add(gullSavedRooms[i]);
        }
        catch (Exception error) { Log("GULL connectedRooms restore FAILED " + error.GetType().Name); }
        gullConnectedRestored = true;
    }

    // ------------------------------------------------------------------ live reads used by the checks

    private int GullCounter(string name)
    {
        object value = Field<object>(name);
        return value == null ? -1 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    // Counts a product collection without depending on its runtime interface: the finished set is a
    // HashSet<int> (IEnumerable only), the replica tables are Dictionary<int, ...> (IDictionary).
    private static int GullCollectionCount(object value)
    {
        if (value == null) return -1;
        System.Collections.ICollection collection = value as System.Collections.ICollection;
        if (collection != null) return collection.Count;
        System.Collections.IEnumerable sequence = value as System.Collections.IEnumerable;
        if (sequence == null) return -1;
        int count = 0;
        foreach (object item in sequence) count++;
        return count;
    }

    private int GullHostWireId()
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null || gullActor == null) return -1;
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            AIActor actor = Member<AIActor>(state, "actor");
            if (actor != null && ReferenceEquals(actor, gullActor))
                return Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
        }
        return -1;
    }

    private bool GullHostWireRegistered()
    {
        return GullHostWireId() >= 0;
    }

    private AIActor GullClientActor()
    {
        System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
        if (states == null) return null;
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            if (state == null) continue;
            AIActor actor = Member<AIActor>(state, "actor");
            if (actor != null && actor.GetComponent<GatlingGullIntroDoer>() != null) return actor;
        }
        return null;
    }

    private bool GullClientBossDead()
    {
        AIActor actor = GullClientActor();
        if (actor == null) return true;
        if (actor.healthHaver != null && actor.healthHaver.IsDead) return true;
        return actor.gameObject == null;
    }

    private bool GullClientOutroDrained()
    {
        System.Collections.IDictionary replicas = Field<System.Collections.IDictionary>("gullOutroReplicas");
        return replicas != null && replicas.Count == 0 && gullClientOutroFrames > 0;
    }

    private bool GullHostCorpseBound()
    {
        System.Collections.IDictionary bound = Field<System.Collections.IDictionary>("corpseObjectByEntity");
        if (bound == null || gullCorpse == null) return false;
        foreach (DictionaryEntry entry in bound)
            if (entry.Value != null && ReferenceEquals(entry.Value, gullCorpse)) return true;
        return false;
    }

    private int GullHostOutroSources()
    {
        System.Collections.IDictionary sources = Field<System.Collections.IDictionary>("gullOutroSources");
        return sources == null ? 0 : sources.Count;
    }

    private void RecordGullCombat()
    {
        if (gullActor == null || gullActor.healthHaver == null) return;
        gullCombatSamples++;
        gullCombatHostHp = gullActor.healthHaver.GetCurrentHealth();
        gullCombatHostMax = gullActor.healthHaver.GetMaxHealth();
        if (role == "A")
        {
            try
            {
                if (GameUIRoot.Instance != null && GameUIRoot.Instance.bossController != null
                    && GameUIRoot.Instance.bossController.IsActive) gullCombatHostBar = true;
            }
            catch (Exception) { }
        }
        else
        {
            AIActor actor = GullClientActor();
            if (actor != null && actor.healthHaver != null)
            {
                gullCombatClientHp = actor.healthHaver.GetCurrentHealth();
                gullCombatClientMax = actor.healthHaver.GetMaxHealth();
            }
            try
            {
                if (GameUIRoot.Instance != null && GameUIRoot.Instance.bossController != null
                    && GameUIRoot.Instance.bossController.IsActive) gullCombatClientBar = true;
            }
            catch (Exception) { }
        }
    }

    private int gullHostBossSequenceStart = -1, gullHostOutroSequenceStart = -1;
    private int gullHostBossSequenceEnd = -1, gullHostOutroSequenceEnd = -1;
    private string gullActorName;
    private string gullCorpseName;
    private int gullCombatStartFrame = -1;
    private float gullHealthBefore;
    private int gullCombatSamples;
    private float gullCombatHostHp = -1f, gullCombatHostMax = -1f;
    private float gullCombatClientHp = -1f, gullCombatClientMax = -1f;
    private bool gullCombatHostBar, gullCombatClientBar;
    private bool gullDeathRequested;
    private bool gullLandingCaptureDone, gullFeatherCaptureDone, gullCardCaptureDone;
    private bool gullClientIntroSeen;
    private int gullClientNativeRunningFrames;

    // ------------------------------------------------------------------ client replay facts (#80)

    // The six script-direct `AkSoundEngine.PostEvent` calls inside
    // `decompiled/GatlingGullIntroDoer.cs` (449, 461, 474, 501, 517, 542). They bypass both the
    // generic intro prefix and the product's authored-audio callsites, so the client used to lose
    // every one of them; the product now replays them from the replicated phase.
    private static readonly string[] GullScriptAudioEvents = new string[] {
        "Play_ANM_Gull_Shadow_01", "Play_ANM_Gull_Intro_01", "Play_ANM_Gull_Lift_01",
        "Play_ANM_Gull_Descend_01", "Play_ANM_Gull_Flex_01", "Play_UI_boss_intro_01" };
    private const string GullBossMusicEventName = "Play_MUS_Boss_Theme_Gull";
    private const string GullBossMusicStopEventName = "Stop_MUS_Boss_Theme";
    private bool gullClientReplayBound;
    private bool gullMusicStartSeen, gullMusicEndSeen;
    private readonly List<string> gullScriptAudioSeen = new List<string>();
    private readonly List<string> gullScriptAudioMissing = new List<string>();

    private bool GullAudioEventSeen(string eventName)
    {
        for (int i = 0; i < gullAudioRows.Count; i++)
        {
            object value;
            if (!gullAudioRows[i].TryGetValue("event", out value)) continue;
            if (string.Equals(value as string, eventName, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private void GullComputeClientReplay()
    {
        gullScriptAudioSeen.Clear();
        gullScriptAudioMissing.Clear();
        for (int i = 0; i < GullScriptAudioEvents.Length; i++)
        {
            if (GullAudioEventSeen(GullScriptAudioEvents[i])) gullScriptAudioSeen.Add(GullScriptAudioEvents[i]);
            else gullScriptAudioMissing.Add(GullScriptAudioEvents[i]);
        }
        gullMusicStartSeen = GullAudioEventSeen(GullBossMusicEventName);
        // `EndBossMusic` posts `Stop_MUS_Boss_Theme` before the victory theme
        // (`decompiled/DungeonFloorMusicController.cs:195-201`); the stop event is the one the
        // product's outro hook is responsible for on the client.
        gullMusicEndSeen = GullAudioEventSeen(GullBossMusicStopEventName);
        Log("GULL-REPLAY role=" + role + " scriptAudio=" + gullScriptAudioSeen.Count + "/"
            + GullScriptAudioEvents.Length + " missing=" + string.Join(",", gullScriptAudioMissing.ToArray())
            + " musicStart=" + gullMusicStartSeen + " musicEnd=" + gullMusicEndSeen
            + " feathers=" + gullFeatherSpawnCount + " debris=" + gullDebrisSpawnCount
            + " expectedFeathers=" + gullExpectedFeathers);
    }

    // ------------------------------------------------------------------ validation

    private void ValidateGullPresentation()
    {
        gullValidated = true;
        gullHostBossSequenceEnd = GullCounter("bossSequence");
        gullHostOutroSequenceEnd = GullCounter("gullOutroSequence");
        GullComputeClientReplay();
        GullUncovered("the native walk-in coop landing spots",
            "the fixture arena has no connected neighbour, so HandlePlayerWalkIn returns before it fills"
            + " m_idealStartingPositions and phase 1 would dereference null; the fixture supplies the two"
            + " coop landing spots itself and publishes them (no room graph, exit definition or trigger zone"
            + " is fabricated)");
        GullUncovered("the room Entered -> TriggerSequence route into the entrance",
            "the fixture arena is an ENTRANCE-category room with no native boss trigger zone, so the"
            + " original's own sequence is entered by an explicit, recorded TriggerSequence call; the"
            + " room-event route is a different harness (#298)");
        GullUncovered("the ticket's N3 transition phases",
            "the ticket's matrix marks N3 U/U with no confirmed native source, so no phase boundary is invented");
        GullUncovered("the ticket's N2 weapon/summoned-object and independent lighting cells",
            "those matrix cells are U/U in the ticket and their native sources are not bound for this boss;"
            + " this fixture reads only the N2 body/health/bar minimum and claims nothing else");
        GullUncovered("environment, lighting and post-processing restoration at the exit",
            "the ticket's N4/N5 lighting and fade cells are U/U and belong to the room/lighting tickets");
        GullUncovered("Steam and remote four-end layering",
            "tracked by #15; this lane observes one local two-peer window only");
        GullUncovered("the original kill cam trigger path and its timing",
            "the boss death chain may run BossKillCam in this arena (it already did in the first native"
            + " window); the fixture waits for it and records outroTriggerSource, but cannot force or time"
            + " the camera path itself, so only the explicit path is under fixture control");
        // Both former product gaps are closed in this lane and are asserted instead of disclosed:
        // the phase 9 landing shake is replayed from the phase frame with the replica's own settings,
        // and the six script-direct PostEvent calls plus the boss theme start/stop are replayed from
        // the same phase stream (src/EtgMultiplayerGullIntroPresentation.cs). See GullGroupSync.
        GullUncovered("live particle counts of the feather systems",
            "the fixture reads the feather prefab identity and the live ParticleSystem object presence"
            + " (bounded scene scan), not particleCount, so no particle-count threshold is claimed");

        GullGroupOrderEnsure();
        GullGroupWindow();
        GullGroupScreen();
        GullGroupSync();
        GullGroupObject();
        foreach (string group in gullGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!gullGroups.ContainsKey(group)) gullGroups.Add(group, new List<Dictionary<string, object>>());
        }
        gullPassed = !gullHarnessFailed && gullUnobserved.Count == 0 && GullAllChecks();
        instanceStatus = gullHarnessFailed ? "FAIL_HARNESS"
            : gullPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
        if (gullHarnessFailed && instanceFirstFailure == null)
            InstanceCheck(false, "gull harness: " + (gullHarnessReason ?? "unknown"), "FAIL_HARNESS");
    }

    private void GullHarnessFailureIf(bool condition, string reason)
    {
        if (condition) GullHarnessFailure(reason);
    }

    private void GullGroupOrderEnsure()
    {
        foreach (string group in gullGroupOrder)
            if (!gullGroups.ContainsKey(group)) gullGroups.Add(group, new List<Dictionary<string, object>>());
    }

    private void GullGroupObject()
    {
        string group = "objectExists";
        GullGroup(group, gullArenaOk, "the fixture arena identity was verified");
        GullGroup(group, projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        if (role == "A")
        {
            // A-family fix (#80) item 5: these read the spawn-time snapshots, never the destroyed actor.
            GullGroup(group, gullPrefabBound && gullActorBound && gullIntroBound,
                "the discovered prefab, the live actor and its GatlingGullIntroDoer are bound (snapshot frame "
                + gullActorSnapshotFrame + ")");
            GullGroup(group, gullGuid != null && gullGuid.Length > 0, "the discovered prefab carries a real EnemyGuid: " + gullGuid);
            GullGroup(group, gullActorIsBoss,
                "the spawned actor is a real boss (IsBoss=true, captured at snapshot frame " + gullActorSnapshotFrame + ")");
            GullGroup(group, gullIntroTriggered, "the original TriggerSequence ran (explicit entry, frame "
                + gullIntroTriggerFrame + ")");
            GullGroup(group, gullIntroRunningSeen, "the native m_isRunning was observed true");
            GullGroup(group, gullPhaseMax >= GullEndPhase, "the native phase machine reached phase 14 (max=" + gullPhaseMax + ")");
            for (int phase = 0; phase <= GullEndPhase; phase++)
            {
                bool seen = gullPhaseRows.ContainsKey(phase);
                GullGroup(group, seen, "native intro phase " + phase + " was observed");
                if (!seen) GullUnobserved(group, "native intro phase " + phase,
                    "the native phase machine never reported phase " + phase
                    + " (max=" + gullPhaseMax + " unknown=" + gullUnknownPhase + ")");
            }
            GullGroup(group, gullDeathSeen && gullDeathViaHealthHaver && gullDeathFrame >= 0,
                "death ran through the real HealthHaver chain (frame " + gullDeathFrame
                + " source=" + (gullDeathFrameSource ?? "<none>") + ")");
            GullGroup(group, gullCorpseSeen && gullOutroPresent, "a real corpse carries GatlingGullOutroDoer");
            GullGroup(group, gullCrowSpawned == GullExpectedCrows,
                "the outro spawned the original's 100 crows (got " + gullCrowSpawned + ")");
            GullGroup(group, gullFeatherSpawnCount == 1 && gullDebrisSpawnCount == gullExpectedFeathers,
                "phase 11 spawned one feather system and " + gullExpectedFeathers + " debris pieces"
                + " (vfx=" + gullFeatherSpawnCount + " debris=" + gullDebrisSpawnCount + ")");
        }
        else
        {
            GullGroup(group, gullClientActorSeen, "the client owned a replicated gull actor (observed before retirement)");
            GullGroup(group, gullClientBossFrames > 0, "the client received boss frames for the replica");
            GullGroup(group, gullClientPhaseFrames > 0, "the client received intro phase frames");
            GullGroup(group, gullClientPhaseSeen >= GullCardPhase,
                "the client saw the replicated intro reach the portrait phase (max=" + gullClientPhaseSeen + ")");
            GullGroup(group, gullClientNativeRunningFrames == 0,
                "the client does not run the original intro itself (nativeRunningFrames="
                + gullClientNativeRunningFrames + ")");
            GullGroup(group, gullClientOutroFrames > 0, "the client received gull outro frames");
            GullGroup(group, gullClientOutroErrors == 0, "the client's gull outro decoder reported no errors");
            GullGroup(group, gullClientBirdsPeak > 0, "the client drew the crow replica (peak=" + gullClientBirdsPeak + ")");
        }
    }

    private void GullGroupWindow()
    {
        string group = "performance";
        int frames = projectileCaseFrames == null ? 0 : projectileCaseFrames.Count;
        GullGroup(group, gullWindowSeconds >= 15f, "a measured window was requested (" + gullWindowSeconds + " s)");
        GullGroup(group, frames > 0, "the frame series inside the measured window is non-empty (frames=" + frames + ")");
        GullGroup(group, projectileCaseFrameDrops == 0, "the frame series has no dropped rows (drops="
            + projectileCaseFrameDrops + ")");
    }

    private void GullGroupScreen()
    {
        string group = "screenVisible";
        bool landed = false;
        foreach (Dictionary<string, object> row in gullCaptures)
            if ((bool)row["landed"]) landed = true;
        GullGroup(group, landed, "a screenshot of the real sequence landed on disk on this peer");
        if (!landed)
            GullUnobserved(group, "a screenshot of the real sequence on peer " + role,
                gullCaptures.Count == 0 ? "no capture was ever requested" : "no requested PNG became non-empty within the timeout");
        GullGroup(group, !gullCapturesTruncated, "the capture budget covered every offered moment (limit "
            + GullMaximumCapture + ")");
        if (gullCapturesTruncated)
            GullUnobserved(group, "a capture of every moment the sequence offered",
                "the " + GullMaximumCapture + "-capture budget was already spent when a moment arrived");
        if (role == "A")
        {
            GullGroup(group, gullIntroRunningFrames > 0, "the native intro was live on screen (frames="
                + gullIntroRunningFrames + ")");
            GullGroup(group, GullHostEnabledFrames("introEnabledFrames") > 0,
                "the native intro stand-in sprite was enabled on screen");
            GullGroup(group, GullHostEnabledFrames("gunFrames") > 0, "the native gun sprite was enabled on screen");
            GullGroup(group, GullHostEnabledFrames("shadowFrames") > 0, "the native shadow sprite was enabled on screen");
            GullGroup(group, gullFeatherSpawnCount > 0, "the feather particle object was spawned on screen");
        }
        else
        {
            GullGroup(group, gullClientIntroFrames > 0, "the client's replicated intro was live (frames="
                + gullClientIntroFrames + ")");
            GullGroup(group, gullClientIntroEnabledFrames > 0, "the client intro stand-in sprite was enabled on screen");
            GullGroup(group, gullClientGunEnabledFrames > 0, "the client gun sprite was enabled on screen");
            GullGroup(group, gullClientShadowEnabledFrames > 0, "the client shadow sprite was enabled on screen");
        }
        GullGroup(group, gullClientBirdsPeak > 0 || gullCrowSpawned > 0,
            "the crow cluster existed in this peer's own view (host=" + gullCrowSpawned
            + " clientPeak=" + gullClientBirdsPeak + ")");
        GullGroup(group, roomCameraEnabled,
            "the whole-room camera fixture was requested for this run (enabled=" + roomCameraEnabled + ")");
        // The original entrance takes manual camera control, so the fixture is not required to own the
        // camera while the intro runs; only a peer whose snapshots never saw a camera at all is a hole.
        if (roomCameraEnabled && roomCameraApplied == null && role == "B")
            GullUnobserved(group, "the whole-room camera fixture posing the camera",
                "the fixture was enabled but never owned the camera on this peer, so its pictures are"
                + " native-zoom views that cannot contain the whole arena");
    }

    private int GullHostEnabledFrames(string field)
    {
        int total = 0;
        foreach (Dictionary<string, object> row in gullPhaseRows.Values)
        {
            object value;
            if (row.TryGetValue(field, out value)) total += Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        return total;
    }

    private void GullGroupSync()
    {
        string group = "peersSync";
        int produced = gullHostBossSequenceEnd - gullHostBossSequenceStart;
        if (role == "A")
        {
            GullGroup(group, gullIntroWireId >= 0, "the authority registered the boss in its own wire table (wireId="
                + gullIntroWireId + ")");
            GullGroup(group, produced > 0, "the authority produced boss state frames (" + produced + ")");
            GullGroup(group, gullIntroTriggered && gullIntroRunningSeen, "the authority's own intro was triggered and seen");
            GullGroup(group, gullIntroEndFrame >= 0, "the authority's own intro ended inside the window (frame="
                + gullIntroEndFrame + ")");
            GullGroup(group, gullDeathSeen, "the authority's own death chain ran");
            GullGroup(group, gullHostCorpseBoundSeen, "the product bound the native gull corpse (observed during the outro)");
            GullGroup(group, gullHostOutroSourcesPeak > 0, "the product registered a gull outro source (peak "
                + gullHostOutroSourcesPeak + ", the table is drained by the time the window closes)");
            GullGroup(group, gullOutroTriggered && gullOutroTriggerSource != null,
                "the original outro sequence ran (source=" + (gullOutroTriggerSource ?? "<none>")
                + ", native=" + gullOutroTriggeredByNative + ", explicit=" + gullOutroTriggerExplicit + ")");
            GullGroup(group, gullCrowSpawned == GullExpectedCrows, "the authority's alive crow list held 100 crows");
            GullGroup(group, (gullHostOutroSequenceEnd - gullHostOutroSequenceStart) > 0,
                "the authority produced gull outro frames (" + (gullHostOutroSequenceEnd - gullHostOutroSequenceStart) + ")");
            GullGroup(group, gullLandingShakeSeen, "the authority's own phase 9 landing shake ran");
            GullGroup(group, gullFeatherShakeSeen, "the authority's own phase 11 feather shake ran");
            GullGroup(group, gullOutroAudioSeen, "the outro audio event was posted by the original");
            GullGroup(group, gullScriptAudioMissing.Count == 0,
                "the original posted all 6 script-direct entrance audio events (missing="
                + string.Join(",", gullScriptAudioMissing.ToArray()) + ")");
            GullGroup(group, gullMusicStartSeen, "the original started " + GullBossMusicEventName);
            GullGroup(group, gullMusicEndSeen, "the original ended the boss theme through EndBossMusic");
            if (!gullLandingShakeSeen)
                GullUnobserved(group, "the native landing screen shake", "DoScreenShake was never recorded for the landing settings");
        }
        else
        {
            GullGroup(group, gullClientPhaseSeen >= 0, "the client saw a replicated intro phase");
            GullGroup(group, gullClientBossFrames > 0, "the client received the boss channel (frames=" + gullClientBossFrames + ")");
            GullGroup(group, gullClientIntroFrames > 0, "the client's own intro state was reached");
            GullGroup(group, gullClientBirdsPeak > 0, "the client's crow replica reached a non-zero count");
            GullGroup(group, gullClientOutroFrames > 0, "the client accepted gull outro frames (" + gullClientOutroFrames + ")");
            GullGroup(group, gullClientOutroErrors == 0, "the client decoder reported no errors");
            GullGroup(group, gullClientBodyHidden, "the client hid the corpse body at the end of the outro");
            // #80 client replay: every fact below is read from this peer's own hooks and tables.
            GullGroup(group, gullLandingShakeSeen && gullFeatherShakeSeen,
                "the client replayed both the phase 9 landing shake and the phase 11 feather shake");
            GullGroup(group, gullScriptAudioMissing.Count == 0,
                "the client replayed all 6 script-direct entrance audio events (missing="
                + string.Join(",", gullScriptAudioMissing.ToArray()) + ")");
            GullGroup(group, gullMusicStartSeen, "the client started " + GullBossMusicEventName);
            GullGroup(group, gullMusicEndSeen,
                "the client ended the boss theme (" + GullBossMusicStopEventName + ") at the replicated death");
            GullGroup(group, gullFeatherSpawnCount > 0 && gullDebrisSpawnCount >= gullExpectedFeathers,
                "the client replayed the feather burst (vfx=" + gullFeatherSpawnCount + " debris="
                + gullDebrisSpawnCount + " expectedDebris=" + gullExpectedFeathers + ")");
            GullGroup(group, gullClientLifetimeEnded || GullClientOutroDrained(),
                "the client's outro replica ended inside the window");
            if (!gullClientLifetimeEnded && !GullClientOutroDrained())
                GullUnobserved(group, "the client's outro termination",
                    "no lifetime end and no drained replica table was observed inside the window");
        }
        if (produced <= 0 && role == "A")
            GullUnobserved(group, "boss state frames produced by the authority",
                "the product's own bossSequence counter did not advance, so no 0x70 frame could carry the intro");
    }

    private void GullGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!gullGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            gullGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        gullChecks.Add(new Dictionary<string, object> { { "name", group + ": " + name }, { "passed", passed } });
        Log("GULL-GROUP-" + group + " " + passed + " " + name);
    }

    private void GullUnobserved(string group, string name, string why)
    {
        gullUnobserved.Add(group + ": " + name + " -- " + why);
        Log("GULL-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void GullUncovered(string name, string why)
    {
        gullUncovered.Add(name + " -- " + why);
    }

    private void GullHarnessFailure(string reason)
    {
        if (!gullHarnessFailed) gullHarnessReason = reason;
        gullHarnessFailed = true;
        Log("GULL-HARNESS-FAIL " + reason);
    }

    private bool GullAllChecks()
    {
        if (gullHarnessFailed) return false;
        if (gullUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in gullChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in gullGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!gullGroups.TryGetValue(group, out checks) || checks.Count == 0) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> GullGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!gullGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in gullUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks.ToArray());
    }

    // ------------------------------------------------------------------ evidence

    private void WriteGullPresentationEvidence(string status)
    {
        try
        {
            List<float> times = new List<float>();
            int over50 = 0, over100 = 0;
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "gull-frames.tsv")))
            {
                writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
                if (projectileCaseFrames != null)
                {
                    foreach (ProjectileCaseFrame frame in projectileCaseFrames)
                    {
                        writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                            + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                            + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                        if (frame.phase != 2) continue;
                        times.Add(frame.ms);
                        if (frame.ms > 50f) over50++;
                        if (frame.ms > 100f) over100++;
                    }
                }
            }
            times.Sort();
            Dictionary<string, object> performance = ChancebulonObject(
                "frames", times.Count,
                "frameDrops", projectileCaseFrameDrops,
                "p50", GullPercentile(times, 0.50),
                "p95", GullPercentile(times, 0.95),
                "p99", GullPercentile(times, 0.99),
                "max", times.Count == 0 ? -1f : times[times.Count - 1],
                "over50", over50, "over100", over100,
                "measurement", gullMeasurement);
            Dictionary<string, object> groups = new Dictionary<string, object>();
            foreach (string group in gullGroupOrder) groups.Add(group, GullGroupRow(group));
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", GullIssue, "instanceId", projectileInstanceId,
                "projectileId", GullProjectileId, "role", role, "measurement", gullMeasurement,
                "validated", gullValidated, "passed", gullPassed,
                "harnessFailed", gullHarnessFailed, "harnessReason", gullHarnessReason,
                "status", gullHarnessFailed ? "FAIL_HARNESS"
                    : gullPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
                "selector", "boss-presentation/gull-normal",
                "introType", typeof(GatlingGullIntroDoer).FullName,
                "outroType", typeof(GatlingGullOutroDoer).FullName,
                "crowType", typeof(GatlingGullCrowController).FullName,
                "arenaRequested", instanceArenaRequested,
                "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance,
                "arenaIdentity", instanceArenaIdentity,
                "arenaProblem", instanceArenaProblem,
                "arenaLayoutHash", instanceArenaLayoutHash,
                "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "fixtureHealth", InstanceFixtureHealth,
                "fixtureHealthAdjusted", fixtureHealthAdjusted,
                "fixtureHealthRestored", fixtureHealthRestored,
                "fixtureHealthPlayers", fixtureHealthPlayers.Count,
                "fixtureHealthOneshot", InstanceFixtureHealthOneShot,
                "fixtureHealthScope", "every PlayerController in this process, one native instance window; restored at teardown",
                "collisionAndDamageUnmodified", true,
                "nativeEffectsUnmodified", true,
                "entry", gullEntry, "enemyGuid", gullGuid, "prefab", gullPrefabName, "actor", gullActorName,
                "featherPrefab", gullFeatherVfxName, "debrisPrefab", gullFeatherDebrisName,
                "expectedFeathers", gullExpectedFeathers,
                "portedSettings", gullPortraitSettings,
                "landingShakeSettings", gullLandingShake, "featherShakeSettings", gullFeatherShake,
                "bankScanned", gullBankScanned, "bankMatches", gullBankMatches,
                "bankNoIntro", gullBankNoIntro, "bankNoHealth", gullBankNoHealth,
                "bankNotBoss", gullBankNotBoss, "bankNoResources", gullBankNoResources,
                "bankNoCorpse", gullBankNoCorpse, "bankScan", gullBankScan.ToArray(),
                "wireId", gullIntroWireId,
                "triggerExplicit", gullIntroTriggered,
                "triggerFrame", gullIntroTriggerFrame, "triggerSeconds", gullIntroTriggerSeconds,
                "walkInPositionsSupplied", gullWalkInPositionsSupplied,
                "walkInPrimarySpot", Vec(gullWalkInPrimarySpot),
                "walkInSecondarySpot", Vec(gullWalkInSecondarySpot),
                "connectedRoomsBypassed", gullConnectedRoomsBypassed,
                "connectedRoomsRestored", gullConnectedRestored,
                "connectedRoomsCount", gullConnectedRoomsCount,
                "introRunningFrames", gullIntroRunningFrames,
                "introPhaseMax", gullPhaseMax,
                "introUnknownPhase", gullUnknownPhase,
                "introPhaseRowsDropped", gullPhaseRowsDropped,
                "introPhaseLimit", GullPhaseLimit,
                "introEndFrame", gullIntroEndFrame, "introEndSeconds", gullIntroEndSeconds,
                "portraitHostSeen", gullPortraitHostSeen, "portraitClientSeen", gullPortraitClientSeen,
                "landingShakeSeen", gullLandingShakeSeen, "featherShakeSeen", gullFeatherShakeSeen,
                "clientReplayBound", gullClientReplayBound,
                "scriptAudioEvents", GullScriptAudioEvents,
                "scriptAudioSeen", gullScriptAudioSeen.ToArray(),
                "scriptAudioMissing", gullScriptAudioMissing.ToArray(),
                "musicStartSeen", gullMusicStartSeen, "musicEndSeen", gullMusicEndSeen,
                "featherSpawnCount", gullFeatherSpawnCount, "debrisSpawnCount", gullDebrisSpawnCount,
                "audioRowsDropped", gullAudioRowsDropped,
                "spawnRowsDropped", gullSpawnRowsDropped,
                "shakeRowsDropped", gullShakeRowsDropped,
                "deathSeen", gullDeathSeen, "deathViaHealthHaver", gullDeathViaHealthHaver,
                "deathRequested", gullDeathRequested, "deathAllowCorpse", gullDeathAllowCorpse,
                "deathRequestFrame", gullDeathRequestFrame, "deathFrameSource", gullDeathFrameSource,
                "deathToOutroFrames", gullDeathFrame >= 0 && gullOutroTriggerFrame >= gullDeathFrame
                    ? gullOutroTriggerFrame - gullDeathFrame : -1,
                "deathFrame", gullDeathFrame, "deathSeconds", gullDeathSeconds,
                "corpse", gullCorpseName, "corpseBound", GullHostCorpseBound(),
                "outroPresent", gullOutroPresent, "outroTriggered", gullOutroTriggered,
                "outroTriggerSource", gullOutroTriggerSource,
                "outroTriggerExplicit", gullOutroTriggerExplicit,
                "outroTriggeredByNative", gullOutroTriggeredByNative,
                "outroScanCorpses", gullOutroScanCorpses,
                "outroCrowsFieldBound", GullOutroCrowsField != null,
                "outroTriggerFrame", gullOutroTriggerFrame, "outroTriggerSeconds", gullOutroTriggerSeconds,
                "crowSpawned", gullCrowSpawned, "crowPeak", gullCrowPeak,
                "crowRowsDropped", gullCrowRowsDropped,
                "shrinkRowsDropped", gullShrinkRowsDropped,
                "outroBodyHidden", gullOutroBodyHidden, "outroShadowDestroyed", gullOutroShadowDestroyed,
                "outroCrowsEscaped", gullOutroCrowsEscaped, "outroEnded", gullOutroEnded,
                "outroEndFrame", gullOutroEndFrame, "outroEndSeconds", gullOutroEndSeconds,
                "outroAudioSeen", gullOutroAudioSeen,
                "hostOutroSources", GullHostOutroSources(),
                "clientActorSeen", gullClientActorSeen,
                "hostOutroSourcesPeak", gullHostOutroSourcesPeak, "hostCorpseBoundSeen", gullHostCorpseBoundSeen,
                "hostBossFramesProduced", gullHostBossSequenceEnd - gullHostBossSequenceStart,
                "hostOutroFramesProduced", gullHostOutroSequenceEnd - gullHostOutroSequenceStart,
                "clientPhaseSeen", gullClientPhaseSeen,
                "clientBossFrames", gullClientBossFrames,
                "clientPhaseFrames", gullClientPhaseFrames,
                "clientIntroFrames", gullClientIntroFrames,
                "clientNativeRunningFrames", gullClientNativeRunningFrames,
                "clientMaxIntroSprite", gullClientMaxIntroSprite,
                "clientMaxGunSprite", gullClientMaxGunSprite,
                "clientMaxShadowSprite", gullClientMaxShadowSprite,
                "clientIntroEnabledFrames", gullClientIntroEnabledFrames,
                "clientGunEnabledFrames", gullClientGunEnabledFrames,
                "clientShadowEnabledFrames", gullClientShadowEnabledFrames,
                "clientOutroFrames", gullClientOutroFrames,
                "clientOutroFramesByProduct", gullClientOutroFramesByProduct,
                "clientOutroErrors", gullClientOutroErrors,
                "clientBirdsPeak", gullClientBirdsPeak, "clientBirdsFinal", gullClientBirdsFinal,
                "clientBirdsPeakFrame", gullClientBirdsPeakFrame,
                "clientCrowSamplesDropped", gullClientCrowSamplesDropped,
                "clientBodyHidden", gullClientBodyHidden, "clientShadowHidden", gullClientShadowHidden,
                "clientLifetimeEnded", gullClientLifetimeEnded,
                "clientLifetimeEndFrame", gullClientLifetimeEndFrame,
                "clientLifetimeEndSeconds", gullClientLifetimeEndSeconds,
                "clientCrowDeltaMax", gullClientCrowDeltaMax,
                "combatSamples", gullCombatSamples,
                "combatHostHp", gullCombatHostHp, "combatHostMax", gullCombatHostMax,
                "combatClientHp", gullCombatClientHp, "combatClientMax", gullCombatClientMax,
                "combatHostBar", gullCombatHostBar, "combatClientBar", gullCombatClientBar,
                "windowSeconds", gullWindowSeconds,
                "snapshotRowsDropped", gullSnapshotRowsDropped,
                "captureFailed", gullCaptureFailed, "capturesTruncated", gullCapturesTruncated,
                "roomCameraEnabled", roomCameraEnabled,
                "roomCameraAppliedName", roomCameraApplied == null ? "null" : roomCameraApplied.name,
                "roomCameraFixtureFrames", gullCameraFixtureFrames,
                "captureLimit", GullMaximumCapture,
                "phases", GullPhaseRowsArray(),
                "attachments", gullAttachmentRows.ToArray(),
                "audio", gullAudioRows.ToArray(),
                "spawns", gullSpawnRows.ToArray(),
                "shakes", gullShakeRows.ToArray(),
                "snapshots", gullSnapshotRows.ToArray(),
                "crows", gullCrowRows.ToArray(),
                "shrinks", gullShrinkRows.ToArray(),
                "clientCrowSamples", gullClientCrowSamples.ToArray(),
                "captures", gullCaptures.ToArray(),
                "performance", performance,
                "groups", groups,
                "checks", gullChecks.ToArray(),
                "hooks", gullHookRows.ToArray(),
                "hooksFailed", BossPresentationProbeGuard.HookFailures(gullHookRows),
                "hookFailures", GullHookFailureLines(),
                "serializer", "managed:FullSerializer.fsSerializer write + fsJsonParser read-back"
                    + " (JsonUtility is never used: it drops List contents both ways, FI-008)",
                "audioPriorityRows", gullPriorityAudioRows, "audioGullRows", gullGullAudioRows,
                "actorSnapshotFrame", gullActorSnapshotFrame,
                "actorBound", gullActorBound, "introBound", gullIntroBound,
                "actorIsBoss", gullActorIsBoss,
                "unobserved", gullUnobserved.ToArray(),
                "uncovered", gullUncovered.ToArray(),
                "boundary", "Observation fixture only. The authority spawns the real GatlingGull prefab found in"
                    + " the live EnemyDatabase in the generated fixture arena, enters the original entrance through"
                    + " GatlingGullIntroDoer.TriggerSequence, reaches death only through HealthHaver.ApplyDamage, and"
                    + " enters the original outro through GatlingGullOutroDoer.TriggerSequence (the same entry"
                    + " BossKillCam.EndSequence calls) only when the original kill cam did not already trigger it;"
                    + " outroTriggerSource records native-killcam or explicit. The client is judged from the product's own bossIntro*/"
                    + " gullOutro* tables and from its visible replica objects, never from the authority's numbers."
                    + " No src/ file, time-scale timeline, damage value, collision layer or wire revision is changed.");
            gullLifecycle.Publish(evidence);
            gullPollFault.Publish(evidence, "clientOutroPoll");
            gullFrameFault.Publish(evidence, "framePoll");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("gull evidence serialization failed: " + result.FormattedMessages);
            string evidencePath = Path.Combine(output, "projectile-instance.json");
            File.WriteAllText(evidencePath, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            // A-family fix (#80): every list is written, read back from the exact file and counted.
            // FullSerializer's parser is used on purpose (JsonUtility drops List contents both ways).
            CheckGullEvidenceReadBack(evidencePath);
            evidence["writeRead"] = gullWriteReadRows.ToArray();
            evidence["writeReadOk"] = BossPresentationProbeGuard.AllWriteReadOk(gullWriteReadRows);
            evidence["writeReadInvalid"] = gullWriteReadInvalid.ToArray();
            evidence["writeReadSerializer"] = "managed:FullSerializer.fsJsonParser reads the written file";
            fsResult second = new fsSerializer().TrySerialize(evidence, out data);
            if (second.Failed) throw new InvalidDataException("gull evidence re-serialization failed: " + second.FormattedMessages);
            File.WriteAllText(evidencePath, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            // The final file also carries the writeRead list itself: verify that exact file again.
            CheckGullEvidenceReadBack(evidencePath);
            evidence["writeRead"] = gullWriteReadRows.ToArray();
            evidence["writeReadOk"] = BossPresentationProbeGuard.AllWriteReadOk(gullWriteReadRows);
            evidence["writeReadInvalid"] = gullWriteReadInvalid.ToArray();
            evidence["writeReadFinalOk"] = BossPresentationProbeGuard.AllWriteReadOk(gullWriteReadRows);
            fsResult third = new fsSerializer().TrySerialize(evidence, out data);
            if (third.Failed) throw new InvalidDataException("gull evidence final serialization failed: " + third.FormattedMessages);
            File.WriteAllText(evidencePath, fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            Log("GULL evidence status=" + status + " role=" + role
                + " phases=" + gullPhaseRows.Count + " crows=" + gullCrowSpawned
                + " clientBirds=" + gullClientBirdsPeak + " failures=" + instanceFailures);
        }
        catch (Exception error)
        {
            Log("GULL evidence write FAILED " + error.GetType().Name + ": " + error.Message);
        }
    }

    // A-family (#80) write/read self-check: the written file is parsed back and each list's row
    // count must equal the in-memory count. Empty required lists are named INVALID(fixture:empty-list).
    private string[] GullHookFailureLines()
    {
        List<string> lines = new List<string>();
        for (int i = 0; i < gullHookRows.Count; i++)
        {
            Dictionary<string, object> row = gullHookRows[i];
            object applied;
            if (row == null || !row.TryGetValue("applied", out applied) || Convert.ToBoolean(applied, CultureInfo.InvariantCulture)) continue;
            object target, error;
            row.TryGetValue("target", out target);
            row.TryGetValue("error", out error);
            lines.Add("GULL-HOOK name=fail " + Convert.ToString(target, CultureInfo.InvariantCulture) + ": "
                + Convert.ToString(error, CultureInfo.InvariantCulture));
        }
        return lines.ToArray();
    }

    private void CheckGullEvidenceReadBack(string path)
    {
        gullWriteReadRows.Clear();
        gullWriteReadInvalid.Clear();
        try
        {
            fsData parsed = fsJsonParser.Parse(File.ReadAllText(path));
            Dictionary<string, fsData> root = parsed == null || !parsed.IsDictionary ? null : parsed.AsDictionary;
            bool host = role == "A";
            // Role-required lists: a zero count here is a fixture observation hole, named
            // INVALID(fixture:empty-list). Lists that are legitimately empty on one role stay optional.
            AddGullWriteRead(root, "phases", GullPhaseRowsArray().Length, host);
            AddGullWriteRead(root, "attachments", gullAttachmentRows.Count, host);
            AddGullWriteRead(root, "audio", gullAudioRows.Count, host);
            AddGullWriteRead(root, "spawns", gullSpawnRows.Count, host);
            AddGullWriteRead(root, "shakes", gullShakeRows.Count, host);
            AddGullWriteRead(root, "snapshots", gullSnapshotRows.Count, false);
            AddGullWriteRead(root, "crows", gullCrowRows.Count, host);
            AddGullWriteRead(root, "shrinks", gullShrinkRows.Count, false);
            AddGullWriteRead(root, "clientCrowSamples", gullClientCrowSamples.Count, !host);
            AddGullWriteRead(root, "captures", gullCaptures.Count, true);
            AddGullWriteRead(root, "hooks", gullHookRows.Count, true);
            AddGullWriteRead(root, "checks", gullChecks.Count, true);
            Log("GULL-WRITEREAD rows=" + gullWriteReadRows.Count + " failed="
                + BossPresentationProbeGuard.WriteReadFailures(gullWriteReadRows)
                + " invalid=" + string.Join(";", gullWriteReadInvalid.ToArray()));
        }
        catch (Exception error)
        {
            gullWriteReadInvalid.Add("INVALID(fixture:write-read-error:" + BossPresentationProbeGuard.FirstLine(error.Message) + ")");
            Log("GULL-WRITEREAD FAILED " + BossPresentationProbeGuard.Describe(error));
        }
    }

    private void AddGullWriteRead(Dictionary<string, fsData> root, string label, int writeCount, bool required)
    {
        fsData node;
        int readCount = root != null && root.TryGetValue(label, out node) && node != null && node.IsList
            ? node.AsList.Count : -1;
        Dictionary<string, object> row = BossPresentationProbeGuard.WriteReadRow(label, writeCount, readCount);
        gullWriteReadRows.Add(row);
        object invalid;
        if (row.TryGetValue("invalid", out invalid) && invalid != null)
            gullWriteReadInvalid.Add(Convert.ToString(invalid, CultureInfo.InvariantCulture) + ":" + label);
        if (required && writeCount == 0)
            gullWriteReadInvalid.Add(BossPresentationProbeGuard.EmptyList + ":" + label);
    }

    private Dictionary<string, object>[] GullPhaseRowsArray()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int phase = 0; phase <= GullEndPhase; phase++)
        {
            Dictionary<string, object> row;
            if (gullPhaseRows.TryGetValue(phase, out row)) rows.Add(row);
        }
        return rows.ToArray();
    }

    private static float GullPercentile(List<float> sorted, double fraction)
    {
        if (sorted == null || sorted.Count == 0) return -1f;
        int index = (int)Math.Round((sorted.Count - 1) * fraction);
        if (index < 0) index = 0;
        if (index >= sorted.Count) index = sorted.Count - 1;
        return sorted[index];
    }
}
