﻿using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// Sustained-combat load test for docs/host-stutter-sync-plan-v2.md sections
// 11.3/11.4.  The point is to reproduce, on demand, the load that made the host
// stutter in real play: a native combat room full of live enemies firing
// bullets, four players continuously firing their own guns, and every sync
// path (enemy snapshots, projectile snapshots, shots, vitals, hit requests)
// active at once.  The host then reports whole-session distributions and
// asserts the plan's release gates.
public sealed partial class FourPlayerScenario
{
    private const string StutterEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan
    // 玩家保命**只改血条**，不靠护甲（用户要求）：`Armor > 0` 时每一次命中都会
    // `Armor -= 1` → `PlayerController.OnLostArmor()` → `ForceBlank()`
    // （`decompiled/HealthHaver.cs:689-696` → `decompiled/PlayerController.cs:4241-4243`）⇒ 半径 25 的
    // 清屏把场上弹幕一次性抹掉 —— 这一档量的正是**帧时/卡顿**与弹幕负载，被清一次场就全废。
    private const float StutterHealthRefillFraction = 0.5f;
    private const int GameplayRoomsBeforeDescend = 3;
    // One forced-move leg.  Short enough that a leg pinned on geometry ends
    // before the stuck detector fires, long enough for a two-cell hop.
    private const float GameplayLegSeconds = 0.8f;

    private RoomHandler stutterRoom;
    private Vector2 stutterAnchor;
    private readonly List<AIActor> stutterEnemies = new List<AIActor>();
    private float stutterFireAt;
    private float stutterRespawnAt;
    private float stutterArmorAt;
    private float stutterSampleAt;
    private int stutterFireCursor;

    // ---- plan 11.3.5: heavy late-game weapon load ----
    // The soak used whatever the character started with.  A late-game gun
    // fires a much larger volley, so the same session carries far more
    // replicated player shots, meshes and local projectiles.
    private int stutterHeavyBps;
    private string stutterHeavyName = "";
    private int stutterEnemyTarget;
    private bool stutterBlankDone;

    // ---- party output / blank reachability ----
    // The fixture used to stand everyone on the room's bounding-box centre and
    // only ever checked the blank user's own counter: players parked inside a
    // wall pocket silently halved the load, and a blank that never left its
    // origin passed.  Both are compared against pre-soak snapshots now.
    private double[] stutterDamageBefore;
    private long stutterBlankReplaysBefore;
    private long stutterBlankReceivedBefore;
    private long stutterBlankRequestsBefore;

    // ---- plan 11.3.6: adversarial capacity tier ----
    // The host floods two clients with well-formed snapshots for ids that do
    // not exist.  Every id goes through the real socket, decode, pending-pose
    // ledger, missing-id request and host REMOVE compensation, so the cache
    // caps are exercised as code paths rather than only bounded on paper.
    private int stutterFloodIds;
    private long stutterFloodPackets;
    private int stutterWorstPoses, stutterWorstTombstones, stutterWorstMissing;
    private readonly int[] stutterFloodCursors = new int[4];

    // ---- plan 11.3.4: quantified short bidirectional outages ----
    // Role C loses both directions for a fixed 0.5s/2s while the host kills one
    // enemy and respawns another: after recovery the terminal state, the new
    // definition and a deliberately stale packet all have to be handled once.
    private static bool stutterBlackout;
    private int stutterBlockedIncoming, stutterBlockedOutgoing;
    private double stutterOutageSeconds;
    private float stutterOutageStartedAt, stutterOutageReleaseAt, stutterOutageReconvergeMs = -1f;
    private bool stutterOutageArmed, stutterOutageFinished, stutterOutageSnapshotted;
    private bool stutterOutageVictimKilled, stutterOutageInjected, stutterOutageChecked;
    private int stutterOutageVictimId = -1;
    // The receiver publishes which live entity ids the host should attack with
    // the deliberately stale sample.  The per-entity ordering rule only applies
    // to an entity the receiver already tracks in its live state map; an id it
    // has never seen takes the definition-recovery path, where there is no
    // previously applied sample to order against.
    private int stutterOutageStaleTarget = -1;
    private List<int> stutterOutageStaleTargets = new List<int>();
    private long stutterInjectedSeen;
    private int stutterInjectedId = -1;
    private long stutterInjectedSeq = -1;
    private long stutterOutageReplacementIds;
    private long stutterOutageStaleBefore = -1;
    private HashSet<int> stutterOutageIdsBefore = new HashSet<int>();
    private static readonly Dictionary<uint, float> stutterHitAckApplied = new Dictionary<uint, float>();
    private static long stutterHitAckConflicts;
    private string stutterOutageSummary = "";

    // ---- E03 long-horizon replay (plan 8.6: "600s 后重放") ----
    // The short outage replays a crafted sample a couple of seconds later.  This
    // one holds a *real* broadcast snapshot byte-for-byte, kills the entity it
    // names so an exact tombstone exists, and replays the same datagram after a
    // long gap (600s by default) through the product's own broadcast entry point.
    private double stutterLongReplaySeconds;
    private byte[] stutterLongHeldPacket;
    private string stutterLongHeldHash = "";
    private int stutterLongHeldId = -1;
    private int stutterLongHeldRecords;
    private float stutterLongCapturedAt = -1f;
    private float stutterLongKilledAt = -1f;
    private float stutterLongReplayedAt = -1f;
    private bool stutterLongCaptureArmed, stutterLongKillDone, stutterLongReplayDone, stutterLongVerified;
    private long stutterLongReplaySeen;
    private int stutterLongSeenId = -1;
    private long stutterLongRejectsBefore = -1;
    private long stutterLongCounterBefore = -1;
    private long stutterLongCounterAfter = -1;
    private int stutterLongLiveBefore = -1;
    private string stutterLongSummary = "";

    // ---- R6-P02 (plan 9.6): service for the client that is NOT flooded ----
    // B and D take the synthetic id flood; C must keep getting its own business
    // (blank, hit claims, pickups) committed with a bounded local age while that
    // happens.  Ages come from the product's own received->applied instrumentation.
    private long stutterServiceBlankBefore = -1;
    private long stutterServiceBlockBefore = -1;
    private double stutterServiceMaxAgeMs = -1.0;
    private double stutterServiceP99AgeMs = -1.0;
    private long stutterServiceHitsBefore = -1;
    private string stutterServiceSummary = "";
    // Protocol 23 (R6-P02): the flood window's own commit-age maximum plus the
    // two counters that prove the relay stream had no hole for the unflooded
    // client's own blank (30 gap-grace abandons per 150s soak before the fix).
    private bool stutterServiceWindowOpened;
    private double stutterServiceWindowMaxMs = -1.0;
    private string stutterServiceWindowPhase = "";
    private long stutterServiceGapsBefore = -1;
    private long stutterServiceEchoesBefore = -1;
    private long stutterServiceWindowSeconds = -1;
    private int stutterLongExpectedLength = -1;
    private string stutterLongMechanism = "";
    private double stutterLongPublishedGap = -1;

    private IEnumerator RunStutterScenario()
    {
        float seconds = FloatArg("-etgm-stutter-seconds", 120f);
        // The shared Mark/AllMarked helpers assume four roles; this scenario
        // can also run host + N clients for scheduling comparisons.
        int participants = (int)FloatArg("-etgm-stutter-peers", 3f) + 1;
        int enemyTarget = (int)FloatArg("-etgm-stutter-enemies", 10f);
        stutterEnemyTarget = enemyTarget;
        float fireInterval = FloatArg("-etgm-stutter-fire", 0.2f);
        if (fireInterval < 0.05f) fireInterval = 0.05f;
        // R7.1: the requested load and the requested duration are what the verdict measures
        // against; the variant names which of the two load questions this run answers.
        stutterSecondsRequested = seconds;
        stutterFireInterval = fireInterval;
        string variantArg = Argument(Environment.GetCommandLineArgs(), "-etgm-stutter-variant");
        stutterVariant = variantArg == StutterWorkloadAccounting.VariantResident
            ? StutterWorkloadAccounting.VariantResident : StutterWorkloadAccounting.VariantChurn;
        int heavy = (int)FloatArg("-etgm-stutter-heavy", 0f);
        stutterOutageSeconds = FloatArg("-etgm-stutter-outage", 0f);
        // Startup assembly budget.  It only decides how long the four processes
        // wait for each other BEFORE the soak; every release gate below is
        // unchanged.  A lossy link needs a longer assembly window because the
        // join handshake itself is retried, and the runner scales it from the
        // configured latency/jitter/loss instead of relaxing any measurement.
        float stutterBarrier = FloatArg("-etgm-stutter-barrier", 60f);
        stutterFloodIds = (int)FloatArg("-etgm-stutter-flood-ids", 0f);
        stutterLongReplaySeconds = FloatArg("-etgm-stutter-long-replay", 0f);

        // The shared harness caps the frame rate at 30 FPS; the soak picks its
        // own target.  Four instances share one machine, so an uncapped run
        // saturates the CPU and measures the scheduler instead of the mod.
        float fpsCap = FloatArg("-etgm-stutter-fps", 60f);
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = (int)fpsCap;

        // Same opening as the other scenarios: menu -> character select ->
        // foyer -> host starts a seeded run -> all four arrive on floor 1.
        yield return WaitFor("stutter main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 90f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("stutter character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 30f);
        if (failed) yield break;
        string character = Characters[Array.IndexOf(Roles, role)];
        FoyerCharacterSelectFlag selectedFlag = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selectedFlag = flag; break; }
        Check(selectedFlag != null, "stutter test requested base character is selectable: " + character);
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selectedFlag));
        yield return WaitFor("stutter native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        yield return StutterBarrier("selected", participants, 150f);
        if (failed) yield break;
        yield return WaitFor("stutter " + participants + " participants", delegate
        {
            return Map("ghosts").Count >= participants - 1;
        }, 60f);
        if (failed) yield break;
        // Start the shared run the same way the other scenarios do: the mod's
        // foyer front-door gate only releases once the full online party is
        // standing at the entrance, so a bare InitializeForRunWithSeed +
        // OnSessionStartPressed never leaves the foyer (the party gate holds
        // the departure).  Walk everyone to the party door and let the native
        // automatic departure fire, exactly like FourPlayerFoyerScenario.
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        yield return AssembleNativeFoyer(438270);
        if (failed) yield break;

        yield return WaitFor("stutter floor 1", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 90f);
        if (failed) yield break;

        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Check(player != null && player.CurrentGun != null, "stutter load test has a native player and gun");
        if (failed) yield break;

        // Everyone gathers in one large native combat room: enemies only
        // engage and fire when a player is actually inside, and all four
        // players being present is what makes vitals and hit traffic real.
        Vector2 anchor = Vector2.zero;
        if (role == "A")
        {
            int openSize = 0;
            bool staged = PickStutterStage(out stutterRoom, out anchor, out openSize);
            Check(staged, "a native combat room with an open arena is available for the load test");
            if (!staged) yield break;
            stutterAnchor = anchor;
            Log("STUTTER-STAGE open=" + openSize + "x" + openSize + " room="
                + stutterRoom.area.dimensions.x + "x" + stutterRoom.area.dimensions.y
                + " anchor=" + anchor.x.ToString("0.0", CultureInfo.InvariantCulture) + ","
                + anchor.y.ToString("0.0", CultureInfo.InvariantCulture));
            File.WriteAllText(Path.Combine(root, "stutter-room.txt"),
                anchor.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + anchor.y.ToString("R", CultureInfo.InvariantCulture));
        }
        yield return WaitFor("stutter room plan", delegate
        {
            return File.Exists(Path.Combine(root, "stutter-room.txt"));
        }, 20f);
        if (failed) yield break;
        string[] plan = File.ReadAllText(Path.Combine(root, "stutter-room.txt")).Split('\t');
        anchor = new Vector2(float.Parse(plan[0], CultureInfo.InvariantCulture),
            float.Parse(plan[1], CultureInfo.InvariantCulture));
        if (stutterRoom == null)
        {
            IntVector2 cell = anchor.ToIntVector2(VectorConversions.Floor);
            if (GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(cell))
                stutterRoom = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
        }
        Check(stutterRoom != null, "the shared load-test room resolves on every process");
        if (failed) yield break;

        int index = Array.IndexOf(Roles, role);
        Vector2 spot = anchor + new Vector2((index % 2) * 2f - 1f, (index / 2) * 2f - 1f);
        IntVector2 spotCell = spot.ToIntVector2(VectorConversions.Floor);
        Check(GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(spotCell)
            && GameManager.Instance.Dungeon.data[spotCell.x, spotCell.y].type == CellType.FLOOR,
            "the " + role + " standing spot is open floor (" + spot.x + "," + spot.y + ")");
        player.healthHaver.Armor = 0f;
        player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth());
        player.WarpToPoint(spot, false, true);
        player.ClearInputOverride("etgm-four-stutter");
        yield return YieldUnscaled(1f);

        yield return StutterBarrier("stutter-ready", participants, stutterBarrier);
        if (failed) yield break;

        // Percentiles are computed at the end from whole-session histograms,
        // so start them from a clean slate once everyone is in position.
        // Reset on every role: a client's distribution must describe the
        // soak, not startup and the floor load that preceded it.
        Invoke("PerfReset");
        stutterInitialPacketsIn = FieldOrZero<long>("packetsIn");
        stutterInitialPacketsOut = Field<long>("packetsOut");
        stutterInitialBytes = Field<long>("profileInBytes");
        stutterStartAt = Time.realtimeSinceStartup;
        stutterDamageBefore = SnapshotPartyDamage();
        stutterBlankReplaysBefore = Field<long>("blankReplays");
        stutterBlankReceivedBefore = Field<long>("blanksBroadcastReceived");
        stutterBlankRequestsBefore = role == "A" ? Field<long[]>("blankRequestsBySlot")[1] : 0L;
        if (heavy > 0) EquipHeavyWeapon(player);

        float until = Time.realtimeSinceStartup + seconds;
        float lastReport = Time.realtimeSinceStartup;
        // Standing still and firing is not a real load: the party has to walk
        // the floor, clear rooms and take the elevator down while the same
        // distributions are being sampled.  -etgm-stutter-gameplay 1 switches
        // the soak to that driver; everything else (gates, reporting) is shared.
        bool gameplay = FloatArg("-etgm-stutter-gameplay", 0f) > 0f;
        stutterGameplayMode = gameplay;
        if (gameplay) gameplayFpsCap = fpsCap;
        // Stationary combat only: prove the fight is real before measuring it.
        // With the party parked beside a wall the soak still reported clean
        // frame times while nobody hit anything (4/19/14/0 damage across the
        // four players in the first run of this fixture).  The gameplay soak
        // instead proves itself by clearing rooms and descending.
        if (!gameplay)
        {
            yield return WaitFor("the load room is populated with live enemies", delegate
            {
                IDictionary states = Map("enemyStates");
                return states != null && states.Count >= 3;
            }, 30f);
            if (failed) yield break;
            string lineDetail;
            Check(StutterLinesOfFire(out lineDetail),
                "the " + role + " player has a clear line of fire (" + lineDetail + ")");
        }
        while (Time.realtimeSinceStartup < until)
        {
            // A floor load resets the target frame rate, so keep it applied.
            if (Application.targetFrameRate != (int)fpsCap) Application.targetFrameRate = (int)fpsCap;
            if (gameplay) yield return GameplaySoakStep(enemyTarget, fireInterval);
            else
            {
                if (role == "A") TickStutterHost(enemyTarget);
                TickStutterFire(player, fireInterval);
            }
            float soakElapsed = Time.realtimeSinceStartup - stutterStartAt;
            if (role == "B" && !stutterBlankDone && stutterFloodIds <= 0 && soakElapsed > 15f
                && player.Blanks > 0 && !player.IsInputOverridden
                && player.CurrentInputState == PlayerInputState.AllInput)
                UseStutterBlank(player);
            // R6-P02: with the flood running, the blank comes from the client that is
            // NOT flooded, and it happens inside the flood window (20s..120s).
            if (role == "C" && !stutterBlankDone && stutterFloodIds > 0 && soakElapsed > 35f
                && player.Blanks > 0 && !player.IsInputOverridden
                && player.CurrentInputState == PlayerInputState.AllInput)
                UseStutterBlank(player);
            // 20-120s: both flooded clients must actually reach the 8192-tombstone
            // cap (measured 60s: B=8192, D=7960), so the window covers a full
            // cap-and-evict cycle on the slower role too.  The remaining 30s of
            // a 150s soak let the real enemy set refresh for the recovery check.
            if (role == "A" && stutterFloodIds > 0 && soakElapsed > 20f && soakElapsed < 120f) TickCacheFlood();
            if (stutterFloodIds > 0) SampleCapacityTier();
            if (stutterFloodIds > 0) SampleServiceTier(soakElapsed);
            SampleLoadPeaks();
            SampleSoakDuty();
            if (stutterMemMidMB == 0 && soakElapsed > seconds * 0.5f)
            {
                stutterMemMidMB = SettledManagedMemory();
                stutterMemSampleAt = Time.unscaledTime;
            }
            if (stutterOutageSeconds > 0) TickShortOutage(soakElapsed, enemyTarget);
            if (stutterLongReplaySeconds > 0) TickLongReplay(soakElapsed);
            if (role == "A" && Time.realtimeSinceStartup - lastReport >= 10f)
            {
                lastReport = Time.realtimeSinceStartup;
                Log(StutterLine("STUTTER-RUNNING") + " gameplay=" + gameplay
                    + " cleared=" + gameplayRoomsVisited + " descended=" + gameplayDescended
                    + " walkFails=" + gameplayWalkFails + " timeouts=" + gameplayRoomTimeouts
                    + " warpRooms=" + gameplayWarpRooms
                    + " validSec=" + gameplayValidSeconds.ToString("0", CultureInfo.InvariantCulture)
                    + " stuckSec=" + gameplayStuckSeconds.ToString("0", CultureInfo.InvariantCulture));
            }
            yield return null;
        }
        // The soak's own view, from every role: with the fixture's host-only enemies in the
        // room this frame is what that process actually shows, so "the client sees no
        // monsters" can be judged from the image and not only from counters.
        yield return Capture("stutter-view");
        if (gameplay)
            Check(role != "A" || (gameplayRoomsVisited >= 3 && gameplayDescended >= 1
                    && StutterFixtureAccounting.HasValidPlay(seconds, gameplayValidSeconds, gameplayStuckSeconds)),
                "the soak actually played the dungeon (cleared=" + gameplayRoomsVisited
                + " descended=" + gameplayDescended + " walkFails=" + gameplayWalkFails
                + " timeouts=" + gameplayRoomTimeouts + " warps=" + gameplayWarpRooms
                + " valid=" + gameplayValidSeconds.ToString("0") + "s"
                + " stuck=" + gameplayStuckSeconds.ToString("0") + "s"
                + " combat=" + gameplayCombatSeconds.ToString("0") + "s"
                + " walk=" + gameplayWalkSeconds.ToString("0") + "s"
                + " stuckReplans=" + gameplayStuckReplans
                + " descendFails=" + gameplayDescendFails + ")");

        yield return StutterBarrier("stutter-done", participants, 60f);
        if (failed) yield break;

        if (role == "A")
        {
            string line = StutterLine("STUTTER");
            Log(line);
            CheckStutterGates(line, seconds);
        }
        else
        {
            // Clients must stay healthy too: a host-side fix that starves the
            // clients would show up here as frames parked at the cap, and any
            // long frame the client's own sync work caused is still our bug.
            Log("STUTTER-CLIENT " + StutterLine("STUTTER"));
            // 问题1（残影不移动）：客户端至少要观测到一个远端敌人复制体在 soak 期间
            // 真的动过（位移>0.5 单位）。0 个 = 客户端看到的全是不动残影，正是问题1。
            Log("GHOST-MOBILITY " + role + " tracked=" + stutterGhostFirstPos.Count
                + " moved=" + stutterGhostMoved.Count + " movedPeak=" + stutterGhostMovedPeak);
            Check(stutterGhostFirstPos.Count > 0,
                "the client tracked at least one remote enemy replica during the soak (tracked="
                + stutterGhostFirstPos.Count + ")");
            Check(stutterGhostMovedPeak > 0,
                "remote enemy replicas visibly move on the client, not a frozen ghost (movedPeak="
                + stutterGhostMovedPeak + "/" + stutterGhostFirstPos.Count + ")");
            // 问题1死亡残留维度：客户端屏幕上不该残留「姿态停更却仍可见」的死敌人贴图。
            // 屏幕外的是刻意停放（设计），屏幕内的按产品逻辑应销毁——>0 即用户实测的幽灵。
            Log("FROZEN-GHOST " + role + " onScreenFrozenPeak=" + frozenGhostPeak);
            Check(frozenGhostPeak == 0,
                "no frozen on-screen enemy corpse lingers as a harmless ghost (onScreenFrozenPeak="
                + frozenGhostPeak + ")");
            long frames = Field<long>("perfFrameSamples");
            long stalls = Field<long>("perfFrameOver50");
            long ours = Field<long>("perfStallsAttributed");
            long gc = Field<long>("perfGcStalls");
            long sched = Field<long>("perfDescheduledStalls");
            long other = Field<long>("perfStallsOther");
            Check(frames > 0, "the client recorded frame samples during the load test");
            Check(ours == 0, "the client saw no long frame caused by its own sync work (ours=" + ours + ")");
            Check(gc + sched + other + ours == stalls, "the client accounted for every long frame");
            Check(Field<double>("perfFrameMaxMs") <= 500.0,
                "no client frame in the soak exceeded the load-frame threshold (max="
                + Field<double>("perfFrameMaxMs").ToString("0") + "ms)");
            // A client whose deferred business queues up is a slow client for
            // everyone: its own queue latency is reported and bounded by the
            // runner's cross-process gate.
            Log("STUTTER-CLIENT-QUEUE " + role
                + " businessP95=" + BusinessDelayQuantile(0.95).ToString("0.0")
                + " businessP99=" + BusinessDelayQuantile(0.99).ToString("0.0")
                + " deferredMax=" + Field<double>("perfDeferredMaxMs").ToString("0.00")
                + " worst=" + Field<string>("perfDeferredWorstPhase"));
        }
        if (failed) yield break;
        // Ground-drop cosmetics are intentionally not synced: each process
        // spawns its own.  Whether a given shot ejects a casing depends on the
        // shooter's gun (native guns carry their own casing prefab, or none at
        // all), so only the cross-process total is meaningful; the runner sums
        // remoteCasings from every role's summary.
        Log("STUTTER-CASINGS " + StutterLine("CASINGS"));
        VerifyPartyOutput();
        VerifyBlankReplay();
        VerifyItemMatrix();
        VerifyCapacityTier();
        VerifyServiceTier();
        VerifyShortOutage();
        VerifyLongReplay();
        WriteStutterSummary();
    }

    // One real blank in the middle of the combat soak: a client's blank is
    // replayed by the host and relayed to the other clients, so all four
    // processes must report the effect.  This is the user-reported case
    // ("teammates cannot see the blank clear") exercised in live combat, and
    // it is asserted from every process, not just the shooter's.
    private void UseStutterBlank(PlayerController player)
    {
        if (player == null) return;
        stutterBlankDone = true;
        player.Blanks += 1;
        MethodInfo consume = typeof(PlayerController).GetMethod("DoConsumableBlank", Hidden);
        if (consume == null)
        {
            Log("STUTTER-BLANK native entry missing");
            return;
        }
        consume.Invoke(player, null);
        Log("STUTTER-BLANK slot=" + Field<byte>("mySlot") + " used at " + player.CenterPosition);
    }

    private void VerifyBlankReplay()
    {
        long replays = Field<long>("blankReplays");
        Check(replays > stutterBlankReplaysBefore,
            "the combat blank reached this process (role=" + role + " before=" + stutterBlankReplaysBefore
            + " after=" + replays + ")");
        long received = Field<long>("blanksBroadcastReceived");
        if (role == "A")
            Check(Field<long[]>("blankRequestsBySlot")[1] > stutterBlankRequestsBefore,
                "the host accepted the slot-1 blank request (before=" + stutterBlankRequestsBefore
                + " after=" + Field<long[]>("blankRequestsBySlot")[1] + ")");
        if (role != "B" && role != "A")
            Check(received > stutterBlankReceivedBefore,
                "the relayed blank datagram arrived at " + role + " (before=" + stutterBlankReceivedBefore
                + " after=" + received + ")");
    }

    // R6-P04 (plan 9.4 step 7): a deferred item is one native call this mod runs as
    // a unit, so its real duration has to stay in the frame data under its own
    // class.  This reads the product's per-class matrix and checks three things a
    // "moved outside the timer" implementation cannot satisfy: every deferred item
    // is attributed to a class (the matrix total equals the deferred sample count),
    // the over-budget items in the matrix are exactly the ones the governor marked
    // unschedulable, and the worst item is inside the frame's measured work.
    private void VerifyItemMatrix()
    {
        PropertyInfo countProperty = typeof(EtgMultiplayerPlugin).GetProperty("PerfItemClassCount", Hidden);
        MethodInfo samplesMethod = typeof(EtgMultiplayerPlugin).GetMethod("PerfItemClassSamplesTotal", Hidden);
        MethodInfo overMethod = typeof(EtgMultiplayerPlugin).GetMethod("PerfItemClassOverBudgetTotal", Hidden);
        MethodInfo worstNameMethod = typeof(EtgMultiplayerPlugin).GetMethod("PerfItemWorstClassName", Hidden);
        MethodInfo maxMethod = typeof(EtgMultiplayerPlugin).GetMethod("PerfItemClassMaxMs", Hidden);
        if (countProperty == null || samplesMethod == null || overMethod == null
            || worstNameMethod == null || maxMethod == null)
        {
            CheckProduct(false, "the per-class native-item matrix exists on " + role);
            return;
        }
        int classes = Convert.ToInt32(countProperty.GetValue(mod, null));
        long matrixSamples = Convert.ToInt64(samplesMethod.Invoke(mod, null));
        long matrixOver = Convert.ToInt64(overMethod.Invoke(mod, null));
        string worstName = Convert.ToString(worstNameMethod.Invoke(mod, null));
        double worstMax = worstName == null || worstName.Length == 0 ? 0.0
            : Convert.ToDouble(maxMethod.Invoke(mod, new object[] { worstName }));
        PropertyInfo overflowProperty = typeof(EtgMultiplayerPlugin)
            .GetProperty("PerfItemClassOverflow", Hidden);
        long overflow = overflowProperty == null ? -1L
            : Convert.ToInt64(overflowProperty.GetValue(mod, null));
        long deferredSamples = Field<long>("perfDeferredSamples");
        long unschedulable = 0L;
        FieldInfo governorField = typeof(EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (governorField != null)
        {
            object governor = governorField.GetValue(mod);
            PropertyInfo property = governor == null ? null
                : governor.GetType().GetProperty("UnschedulableCount");
            if (property != null) unschedulable = Convert.ToInt64(property.GetValue(governor, null));
        }
        double frameWorkMax = Field<double>("perfFrameWorkMaxMs");
        Log("STUTTER-ITEMS role=" + role + " classes=" + classes + " samples=" + matrixSamples
            + "/" + deferredSamples + " over=" + matrixOver + " unschedulable=" + unschedulable
            + " overflow=" + overflow
            + " worst=" + (worstName == null || worstName.Length == 0 ? "none" : worstName)
            + "@" + worstMax.ToString("0.00", CultureInfo.InvariantCulture)
            + " frameWorkMax=" + frameWorkMax.ToString("0.00", CultureInfo.InvariantCulture));
        CheckProduct((classes >= 1 && matrixSamples > 0) || deferredSamples == 0,
            "every deferred native item is attributed to a class on " + role + " (classes=" + classes
            + " matrix=" + matrixSamples + " deferred=" + deferredSamples + ")");
        CheckProduct(matrixSamples == deferredSamples,
            "the per-class matrix accounts for every deferred item on " + role + " (matrix="
            + matrixSamples + " deferred=" + deferredSamples + ")");
        CheckProduct(matrixOver == unschedulable,
            "the over-budget items are exactly the ones marked unschedulable on " + role
            + " (matrixOver=" + matrixOver + " unschedulable=" + unschedulable + ")");
        CheckProduct(frameWorkMax + 0.001 >= worstMax,
            "the worst native item stays inside the frame's measured work on " + role
            + " (item=" + worstMax.ToString("0.00") + " frameWorkMax=" + frameWorkMax.ToString("0.00")
            + " class=" + worstName + ")");
        if (role == "A")
        {
            // The host replays the clients' blanks, and that native effect is the
            // session's reliable over-budget single call.
            CheckProduct(matrixOver >= 1,
                "the host measured at least one over-budget native item (over=" + matrixOver
                + " worst=" + worstName + "@" + worstMax.ToString("0.00") + ")");
        }
    }

    // The load tier only proves what it claims when every participant actually
    // fights: a fixture that parks two players behind a wall (or leaves them
    // without a target) silently halves the replicated traffic while still
    // reporting a clean soak.  The mod already shares authoritative run stats,
    // so every process can require that all four players dealt damage inside
    // the measured window.
    private void VerifyPartyOutput()
    {
        IDictionary stats = Map("runStats");
        string line = "STUTTER-OUTPUT";
        for (int slot = 0; slot < Roles.Length; slot++)
        {
            double dealt = stats.Contains(slot) ? Value<double>(stats[slot], "damageDealt") : 0d;
            double before = stutterDamageBefore != null && slot < stutterDamageBefore.Length
                ? stutterDamageBefore[slot] : 0d;
            double gained = dealt - before;
            line += " p" + (slot + 1) + "=" + gained.ToString("0.0", CultureInfo.InvariantCulture);
            Check(gained >= 40d,
                "player " + (slot + 1) + " dealt soak damage (gained="
                + gained.ToString("0.0", CultureInfo.InvariantCulture) + ")");
        }
        Log(line);
    }

    private double[] SnapshotPartyDamage()
    {
        double[] damage = new double[Roles.Length];
        IDictionary stats = Map("runStats");
        for (int slot = 0; slot < Roles.Length; slot++)
            damage[slot] = stats.Contains(slot) ? Value<double>(stats[slot], "damageDealt") : 0d;
        return damage;
    }

    // The load test needs an open arena, not the room's bounding-box centre.
    // An irregular room (or one with an interior wall block) leaves half the
    // party standing beside a wall with nothing to shoot: the first run of
    // this fixture measured 4/19/14/0 damage across the four players while
    // still reporting a clean soak.  Score every normal room by the largest
    // square of contiguous floor it contains, then stand the party in the
    // middle of that square.
    private bool PickStutterStage(out RoomHandler room, out Vector2 anchor, out int openSize)
    {
        room = null; anchor = Vector2.zero; openSize = 0;
        DungeonData data = GameManager.Instance.Dungeon.data;
        foreach (RoomHandler candidate in data.rooms)
        {
            if (candidate == null || candidate.area == null) continue;
            if (candidate == data.Entrance) continue;
            if (candidate.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.NORMAL) continue;
            IntVector2 basePosition = candidate.area.basePosition;
            int width = candidate.area.dimensions.x, height = candidate.area.dimensions.y;
            if (width < 8 || height < 8) continue;
            // prefix sums of the room's floor cells, so any rectangle is O(1)
            int[,] floor = new int[width + 1, height + 1];
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                {
                    bool walkable = data.CheckInBoundsAndValid(basePosition.x + x, basePosition.y + y)
                        && data[basePosition.x + x, basePosition.y + y].type == CellType.FLOOR
                        && data.GetAbsoluteRoomFromPosition(new IntVector2(basePosition.x + x, basePosition.y + y)) == candidate;
                    floor[x + 1, y + 1] = floor[x, y + 1] + floor[x + 1, y] - floor[x, y] + (walkable ? 1 : 0);
                }
            int bestSide = 0, bestX = 0, bestY = 0;
            for (int side = Mathf.Min(width, height); side >= 4 && bestSide == 0; side--)
                for (int x = 0; x + side <= width && bestSide == 0; x++)
                    for (int y = 0; y + side <= height && bestSide == 0; y++)
                    {
                        int sum = floor[x + side, y + side] - floor[x, y + side] - floor[x + side, y] + floor[x, y];
                        if (sum == side * side) { bestSide = side; bestX = x; bestY = y; }
                    }
            if (bestSide <= openSize) continue;
            openSize = bestSide;
            room = candidate;
            anchor = new Vector2(basePosition.x + bestX + bestSide * 0.5f,
                basePosition.y + bestY + bestSide * 0.5f);
            Log("STUTTER-CANDIDATE room=" + candidate.area.dimensions.x + "x" + candidate.area.dimensions.y
                + " open=" + openSize + "x" + openSize
                + " at " + basePosition.x + "," + basePosition.y);
        }
        return room != null && openSize >= 6;
    }

    // True when the straight line between two points stays on floor tiles.
    private static bool ClearStutterLine(Vector2 from, Vector2 to)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        int steps = Mathf.Max(1, Mathf.CeilToInt((to - from).magnitude * 2f));
        for (int step = 0; step <= steps; step++)
        {
            Vector2 point = Vector2.Lerp(from, to, (float)step / steps);
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell) || data[cell.x, cell.y].type != CellType.FLOOR) return false;
        }
        return true;
    }

    // A wall-free line from this player to at least one live enemy: standing
    // beside a wall leaves the player firing into it, which produced a clean
    // soak with almost no authoritative damage.
    private bool StutterLinesOfFire(out string detail)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        IDictionary states = Map("enemyStates");
        detail = "player=" + (player != null ? Number(player.CenterPosition.x) + "," + Number(player.CenterPosition.y) : "none")
            + " tracked=" + (states != null ? states.Count : 0);
        if (player == null || states == null || states.Count == 0) return false;
        List<Vector2> targets = new List<Vector2>();
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone
                && actor.specRigidbody != null)
                targets.Add(actor.specRigidbody.UnitCenter);
        }
        int clear = 0;
        float nearest = float.MaxValue;
        foreach (Vector2 target in targets)
        {
            float distance = (target - (Vector2)player.CenterPosition).magnitude;
            if (distance < nearest) nearest = distance;
            if (ClearStutterLine(player.CenterPosition, target)) clear++;
        }
        detail += " live=" + targets.Count + " clear=" + clear + " nearest="
            + (nearest == float.MaxValue ? "-" : Number(nearest));
        return clear > 0;
    }

    // ---------- late-game weapon load (plan 11.3.5) ----------    // The heaviest volley in the database, not the starting pistol: the same
    // session then carries far more replicated player shots and meshes.
    private void EquipHeavyWeapon(PlayerController player)
    {
        if (player == null) return;
        float bps = 0f;
        Gun gun = FindHeavyLoadGun(out bps);
        if (gun == null)
        {
            Log("STUTTER-LOAD no heavy weapon found in the database");
            return;
        }
        Gun owned = player.inventory.AddGunToInventory(gun, true);
        if (owned == null)
        {
            Log("STUTTER-LOAD the heavy weapon could not be equipped");
            return;
        }
        owned.ammo = Mathf.Max(owned.ammo, 200);
        if (owned.CurrentAmmo < 1) owned.CurrentAmmo = 200;
        stutterHeavyBps = Mathf.RoundToInt(bps);
        stutterHeavyName = string.IsNullOrEmpty(gun.DisplayName) ? gun.name : gun.DisplayName;
        Log("STUTTER-LOAD role=" + role + " gun=" + stutterHeavyName + " bps=" + stutterHeavyBps
            + " volley=" + gun.DefaultModule.projectiles.Count
            + " cooldown=" + gun.DefaultModule.cooldownTime.ToString("0.###", CultureInfo.InvariantCulture));
    }

    // Bullets per second of the primary volley, ignoring charge weapons (their
    // Attack path needs a charge) and beams (few discrete projectiles, but each
    // one replicates a mesh, which the mesh tier covers separately).
    private static Gun FindHeavyLoadGun(out float bps)
    {
        Gun best = null;
        bps = 0f;
        if (PickupObjectDatabase.Instance == null) return null;
        foreach (PickupObject obj in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = obj as Gun;
            if (gun == null || gun.DefaultModule == null) continue;
            ProjectileModule module = gun.DefaultModule;
            if (module.projectiles == null || module.projectiles.Count == 0 || module.projectiles[0] == null) continue;
            if (module.chargeProjectiles != null && module.chargeProjectiles.Count > 0) continue;
            if (module.projectiles[0].GetComponent<BeamController>() != null) continue;
            if (gun.RequiresFundsToShoot) continue;
            float candidate = module.projectiles.Count / Mathf.Max(0.05f, module.cooldownTime);
            if (candidate > bps) { bps = candidate; best = gun; }
        }
        return best;
    }

    // ---------- adversarial capacity tier (plan 11.3.6) ----------
    // The host sends well-formed snapshots for ids that do not exist to the
    // two client roles that carry this case.  Nothing here is a shortcut
    // through the product: the packets go out over the real socket, so the
    // receiving client decodes them, grows its pending-pose ledger, requests
    // the definitions and buries the host's REMOVE compensation like any
    // other traffic - only the id space is synthetic.
    private void TickCacheFlood()
    {
        IDictionary peers = Map("peers");
        if (peers == null) return;
        foreach (DictionaryEntry entry in peers)
        {
            IPEndPoint endpoint = entry.Key as IPEndPoint;
            if (endpoint == null) continue;
            int slot = Value<int>(entry.Value, "assignedSlot");
            if (slot != 1 && slot != 3) continue;
            for (int i = 0; i < 8; i++)
            {
                // The product's own directed world send: the hand-rolled 12-byte
                // envelope this fixture used predates the protocol-22 envelope, and a
                // flood of 62330 datagrams that never arrives is exactly the kind of
                // vacuous tier the R6-P02 assertions exist to catch.
                MeshInvoke("SendWorldPacket", BuildFloodSnapshot(slot), endpoint);
                stutterFloodPackets++;
            }
        }
    }

    private byte[] BuildFloodSnapshot(int slot)
    {
        // 8 + 28*records + envelope must fit the product's datagram budget (v18+):
        // 74 records built for the old hand-rolled envelope exceeded it and the send
        // refused, so the flood now stays inside the real limit and compensates with
        // more datagrams per tick.
        const int records = 41;
        int baseId = slot == 1 ? 26000 : 42000;
        int cursor = stutterFloodCursors[slot];
        byte[] packet = new byte[8 + 28 * records];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
        packet[4] = 0x10;
        packet[6] = (byte)records;
        packet[7] = EtgMultiplayer.WireProtocol.Revision;
        for (int i = 0; i < records; i++)
        {
            int offset = 8 + i * 28;
            Array.Copy(BitConverter.GetBytes((ushort)(baseId + cursor)), 0, packet, offset, 2);
            cursor = (cursor + 1) % stutterFloodIds;
            Array.Copy(BitConverter.GetBytes((uint)(cursor + 1)), 0, packet, offset + 10, 4);
        }
        stutterFloodCursors[slot] = cursor;
        return packet;
    }

    private byte[] WrapStutterEnvelope(byte[] inner)
    {
        byte[] packet = new byte[12 + inner.Length];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
        packet[4] = 0x0F;
        Array.Copy(BitConverter.GetBytes((ushort)Field<int>("hostFloorCounter")), 0, packet, 6, 2);
        Array.Copy(BitConverter.GetBytes(Field<uint>("sessionEpoch")), 0, packet, 8, 4);
        Array.Copy(inner, 0, packet, 12, inner.Length);
        return packet;
    }

    private static MethodInfo stutterSendTo;
    private static MethodInfo stutterBroadcastWorld;

    private void SampleCapacityTier()
    {
        if (role != "B" && role != "D") return;
        if (Time.unscaledTime - stutterSampleAt < 0.25f) return;
        stutterSampleAt = Time.unscaledTime;
        int poses = CountOf("pendingEnemyPoses");
        int tombstones = CountOf("removedEnemyIds");
        int missing = CountOf("missingEnemyIds");
        if (poses > stutterWorstPoses) stutterWorstPoses = poses;
        if (tombstones > stutterWorstTombstones) stutterWorstTombstones = tombstones;
        if (missing > stutterWorstMissing) stutterWorstMissing = missing;
    }

    // Measured load, sampled four times a second: live projectiles (native +
    // replicas, so the host reports its real bullet count), tracked enemies,
    // and replica bullets alone.
    // One sample per 0.25s: the question is seconds of real combat, not frames.
    private void SampleSoakDuty()
    {
        if (Time.unscaledTime - soakDutySampleAt < 0.25f) return;
        soakDutySampleAt = Time.unscaledTime;
        soakTrackedAlive.Add(CountOf("enemyStates"));
        soakRoomAlive.Add(role == "A" && stutterRoom != null
            ? StutterFixtureAccounting.LiveEnemies(stutterRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
            : 0);
        SampleGhostMobility();
        SampleFrozenGhost();
    }

    // 问题1（残影不移动）的死亡残留维度：用户实测看到「不会移动、不会攻击、碰撞没伤害」
    // 的敌人贴图——那是死敌人在客户端没被清掉的可见残影。这里只盯**屏幕内**的陈旧复制体：
    // 屏幕外的陈旧复制体被 EnemyReplicaParked 刻意「停放」（设计行为，等姿态回来），不算 bug；
    // 屏幕内的陈旧复制体按产品逻辑应被销毁（EnemyReplicaParked 返回 false → Destroy），
    // 所以「屏幕内 + 姿态超时未更新 + actor 仍可见」一旦出现，就是用户报告的那个幽灵。
    private const float FrozenGhostSeconds = 5f;
    private void SampleFrozenGhost()
    {
        if (role == "A") return;
        IDictionary states = Map("enemyStates");
        if (states == null) return;
        Camera cam = Camera.main;
        float now = Time.unscaledTime;
        int frozenNow = 0;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.IsGone) continue;
            long poses = Value<long>(entry.Value, "poses");
            if (poses <= 0) continue; // 从没收到姿态的不计（lastPoseAt 仍是初值 0，会误判陈旧）
            float lastPose = Value<float>(entry.Value, "lastPoseAt");
            if (now - lastPose <= FrozenGhostSeconds) continue; // 姿态还在更新 → 活体，不是残影
            // 陈旧：只有落在本机视口内才算用户说的「看得见的幽灵」（带一点边距近似视口垫）。
            Vector3 vp = cam != null
                ? cam.WorldToViewportPoint(actor.transform.position) : new Vector3(-1f, -1f, 0f);
            bool onScreen = vp.z > 0f && vp.x >= -0.05f && vp.x <= 1.05f && vp.y >= -0.05f && vp.y <= 1.05f;
            if (onScreen) frozenNow++;
        }
        if (frozenNow > frozenGhostPeak) frozenGhostPeak = frozenNow;
    }

    // 问题1（残影不移动）：客户端（非主机）对每个远端敌人复制体跟踪位置活性。
    // 主机是权威端、本端敌人是原生实体，不属于「残影」问题域，故只在客户端采样。
    private void SampleGhostMobility()
    {
        if (role == "A") return;
        IDictionary states = Map("enemyStates");
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.IsGone) continue;
            int id = (int)entry.Key;
            Vector2 pos = actor.transform.position;
            Vector2 first;
            if (!stutterGhostFirstPos.TryGetValue(id, out first))
            {
                stutterGhostFirstPos[id] = pos;
                continue;
            }
            // 位移阈值 0.5 游戏单位（=8 像素）：肉眼可分，又大于网络量化抖动。
            if ((pos - first).sqrMagnitude > 0.25f) stutterGhostMoved.Add(id);
        }
        if (stutterGhostMoved.Count > stutterGhostMovedPeak) stutterGhostMovedPeak = stutterGhostMoved.Count;
    }

    private void SampleLoadPeaks()
    {
        if (Time.unscaledTime - stutterLoadSampleAt < 0.25f) return;
        stutterLoadSampleAt = Time.unscaledTime;
        int bullets = LiveBulletCount();
        // In gameplay mode B is the load the party actually fights - the
        // enemies of the room it cleared - not the floor-wide tracked count
        // (which the overload ladder would multiply into an unplayable tier).
        int enemies = stutterGameplayMode && gameplayTarget != null
            ? GameplayEnemyCount(gameplayTarget) : CountOf("enemyStates");
        int remote = CountOf("remoteProjectiles");
        if (bullets > stutterWorstBullets) stutterWorstBullets = bullets;
        if (enemies > stutterWorstEnemies) stutterWorstEnemies = enemies;
        if (remote > stutterWorstRemoteBullets) stutterWorstRemoteBullets = remote;
        int activeRoom = stutterRoom != null
            ? StutterFixtureAccounting.LiveEnemies(stutterRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
            : 0;
        // R7.1: death churn and spawns are measured from the *native* alive count, not from a
        // fixture bookkeeping counter: a drop between samples is a real death the room saw, a
        // rise is a real spawn.  (The fixture's own kill helper only runs in the outage phase,
        // so it could never feed a gameplay soak's churn dimension.)
        if (stutterLastActiveRoomCount >= 0)
        {
            int delta = activeRoom - stutterLastActiveRoomCount;
            if (delta < 0) stutterWindowKilled += -delta;
            else if (delta > 0) stutterWindowSpawned += delta;
        }
        stutterLastActiveRoomCount = activeRoom;
        AccumulateWorkloadSample(enemies, enemies, activeRoom, bullets);
        // Deferred queue depths: the design's own bound (plan 7.1: fixed
        // per-frame drain budgets, a message must not sit 200ms because the
        // queue is merely not full).
        int hitQueue = Field<int>("deferredHostHitCount");
        if (hitQueue > stutterHitQueuePeak) stutterHitQueuePeak = hitQueue;
        int envQueue = Field<int>("pendingHostEnvironmentCount");
        if (envQueue > stutterEnvQueuePeak) stutterEnvQueuePeak = envQueue;
    }

    // R7.1: a dimension whose counter is missing reads 0 and is visible as 0 in the window
    // line; it must never abort a soak (the earlier shape threw on a renamed field).
    private T FieldOrZero<T>(string name)
    {
        try { return Field<T>(name); }
        catch (Exception) { return default(T); }
    }

    private void AccumulateWorkloadSample(int enemies, int floorEnemies, int activeRoomEnemies, int bullets)
    {
        if (stutterWindowStartedAt <= 0f) stutterWindowStartedAt = Time.unscaledTime;
        stutterWindowEnemies.Add(enemies);
        stutterWindowFloorEnemies.Add(floorEnemies);
        stutterWindowActiveRoomEnemies.Add(activeRoomEnemies);
        stutterWindowBullets.Add(bullets);
        // Loot is counted as the two events it really is.  The registry size alone is a net
        // change, and a claim makes it shrink - a "pickups" column that goes negative would
        // describe something the run never did.  Each tick contributes to exactly one side.
        int ground = CountOf("netPickupsById");
        if (stutterPickupsCount >= 0)
        {
            int delta = ground - stutterPickupsCount;
            if (delta > 0) stutterWindowPickupsSpawned += delta;
            else if (delta < 0) stutterWindowPickupsRemoved += -delta;
        }
        stutterPickupsCount = ground;
        if (enemies == 0 && stutterWindowEnemies.Count > 1
            && stutterWindowEnemies[stutterWindowEnemies.Count - 2] > 0) stutterWindowClears++;
        if (Time.unscaledTime - stutterWindowStartedAt < StutterWorkloadAccounting.WindowSeconds) return;
        FlushWorkloadWindow();
    }

    private void FlushWorkloadWindow()
    {
        StutterWorkloadAccounting.Window window = new StutterWorkloadAccounting.Window();
        window.index = stutterWindowIndex++;
        window.seconds = Time.unscaledTime - stutterWindowStartedAt;
        window.enemies = StutterWorkloadAccounting.Percentile(stutterWindowEnemies, 0.5);
        window.enemiesPeak = StutterWorkloadAccounting.Percentile(stutterWindowEnemies, 1.0);
        window.bullets = StutterWorkloadAccounting.Percentile(stutterWindowBullets, 0.5);
        window.bulletsPeak = StutterWorkloadAccounting.Percentile(stutterWindowBullets, 1.0);
        window.enemiesActiveRoom = StutterWorkloadAccounting.Percentile(stutterWindowActiveRoomEnemies, 0.5);
        window.enemiesFloor = StutterWorkloadAccounting.Percentile(stutterWindowFloorEnemies, 0.5);
        window.shots = stutterShotsFired - stutterShotsBaseline;
        window.packetsIn = FieldOrZero<long>("packetsIn") - stutterPacketsBaseline;
        window.bytesIn = FieldOrZero<long>("profileInBytes") - stutterBytesBaseline;
        window.spawned = stutterWindowSpawned;
        window.killed = stutterWindowKilled;
        window.goopCells = (int)(FieldOrZero<long>("goopOpsApplied") - stutterGoopBaseline);
        window.goopOps = window.goopCells;
        window.pickups = stutterWindowPickupsSpawned;
        window.pickupsRemoved = stutterWindowPickupsRemoved;
        stutterShotsBaseline = stutterShotsFired;
        stutterPacketsBaseline = FieldOrZero<long>("packetsIn");
        stutterBytesBaseline = FieldOrZero<long>("profileInBytes");
        stutterGoopBaseline = FieldOrZero<long>("goopOpsApplied");
        window.cleared = stutterWindowClears > 0;
        stutterWindowClearsTotal += stutterWindowClears;
        stutterWindows.Add(window);
        // The soak runs outside the case catalog, so there is no prepared event key: the
        // window goes to the log and to the TSV, not through observations.Observe.
        Log("STUTTER-WORKLOAD-WINDOW " + StutterWorkloadAccounting.Describe(window));
        // Each window is also persisted the moment it closes.  A long scenario can end without
        // reaching its final report (a stalled tail leaves the process alive until the harness
        // stops it), and measurements that only exist in a log line are then unusable for the
        // frozen vector.  Appending per window costs nothing and is what the vector reads.
        try
        {
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "stutter-workload.tsv"),
                StutterWorkloadAccounting.Describe(window) + Environment.NewLine);
        }
        catch (Exception) { }
        stutterWindowEnemies.Clear();
        stutterWindowFloorEnemies.Clear();
        stutterWindowActiveRoomEnemies.Clear();
        stutterWindowBullets.Clear();
        stutterWindowShots = stutterWindowPackets = stutterWindowBytes = 0;
        stutterWindowSpawned = stutterWindowKilled = stutterWindowGoop = 0;
        stutterWindowPickupsSpawned = stutterWindowPickupsRemoved = 0;
        stutterWindowClears = 0;
        stutterWindowStartedAt = Time.unscaledTime;
    }

    // The workload verdict: what this run may honestly be called.  A run whose target was
    // truncated, whose effective combat time fell short, or a "resident" group that got
    // cleared is INVALID instead of quietly relabeled; without a frozen B vector the label
    // never claims a tier (plan 10.1/10.4).
    private string WorkloadVerdictLine()
    {
        StutterWorkloadAccounting.Request request = new StutterWorkloadAccounting.Request();
        request.variant = stutterVariant;
        request.requestedEnemies = stutterEnemyTarget;
        request.reachedEnemies = stutterWorstEnemies;
        request.capTruncated = stutterWorstEnemies < stutterEnemyTarget;
        request.requestedSeconds = stutterSecondsRequested;
        request.effectiveSeconds = stutterGameplayMode ? gameplayValidSeconds : stutterSoakSeconds;
        request.fireInterval = stutterFireInterval;
        request.roomClears = stutterWindowClearsTotal;
        request.windows = stutterWindows.Count;
        // R7.1: a tier name needs a *complete* frozen B basis (plan file) plus this run's own
        // dimension for its variant, inside the frozen envelope.  Loot and goop are basis
        // dimensions - demanding them of every run made the name unreachable (see R7-P02).
        string basisPath = Argument(Environment.GetCommandLineArgs(), "-etgm-stutter-b-basis");
        bool basisComplete = StutterWorkloadAccounting.BasisIsComplete(basisPath);
        long spawned = 0, killed = 0, goop = 0, pickups = 0;
        for (int w = 0; w < stutterWindows.Count; w++)
        {
            spawned += stutterWindows[w].spawned;
            killed += stutterWindows[w].killed;
            goop += stutterWindows[w].goopOps;
            pickups += stutterWindows[w].pickups;
        }
        request.hasFrozenB = basisComplete;
        request.basisName = basisComplete ? System.IO.Path.GetFileName(basisPath) : "none";
        request.frozenEnemiesPeak = StutterWorkloadAccounting.BasisPeak(basisPath, "enemies");
        // Only a process whose own room actually held the requested group can measure its
        // churn: on this fixture the host's room held all 14 while a client's room held 2 of
        // its own, and the client never sees a spawn or a death of the group.
        int roomPeak = 0;
        for (int w = 0; w < stutterWindows.Count; w++)
            if (stutterWindows[w].enemiesActiveRoom > roomPeak) roomPeak = stutterWindows[w].enemiesActiveRoom;
        request.fixtureVisible = request.requestedEnemies > 0 && roomPeak >= request.requestedEnemies;
        request.spawned = spawned;
        request.killed = killed;
        request.goop = goop;
        request.pickups = pickups;
        StutterWorkloadAccounting.Verdict verdict = StutterWorkloadAccounting.Evaluate(request);
        // The basis file is named in the line: a path the process could not read is
        // indistinguishable from "no basis" in the label alone, and that silence is how a
        // tier name goes missing without anyone noticing.
        return "workload=" + (verdict.valid ? "VALID" : "INVALID") + " label=" + verdict.label
            + " windows=" + stutterWindows.Count + " reached=" + stutterWorstEnemies
            + " basis=" + (basisComplete ? basisPath : "none")
            + " reasons=" + verdict.reasons;
    }

    // "Does the session grow without bound" is a question about live memory,
    // not about uncollected garbage: the gameplay soak loads floors (each one
    // allocates tens of MB) and a plain GetTotalMemory(false) sample reports
    // that garbage as growth.  One full collection before the sample makes the
    // midpoint/end trend comparable.
    private static long SettledManagedMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(true);
    }

    private List<int> WorkloadEnemySamples()
    {
        List<int> samples = new List<int>();
        for (int i = 0; i < stutterWindows.Count; i++) samples.Add(stutterWindows[i].enemies);
        return samples;
    }

    private void ReportWorkloadVerdict(float elapsed)
    {
        stutterSoakSeconds = elapsed;
        if (stutterWindowStartedAt > 0f && stutterWindowEnemies.Count > 0) FlushWorkloadWindow();
        string line = WorkloadVerdictLine();
        List<string> windowLines = new List<string>();
        for (int i = 0; i < stutterWindows.Count; i++)
            windowLines.Add(StutterWorkloadAccounting.Describe(stutterWindows[i]));
        windowLines.Add(line);
        // The soak has no prepared case key (that is what CaseFile needs), so the file goes
        // to this role's own run directory - the same convention as stutter-room.txt.
        File.WriteAllText(Path.Combine(directory, "stutter-workload.tsv"),
            string.Join(Environment.NewLine, windowLines.ToArray()));
        Log("STUTTER-WORKLOAD " + line);
    }

    private static int LiveBulletCount()
    {
        try
        {
            System.Collections.ObjectModel.ReadOnlyCollection<Projectile> all =
                StaticReferenceManager.AllProjectiles;
            return all != null ? all.Count : 0;
        }
        catch (Exception) { return 0; }
    }

    private int CountOf(string name)
    {
        object container = Field<object>(name);
        if (container == null) return 0;
        PropertyInfo count = container.GetType().GetProperty("Count");
        return count == null ? 0 : (int)count.GetValue(container, null);
    }

    private void VerifyCapacityTier()
    {
        if (stutterFloodIds <= 0 || (role != "B" && role != "D")) return;
        Check(stutterWorstPoses > 0 && stutterWorstPoses <= 4096,
            "the pending-pose cache stayed inside its cap under the id flood (max=" + stutterWorstPoses + ")");
        Check(stutterWorstTombstones <= 8192,
            "the tombstone ledger stayed inside its cap under the id flood (max=" + stutterWorstTombstones + ")");
        Check(stutterWorstMissing <= 1024,
            "the missing-definition ledger stayed inside its cap under the id flood (max=" + stutterWorstMissing + ")");
        long poseLifecycle = Field<long>("enemyPoseExpiries");
        long tombEvictions = Field<long>("enemyTombstoneEvictions");
        long missingClears = Field<long>("enemyMissingClears");
        // Review P1-08: an evicted tombstone must not reopen the entity-creation
        // path, so reaching the cap requires the evicted-id memory to be live.
        long evictedRemembered = Field<int>("evictedEnemyTombstoneCount");
        Check(poseLifecycle > 0, "the flood reached the pose lifecycle (expired/evicted=" + poseLifecycle + ")");
        Check(tombEvictions > 0, "the flood reached the tombstone cap (evicted=" + tombEvictions + ")");
        // P1-08: reaching the cap is only acceptable when the evicted ids stay
        // remembered, so a replayed definition cannot resurrect a removed
        // entity.  The remembered set must cover every eviction.
        Check(evictedRemembered > 0,
            "evicted tombstones stay remembered for the floor (remembered=" + evictedRemembered
            + " evicted=" + tombEvictions + ")");
        Check(evictedRemembered >= tombEvictions,
            "every evicted tombstone is covered by the remembered set (remembered=" + evictedRemembered
            + " evicted=" + tombEvictions + ")");
        Check(missingClears > 0, "the flood reached the missing-ledger cap (clears=" + missingClears + ")");
        // Recovery: the flood ids are synthetic, so the real enemy set must
        // still be tracked with fresh samples after the window.
        int live = 0;
        float newest = -99f;
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.IsGone) continue;
            live++;
            float last = Value<float>(entry.Value, "lastPacket");
            if (last > newest) newest = last;
        }
        Check(live > 0 && Time.unscaledTime - newest < 1.5f,
            "real enemy replicas still receive fresh samples after the flood (live=" + live
            + " age=" + (Time.unscaledTime - newest).ToString("0.00", CultureInfo.InvariantCulture) + "s)");
    }

    // R6-P02 (plan 9.6): the flooded tier must not starve the client that is not
    // flooded.  This only samples; the assertions run after the soak.
    private void SampleServiceTier(float elapsed)
    {
        if (stutterFloodIds <= 0) return;
        if (!stutterServiceWindowOpened && elapsed > 20f)
        {
            // The flood runs 20s..120s, so the commit-age window opens with it.
            // It is reset on every role: the host (flood sender) and C (the
            // client that must keep being served) both gate their own window.
            stutterServiceWindowOpened = true;
            stutterServiceWindowSeconds = (long)elapsed;
            // A counterexample run pins an older product without this entry; the
            // gate then reads that product's session maximum instead and fails,
            // which is the honest outcome for a product that cannot show a window.
            InvokeOptional("PerfResetAppliedWindow");
            if (role == "C")
            {
                stutterServiceBlankBefore = Field<long>("blankReplays");
                stutterServiceHitsBefore = Field<long>("enemyHitsApplied");
                stutterServiceBlockBefore = Field<long>("hostHitsDeferred");
                stutterServiceGapsBefore = FieldOr<long>("blankRelayGapsAbandoned", -1L);
                stutterServiceEchoesBefore = FieldOr<long>("blankRelayOwnEchoes", -1L);
            }
        }
        if (role != "C") return;
        // Kept as context only: this is the session maximum, so it also carries
        // the floor load that preceded the flood window.
        double sessionMax = Field<double>("perfAppliedMaxMs");
        if (sessionMax > stutterServiceMaxAgeMs) stutterServiceMaxAgeMs = sessionMax;
        string phase;
        double windowMax = GateAppliedMaxMs(out phase);
        if (windowMax > stutterServiceWindowMaxMs)
        {
            stutterServiceWindowMaxMs = windowMax;
            stutterServiceWindowPhase = phase;
        }
    }

    // The flood-window pair exists from the protocol-23 candidate on.  An older
    // product under a negative run only has the session maximum, so the gate
    // falls back to it (and the summary names which one was measured).
    private double GateAppliedMaxMs(out string phase)
    {
        double window = FieldOr<double>("perfAppliedWindowMaxMs", -1.0);
        if (window >= 0.0)
        {
            phase = FieldOr<string>("perfAppliedWindowWorstPhase", "none");
            return window;
        }
        phase = FieldOr<string>("perfAppliedWorstPhase", "none");
        return Field<double>("perfAppliedMaxMs");
    }

    private void VerifyServiceTier()
    {
        if (stutterFloodIds <= 0) return;
        if (role != "C")
        {
            if (role != "A") return;
            // The host is the flood *sender*: its own business must survive too.
            string hostPhase;
            double hostWindowMax = GateAppliedMaxMs(out hostPhase);
            Check(hostWindowMax <= 150.0,
                "the host's business stays inside 150ms while it floods two clients (max="
                + hostWindowMax.ToString("0.0", CultureInfo.InvariantCulture) + "ms phase="
                + hostPhase + " window="
                + stutterServiceWindowSeconds.ToString("0", CultureInfo.InvariantCulture) + "s)");
            return;
        }
        long blanksAfter = Field<long>("blankReplays");
        long blanksBefore = stutterServiceBlankBefore < 0 ? 0 : stutterServiceBlankBefore;
        stutterServiceP99AgeMs = BusinessDelayQuantile(0.99);
        bool blankServed = blanksAfter > blanksBefore;
        string phase;
        double windowMax = GateAppliedMaxMs(out phase);
        if (windowMax > stutterServiceWindowMaxMs)
        {
            stutterServiceWindowMaxMs = windowMax;
            stutterServiceWindowPhase = phase;
        }
        bool ageBounded = stutterServiceWindowMaxMs >= 0.0 && stutterServiceWindowMaxMs <= 150.0;
        bool p99Bounded = stutterServiceP99AgeMs <= 150.0;
        // Protocol 23 mechanism: the client's own blank relay is delivered back
        // to it, its sequence is committed on arrival, and the stream therefore
        // has no hole that the 1.2s gap grace has to abandon.
        long echoesAfter = FieldOr<long>("blankRelayOwnEchoes", -1L);
        long gapsAfter = FieldOr<long>("blankRelayGapsAbandoned", -1L);
        bool echoClosed = stutterServiceEchoesBefore >= 0 && echoesAfter > stutterServiceEchoesBefore;
        bool gapFree = stutterServiceGapsBefore >= 0 && gapsAfter == stutterServiceGapsBefore;
        stutterServiceSummary = "STUTTER-SERVICE role=" + role
            + " blocks=" + (blanksBefore < 0 ? "n/a" : blanksBefore.ToString(CultureInfo.InvariantCulture))
            + "->" + blanksAfter
            + " windowMaxMs=" + stutterServiceWindowMaxMs.ToString("0.0", CultureInfo.InvariantCulture)
            + " windowPhase=" + (stutterServiceWindowPhase == null || stutterServiceWindowPhase.Length == 0
                ? "none" : stutterServiceWindowPhase)
            + " sessionMaxMs=" + stutterServiceMaxAgeMs.ToString("0.0", CultureInfo.InvariantCulture)
            + " p99Ms=" + stutterServiceP99AgeMs.ToString("0.0", CultureInfo.InvariantCulture)
            + " ownEchoes=" + (stutterServiceEchoesBefore < 0 ? "n/a"
                : (echoesAfter - stutterServiceEchoesBefore).ToString(CultureInfo.InvariantCulture))
            + " gaps+=" + (stutterServiceGapsBefore < 0 ? "n/a"
                : (gapsAfter - stutterServiceGapsBefore).ToString(CultureInfo.InvariantCulture))
            + " hitsBefore=" + stutterServiceHitsBefore
            + " hitDeferred=" + stutterServiceBlockBefore;
        Log(stutterServiceSummary);
        Check(blankServed, "the unflooded client's blank is still served during the id flood (role="
            + role + " before=" + blanksBefore + " after=" + blanksAfter + ")");
        Check(ageBounded, "the unflooded client's max commit age stays inside 150ms in the flood window (max="
            + stutterServiceWindowMaxMs.ToString("0.0", CultureInfo.InvariantCulture) + "ms phase="
            + (stutterServiceWindowPhase == null || stutterServiceWindowPhase.Length == 0
                ? "none" : stutterServiceWindowPhase)
            + " window=" + stutterServiceWindowSeconds.ToString("0", CultureInfo.InvariantCulture) + "s)");
        Check(p99Bounded, "the unflooded client's p99 business age stays inside 150ms during the flood (p99="
            + stutterServiceP99AgeMs.ToString("0.0", CultureInfo.InvariantCulture) + "ms)");
        Check(echoClosed, "the client's own blank relay came back and closed its sequence hole (echoes+="
            + (stutterServiceEchoesBefore < 0 ? "n/a"
                : (echoesAfter - stutterServiceEchoesBefore).ToString(CultureInfo.InvariantCulture)) + ")");
        Check(gapFree, "no relay gap had to wait out the 1.2s grace in the flood window (gaps+="
            + (stutterServiceGapsBefore < 0 ? "n/a"
                : (gapsAfter - stutterServiceGapsBefore).ToString(CultureInfo.InvariantCulture)) + ")");
    }

    // ---------- quantified 0.5s / 2s outages (plan 11.3.4) ----------
    private void TickShortOutage(float elapsed, int enemyTarget)
    {
        if (role == "C")
        {
            if (!stutterOutageSnapshotted && elapsed > 25f)
            {
                stutterOutageSnapshotted = true;
                stutterOutageIdsBefore = LiveStutterIds();
                stutterOutageStaleBefore = Field<long>("enemyStaleRejects");
            }
            if (!stutterOutageArmed && elapsed > 30f)
            {
                stutterOutageArmed = true;
                Mark("outage-armed");
                stutterBlackout = true;
                stutterOutageStartedAt = Time.realtimeSinceStartup;
                Log("STUTTER-OUTAGE blackout started requested="
                    + stutterOutageSeconds.ToString("F2", CultureInfo.InvariantCulture) + "s");
            }
            if (stutterBlackout && Time.realtimeSinceStartup - stutterOutageStartedAt >= stutterOutageSeconds)
            {
                stutterBlackout = false;
                stutterOutageFinished = true;
                stutterOutageReleaseAt = Time.realtimeSinceStartup;
                // Published before outage-released.ok so the host, which polls
                // that marker, always finds the target in the same frame.
                PublishStaleTargets();
                Mark("outage-released");
                Log("STUTTER-OUTAGE blackout released blockedIn=" + stutterBlockedIncoming
                    + " blockedOut=" + stutterBlockedOutgoing);
            }
            if (stutterOutageFinished && stutterOutageReconvergeMs < 0f)
            {
                int victim = ReadOutageVictim();
                HashSet<int> live = LiveStutterIds();
                if (victim >= 0 && !live.Contains(victim) && live.Count >= enemyTarget - 1)
                {
                    stutterOutageReconvergeMs = (Time.realtimeSinceStartup - stutterOutageReleaseAt) * 1000f;
                    Log("STUTTER-OUTAGE reconverged in " + stutterOutageReconvergeMs.ToString("0") + "ms");
                }
            }
        }
        else if (role == "A")
        {
            if (!stutterOutageVictimKilled
                && File.Exists(Path.Combine(Path.Combine(root, "C"), "outage-armed.ok")))
            {
                stutterOutageVictimKilled = true;
                KillStutterVictim();
            }
            if (!stutterOutageInjected
                && File.Exists(Path.Combine(Path.Combine(root, "C"), "outage-released.ok")))
            {
                stutterOutageInjected = true;
                List<int> targets = ReadStaleTargets();
                if (targets.Count == 0) SendStaleEnemySample(-1);
                else for (int i = 0; i < targets.Count; i++) SendStaleEnemySample(targets[i]);
            }
        }
    }

    private HashSet<int> LiveStutterIds()
    {
        HashSet<int> ids = new HashSet<int>();
        IDictionary states = Map("enemyStates");
        if (states == null) return ids;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor != null && !actor.IsGone) ids.Add((int)entry.Key);
        }
        return ids;
    }

    private int ReadOutageVictim()
    {
        string path = Path.Combine(Path.Combine(root, "A"), "outage-victim.txt");
        if (!File.Exists(path)) return -1;
        int id;
        return int.TryParse(File.ReadAllText(path).Trim(), out id) ? id : -1;
    }

    // The host kills one live enemy while the client cannot hear anything, so
    // the client misses the authoritative REMOVE and has to fall back on its
    // bounded replica lifetime; the death also frees a spawn slot, so a new
    // enemy is registered during the same window and its definition has to be
    // recovered over UDP afterwards.
    private void KillStutterVictim()
    {
        // R7.1: the death-churn dimension is the fixture's own native kills, counted here.
        stutterWindowKilled++;
        if (stutterEnemies == null) return;
        for (int i = 0; i < stutterEnemies.Count; i++)
        {
            AIActor actor = stutterEnemies[i];
            if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead || actor.IsGone) continue;
            int id = -1;
            foreach (DictionaryEntry entry in Map("enemyStates"))
                if (Value<AIActor>(entry.Value, "actor") == actor) { id = (int)entry.Key; break; }
            if (id < 0) continue;
            stutterOutageVictimId = id;
            actor.healthHaver.ApplyDamage(99999f, Vector2.zero, "etgm-outage-test", CoreDamageTypes.None,
                DamageCategory.Normal, true, null, true);
            try
            {
                File.WriteAllText(Path.Combine(Path.Combine(root, "A"), "outage-victim.txt"),
                    id.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception) { }
            Log("STUTTER-OUTAGE host killed victim id=" + id);
            return;
        }
    }

    // One well-formed snapshot with a sequence from the very start of the
    // session and a position no room uses: the replica must reject it on the
    // per-entity sequence alone and keep the position it already had.
    // Up to four live ids, because one of them dying inside the one-frame gap
    // between publication and the host reading the file must not be able to
    // make the ordering check unobservable.
    private void PublishStaleTargets()
    {
        List<int> ids = new List<int>();
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.IsGone) continue;
            ids.Add((int)entry.Key);
            if (ids.Count >= 4) break;
        }
        string text = "";
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text += ",";
            text += ids[i].ToString(CultureInfo.InvariantCulture);
        }
        stutterOutageStaleTarget = ids.Count > 0 ? ids[0] : -1;
        stutterOutageStaleTargets = ids;
        try
        {
            File.WriteAllText(Path.Combine(Path.Combine(root, "C"), "outage-stale-target.txt"), text);
        }
        catch (Exception) { }
        Log("STUTTER-OUTAGE stale targets=" + text);
    }

    private List<int> ReadStaleTargets()
    {
        List<int> ids = new List<int>();
        string path = Path.Combine(Path.Combine(root, "C"), "outage-stale-target.txt");
        if (!File.Exists(path)) return ids;
        string[] parts = File.ReadAllText(path).Trim().Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            int id;
            if (int.TryParse(parts[i].Trim(), out id) && id >= 0) ids.Add(id);
        }
        return ids;
    }

    private void SendStaleEnemySample(int forcedId)
    {
        IPEndPoint target = null;
        foreach (DictionaryEntry entry in Map("peers"))
            if (Value<int>(entry.Value, "assignedSlot") == 2) target = entry.Key as IPEndPoint;
        if (target == null)
        {
            Log("STUTTER-OUTAGE stale injection skipped: no endpoint for slot 2");
            return;
        }
        int id = forcedId;
        if (id < 0)
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor != null && !actor.IsGone) { id = (int)entry.Key; break; }
            }
        }
        if (id < 0)
        {
            Log("STUTTER-OUTAGE stale injection skipped: no live enemy");
            return;
        }
        byte[] packet = new byte[8 + 28];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
        packet[4] = 0x10;
        packet[6] = 1;
        packet[7] = EtgMultiplayer.WireProtocol.Revision;
        Array.Copy(BitConverter.GetBytes((ushort)id), 0, packet, 8, 2);
        Array.Copy(BitConverter.GetBytes((short)9876), 0, packet, 10, 2);   // 1234.5
        Array.Copy(BitConverter.GetBytes((short)7898), 0, packet, 12, 2);   // 987.25
        Array.Copy(BitConverter.GetBytes((uint)1), 0, packet, 18, 4);
        // Same reason as the flood: the product wraps it with the current envelope,
        // so a protocol change cannot silently turn the injection into a no-op.
        MeshInvoke("SendWorldPacket", packet, target);
        Log("STUTTER-OUTAGE host injected a stale snapshot for id=" + id + " (seq=1)"
            + " epoch=" + Field<uint>("sessionEpoch") + " floor=" + Field<int>("hostFloorCounter"));
    }

    private void VerifyShortOutage()
    {
        if (stutterOutageSeconds <= 0 || role != "C") return;
        float actual = stutterOutageReleaseAt - stutterOutageStartedAt;
        Check(stutterOutageArmed && stutterOutageFinished && stutterBlockedIncoming > 0 && stutterBlockedOutgoing > 0,
            "the client survived a real bidirectional outage (in=" + stutterBlockedIncoming
            + " out=" + stutterBlockedOutgoing + ")");
        Check(actual >= stutterOutageSeconds - 0.05 && actual <= stutterOutageSeconds + 0.75,
            "the outage lasted the requested time (actual=" + actual.ToString("F2", CultureInfo.InvariantCulture) + "s)");
        Check(stutterOutageReconvergeMs >= 0f && stutterOutageReconvergeMs <= 6000f,
            "the live enemy set reconverged after the outage (reconvergeMs="
            + stutterOutageReconvergeMs.ToString("0") + ")");
        long replacement = 0;
        foreach (int id in LiveStutterIds())
            if (!stutterOutageIdsBefore.Contains(id)) replacement++;
        stutterOutageReplacementIds = replacement;
        Check(replacement >= 1,
            "the enemy spawned during the outage was recovered over UDP afterwards (" + replacement + ")");
        long staleAfter = Field<long>("enemyStaleRejects");
        Check(stutterOutageStaleBefore >= 0 && staleAfter > stutterOutageStaleBefore,
            "the deliberately stale snapshot was rejected by the per-entity sequence ("
            + stutterOutageStaleBefore + " -> " + staleAfter + ", target=" + stutterOutageStaleTarget + ")");
        bool bogus = false;
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null) continue;
            if (((Vector2)actor.transform.position - new Vector2(1234.5f, 987.25f)).sqrMagnitude < 4f) bogus = true;
        }
        Check(!bogus, "no replica accepted the stale packet's position");
        Check(stutterHitAckConflicts == 0,
            "no hit sequence was applied twice across the outage (conflicts=" + stutterHitAckConflicts + ")");
        long targetSeq = -1;
        IDictionary states = Map("enemyStates");
        if (states != null && stutterOutageStaleTarget >= 0 && states.Contains(stutterOutageStaleTarget))
            targetSeq = Value<uint>(states[stutterOutageStaleTarget], "sampleSeq");
        // Per-target disposition: were the published ids still tracked as live
        // entities, already tombstoned, or only present as pending poses?
        string targets = "";
        IDictionary tombs = Map("removedEnemyIds");
        IDictionary pending = Map("pendingEnemyPoses");
        for (int i = 0; i < stutterOutageStaleTargets.Count; i++)
        {
            int id = stutterOutageStaleTargets[i];
            if (i > 0) targets += " ";
            targets += id + ":";
            if (tombs != null && tombs.Contains(id)) targets += "tomb";
            else if (states != null && states.Contains(id))
            {
                AIActor actor = Value<AIActor>(states[id], "actor");
                targets += actor == null ? "nullactor" : "live";
            }
            else targets += "nostate";
            if (pending != null && pending.Contains(id)) targets += "+pend";
        }
        stutterOutageSummary = "STUTTER-OUTAGE seconds=" + actual.ToString("F2", CultureInfo.InvariantCulture)
            + " requested=" + stutterOutageSeconds.ToString("F2", CultureInfo.InvariantCulture)
            + " blockedIn=" + stutterBlockedIncoming + " blockedOut=" + stutterBlockedOutgoing
            + " reconvergeMs=" + stutterOutageReconvergeMs.ToString("0", CultureInfo.InvariantCulture)
            + " replacementIds=" + stutterOutageReplacementIds
            + " staleRejects=" + (staleAfter - stutterOutageStaleBefore)
            + " staleTarget=" + stutterOutageStaleTarget
            + " staleTargetSeq=" + targetSeq
            + " injectedSeen=" + stutterInjectedSeen
            + " injectedSeq=" + stutterInjectedSeq
            + " targets=" + targets
            + " duplicateHitAcks=" + stutterHitAckConflicts
            + " pendingHits=" + CountOf("pendingEnemyHits");
        Log(stutterOutageSummary);
    }

    // Every path that plays the blank effect counts, so the environment case
    // can tell a received packet from a visible replay.


    // Role-count aware barrier: Mark writes this role's file, then waits for
    // exactly the participating roles instead of all four.
    private IEnumerator StutterBarrier(string stage, int participants, float timeout)
    {
        Mark(stage);
        yield return WaitFor(stage + " barrier", delegate
        {
            for (int i = 0; i < participants && i < Roles.Length; i++)
                if (!File.Exists(Path.Combine(Path.Combine(root, Roles[i]), stage + ".ok"))) return false;
            return true;
        }, timeout);
    }

    private long stutterInitialPacketsIn;
    private long stutterInitialPacketsOut;
    private float stutterStartAt;

    // ---------- real dungeon playthrough driver ----------
    // The party walks real native paths (Pathfinder + forced input), clears one
    // room at a time, and rides the run elevator down a floor.  The perf
    // sampling and the section 11.4 gates are shared with the stationary soak;
    // only the load generator differs.
    private float gameplayFpsCap = 60f;
    private float gameplayWalkFails;
    private int gameplayRoomsVisited;   // unique rooms really cleared (see accounting)
    private int gameplayDescended;      // real floor generation advances only
    private int gameplaySeq;
    // Host-published descend step the process has already adopted.
    private int gameplayDescendSeq;
    // Rooms whose walk timed out (locked door, unreachable pocket): retrying
    // them for 30s each every round is wasted play, so they are skipped until
    // every room has been skipped once.
    private readonly List<RoomHandler> gameplaySkippedRooms = new List<RoomHandler>();
    // Of the unique counted clears, how many were entered on foot (a warped
    // entry can never count as one of these).
    private int gameplayNativeCleared;
    private float gameplayHpLogAt;
    private float gameplayRepathAt;
    private float gameplayWalkLogAt;
    private readonly Dictionary<string, Vector2> gameplayDoorCache = new Dictionary<string, Vector2>();
    private int gameplayPhase;          // 0 idle, 1 walking, 2 fighting, 3 descending
    private float gameplayPhaseUntil;
    private RoomHandler gameplayTarget;
    private List<RoomHandler> gameplayQueue = new List<RoomHandler>();
    private float gameplayMoveAt;
    private int gameplayMoveCursor;

    // ---- honest-play accounting (review 2026-09-11, action 1) ----
    // The old driver counted a room after a 20s combat timeout, counted a
    // descend even when no elevator existed, and walked with straight forced
    // moves that rammed walls.  Every decision now goes through
    // StutterFixtureAccounting, rooms are counted once each (the queue is
    // re-enumerated after a floor change), and the summary reports the valid
    // walking / combat / stuck / recovery time so a wall-bumping window cannot
    // masquerade as the 20 minute acceptance soak.
    private readonly HashSet<string> gameplayClearedKeys = new HashSet<string>();
    private int gameplayRoomTimeouts;      // phase-2 windows that ended without a real clear
    private int gameplayWarpRooms;         // rooms reached by warp; diagnostics only
    private int gameplayStuckReplans;      // walk-phase forced re-plans after no progress
    private int gameplayDescendFails;      // descend attempts with no floor change
    private float gameplayValidSeconds;    // walking with progress + combat with live enemies
    // R7.1: what the run asked for and what it really held, so the verdict compares the two.
    private float stutterSecondsRequested;
    private float stutterFireInterval = 0.2f;
    private float stutterSoakSeconds;
    private int stutterWindowClearsTotal;
    private float gameplayWalkSeconds;
    private float gameplayCombatSeconds;
    private float gameplayStuckSeconds;
    private float gameplayRecoverySeconds; // time after a walk timeout / warp
    private bool gameplayTargetWarped;
    private bool gameplayTargetHadEnemy;
    private int gameplayTargetFloor;
    private List<Vector2> gameplayPath = new List<Vector2>();
    private int gameplayPathIndex;
    private Vector2 gameplayLastPos;
    private float gameplayLastProgressAt;
    private bool stutterGameplayMode;      // continuous combat only for the stationary soak
    private float gameplayPhase2StartAt = -1f;

    // ---- real load sampling (review P2-10) ----
    // The old report called gunBps an estimate and bullets "remoteProjectiles",
    // which is zero on the host.  These counters sample what the process really
    // holds: live native projectiles (authoritative on the host, replicas on
    // clients), tracked enemies, and the measured shot rate of the fixture.
    private long stutterShotsFired;
    private float stutterLoadSampleAt;
    // R7.1 (plan 10.1): the load vector is accumulated in 10s windows, so the run can report
    // what it actually held - per window and as a median/peak - instead of one peak number.
    private readonly List<StutterWorkloadAccounting.Window> stutterWindows =
        new List<StutterWorkloadAccounting.Window>();
    private StutterWorkloadAccounting.Window stutterWindowOpen;
    private float stutterWindowStartedAt;
    private readonly List<int> stutterWindowEnemies = new List<int>();
    // R7.1: the plan wants the active-room and all-floor dimensions side by side, so a window
    // reports both instead of one number that hides which one it is.
    private readonly List<int> stutterWindowFloorEnemies = new List<int>();
    private readonly List<int> stutterWindowActiveRoomEnemies = new List<int>();
    private readonly List<int> stutterWindowBullets = new List<int>();
    private long stutterWindowShots, stutterWindowPackets, stutterWindowBytes;
    // R7.1 continued: the seven dimensions come from real sources - fixture shots/spawns/kills and
    // the mod's own packet/byte/goop/pickup counters - as per-window deltas, never as guesses.
    private long stutterShotsBaseline, stutterPacketsBaseline, stutterBytesBaseline;
    private long stutterGoopBaseline;
    private int stutterWindowSpawned, stutterWindowKilled, stutterWindowGoop;
    private int stutterWindowPickupsSpawned, stutterWindowPickupsRemoved, stutterPickupsCount = -1;
    private int stutterWindowClears;
    private int stutterLastActiveRoomCount = -1;
    private float stutterPickupSampleAt;
    private int stutterWindowIndex;
    private string stutterVariant = StutterWorkloadAccounting.VariantChurn;
    private int stutterWorstBullets;
    private int stutterWorstEnemies;
    private int stutterHitQueuePeak;
    private int stutterEnvQueuePeak;
    private int stutterWorstRemoteBullets;
    private long stutterInitialBytes;
    // Memory trend (plan 11.4 "20 分钟会话不持续无界增长"): sampled at the
    // midpoint and reported next to the end value.
    private long stutterMemMidMB;
    // R7.1 (plan 10.4): the soak length is a parameter, not proof of combat.  These two series
    // are the dedicated effective-duration evidence: the host's own room (the timed hold the
    // plan defines) and every process's tracked enemy set (which collapses if the snapshot
    // stream stops, the way it did when a full chunk exceeded the datagram budget).
    private readonly List<int> soakRoomAlive = new List<int>();
    private readonly List<int> soakTrackedAlive = new List<int>();
    private float soakDutySampleAt;
    private float stutterMemSampleAt;
    // 问题1（残影不移动）位置活性证据：客户端在 soak 期间对每个 enemyStates 复制体
    // 记录首采样位置，位移超过阈值即记为「在动」。峰值防敌人死亡后 moved 集合缩水误报。
    private readonly Dictionary<int, Vector2> stutterGhostFirstPos = new Dictionary<int, Vector2>();
    private readonly HashSet<int> stutterGhostMoved = new HashSet<int>();
    private int stutterGhostMovedPeak;
    // 问题1死亡残留维度：屏幕内姿态超时未更新却仍可见的复制体峰值。按产品逻辑屏幕内陈旧
    // 复制体应被销毁（不停放），所以这个峰值一旦 >0 就是用户实测看到的「不动幽灵贴图」。
    private int frozenGhostPeak;

    private void WriteGameplayPlan(Vector2 centre, int seq)
    {
        // One immutable file per step: a single rewritten file is read by the
        // clients while the host writes it, and Windows denies that write.
        File.WriteAllText(Path.Combine(root, "gameplay-room-" + seq + ".tsv"),
            centre.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + centre.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
    }

    private static int GameplayPlanSeq(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        int seq;
        return name.StartsWith("gameplay-room-", StringComparison.Ordinal)
            && int.TryParse(name.Substring("gameplay-room-".Length), out seq) ? seq : 0;
    }

    private bool ReadGameplayPlan(out Vector2 centre, out int seq)
    {
        centre = Vector2.zero;
        seq = 0;
        try
        {
            int best = 0;
            string bestFile = null;
            foreach (string file in Directory.GetFiles(root, "gameplay-room-*.tsv"))
            {
                int candidate = GameplayPlanSeq(file);
                if (candidate > best) { best = candidate; bestFile = file; }
            }
            if (bestFile == null) return false;
            string[] fields = File.ReadAllText(bestFile).Trim().Split('\t');
            if (fields.Length < 2) return false;
            centre = new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
                float.Parse(fields[1], CultureInfo.InvariantCulture));
            seq = best;
            return true;
        }
        catch (Exception) { return false; }
    }

    // The elevator only departs with the whole party on the platform (vanilla
    // rule, kept by the mod), so a descend is a party decision: the host
    // publishes one immutable step file and every process walks(or warps) onto
    // the platform for it.  A descend the host performs alone can never
    // succeed, which the first soak round measured as three 75s waits.
    private void WriteGameplayDescendPlan(int seq)
    {
        File.WriteAllText(Path.Combine(root, "gameplay-descend-" + seq + ".tsv"),
            Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture) + "\n");
    }

    private bool ReadGameplayDescendPlan(out int seq)
    {
        seq = 0;
        try
        {
            foreach (string file in Directory.GetFiles(root, "gameplay-descend-*.tsv"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                int candidate;
                if (name.StartsWith("gameplay-descend-", StringComparison.Ordinal)
                    && int.TryParse(name.Substring("gameplay-descend-".Length), out candidate)
                    && candidate > seq) seq = candidate;
            }
            return seq > 0;
        }
        catch (Exception) { return false; }
    }

    private void WriteGameplayProgress()    {
        // The unique cleared-room set is part of the evidence: a re-enumerated
        // queue must not let the same room be counted twice.
        List<string> keys = new List<string>(gameplayClearedKeys);
        keys.Sort(StringComparer.Ordinal);
        string cleared = "";
        for (int i = 0; i < keys.Count; i++) cleared += (i > 0 ? ";" : "") + keys[i];
        File.WriteAllText(Path.Combine(root, "gameplay-visited.tsv"),
            gameplayRoomsVisited + "\t" + gameplayDescended + "\t" + gameplayWalkFails
            + "\t" + gameplayRoomTimeouts + "\t" + gameplayWarpRooms + "\t"
            + gameplayValidSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "\t"
            + gameplayStuckSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "\t"
            + gameplayRecoverySeconds.ToString("0.0", CultureInfo.InvariantCulture) + "\t"
            + cleared + "\n");
    }

    private IEnumerator GameplaySoakStep(int enemyTarget, float fireInterval)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null) yield break;
        if (gameplayFpsCap > 0f && Application.targetFrameRate != (int)gameplayFpsCap)
            Application.targetFrameRate = (int)gameplayFpsCap;

        // The descend overrides whatever the party was doing: all four
        // processes must be standing on the platform at the same time for the
        // native departure to fire, so every role switches to the ride as soon
        // as the host publishes it.
        if (gameplayPhase != 3)
        {
            int descendSeq;
            if (ReadGameplayDescendPlan(out descendSeq) && descendSeq > gameplayDescendSeq)
            {
                gameplayDescendSeq = descendSeq;
                gameplayPhase = 3;
                gameplayTarget = null;
                gameplayPath.Clear();
                gameplayPathIndex = 0;
                yield break;
            }
        }

        if (gameplayPhase == 0)
        {
            // The host owns the itinerary; clients adopt the published step so
            // all four walk into the same room at the same time.
            if (role == "A")
            {
                // Clear a few rooms, then take the elevator: that keeps a real
                // floor load inside any sane budget instead of sweeping a whole
                // floor first, and the sweep continues on the next floor.
                if (gameplayDescended < 1 && gameplayRoomsVisited >= GameplayRoomsBeforeDescend)
                {
                    gameplayDescendSeq++;
                    WriteGameplayDescendPlan(gameplayDescendSeq);
                    gameplayPhase = 3;
                    gameplayPhaseUntil = Time.realtimeSinceStartup + 90f;
                    yield break;
                }
                if (gameplayQueue.Count == 0) gameplayQueue = GameplayRooms();
                if (gameplayQueue.Count == 0)
                {
                    if (gameplayDescended < 1)
                    {
                        gameplayDescendSeq++;
                        WriteGameplayDescendPlan(gameplayDescendSeq);
                        gameplayPhase = 3;
                        gameplayPhaseUntil = Time.realtimeSinceStartup + 90f;
                    }
                    yield break;
                }
                gameplayTarget = gameplayQueue[0];
                gameplayQueue.RemoveAt(0);
                gameplaySeq++;
                WriteGameplayPlan(gameplayTarget.area.UnitCenter, gameplaySeq);
                Log("GAMEPLAY room " + (gameplayRoomsVisited + 1) + " centre=" + gameplayTarget.area.UnitCenter
                    + " enemies=" + GameplayEnemyCount(gameplayTarget));
            }
            else
            {
                Vector2 centre;
                int seq;
                if (!ReadGameplayPlan(out centre, out seq) || seq <= gameplaySeq) yield break;
                gameplaySeq = seq;
                IntVector2 cell = centre.ToIntVector2(VectorConversions.Floor);
                if (GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(cell))
                    gameplayTarget = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            }
            // A fresh plan: this stage's entry has not been walked yet, and the
            // floor the plan belongs to is the floor it must be cleared on.
            gameplayTargetWarped = false;
            gameplayTargetHadEnemy = false;
            gameplayTargetFloor = Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
            gameplayPath.Clear();
            gameplayPathIndex = 0;
            gameplayLastPos = player.CenterPosition;
            gameplayLastProgressAt = Time.realtimeSinceStartup;
            gameplayPhase = 1;
            gameplayPhaseUntil = Time.realtimeSinceStartup + 20f;
            yield break;
        }

        if (gameplayPhase == 1)
        {
            bool arrived = gameplayTarget != null
                && GameplayWalkStep(player, gameplayTarget, (int)Field<byte>("mySlot"));
            if (!arrived && Time.realtimeSinceStartup < gameplayPhaseUntil) yield break;
            if (!arrived && gameplayTarget != null)
            {
                // Never let the soak hang on geometry: warp instead, but record
                // that the walk did not finish.  A warped entry is diagnostics
                // only - it can never count as a cleared room, so a party that
                // only knows how to ram walls cannot satisfy the soak.
                gameplayWalkFails++;
                gameplayWarpRooms++;
                gameplayTargetWarped = true;
                if (gameplayTarget != null && !gameplaySkippedRooms.Contains(gameplayTarget))
                    gameplaySkippedRooms.Add(gameplayTarget);
                gameplayRecoverySeconds += 2f;
                Log("GAMEPLAY walk timed out; from=" + (Vector2)player.CenterPosition
                    + " room=" + gameplayTarget.area.basePosition + " centre=" + gameplayTarget.area.UnitCenter
                    + " here=" + (player.CurrentRoom != null
                        ? player.CurrentRoom.area.basePosition.ToString() : "none"));
                player.WarpToPoint(GameplaySpot(gameplayTarget, (int)Field<byte>("mySlot")), false, true);
                player.specRigidbody.Velocity = Vector2.zero;
            }
            // The party fights from inside the room it actually entered.
            if (gameplayTarget != null) stutterAnchor = GameplaySpot(gameplayTarget, 0);
            gameplayPhase = 2;
            gameplayPhase2StartAt = Time.realtimeSinceStartup;
            gameplayPhaseUntil = Time.realtimeSinceStartup + 90f;
            yield break;
        }

        if (gameplayPhase == 2)
        {
            // Motion is sampled every frame: the combat walk is not the only
            // thing that moves the player here.
            TrackGameplayMotion(player, false);
            if (role == "A" && gameplayTarget != null) TickStutterHost(enemyTarget, gameplayTarget);
            TickStutterFire(player, fireInterval);
            GameplayCombatMove(player);
            // Diagnostic (throttled): the party must actually be damaging the
            // room it stands in.  A sealed room with falling HP is progress; a
            // sealed room with flat HP is a fixture/aim problem, not a product
            // finding.
            if (role == "A" && Time.realtimeSinceStartup >= gameplayHpLogAt)
            {
                gameplayHpLogAt = Time.realtimeSinceStartup + 5f;
                List<AIActor> list = gameplayTarget != null
                    ? gameplayTarget.GetActiveEnemies(RoomHandler.ActiveEnemyType.All) : null;
                float total = 0f;
                int live = 0;
                if (list != null)
                    foreach (AIActor actor in list)
                        if (actor != null && actor.healthHaver != null)
                        { total += actor.healthHaver.GetCurrentHealth(); live++; }
                Log("GAMEPLAY-HP total=" + total.ToString("0.0") + " live=" + live
                    + " shots=" + stutterShotsFired + " pos=" + player.CenterPosition
                    + " gun=" + (player.CurrentGun != null ? player.CurrentGun.name : "none"));
            }
            bool hadEnemy = gameplayTarget != null && GameplayEnemyCount(gameplayTarget) > 0;
            if (hadEnemy) gameplayTargetHadEnemy = true;
            // Valid combat time: real enemies alive in the target room.  The
            // room must also have unsealed: a combat room keeps its doors shut
            // until the clear animation finishes, and walking into a still
            // sealed door burns the whole walk budget.
            if (hadEnemy) gameplayCombatSeconds += Time.unscaledDeltaTime;
            bool cleared = GameplayCleared(gameplayTarget);
            bool sealedNow = gameplayTarget != null && gameplayTarget.IsSealed;
            if (Time.realtimeSinceStartup < gameplayPhaseUntil
                && gameplayTarget != null && (sealedNow || !cleared)) yield break;
            if (role == "A")
            {
                StutterFixtureAccounting.RoomVisit visit = new StutterFixtureAccounting.RoomVisit();
                visit.nativeEntry = !gameplayTargetWarped && gameplayTarget != null;
                visit.enemiesCleared = cleared;
                visit.doorsUnsealed = !sealedNow;
                visit.sameFloor = gameplayTargetFloor == Field<int>("hostFloorCounter");
                if (StutterFixtureAccounting.CountsAsReallyCleared(visit) && gameplayTarget != null)
                {
                    string key = gameplayTargetFloor + ":"
                        + gameplayTarget.area.basePosition.x + "," + gameplayTarget.area.basePosition.y;
                    if (gameplayClearedUniqueAdd(key) && visit.nativeEntry) gameplayNativeCleared++;
                    Log("GAMEPLAY cleared room " + gameplayTarget.area.basePosition
                        + " enemies=" + (gameplayTargetHadEnemy ? "yes" : "none")
                        + " native=" + visit.nativeEntry
                        + " unique=" + gameplayRoomsVisited);
                }
                else
                {
                    gameplayRoomTimeouts++;
                    if (gameplayTarget == null) { gameplayPhase = 0; yield break; }
                    Log("GAMEPLAY not counted as cleared (warped=" + gameplayTargetWarped
                        + " cleared=" + cleared + " sealed=" + sealedNow
                        + " floor=" + gameplayTargetFloor + "->" + Field<int>("hostFloorCounter")
                        + ") room=" + (gameplayTarget != null ? gameplayTarget.area.basePosition.ToString() : "none"));
                }
                WriteGameplayProgress();
            }
            gameplayPhase = 0;
            gameplayTarget = null;
            yield break;
        }

        yield return GameplayDescend(player);
    }

    // Returns true when this room had not been counted yet (the unique clear
    // set is what keeps a re-enumerated room list from counting twice).
    private bool gameplayClearedUniqueAdd(string key)
    {
        if (!gameplayClearedKeys.Add(key)) return false;
        gameplayRoomsVisited = gameplayClearedKeys.Count;
        return true;
    }

    // Real play is not standing still: inside a room the party keeps walking to
    // new cells while firing, which is what makes enemy fire, collisions and
    // pathing actually happen at load.  Movement follows the native Pathfinder
    // leg by leg; a leg that stops making progress is cancelled and re-planned
    // instead of ramming the geometry for its whole budget.
    private void GameplayCombatMove(PlayerController player)
    {
        if (player == null || gameplayTarget == null) return;
        if (player.usingForcedInput)
        {
            // Motion is sampled once per frame by the phase-2 step; sampling it
            // here too double-counted the valid-play seconds (the counter could
            // exceed the soak window).
            if (Time.realtimeSinceStartup - gameplayLastProgressAt > 2.5f)
            {
                // Pinned against geometry: drop the leg and re-plan next tick.
                gameplayStuckReplans++;
                player.usingForcedInput = false;
                gameplayPath.Clear();
                gameplayPathIndex = 0;
                gameplayLastProgressAt = Time.realtimeSinceStartup;
            }
            return;
        }
        if (Time.realtimeSinceStartup < gameplayMoveAt) return;
        gameplayMoveAt = Time.realtimeSinceStartup + 0.5f;
        List<Vector2> cells = ClearCells(gameplayTarget);
        if (cells.Count == 0) return;
        Vector2 here = player.CenterPosition;
        Vector2 goal = here;
        // A goal with a wall-free straight line keeps the walk leg from
        // pinning the player against the room's interior walls: that is what
        // "valid play" is meant to measure, and it also keeps the player's own
        // shots clear.
        for (int attempt = 0; attempt < 8 && cells.Count > 0; attempt++)
        {
            gameplayMoveCursor = (gameplayMoveCursor + 1 + (int)Field<byte>("mySlot") * 3) % cells.Count;
            Vector2 candidate = cells[gameplayMoveCursor];
            if ((candidate - here).magnitude < 3f) continue;
            if (!ClearStutterLine(here, candidate)) continue;
            goal = candidate;
            break;
        }
        if (goal == here)
        {
            // No clear-line cell found: still keep moving (a stationary party
            // is reported as invalid play), using the cursor cell as-is.
            gameplayMoveCursor = (gameplayMoveCursor + 1 + (int)Field<byte>("mySlot") * 3) % cells.Count;
            goal = cells[gameplayMoveCursor];
            if ((goal - here).magnitude < 1.5f) return;
        }
        if (!BuildGameplayPath(player, goal)) return;
        AdvanceGameplayLeg(player);
        if (gameplayPathIndex < gameplayPath.Count)
            player.ForceMoveToPoint(gameplayPath[gameplayPathIndex], 0f, GameplayLegSeconds);
    }

    // Skip the waypoints already reached, then walk to the next one.  A leg
    // that hits its time cap mid-way replans to the *same* waypoint instead of
    // the next one, so the straight-line leg never cuts the corner the native
    // path exists to avoid.
    private void AdvanceGameplayLeg(PlayerController player)
    {
        Vector2 here = player.CenterPosition;
        while (gameplayPathIndex < gameplayPath.Count
            && (gameplayPath[gameplayPathIndex] - here).magnitude <= 1.5f)
            gameplayPathIndex++;
    }

    // Valid-play accounting: a player that has not moved a whole unit in the
    // last second is not walking, and a walk leg with no progress for 2.5s is
    // stuck.  The soak reports these separately so wall-bumping cannot fill the
    // acceptance window.
    private void TrackGameplayMotion(PlayerController player, bool walking)
    {
        if (player == null) return;
        Vector2 position = player.CenterPosition;
        if ((position - gameplayLastPos).magnitude > 1.0f)
        {
            gameplayLastPos = position;
            gameplayLastProgressAt = Time.realtimeSinceStartup;
        }
        float sinceProgress = Time.realtimeSinceStartup - gameplayLastProgressAt;
        if (sinceProgress <= 1.0f)
        {
            gameplayValidSeconds += Time.unscaledDeltaTime;
            if (walking) gameplayWalkSeconds += Time.unscaledDeltaTime;
        }
        else if (walking && sinceProgress > 2.5f)
        {
            gameplayStuckSeconds += Time.unscaledDeltaTime;
        }
    }

    // Native Pathfinder route to a goal cell, sampled into short straight legs.
    // The legs must not cut corners: a four-cell hop whose straight line leaves
    // the corridor is exactly the "walked into the wall" failure the first
    // soak round produced 354 replans with, so every direction change and every
    // second cell becomes a waypoint.  Returns false when no route exists so
    // the caller keeps failing (and eventually warps, which is recorded as an
    // invalid entry).
    private bool BuildGameplayPath(PlayerController player, Vector2 goal)
    {
        gameplayPath.Clear();
        gameplayPathIndex = 0;
        IntVector2 start = player.CenterPosition.ToIntVector2(VectorConversions.Floor);
        IntVector2 goalCell = goal.ToIntVector2(VectorConversions.Floor);
        Pathfinding.Path path = TryGameplayPath(start, goalCell);
        if (path == null || path.Positions == null || path.Count == 0) return false;
        List<IntVector2> cells = new List<IntVector2>(path.Positions);
        for (int i = 0; i < cells.Count; i++)
        {
            bool corner = i == 0
                || (i + 1 < cells.Count && cells[i + 1] - cells[i] != cells[i] - cells[i - 1]);
            if (corner || i % 2 == 0)
                gameplayPath.Add(Pathfinding.Pathfinder.GetClearanceOffset(cells[i], path.Clearance));
        }
        gameplayPath.Add(goal);
        return gameplayPath.Count > 0;
    }

    private int GameplayEnemyCount(RoomHandler room)
    {
        if (room == null) return 0;
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        return enemies != null ? enemies.Count : 0;
    }

    private bool GameplayCleared(RoomHandler room)
    {
        if (room == null) return true;
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null || enemies.Count == 0) return true;
        foreach (AIActor actor in enemies)
            if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone
                && actor.healthHaver.GetCurrentHealth() > 0f) return false;
        return true;
    }

    // The floor's walkable rooms, nearest first, so the party walks through real
    // doorways instead of teleporting across the map.  Enemy rooms are not
    // pre-classified: vanilla spawns a room's enemies when a player enters, so
    // the sweep simply visits the rooms and fights whatever is there.
    private List<RoomHandler> GameplayRooms()
    {
        List<RoomHandler> rooms = new List<RoomHandler>();
        Dungeon dungeon = GameManager.Instance.Dungeon;
        if (dungeon == null || dungeon.data == null) return rooms;
        Vector2 here = GameManager.Instance.PrimaryPlayer != null
            ? (Vector2)GameManager.Instance.PrimaryPlayer.CenterPosition : Vector2.zero;
        foreach (RoomHandler room in dungeon.data.rooms)
        {
            if (room == null || room.area == null) continue;
            if (room == dungeon.data.Entrance || room.IsSecretRoom || !room.IsStandardRoom) continue;
            if (ClearCells(room).Count < 2) continue;
            if (gameplaySkippedRooms.Contains(room)) continue;
            rooms.Add(room);
        }
        // Everything skipped: the floor has no reachable room left under the
        // current key inventory, so the whole list becomes eligible again.
        if (rooms.Count == 0 && gameplaySkippedRooms.Count > 0)
        {
            gameplaySkippedRooms.Clear();
            foreach (RoomHandler room in dungeon.data.rooms)
            {
                if (room == null || room.area == null) continue;
                if (room == dungeon.data.Entrance || room.IsSecretRoom || !room.IsStandardRoom) continue;
                if (ClearCells(room).Count < 2) continue;
                rooms.Add(room);
            }
        }
        rooms.Sort(delegate(RoomHandler a, RoomHandler b)
        {
            return ((Vector2)a.area.UnitCenter - here).sqrMagnitude
                .CompareTo(((Vector2)b.area.UnitCenter - here).sqrMagnitude);
        });
        return rooms;
    }

    private Vector2 GameplaySpot(RoomHandler room, int slot)
    {
        List<Vector2> cells = ClearCells(room);
        if (cells.Count == 0) return room.area.UnitCenter;
        return cells[Mathf.Min(slot, cells.Count - 1)];
    }

    // One native step toward the target: Pathfinder yields the cell chain and
    // forced input walks it leg by leg, so doors open and rooms register
    // natively.  Arrival is a real room entry (StutterFixtureAccounting) - the
    // old "within 6 units of the room centre" rule fires from behind a wall.
    private bool GameplayWalkStep(PlayerController player, RoomHandler room, int slot)
    {
        if (player == null || player.specRigidbody == null || room == null) return true;
        StutterFixtureAccounting.WalkObservation observation = new StutterFixtureAccounting.WalkObservation();
        observation.inTargetRoom = player.CurrentRoom == room;
        observation.sameArea = player.CurrentRoom != null && player.CurrentRoom.area == room.area;
        if (StutterFixtureAccounting.WalkArrived(observation)) return true;
        if (role == "A" && Time.realtimeSinceStartup >= gameplayWalkLogAt)
        {
            gameplayWalkLogAt = Time.realtimeSinceStartup + 2f;
            Vector2 doorwayDebug;
            bool hasDoor = DoorwayAt(player.CurrentRoom, room, (Vector2)player.CenterPosition, out doorwayDebug);
            Log("GAMEPLAY-WALK t=" + Time.realtimeSinceStartup.ToString("0.0")
                + " here=" + (Vector2)player.CenterPosition
                + " room=" + (player.CurrentRoom != null ? player.CurrentRoom.area.basePosition.ToString() : "none")
                + " target=" + room.area.basePosition
                + " door=" + (hasDoor ? doorwayDebug.ToString() : "none")
                + " fromRect=" + player.CurrentRoom.area.basePosition + "+" + player.CurrentRoom.area.dimensions
                + " toRect=" + room.area.basePosition + "+" + room.area.dimensions
                + " path=" + gameplayPath.Count + "@" + gameplayPathIndex
                + " forced=" + player.usingForcedInput);
        }
        TrackGameplayMotion(player, true);
        if (player.usingForcedInput)
        {
            if (Time.realtimeSinceStartup - gameplayLastProgressAt > 2.5f)
            {
                // The forced leg is stuck on a corner or a doorway: cancel it
                // and re-plan rather than let it push the wall for its budget.
                gameplayStuckReplans++;
                player.usingForcedInput = false;
                gameplayPath.Clear();
                gameplayPathIndex = 0;
                gameplayLastProgressAt = Time.realtimeSinceStartup;
            }
            return false;
        }
        Vector2 here = player.CenterPosition;
        // Door cells are top-wall cells, and the floor pathfinder's validator
        // refuses top walls, so a path from one room to another never exists
        // (the party stood still for whole budgets).  Cross a doorway the way a
        // player does: path to the inside of the doorway, step straight through
        // it - the door opens on range - then path inside the target room.
        if (player.CurrentRoom != room)
        {
            Vector2 aim;
            if (DoorwayAt(player.CurrentRoom, room, here, out aim))
            {
                // Walk inside this room to the boundary point in the target's
                // direction (the room's edge row is its wall ring, so the goal
                // is clamped three units inside), then push straight at the
                // doorway/corridor: a straight leg is the only thing that can
                // cross a door cell, because the floor pathfinder refuses it.
                CellArea area = player.CurrentRoom.area;
                Vector2 goal = new Vector2(
                    Mathf.Clamp(aim.x, area.basePosition.x + 3f, area.basePosition.x + area.dimensions.x - 4f),
                    Mathf.Clamp(aim.y, area.basePosition.y + 3f, area.basePosition.y + area.dimensions.y - 4f));
                Vector2 toAim = aim - here;
                if ((goal - here).magnitude <= 3.5f || toAim.magnitude <= 3.5f)
                {
                    gameplayPath.Clear();
                    gameplayPathIndex = 0;
                    player.ForceMoveToPoint(aim + (toAim.magnitude > 0.1f ? toAim.normalized : Vector2.down) * 2.5f, 0f, 1.2f);
                    return false;
                }
                if (gameplayPath.Count == 0 || gameplayPathIndex >= gameplayPath.Count)
                {
                    if (Time.realtimeSinceStartup < gameplayRepathAt) return false;
                    gameplayRepathAt = Time.realtimeSinceStartup + 0.5f;
                    if (!BuildGameplayPath(player, goal)
                        && !BuildGameplayPath(player, player.CurrentRoom.area.UnitCenter)) return false;
                }
            }
        }
        else if (gameplayPath.Count == 0 || gameplayPathIndex >= gameplayPath.Count)
        {
            if (Time.realtimeSinceStartup < gameplayRepathAt) return false;
            gameplayRepathAt = Time.realtimeSinceStartup + 0.5f;
            Vector2 goal = GameplaySpot(room, slot);
            if (!BuildGameplayPath(player, goal))
            {
                // No route on foot to this slot's spot; try the room centre so
                // one awkward spot does not fail the whole room.
                if (!BuildGameplayPath(player, room.area.UnitCenter)) return false;
            }
        }
        if (gameplayPathIndex < gameplayPath.Count)
        {
            AdvanceGameplayLeg(player);
            if (gameplayPathIndex < gameplayPath.Count)
                player.ForceMoveToPoint(gameplayPath[gameplayPathIndex], 0f, GameplayLegSeconds);
        }
        return false;
    }

    // The doorway between the current room and the target room.  Exit
    // definitions are the authoritative answer, but their dictionaries can be
    // incomplete for corridor connections, so the scene's own door objects are
    // the primary source: the door that sits between the two room centres.
    // Door cells are top-wall cells the floor pathfinder refuses, so the walker
    // needs this point explicitly.  Cached per room pair - a scene scan per
    // frame would be its own load.
    private bool DoorwayAt(RoomHandler from, RoomHandler to, Vector2 fromPosition, out Vector2 doorway)
    {
        doorway = Vector2.zero;
        if (from == null || to == null || from.area == null || to.area == null) return false;
        string key = from.area.basePosition.x + "," + from.area.basePosition.y + ">"
            + to.area.basePosition.x + "," + to.area.basePosition.y;
        if (gameplayDoorCache.TryGetValue(key, out doorway)) return true;
        Vector2 a = from.area.UnitCenter, b = to.area.UnitCenter;
        float best = float.MaxValue;
        Vector2 found = Vector2.zero;
        try
        {
            foreach (DungeonDoorController door in UnityEngine.Object.FindObjectsOfType<DungeonDoorController>())
            {
                if (door == null) continue;
                Vector2 p = door.transform.position;
                if (p.x < Mathf.Min(a.x, b.x) - 1f || p.x > Mathf.Max(a.x, b.x) + 1f) continue;
                if (p.y < Mathf.Min(a.y, b.y) - 1f || p.y > Mathf.Max(a.y, b.y) + 1f) continue;
                float d = DistanceToSegment(p, a, b);
                if (d < best) { best = d; found = p; }
            }
        }
        catch (Exception) { }
        if (best <= 24f)
        {
            gameplayDoorCache[key] = found;
            doorway = found;
            return true;
        }
        if (DoorwayBetweenRects(from, to, out doorway))
        {
            gameplayDoorCache[key] = doorway;
            return true;
        }
        // No door object and no shared wall (a corridor with no door, and the
        // exit dictionaries did not answer): aim at the target room's centre.
        // The walker then walks to the room's boundary in that direction and
        // pushes straight through the corridor; arrival is still verified by
        // the native room check, so nothing here can fake a clear.
        doorway = to.area.UnitCenter;
        gameplayDoorCache[key] = doorway;
        return true;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSqr = ab.sqrMagnitude;
        if (lengthSqr <= 0.0001f) return (point - a).magnitude;
        float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSqr);
        return (point - (a + ab * t)).magnitude;
    }

    // Geometric fallback: the midpoint of the wall row (or short corridor) that
    // separates two axis-aligned rooms.
    private static bool DoorwayBetweenRects(RoomHandler from, RoomHandler to, out Vector2 doorway)
    {
        doorway = Vector2.zero;
        if (from == null || to == null || from.area == null || to.area == null) return false;
        float ax0 = from.area.basePosition.x, ay0 = from.area.basePosition.y;
        float ax1 = ax0 + from.area.dimensions.x - 1f, ay1 = ay0 + from.area.dimensions.y - 1f;
        float bx0 = to.area.basePosition.x, by0 = to.area.basePosition.y;
        float bx1 = bx0 + to.area.dimensions.x - 1f, by1 = by0 + to.area.dimensions.y - 1f;
        float loY = Mathf.Max(ay0, by0), hiY = Mathf.Min(ay1, by1);
        float loX = Mathf.Max(ax0, bx0), hiX = Mathf.Min(ax1, bx1);
        if (hiY >= loY)
        {
            float gap = bx0 - ax1 - 1f;
            if (gap >= 0f && gap <= 12f)
            { doorway = new Vector2((ax1 + bx0) * 0.5f, (loY + hiY) * 0.5f + 0.5f); return true; }
            gap = ax0 - bx1 - 1f;
            if (gap >= 0f && gap <= 12f)
            { doorway = new Vector2((bx1 + ax0) * 0.5f, (loY + hiY) * 0.5f + 0.5f); return true; }
        }
        if (hiX >= loX)
        {
            float gap = by0 - ay1 - 1f;
            if (gap >= 0f && gap <= 12f)
            { doorway = new Vector2((loX + hiX) * 0.5f + 0.5f, (ay1 + by0) * 0.5f); return true; }
            gap = ay0 - by1 - 1f;
            if (gap >= 0f && gap <= 12f)
            { doorway = new Vector2((loX + hiX) * 0.5f + 0.5f, (by1 + ay0) * 0.5f); return true; }
        }
        return false;
    }

    private static Pathfinding.Path TryGameplayPath(IntVector2 start, IntVector2 goal)
    {
        Pathfinding.Path path = null;
        if (!Pathfinding.Pathfinder.HasInstance) return null;
        if (!Pathfinding.Pathfinder.Instance.GetPath(start, goal, out path, new IntVector2(1, 1), CellTypes.FLOOR,
                Pathfinding.Pathfinder.CellValidator_NoTopWalls, null, false)) return null;
        return path != null && path.Count > 0 ? path : null;
    }

    // Ride the run elevator down one floor, exactly as vanilla requires: the
    // whole party on the platform and no test input override in the way.  Only
    // a real floor generation advance counts as a descend (review action 1);
    // a missing elevator or a timed-out ride is recorded as a failure to
    // descend, never as one.
    private IEnumerator GameplayDescend(PlayerController player)
    {
        return GameplayDescend(player, null);
    }

    // `perFrame` 是给"必须在骑电梯的过程中持续钉住原生状态"的调用方用的：真实 boss 场地档要在
    // 生成窗口的**每一帧**重写 `BossManager.PriorFloorSelectedBossRoom`（`Dungeon.cs:499` 在生成
    // 结束时会清空它），否则这一层又会随机生成一间 boss 房。soak 传 null，行为逐字不变。
    private IEnumerator GameplayDescend(PlayerController player, Action perFrame)
    {
        ElevatorDepartureController elevator = null;
        float findUntil = Time.realtimeSinceStartup + 15f;
        while (elevator == null && Time.realtimeSinceStartup < findUntil)
        {
            elevator = FindRunElevator();
            if (elevator != null && elevator.spawnTransform != null) break;
            elevator = null;
            if (perFrame != null) perFrame();
            yield return null;
        }
        string counterField = role == "A" ? "hostFloorCounter" : "myFloor";
        int before = Field<int>(counterField);
        if (elevator != null && elevator.spawnTransform != null)
        {
            int slot = (int)Field<byte>("mySlot");
            Vector2 offset = new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f);
            player.ClearInputOverride("etgm-four-test");
            player.ClearInputOverride("etgm-four-stutter");
            player.WarpToPoint((Vector2)elevator.spawnTransform.position + offset, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            float until = Time.realtimeSinceStartup + 75f;
            while (Time.realtimeSinceStartup < until)
            {
                if (perFrame != null) perFrame();
                if (!GameManager.Instance.IsLoadingLevel
                    && Field<int>(counterField) > before) break;
                yield return null;
            }
        }
        else Log("GAMEPLAY no elevator on this floor; staying to clear more rooms");
        int after = Field<int>(counterField);
        if (role == "A")
        {
            if (StutterFixtureAccounting.CountsAsDescended(before, after))
            {
                gameplayDescended++;
                // A floor load legitimately allocates a whole new dungeon, so
                // the memory trend is a within-floor question: drop the old
                // midpoint and let the soak re-sample on the new floor.
                stutterMemMidMB = 0;
                Log("GAMEPLAY descended floor " + before + "->" + after);
            }
            else
            {
                gameplayDescendFails++;
                Log("GAMEPLAY descend not counted (floor counter " + before + "->" + after
                    + ", elevator=" + (elevator != null ? "found" : "missing") + ")");
            }
            WriteGameplayProgress();
        }
        gameplayQueue = new List<RoomHandler>();
        gameplayTarget = null;
        gameplayPhase = 0;
    }

    private float FloatArg(string name, float fallback)
    {
        string value = Argument(Environment.GetCommandLineArgs(), name);
        float parsed;
        if (value != null && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            return parsed;
        return fallback;
    }

    // The biggest normal room on the floor with room for a spawn ring; the
    // entrance is excluded because native enemies never spawn or behave there.
    // Falls back to the largest usable room if the floor has no normal room.
    private void TickStutterHost(int enemyTarget)
    {
        TickStutterHost(enemyTarget, stutterRoom);
    }

    private void TickStutterHost(int enemyTarget, RoomHandler room)
    {
        if (room == null) return;
        // The gameplay soak has to be able to really clear a room (plan
        // 11.3.1 / review action 1): feed the fight only while the room still
        // has a live enemy and only for the opening of the phase, then let the
        // party finish so the doors unseal and the clear can be counted.  The
        // stationary soak keeps its continuous respawn.
        if (stutterGameplayMode)
        {
            if (GameplayEnemyCount(room) == 0) return;
            if (gameplayPhase2StartAt > 0f
                && Time.realtimeSinceStartup - gameplayPhase2StartAt > 20f) return;
        }
        stutterEnemies.RemoveAll(delegate(AIActor actor)
        { return actor == null || actor.healthHaver == null || actor.healthHaver.IsDead || actor.IsGone; });
        stutterRespawnAt -= Time.unscaledDeltaTime;
        if (stutterEnemies.Count >= enemyTarget || stutterRespawnAt > 0f) return;
        stutterRespawnAt = 0.25f;
        List<Vector2> cells = ClearCells(room);
        if (cells.Count == 0) return;
        // Spawn the fight inside the same open arena the party stands in, and
        // only where the line to the party anchor is wall-free: an enemy behind
        // the room's interior wall is scenery, not load.
        List<Vector2> spawnCells = new List<Vector2>();
        foreach (Vector2 cell in cells)
        {
            float distance = (cell - stutterAnchor).magnitude;
            if (distance < 3f || distance > 13f) continue;
            if (!ClearStutterLine(stutterAnchor, cell)) continue;
            spawnCells.Add(cell);
        }
        if (spawnCells.Count == 0) spawnCells = cells;
        spawnCells.Sort(delegate(Vector2 a, Vector2 b)
        { return (a - stutterAnchor).sqrMagnitude.CompareTo((b - stutterAnchor).sqrMagnitude); });
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(StutterEnemyGuid);
        if (prefab == null) return;
        int wanted = Mathf.Min(3, enemyTarget - stutterEnemies.Count);
        for (int i = 0; i < wanted && i < spawnCells.Count; i++)
        {
            AIActor actor = AIActor.Spawn(prefab, spawnCells[i], room, false,
                AIActor.AwakenAnimationType.Default, false);
            if (actor == null) continue;
            if (actor.healthHaver != null)
            {
                actor.healthHaver.SetHealthMaximum(220f);
                actor.healthHaver.ForceSetCurrentHealth(220f);
                actor.healthHaver.PreventAllDamage = false;
                actor.healthHaver.IsVulnerable = true;
            }
            actor.IsGone = false;
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = true;
            if (actor.aiShooter != null) actor.aiShooter.enabled = true;
            stutterEnemies.Add(actor);
        }
    }

    // Continuous native fire.  Aiming at a live enemy keeps the shots on a
    // path that produces real hit requests and real contact reports instead of
    // bullets flying into a wall.
    private void TickStutterFire(PlayerController player, float fireInterval)
    {
        stutterArmorAt -= Time.unscaledDeltaTime;
        if (stutterArmorAt <= 0f)
        {
            stutterArmorAt = 5f;
            if (player != null && player.healthHaver != null)
            {
                // 护甲压到 0（受伤只走血量 ⇒ 不会触发 `OnLostArmor → ForceBlank` 的清屏），
                // 血量低于满血的一半就用原生 `ForceSetCurrentHealth` 回满。
                if (player.healthHaver.Armor != 0f) player.healthHaver.Armor = 0f;
                float stutterMax = player.healthHaver.GetMaxHealth();
                if (stutterMax > 0f
                    && player.healthHaver.GetCurrentHealth() < stutterMax * StutterHealthRefillFraction)
                    player.healthHaver.ForceSetCurrentHealth(stutterMax);
            }
        }
        if (player == null || player.IsInputOverridden || player.CurrentGun == null) return;
        if (GameManager.Instance.IsPaused || GameManager.Instance.IsLoadingLevel) return;
        stutterFireAt -= Time.unscaledDeltaTime;
        if (stutterFireAt > 0f) return;
        stutterFireAt = fireInterval;
        AIActor target = NextStutterTarget();
        if (target == null || target.specRigidbody == null) return;
        Gun gun = player.CurrentGun;
        try
        {
            ProjectileData data = new ProjectileData();
            data.SetAll(gun.DefaultModule.projectiles[0].baseData);
            data.damage = 4f;
            data.speed = 30f;
            data.range = 60f;
            data.force = 0f;
            Vector2 aim = target.specRigidbody.UnitCenter;
            gun.DefaultModule.angleVariance = 0f;
            player.forceAimPoint = aim;
            player.ForceIdleFacePoint(aim - player.CenterPosition, false);
            gun.HandleAimRotation(aim);
            gun.ClearCooldowns();
            gun.ClearReloadData();
            // The heavy tier fires far more rounds than a starter pistol; keep
            // it fed so the soak measures synchronization, not ammo pickups.
            if (stutterHeavyBps > 0 && gun.ammo < 10) gun.GainAmmo(500);
            gun.Attack(data);
            stutterShotsFired++;
        }
        catch (Exception e) { Log("STUTTER fire failed: " + e.Message); }
    }

    private AIActor NextStutterTarget()
    {
        // In the gameplay soak the shot must go at an enemy of the room the
        // party is clearing.  The tracked map spans the whole floor, and a shot
        // at an enemy in another room (or behind a wall) never clears the room,
        // so the doors stay sealed and every walk times out.
        List<AIActor> alive = new List<AIActor>();
        if (stutterGameplayMode && gameplayTarget != null)
        {
            List<AIActor> inRoom = gameplayTarget.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (inRoom != null)
                foreach (AIActor actor in inRoom)
                    if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone)
                        alive.Add(actor);
        }
        if (alive.Count == 0)
        {
            IDictionary states = Map("enemyStates");
            if (states == null || states.Count == 0) return null;
            foreach (DictionaryEntry entry in states)
            {
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone)
                    alive.Add(actor);
            }
        }
        if (alive.Count == 0) return null;
        // Prefer an enemy this player can actually hit: a native room's
        // interior walls swallow every round aimed at a target behind them, and
        // the room then never clears (the phase-2 window just runs out with the
        // doors still sealed).
        PlayerController shooter = GameManager.Instance.PrimaryPlayer;
        if (shooter != null)
            for (int i = 0; i < alive.Count; i++)
            {
                int index = (stutterFireCursor + i) % alive.Count;
                AIActor candidate = alive[index];
                if (candidate.specRigidbody == null) continue;
                if (!ClearStutterLine(shooter.CenterPosition, candidate.specRigidbody.UnitCenter)) continue;
                stutterFireCursor = (index + 1) % alive.Count;
                return candidate;
            }
        stutterFireCursor = (stutterFireCursor + 1) % alive.Count;
        return alive[stutterFireCursor];
    }

    private string StutterLine(string tag)
    {
        long frames = Field<long>("perfFrameSamples");
        long over50 = Field<long>("perfFrameOver50");
        long over100 = Field<long>("perfFrameOver100");
        double elapsed = Math.Max(0.001, Time.realtimeSinceStartup - stutterStartAt);
        // R7.1: the workload verdict belongs to this same measured run; an INVALID
        // verdict is reported as such instead of a tier claim.
        ReportWorkloadVerdict((float)elapsed);

        long rxTotal = Field<long>("perfReceiveSamples");
        long tx = Field<long>("packetsOut") - stutterInitialPacketsOut;
        long rx = FieldOrZero<long>("packetsIn") - stutterInitialPacketsIn;
        int enemies = 0;
        int projectiles = 0;
        try
        {
            if (stutterRoom != null)
            {
                List<AIActor> roomEnemies = stutterRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                enemies = roomEnemies != null ? roomEnemies.Count : 0;
            }
            IDictionary remote = Map("remoteProjectiles");
            projectiles = remote != null ? remote.Count : 0;
        }
        catch (Exception) { }
        return tag + " t=" + elapsed.ToString("0") + "s"
            + " fps=" + Application.targetFrameRate
            + " frames=" + frames + " frameP50=" + FrameQuantile(0.5).ToString("0.0")
            + " frameP95=" + FrameQuantile(0.95).ToString("0.0")
            + " frameP99=" + FrameQuantile(0.99).ToString("0.0")
            + " frameMax=" + Field<double>("perfFrameMaxMs").ToString("0.0")
            + " stalls50=" + over50 + " stalls100=" + over100
            + " | rxSamples=" + rxTotal
            + " rxP50=" + ReceiveQuantile(0.5).ToString("0.00")
            + " rxP95=" + ReceiveQuantile(0.95).ToString("0.00")
            + " rxP99=" + ReceiveQuantile(0.99).ToString("0.00")
            + " rxMax=" + Field<double>("perfReceiveMaxMs").ToString("0.00")
            + " | delayP95=" + DelayQuantile(0.95).ToString("0.0")
            + " delayP99=" + DelayQuantile(0.99).ToString("0.0")
            + " pluginP95=" + PluginQuantile(0.95).ToString("0.00")
            + " pluginP99=" + PluginQuantile(0.99).ToString("0.00")
            + " netStalls=" + Field<long>("perfStallsAttributed")
            + " cpuP95=" + CpuQuantile(0.95).ToString("0.0")
            + " cpuMax=" + Field<double>("perfCpuMaxMs").ToString("0.0")
            + " descheduled=" + Field<long>("perfDescheduledStalls")
            + " gcStalls=" + Field<long>("perfGcStalls")
            + " otherStalls=" + Field<long>("perfStallsOther")
            + " | tx/s=" + (tx / elapsed).ToString("0") + " rx/s=" + (rx / elapsed).ToString("0")
            + " rxKB/s=" + (Math.Max(0L, Field<long>("profileInBytes") - stutterInitialBytes) / 1024.0 / elapsed)
                .ToString("0.0", CultureInfo.InvariantCulture)
            + " enemies=" + enemies + " bullets=" + projectiles
            + " remoteCasings=" + Field<long>("remoteCasingsSpawned")
            // Real load peaks (review P2-10): live native projectiles, tracked
            // enemies, replica bullets, per-frame replica/enemy spawn peaks and
            // the fixture's measured shot rate - not estimates.
            // R7.1: the measured soak length and the workload vector/verdict belong to the
            // same report, so a tier claim and its basis are read together.
            + " soakSec=" + elapsed.ToString("0.0", CultureInfo.InvariantCulture)
            + " workloadVariant=" + stutterVariant
            + " workloadWindows=" + stutterWindows.Count
            + " workloadEnemiesP50=" + StutterWorkloadAccounting.Percentile(WorkloadEnemySamples(), 0.5)
            + " workloadEnemiesP95=" + StutterWorkloadAccounting.Percentile(WorkloadEnemySamples(), 0.95)
            + " workloadAliveDuty=" + StutterWorkloadAccounting.AliveDutyCycle(WorkloadEnemySamples())
                .ToString("0.00", CultureInfo.InvariantCulture)
            + " workloadClears=" + stutterWindowClearsTotal
            + " peakBullets=" + stutterWorstBullets + " peakEnemies=" + stutterWorstEnemies
            + " peakRemoteBullets=" + stutterWorstRemoteBullets
            + " spawnPeakPerFrame=" + Field<long>("perfSpawnPeakPerFrame")
            + " enemySpawnPeakPerFrame=" + Field<long>("perfEnemySpawnPeakPerFrame")
            + " gunShots=" + stutterShotsFired
            + " gunShots/s=" + (stutterShotsFired / elapsed).ToString("0.0", CultureInfo.InvariantCulture)
            // Deferred network business measured with the same clock as the
            // pump (review P1-06).  Its own wall time joins the per-frame
            // receive total below (plan 7.1 budgets the frame, not the packet);
            // its received->applied latency is reported here and gated on the
            // normal tiers.
            + " deferredSamples=" + Field<long>("perfDeferredSamples")
            + " deferredP95=" + DeferredQuantile(0.95).ToString("0.00")
            + " deferredMax=" + Field<double>("perfDeferredMaxMs").ToString("0.00")
            + " deferredWorst=" + Field<string>("perfDeferredWorstPhase")
            + " frameWorkP95=" + FrameWorkQuantile(0.95).ToString("0.00")
            + " frameWorkMax=" + Field<double>("perfFrameWorkMaxMs").ToString("0.00")
            + " frameWorkOver=" + Field<long>("perfFrameOverBudgetFrames")
            + " frameWorkOverMax=" + Field<double>("perfFrameOverBudgetMaxMs").ToString("0.00")
            + " frameWorkExplained=" + Field<long>("perfFrameExplainedOver")
            + " frameWorkGc=" + Field<long>("perfFrameGcOver")
            + " frameItemsPeak=" + Field<int>("perfFrameItemsPeak")
            + " singleItemMax=" + Field<double>("perfSingleItemMaxMs").ToString("0.00")
            + " businessN=" + Field<long>("perfAppliedSamples")
            + " hitQueuePeak=" + stutterHitQueuePeak
            + " envQueuePeak=" + stutterEnvQueuePeak
            + " businessP50=" + BusinessDelayQuantile(0.5).ToString("0.0")
            + " businessP95=" + BusinessDelayQuantile(0.95).ToString("0.0")
            + " businessP99=" + BusinessDelayQuantile(0.99).ToString("0.0")
            + " businessMax=" + Field<double>("perfAppliedMaxMs").ToString("0.0")
            + " dangerSpawnP95=" + DangerQuantile("perfDangerSpawnHistogram", "perfDangerSpawnSamples", 0.95).ToString("0.0")
            + " dangerSpawnN=" + Field<long>("perfDangerSpawnSamples")
            + " dangerEndP95=" + DangerQuantile("perfDangerTerminalHistogram", "perfDangerTerminalSamples", 0.95).ToString("0.0")
            + " dangerEndN=" + Field<long>("perfDangerTerminalSamples")
            + " deadOwnerBullets=" + Field<long>("deadOwnerBulletSpawns")
            + " supersededMeshDone=" + Field<long>("supersededMeshCompletions")
            // R6-P08/P09: the mesh sender's own accounting - how much of the mesh
            // stream was skipped (state unchanged), superseded (latest wins),
            // deferred by the per-tick byte budget, refused by the queue window, and
            // how many bytes the queue holds right now.  Read by name so an older
            // product reports 0 instead of failing the fixture.
            + " meshSkippedUnchanged=" + FieldOr<long>("meshSkippedUnchanged", 0L)
            + " meshSupersededFrames=" + FieldOr<long>("meshSupersededFrames", 0L)
            + " meshChunksSent=" + FieldOr<long>("meshChunksSent", 0L)
            + " meshBudgetDeferrals=" + FieldOr<long>("meshBudgetDeferrals", 0L)
            + " meshWindowRejects=" + FieldOr<long>("meshWindowRejects", 0L)
            + " meshQueuedFrames=" + FieldOr<long>("meshQueuedFrames", 0L)
            + " meshQueuedSendBytes=" + FieldOr<long>("meshQueuedSendBytes", 0L)
            + " meshBytesSent=" + FieldOr<long>("playerMeshBytesSent", 0L)
            + " meshFrameSendMsMax=" + FieldOr<long>("meshFrameSendMsMax", 0L)
            + " meshFramesOverWindow=" + FieldOr<long>("meshFramesOverWindow", 0L)
            + " meshDirtyLatencyMsMax=" + FieldOr<long>("meshDirtyLatencyMsMax", 0L)
            + " meshFrameBytesMax=" + FieldOr<long>("meshFrameBytesMax", 0L)
            + " meshTickBytesMax=" + FieldOr<long>("meshTickBytesMax", 0L)
            + " meshTickFramesMax=" + FieldOr<long>("meshTickFramesMax", 0L)
            + " rxPackets=" + Field<long>("profileInPackets")
            + " rxBytes=" + Field<long>("profileInBytes")
            + " gcWithWork=" + Field<long>("perfGcWithWorkStalls")
            // Reliable queues must not overflow on normal tiers (plan 7.2):
            // the counters are reported in every tier and gated below.
            + " hitQueueRejects=" + Field<long>("hostHitsQueueRejected")
            + " envQueueRejects=" + Field<long>("environmentQueueRejects")
            + " blankQueueRejects=" + Field<long>("blankQueueRejects")
            + " envClientExpired=" + Field<long>("environmentRequestExpired")
            + " memMidMB=" + (stutterMemMidMB / 1048576L)
            + " memEndMB=" + ((double)GC.GetTotalMemory(false) / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
            // Receive-tail attribution: how many frames spent over 2.5ms in the
            // pump, and the single most expensive datagram handler (inner type
            // byte).  Plan 11.4 allows individual overruns with clear
            // attribution, so the gate's tail must be explainable.
            + " slowRecv=" + NestedProperty<long>("receiveLatencyCore", "SlowFrames")
            + " worstHandler=" + NestedProperty<double>("receiveLatencyCore", "WorstMs").ToString("0.00")
            + "@0x" + NestedProperty<byte>("receiveLatencyCore", "WorstType").ToString("X2")
            // B1 (plan 6.1): samples dropped per entity because their sequence
            // was not newer.  Reported so a soak shows the ordering rule working
            // (and, in the capacity tier, the cache lifecycle counters).
            + " staleSamples=" + Field<long>("profileStaleSamples")
            + " cumStale=" + Field<long>("enemyStaleRejects")
            + " cacheExpiredPoses=" + Field<long>("enemyPoseExpiries")
            + " cacheRejectedPoses=" + Field<long>("enemyPoseRejects")
            + " recoveryRequests=" + Field<long>("enemyRecoveryRequestsSent")
            + " recoveryIdsSent=" + Field<long>("enemyRecoveryIdsSent")
            + " tombstones=" + CountOf("removedEnemyIds")
            + " cacheEvictedSpawns=" + Field<long>("enemySpawnEvictions")
            + " cacheEvictedTombstones=" + Field<long>("enemyTombstoneEvictions")
            + " evictedRemembered=" + Field<int>("evictedEnemyTombstoneCount")
            + " exactDead=" + CountOf("exactDeadEnemyIds")
            + " cacheMissingClears=" + Field<long>("enemyMissingClears")
            // Environment transactions (review P1-05): precise ACKs replace the
            // old "any state within 3 units" confirmation.
            + " envApplied=" + Field<long>("environmentRequestsApplied")
            + " envAcks=" + Field<long>("environmentAcksSent")
            + " envDuplicates=" + Field<long>("environmentRequestDuplicates")
            + " envQueueRejects=" + Field<long>("environmentQueueRejects")
            + " envStale=" + Field<long>("environmentRequestsStale")
            + " envClientAcks=" + Field<long>("environmentRequestAcks")
            + " envClientUnknown=" + Field<long>("environmentRequestUnknown")
            + " hitsDeferred=" + Field<long>("hostHitsDeferred")
            + " hitsDeferredApplied=" + Field<long>("hostHitsAppliedDeferred")
            + " hitQueueMax=" + Field<long>("hostHitsQueueMax")
            + " rooms=" + gameplayRoomsVisited + " descended=" + gameplayDescended
            + " walkFails=" + gameplayWalkFails
            + " roomTimeouts=" + gameplayRoomTimeouts + " warpRooms=" + gameplayWarpRooms
            + " descendFails=" + gameplayDescendFails + " stuckReplans=" + gameplayStuckReplans
            + " validSec=" + gameplayValidSeconds.ToString("0", CultureInfo.InvariantCulture)
            + " combatSec=" + gameplayCombatSeconds.ToString("0", CultureInfo.InvariantCulture)
            + " walkSec=" + gameplayWalkSeconds.ToString("0", CultureInfo.InvariantCulture)
            + " stuckSec=" + gameplayStuckSeconds.ToString("0", CultureInfo.InvariantCulture)
            + " recoverSec=" + gameplayRecoverySeconds.ToString("0", CultureInfo.InvariantCulture)
            + " clearedKeys=" + gameplayClearedKeys.Count
            + " nativeCleared=" + gameplayNativeCleared
            + " gunBps=" + stutterHeavyBps
            + " floodPackets=" + stutterFloodPackets
            + " floodPosesMax=" + stutterWorstPoses
            + " floodTombstonesMax=" + stutterWorstTombstones
            + " floodMissingMax=" + stutterWorstMissing
            + " outageSeconds=" + (stutterOutageSeconds > 0 && stutterOutageFinished
                ? (stutterOutageReleaseAt - stutterOutageStartedAt).ToString("0.00", CultureInfo.InvariantCulture) : "0")
            + " outageReconvergeMs=" + (stutterOutageReconvergeMs < 0f ? "0" : stutterOutageReconvergeMs.ToString("0", CultureInfo.InvariantCulture))
            + " duplicateHitAcks=" + stutterHitAckConflicts
            + " memMB=" + (GC.GetTotalMemory(false) / 1048576L);
    }

    private static double Quantile(long[] histogram, double bucketMs, long total, double quantile)
    {
        if (histogram == null || total <= 0) return 0.0;
        long target = (long)Math.Ceiling(total * quantile);
        long seen = 0;
        for (int i = 0; i < histogram.Length; i++)
        {
            seen += histogram[i];
            if (seen >= target) return i * bucketMs;
        }
        return (histogram.Length - 1) * bucketMs;
    }

    private double FrameQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfFrameHistogram"), 1.0, Field<long>("perfFrameSamples"), quantile);
    }

    private double ReceiveQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfReceiveHistogram"), 0.25, Field<long>("perfReceiveSamples"), quantile);
    }

    private double DelayQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfDelayHistogram"), 1.0, Field<long>("perfDelaySamples"), quantile);
    }

    private double PluginQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfPluginHistogram"), 0.25, Field<long>("perfPluginSamples"), quantile);
    }

    private double DeferredQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfDeferredHistogram"), 0.25,
            Field<long>("perfDeferredSamples"), quantile);
    }

    private double BusinessDelayQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfAppliedDelayHistogram"), 1.0,
            Field<long>("perfAppliedSamples"), quantile);
    }

    private double FrameWorkQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfFrameWorkHistogram"), 0.25,
            Field<long>("perfFrameWorkSamples"), quantile);
    }

    private double DangerQuantile(string histogram, string samples, double quantile)
    {
        return Quantile(Field<long[]>(histogram), 1.0, Field<long>(samples), quantile);
    }

    private double CpuQuantile(double quantile)
    {
        return Quantile(Field<long[]>("perfCpuHistogram"), 1.0, Field<long>("perfCpuSamples"), quantile);
    }

    // Release gates from plan section 11.4.  A failure here is a real,
    // reproducible stutter finding, not a flaky assertion: the distributions
    // cover the whole soak, not one lucky window.
    private void CheckStutterGates(string line, float seconds)
    {
        long frames = Field<long>("perfFrameSamples");
        long stalls50 = Field<long>("perfFrameOver50");
        long stalls100 = Field<long>("perfFrameOver100");
        double frameP50 = FrameQuantile(0.5);
        double frameP95 = FrameQuantile(0.95);
        double rxP95 = ReceiveQuantile(0.95);
        double rxP99 = ReceiveQuantile(0.99);
        double delayP95 = DelayQuantile(0.95);
        double delayP99 = DelayQuantile(0.99);

        // The floor follows the tier: B/2B are release-gated on frame sampling, 5B overload
        // only has to be measurable (plan 10.4 - its contract is bounded, fair degradation).
        bool sampleOverload = StutterWorkloadAccounting.IsOverloadTier(stutterFloodIds, stutterEnemyTarget);
        Check(frames >= StutterWorkloadAccounting.FrameSampleFloor(sampleOverload, seconds),
            "the host produced a " + (sampleOverload ? "measurable" : "full")
            + " sample of frames (" + frames + ")");
        double pluginP95 = PluginQuantile(0.95);
        double pluginP99 = PluginQuantile(0.99);
        long netStalls = Field<long>("perfStallsAttributed");
        long gcStalls = Field<long>("perfGcStalls");
        long descheduled = Field<long>("perfDescheduledStalls");
        long otherStalls = Field<long>("perfStallsOther");
        double cpuP95 = CpuQuantile(0.95);
        Log("STUTTER-CLASS ours=" + netStalls + " gc=" + gcStalls + " descheduled=" + descheduled
            + " other=" + otherStalls + " of stalls50=" + stalls50);
        // The plan's gate is about stalls this mod causes.  Every long frame is
        // classified from independent evidence: a GC pause (gen0 collection in
        // the same frame), a scheduler preemption (the process was mostly not
        // running), or this mod's own CPU work.
        Check(netStalls == 0,
            "no long frame was caused by this mod's own work (ours=" + netStalls + " of " + stalls50 + ")");
        Check(gcStalls + descheduled + otherStalls + netStalls == stalls50,
            "every long frame is accounted for by one classification");
        // Process CPU is reported for context only: it covers the whole game
        // (render, audio, physics) across every process on this machine, so it
        // is not this mod's cost.  The mod's cost gate is pluginP95 above.
        Log("STUTTER-CPU processCpuP95=" + cpuP95.ToString("0.0") + "ms (context only)");
        long stallAllowance = (long)Math.Max(4f, frames * 0.005f);
        // Plan 11.3.6: the overload tiers explicitly do not require latency
        // bounds ("不要求无限负载下无延迟").  That covers both the synthetic id
        // flood and the 5B input tier: the 48-enemy arena now really fights
        // (the fixture used to park half the party against a wall), and the
        // resulting *native* load produced 36 >50ms frames against a 31-frame
        // machine-noise allowance with ours=0, descheduled=9, other=27 - no
        // mod attribution at all.  On those tiers the stall allowance and the
        // percentile bars are reported instead of gated; what stays hard is
        // that no long frame is attributed to this mod (netStalls), that every
        // long frame is accounted for, and that the cache bounds hold.
        bool overload = StutterWorkloadAccounting.IsOverloadTier(stutterFloodIds, stutterEnemyTarget);
        if (overload)
            Log("STUTTER-OVERLOAD queueRejects hits=" + Field<long>("hostHitsQueueRejected")
                + " env=" + Field<long>("environmentQueueRejects")
                + " blank=" + Field<long>("blankQueueRejects"));
        if (overload)
            Log("STUTTER-OVERLOAD stalls50=" + stalls50 + " allowance=" + stallAllowance
                + " frameP95=" + frameP95.ToString("0.0") + " pluginP95=" + pluginP95.ToString("0.00")
                + " pluginP99=" + pluginP99.ToString("0.00") + " rxP95=" + rxP95.ToString("0.00")
                + " rxP99=" + rxP99.ToString("0.00") + " delayP95=" + delayP95.ToString("0.0")
                + " delayP99=" + delayP99.ToString("0.0") + " -> reported, not gated (plan 11.3.6)");
        if (!overload)
        {
            // The normal-tier decision goes through the same accounting module
            // the counterexample suite pins down (tools\FixtureCounterexampleRunner
            // and the smoke suite): the receive budget is absolute, with no
            // frame-rate exemption.  The adversarial review (section 6, ruling
            // c) rejected the old "frameP50>14ms skips rxP99<=4ms" escape for
            // normal tiers outright.
            StutterFixtureAccounting.NormalGateInputs gates = new StutterFixtureAccounting.NormalGateInputs();
            gates.seconds = seconds;
            gates.frames = frames;
            gates.stalls50 = stalls50;
            gates.stallAllowance = stallAllowance;
            gates.frameP50 = frameP50;
            gates.frameP95 = frameP95;
            gates.pluginP95 = pluginP95;
            gates.pluginP99 = pluginP99;
            gates.rxP95 = rxP95;
            gates.rxP99 = rxP99;
            gates.delayP95 = delayP95;
            gates.delayP99 = delayP99;
            gates.businessP95 = BusinessDelayQuantile(0.95);
            gates.businessP99 = BusinessDelayQuantile(0.99);
            gates.businessSamples = Field<long>("perfAppliedSamples");
            gates.hitQueuePeak = stutterHitQueuePeak;
            gates.envQueuePeak = stutterEnvQueuePeak;
            Log("STUTTER-QUEUEDEPTH hitPeak=" + stutterHitQueuePeak + " envPeak=" + stutterEnvQueuePeak
                + " (budgets 12/frame, 2/frame)");
            // Plan 7.1 budgets the receive path *per frame* (2ms target, 4ms
            // while a short critical backlog drains).  The frame total covers
            // pump + every deferred application; a frame over budget because of
            // one long native call is recorded as a single-item overrun (the
            // plan forbids hiding it, not running it), and a frame over budget
            // with no dominant item is accumulation and fails.
            long frameWorkOver = Field<long>("perfFrameOverBudgetFrames");
            long frameWorkExplained = Field<long>("perfFrameExplainedOver");
            Log("STUTTER-FRAMEWORK p95=" + FrameWorkQuantile(0.95).ToString("0.00")
                + " max=" + Field<double>("perfFrameWorkMaxMs").ToString("0.00")
                + " overBudget=" + frameWorkOver
                + " overBudgetMax=" + Field<double>("perfFrameOverBudgetMaxMs").ToString("0.00")
                + " explainedItems=" + frameWorkExplained
                + " singleItemMax=" + Field<double>("perfSingleItemMaxMs").ToString("0.00")
                + " businessN=" + gates.businessSamples);
            gates.frameWorkP95 = FrameWorkQuantile(0.95);
            gates.frameWorkOverBudgetFrames = frameWorkOver;
            gates.frameWorkExplainedFrames = frameWorkExplained;
            gates.netStalls = netStalls;
            gates.reliableQueueRejects = Field<long>("hostHitsQueueRejected")
                + Field<long>("environmentQueueRejects") + Field<long>("blankQueueRejects");
            // Plan 7.2 / review: no reliable queue may overflow on a normal
            // tier, and a 20 minute session must not grow without bound.
            long queueRejects = gates.reliableQueueRejects;
            Log("STUTTER-QUEUES rejects=" + queueRejects
                + " hits=" + Field<long>("hostHitsQueueRejected")
                + " env=" + Field<long>("environmentQueueRejects")
                + " blank=" + Field<long>("blankQueueRejects"));
            // R7.1 (plan 10.4): a dedicated effective-duration assertion.  "StutterSeconds=1200"
            // is a parameter; what has to be true is that the combat actually covered the
            // window.  Two independent series answer it: the host's own room (the timed hold)
            // and every process's tracked enemy set (which collapses when the snapshot stream
            // dies - the way it did when a full chunk exceeded the datagram budget).
            double roomDuty = StutterWorkloadAccounting.AliveDutyCycle(soakRoomAlive);
            double trackedDuty = StutterWorkloadAccounting.AliveDutyCycle(soakTrackedAlive);
            Log("STUTTER-DUTY role=" + role + " roomDuty=" + roomDuty.ToString("0.000", CultureInfo.InvariantCulture)
                + " trackedDuty=" + trackedDuty.ToString("0.000", CultureInfo.InvariantCulture)
                + " samples=" + soakTrackedAlive.Count
                + " effectiveSec=" + (soakTrackedAlive.Count * 0.25f).ToString("0", CultureInfo.InvariantCulture)
                + " of " + seconds.ToString("0", CultureInfo.InvariantCulture));
            Check(trackedDuty >= 0.9,
                "the process carried live enemies across the soak (trackedDuty="
                + trackedDuty.ToString("0.000", CultureInfo.InvariantCulture) + ")");
            if (role == "A")
                Check(roomDuty >= 0.9,
                    "the host held the fixture group across the soak (roomDuty="
                    + roomDuty.ToString("0.000", CultureInfo.InvariantCulture) + ")");
            long memEnd = SettledManagedMemory();
            if (stutterMemMidMB > 0)
            {
                long growth = memEnd - stutterMemMidMB;
                Log("STUTTER-MEMORY midMB=" + (stutterMemMidMB / 1048576L) + " endMB="
                    + (memEnd / 1048576L) + " growthMB=" + (growth / 1048576L));
                Check(growth <= 64L * 1048576L,
                    "the session does not grow without bound (mid=" + (stutterMemMidMB / 1048576L)
                    + "MB end=" + (memEnd / 1048576L) + "MB growth=" + (growth / 1048576L) + "MB)");
            }
            List<string> violations = StutterFixtureAccounting.NormalGateViolations(gates);
            for (int i = 0; i < violations.Count; i++)
                Check(false, "release gate: " + violations[i]);
            if (violations.Count == 0)
                Log("STUTTER-GATES normal tier within plan 11.4 budgets");
        }
        Check(line.IndexOf("STUTTER", StringComparison.Ordinal) == 0, "the soak produced a machine-readable summary");
    }

    private void WriteStutterSummary()
    {
        try
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "stutter.txt"), false))
            {
                writer.WriteLine(StutterLine("STUTTER"));
                writer.WriteLine("role=" + role);
                writer.WriteLine("heavy=" + stutterHeavyName + " bps=" + stutterHeavyBps);
            }
            if (stutterOutageSummary.Length > 0)
                File.WriteAllText(Path.Combine(directory, "stutter-outage.txt"), stutterOutageSummary + "\n");
            if (stutterLongSummary.Length > 0)
                File.WriteAllText(Path.Combine(directory, "stutter-long-replay.txt"), stutterLongSummary + "\n");
            if (stutterServiceSummary.Length > 0)
                File.WriteAllText(Path.Combine(directory, "stutter-service.txt"), stutterServiceSummary + "\n");
        }
        catch (Exception e) { Log("STUTTER summary write failed: " + e.Message); }
    }

    // ---------- E03 long-horizon replay (plan 8.6 "600s 后重放") ----------
    // Host timeline: t>40s capture the next real enemy-snapshot datagram (its
    // exact bytes and the id of its first record); t>41s kill exactly that entity
    // so an exact tombstone exists; t = captured + N (600s by default) replay the
    // identical bytes through the product's own BroadcastWorldPacket and publish
    // what happened so every end can verify the same event.  The contract the
    // receivers must show: the replayed datagram demonstrably reaches the real
    // receive boundary, no live replica is resurrected, no spawn is queued as if
    // the id were new, the id is refused by the exact tombstone (or, if a bounded
    // structure forgot it, visibly routed to the definition-recovery path), and
    // no live id collides with an exact tombstone afterwards.
    private void TickLongReplay(float elapsed)
    {
        if (role == "A")
        {
            if (!stutterLongCaptureArmed && elapsed > 40f)
            {
                stutterLongCaptureArmed = true;
                Log("STUTTER-LONG-REPLAY capture armed at " + elapsed.ToString("0.0", CultureInfo.InvariantCulture) + "s");
            }
            if (stutterLongHeldPacket != null && !stutterLongKillDone
                && Time.realtimeSinceStartup - stutterLongCapturedAt > 1f)
            {
                stutterLongKillDone = KillLongReplayTarget();
                stutterLongKilledAt = Time.realtimeSinceStartup;
                WriteLongReplayFile("long-replay-kill.txt", stutterLongHeldId + "\t"
                    + stutterLongKilledAt.ToString("F3", CultureInfo.InvariantCulture) + "\t" + stutterLongKillDone);
            }
            if (stutterLongHeldPacket != null && !stutterLongReplayDone && stutterLongKilledAt > 0f
                && Time.realtimeSinceStartup - stutterLongCapturedAt >= stutterLongReplaySeconds)
            {
                stutterLongReplayDone = true;
                stutterLongReplayedAt = Time.realtimeSinceStartup;
                stutterLongCounterBefore = Field<int>("nextEnemyId");
                if (stutterBroadcastWorld == null) throw new InvalidOperationException("broadcast entry missing");
                stutterBroadcastWorld.Invoke(mod, new object[] { (byte[])stutterLongHeldPacket.Clone() });
                stutterLongCounterAfter = Field<int>("nextEnemyId");
                WriteLongReplayFile("long-replay-fired.txt", stutterLongHeldId + "\t"
                    + stutterLongReplayedAt.ToString("F3", CultureInfo.InvariantCulture) + "\t"
                    + (stutterLongReplayedAt - stutterLongCapturedAt).ToString("F3", CultureInfo.InvariantCulture));
                Log("STUTTER-LONG-REPLAY host replayed the "
                    + stutterLongCapturedAt.ToString("0.0", CultureInfo.InvariantCulture) + "s datagram ("
                    + stutterLongHeldPacket.Length + "B, " + stutterLongHeldRecords + " records, id="
                    + stutterLongHeldId + ", hash=" + stutterLongHeldHash + ") after "
                    + (stutterLongReplayedAt - stutterLongCapturedAt).ToString("0.0", CultureInfo.InvariantCulture) + "s");
            }
        }
        else if (stutterLongHeldId < 0)
        {
            // The host publishes what it held and when it fired it, so a receiver
            // verifies the same event instead of guessing.
            ReadLongReplayTarget();
        }
    }

    private void WriteLongReplayFile(string name, string text)
    {
        try { File.WriteAllText(Path.Combine(root, name), text); }
        catch (Exception e) { Log("STUTTER-LONG-REPLAY publish failed: " + e.Message); }
    }

    private void ReadLongReplayTarget()
    {
        string path = Path.Combine(root, "long-replay-target.txt");
        if (!File.Exists(path)) return;
        try
        {
            string[] parts = File.ReadAllText(path).Trim().Split('\t');
            if (parts.Length < 4) return;
            int id;
            int records;
            int length;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
            if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out records)) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out length)) return;
            stutterLongHeldId = id;
            stutterLongHeldRecords = records;
            stutterLongExpectedLength = length;
            stutterLongHeldHash = parts[3];
            Log("STUTTER-LONG-REPLAY receiver read the published target id=" + id + " records=" + records
                + " bytes=" + length + " hash=" + stutterLongHeldHash);
            string fired = Path.Combine(root, "long-replay-fired.txt");
            if (File.Exists(fired))
            {
                string[] firedParts = File.ReadAllText(fired).Trim().Split('	');
                double published;
                if (firedParts.Length >= 3 && double.TryParse(firedParts[2], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out published)) stutterLongPublishedGap = published;
            }
        }
        catch (Exception e) { Log("STUTTER-LONG-REPLAY target read failed: " + e.Message); }
    }

    private void VerifyLongReplay()
    {
        if (stutterLongReplaySeconds <= 0) return;
        List<string> problems = new List<string>();
        bool captured = stutterLongHeldId >= 0;
        float gap = stutterLongReplayedAt > 0f ? stutterLongReplayedAt - stutterLongCapturedAt : -1f;
        if (role == "A")
        {
            if (stutterLongHeldPacket == null) problems.Add("no real snapshot datagram was captured");
            if (!stutterLongKillDone) problems.Add("the captured entity was never killed");
            if (!stutterLongReplayDone) problems.Add("the datagram was never replayed");
            if (gap >= 0f && gap < stutterLongReplaySeconds - 0.5f)
                problems.Add("the replay gap " + gap.ToString("0.0", CultureInfo.InvariantCulture)
                    + "s is shorter than the requested "
                    + stutterLongReplaySeconds.ToString("0", CultureInfo.InvariantCulture) + "s");
            if (captured)
            {
                IDictionary states = Map("enemyStates");
                if (states != null && states.Contains(stutterLongHeldId))
                    problems.Add("the killed id " + stutterLongHeldId + " is live again on the authority");
                // The soak keeps allocating real ids, so equality would be wrong:
                // the property is that the replayed bytes cannot make the counter
                // go backwards or reuse the id.
                if (stutterLongCounterAfter < stutterLongCounterBefore)
                    problems.Add("the id counter went backwards across the replay "
                        + stutterLongCounterBefore + "->" + stutterLongCounterAfter);
            }
        }
        else
        {
            if (!captured) problems.Add("the host never published a captured datagram");
            else
            {
                if (stutterLongReplaySeen <= 0)
                    problems.Add("the replayed datagram never reached this end's receive boundary");
                IDictionary states = Map("enemyStates");
                if (states != null && states.Contains(stutterLongHeldId))
                    problems.Add("the replayed sample resurrected id " + stutterLongHeldId + " as a live replica");
                IDictionary spawns = Map("pendingEnemySpawns");
                if (spawns != null && spawns.Contains(stutterLongHeldId))
                    problems.Add("the replayed sample queued id " + stutterLongHeldId + " as a new spawn");
            }
        }
        if (captured && role != "A")
        {
            bool tombstoned = IsTombstoned(stutterLongHeldId);
            IDictionary poses = Map("pendingEnemyPoses");
            bool queuedPose = poses != null && poses.Contains(stutterLongHeldId);
            bool queuedMissing = MissingEnemyIdContains(stutterLongHeldId);
            if (!tombstoned && !queuedPose && !queuedMissing)
                problems.Add("the replayed id was neither refused by the exact tombstone nor visibly routed "
                    + "to the definition-recovery path (silent drop)");
            stutterLongMechanism = tombstoned ? (queuedPose ? "tombstone+pose" : "tombstone")
                : (queuedMissing ? "definition-recovery" : (queuedPose ? "pose-queue" : "none"));
        }
        if (captured)
        {
            // F5 exactness after the replay: no live id may collide with an exact
            // tombstone on any end.
            int collisions = 0;
            foreach (object key in Map("enemyStates").Keys)
                if (IsTombstoned((int)key)) collisions++;
            if (collisions > 0) problems.Add(collisions + " live id(s) collide with an exact tombstone");
        }
        stutterLongSummary = "STUTTER-LONG-REPLAY role=" + role
            + " requested=" + stutterLongReplaySeconds.ToString("0", CultureInfo.InvariantCulture)
            + " gap=" + (gap >= 0f ? gap.ToString("0.0", CultureInfo.InvariantCulture)
                : "published:" + stutterLongPublishedGap.ToString("0.0", CultureInfo.InvariantCulture))
            + " id=" + stutterLongHeldId + " records=" + stutterLongHeldRecords
            + " hash=" + stutterLongHeldHash + " seen=" + stutterLongReplaySeen
            + " mechanism=" + (stutterLongMechanism.Length == 0 ? "n/a" : stutterLongMechanism)
            + " tombstoned=" + (role == "A" ? "n/a" : IsTombstoned(stutterLongHeldId).ToString())
            + " live=" + Map("enemyStates").Count
            + " rejectsDelta=" + (stutterLongRejectsBefore < 0 ? "n/a"
                : (Field<long>("enemyStaleRejects") - stutterLongRejectsBefore).ToString(CultureInfo.InvariantCulture))
            + " counter=" + (stutterLongCounterBefore < 0 ? "n/a"
                : stutterLongCounterBefore + "->" + stutterLongCounterAfter);
        Log(stutterLongSummary);
        for (int i = 0; i < problems.Count; i++) Check(false, "long-horizon replay: " + problems[i]);
        if (problems.Count == 0) Log("STUTTER-LONG-REPLAY verified role=" + role + " seen=" + stutterLongReplaySeen);
    }

    // Kills the entity the captured datagram names, on the host's real damage
    // path, so every end derives an exact tombstone for that id.
    private bool KillLongReplayTarget()
    {
        if (stutterLongHeldId < 0) return false;
        IDictionary states = Map("enemyStates");
        if (states == null || !states.Contains(stutterLongHeldId)) return false;
        AIActor actor = Value<AIActor>(states[stutterLongHeldId], "actor");
        if (actor == null || actor.healthHaver == null || actor.IsGone) return false;
        actor.healthHaver.ApplyDamage(99999f, Vector2.zero, "etgm-long-replay", CoreDamageTypes.None,
            DamageCategory.Normal, true, null, true);
        stutterLongRejectsBefore = Field<long>("enemyStaleRejects");
        Log("STUTTER-LONG-REPLAY host killed id=" + stutterLongHeldId + " to create the exact tombstone");
        return true;
    }

    private bool IsTombstoned(int id)
    {
        if (id < 0) return false;
        MethodInfo contains = typeof(EtgMultiplayerPlugin).GetMethod("IsEnemyTombstoned", Hidden);
        if (contains == null) return false;
        try { return (bool)contains.Invoke(mod, new object[] { id }); }
        catch (Exception) { return false; }
    }

    private bool MissingEnemyIdContains(int id)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("missingEnemyIds", Hidden);
        if (field == null) return false;
        object set = field.GetValue(mod);
        if (set == null) return false;
        MethodInfo contains = set.GetType().GetMethod("Contains", new Type[] { typeof(int) });
        if (contains == null) return false;
        try { return (bool)contains.Invoke(set, new object[] { id }); }
        catch (Exception) { return false; }
    }

    // Host-side capture on the product's own broadcast entry point: the packet is
    // the inner enemy-snapshot datagram, identical to what the wire carried.
    public static bool CaptureLongReplayPacket(byte[] __0)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || test.stutterLongHeldPacket != null) return true;
        if (!test.stutterLongCaptureArmed || __0 == null || __0.Length < 8 + 28) return true;
        if (__0[4] != 0x10 || __0[6] < 1) return true;
        int id = BitConverter.ToUInt16(__0, 8);
        IDictionary states = test.Map("enemyStates");
        if (states == null || !states.Contains(id)) return true;
        test.stutterLongHeldPacket = (byte[])__0.Clone();
        test.stutterLongHeldId = id;
        test.stutterLongHeldRecords = __0[6];
        test.stutterLongHeldHash = R1PacketFacts.Hash(__0);
        test.stutterLongCapturedAt = Time.realtimeSinceStartup;
        test.WriteLongReplayFile("long-replay-target.txt", id + "\t" + __0[6] + "\t" + __0.Length + "\t"
            + test.stutterLongHeldHash);
        test.Log("STUTTER-LONG-REPLAY host captured a real snapshot datagram: id=" + id
            + " records=" + __0[6] + " bytes=" + __0.Length + " hash=" + test.stutterLongHeldHash);
        return true;
    }

    // Receive-boundary arrival counter for the replayed bytes (length + SHA256),
    // so "nothing changed" can never be confused with "nothing arrived".
    public static bool CountLongReplayArrival(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || data == null || test.stutterLongExpectedLength <= 0) return false;
        if (test.role == "A" || data.Length != test.stutterLongExpectedLength) return false;
        if (test.stutterLongHeldHash.Length == 0) return false;
        if (R1PacketFacts.Hash(data) != test.stutterLongHeldHash) return false;
        test.stutterLongReplaySeen++;
        test.stutterLongSeenId = BitConverter.ToUInt16(data, 8);
        test.Log("STUTTER-LONG-REPLAY replayed datagram arrived at the receive boundary (seen="
            + test.stutterLongReplaySeen + " id=" + test.stutterLongSeenId + ")");
        return true;
    }

    // ---------- outage hook plumbing (plan 11.3.4) ----------
    private void InstallStutterTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "stutter") return;
        stutterSendTo = typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden);
        stutterBroadcastWorld = typeof(EtgMultiplayerPlugin).GetMethod("BroadcastWorldPacket", Hidden);
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.stutter");
        harmony.Patch(HandlePacketMethod(),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("BlockStutterIncoming")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("BlockStutterOutgoing")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveStutterHitAcks")));
        // E03: the long-horizon replay captures one real snapshot datagram on the
        // host's own broadcast entry point and replays the identical bytes later.
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("BroadcastWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("CaptureLongReplayPacket")));
    }

    public static bool BlockStutterIncoming()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !stutterBlackout) return true;
        test.stutterBlockedIncoming++;
        return false;
    }

    public static bool BlockStutterOutgoing(byte[] __0)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !stutterBlackout) return true;
        test.stutterBlockedOutgoing++;
        return false;
    }

    // Duplicate-application detector for the whole soak: one hit sequence must
    // never be acknowledged with two different positive damage values.
    public static bool ObserveStutterHitAcks(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || data == null || data.Length < 24) return true;
        // E03: byte-identical arrival counter for the long-horizon replay.
        CountLongReplayArrival(data);
        // Trace the deliberately injected single-record snapshot at the inner
        // packet boundary, so a run can tell "never arrived" from "arrived but
        // was not counted as stale".
        if (data[4] == 0x10 && data.Length == 32)
        {
            test.stutterInjectedSeen++;
            test.stutterInjectedId = BitConverter.ToUInt16(data, 8);
            test.stutterInjectedSeq = BitConverter.ToUInt32(data, 18);
            test.Log("STUTTER-OUTAGE injected inner packet seen id=" + test.stutterInjectedId
                + " seq=" + test.stutterInjectedSeq);
            return true;
        }
        if (data[4] != 0x21) return true;
        uint sequence = BitConverter.ToUInt32(data, 8);
        float applied = BitConverter.ToSingle(data, 12);
        float previous;
        if (applied > 0f && stutterHitAckApplied.TryGetValue(sequence, out previous) && previous != applied)
            stutterHitAckConflicts++;
        if (applied > 0f)
        {
            if (stutterHitAckApplied.Count > 20000) stutterHitAckApplied.Clear();
            stutterHitAckApplied[sequence] = applied;
        }
        return true;
    }
}
