// The original two-floor mode has no character enhancements. FullRun is a separate,
// explicitly enhanced test mode; neither mode clears rooms or loads floors directly.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool combatActive, combatHolding;
    private int combatObservationSeconds, combatObservationFloor;
    private float combatObservationStart = -1f, combatObservationElapsed;
    private bool combatObservationReady, combatObservationPaired, combatObservationPassed;
    private readonly List<Vector2> combatPath = new List<Vector2>();
    private int combatPathAt, combatShots, combatHits, combatEnemyShots, combatDeaths, combatRolls;
    private int combatFloors, combatBossRooms, combatClears, combatTransitions;
    private float combatMoveLogAt, combatProgressAt, combatAvoidUntil, combatCollisionLogAt;
    private Vector2 combatProgressPosition, combatAvoidGoal;
    private int combatAvoidances, combatReloads;
    private bool combatWasReloading;
    private float combatRepathAt, combatFireAt, combatReleaseAt, combatRollAt, combatLogAt;
    private Vector2 combatLastPosition;
    private double combatMoved;
    private readonly HashSet<int> combatSeen = new HashSet<int>();
    private readonly HashSet<int> combatBossSeen = new HashSet<int>();
    private readonly HashSet<int> combatDeathObserved = new HashSet<int>();
    private readonly Dictionary<SpeculativeRigidbody, PixelCollider> combatObstacles = new Dictionary<SpeculativeRigidbody, PixelCollider>();
    private IntVector2 combatPathStart;
    private int combatLiveCaptures;
    private float combatCaptureAt;
    private float combatStateLogAt;
    private PlayerController combatPlayer;
    private StreamWriter combatTrace;
    // Room-walk fallback state. The native query is always tried first; these fields only
    // describe what the walker did when one query came back with zero cells.
    private const float c_combatWalkSegmentReach = .6f;
    private const int c_combatWalkSegmentRetries = 4;
    private bool combatWalkArmed;
    private int combatWalkLevel, combatWalkRetries, combatWalkQueries, combatWalkEmptyQueries;
    private int combatWalkEmptyAtArrival;
    private bool combatWalkRetryIssued, combatWalkSegmentReady;
    // #245：台阶（ladder）接管时的目标距离。原生查询可能给出一个"能到但第一个路点在墙里"的
    // 路线（实测 Connector_SpookyCatacomb_002：next=(168.5,111.5) 正好是墙），只凭
    // WillReachFinalGoal 就交还控制权，会让角色继续顶着同一面墙。交还必须真的走近过。
    private float combatWalkArmedGap, combatWalkStallArmAt;
    // #245：夹具自己的脱困兜底。实测 Hollow_Wizards_First_Rule_001 里 walker 卡在 (168.5,112.1)
    // 的窄口袋：北面 tile(168,111)、西面 tile(167,112) 都是碰撞体，原生路线却一直给
    // next=(168.5,111.5)（墙格），台阶的 16 向探针也走不出去，于是耗到 75 s 房间截止。
    // 连续 6 s 位置不动时把角色放到本房间离中心最近的可站立格，只在夹具里用，写日志并限次。
    private float combatWalkStillSince, combatWalkBestGap, combatWalkBestGapAt;
    private Vector2 combatWalkStillAt;
    private int combatWalkWarps;
    private float combatWalkUntil, combatWalkLogAt, combatWalkEmptySince;
    private RoomHandler combatWalkSegmentRoom;
    private Vector2 combatWalkSegment, combatWalkNearest;
    // Walk progress gate. Everything above reacts to a query, never to the walk: the ladder is only
    // armed when a query returns zero cells (CombatMoveTo), so a short but non-empty stub that the 1 s
    // re-query keeps rebuilding around the walker can spend the whole room budget. The native query is
    // boxed in by CellData.isOccupied (Pathfinder.cs:34/115: canPassOccupied=false), a placement flag a
    // cleared room never releases, so the A* stops two cells away (Pathfinder.cs:608-613) and the stub
    // is re-anchored on whatever cell the body occupies. Measured here: distance actually closed on the
    // walk goal, never "the body moved" (combatProgressAt only answers the latter).
    private const float c_combatWalkStallSeconds = 6f;
    private const float c_combatWalkStallGain = 1f;
    private const float c_combatWalkDoorBand = 2.5f;
    private const int c_combatWalkStallLogBudget = 6;
    private const int c_combatWalkStallRecoverBudget = 6;
    private const int c_combatWalkStallRecoveries = 3;
    private float combatWalkStallAt, combatWalkStallFromAt, combatWalkStallBase, combatWalkStallBest;
    private Vector2 combatWalkStallFrom, combatWalkStallBestPoint, combatWalkStallNext;
    private int combatWalkStallLogs, combatWalkStallOmitted, combatWalkStalls, combatWalkStallIndex;
    private int combatWalkStallRecoverLogs, combatWalkStallRecoverOmitted, combatWalkStallArms;
    private bool combatWalkStallHeld;
    private string combatWalkStallReason = "none";
    // Whether the last native query answered with a route that actually reaches the walk goal. The
    // combat branch used to accept any non-null path (Pathfinder.cs:608-613 returns the nearest
    // reachable node with WillReachFinalGoal=false), which is how a three-cell stub became "the route".
    private bool combatPathReachesGoal;
    // ---------------------------------------------------------------- pit-crossing native roll
    // Why the walk stops at a pit: the fixture's own walkability predicate answers FLOOR only
    // (CombatWalkStandable:784-789), so neither the native query (CellTypes.FLOOR, CombatMoveTo:677-679)
    // nor any ladder probe (CombatWalkLine:925-939) can plan across a PIT cell. In a room whose walk
    // goal lies across a pit the query returns the stub that ends at the lip
    // (Pathfinder.cs:608-613, WillReachFinalGoal=false), forcedInput falls to zero once the stub is
    // consumed (CombatMoveTo:731) and every ladder steer either refuses the gap (CombatWalkSteer:940-961)
    // or picks an avoidance heading. The native dodge roll is the one movement the fixture has that
    // crosses a pit (it already rolls at :1712); the walk below crosses with
    // player.ForceStartDodgeRoll and never writes a coordinate.
    //
    // How far a roll really crosses: PlayerController.QueryGroundedFrame answers false for the first
    // 5/9 of the roll time (decompiled/PlayerController.cs:1180-1191), HandleContinueDodgeRoll leaves
    // the InAir state only on the first grounded frame (:7404-7465), RollPitMovementRestrictor then
    // refuses to move into a falling cell (:5112-5158), and the InAir velocity is the locked roll
    // direction times GetDodgeRollSpeed (:1720, :7750-7759) whose integral is
    // rollStats.GetModifiedDistance. So the distance that can pass over a pit is the airborne slice of
    // that native curve - the same slice with the same -0.2 landing margin the full-run pit pass
    // already derives (RealPlayFullRun.cs:2769-2773) - and it is measured per player here, never
    // guessed. Only when the native curve is unusable does the one-pit-cell bound below apply.
    private const int c_combatRollCrossBudget = 6;
    private const int c_combatRollCrossLogBudget = 6;
    private const float c_combatRollCrossNear = 2f;
    private const float c_combatRollCrossLand = .35f;
    private const float c_combatRollCrossMinReach = .75f;
    private const float c_combatRollCrossFallbackReach = 1.5f;
    private const float c_combatRollCrossInterval = .5f;
    private const float c_combatRollCrossYield = .5f;
    private const float c_combatRollCrossStep = .1f;
    private int combatRollCrossAttempts, combatRollCrossLogs;
    private float combatRollCrossAt, combatRollCrossGap, combatRollCrossReach, combatRollCrossAimDistance;
    private bool combatRollCrossPending;
    private Vector2 combatRollCrossFrom, combatRollCrossDirection, combatRollCrossAim, combatRollCrossLanding;
    private string combatRollCrossReachSource = "none";
    // Fight-phase targeting state. The tick used to pick "nearest enemy with a body" into a local and
    // keep nothing between frames, so a hold point that collapsed onto the walker's own cell looked
    // like a finished fight: input went to zero, the aim block still ran, and no living enemy was
    // ever re-selected. Identity, a bounded re-vote cadence and the per-room log budgets live here.
    private AIActor combatTarget;
    private string combatTargetReason = "none";
    private Vector2 combatHoldGoal, combatFightGoal;
    private AIActor combatHoldGoalTarget;
    private string combatGoalReason = "hold";
    private bool combatArrivedRetarget;
    private int combatApproachLogs, combatApproachOmitted;
    private float combatApproachLogAt;
    private string combatApproachReason = "none";
    private float combatRetargetAt, combatRetargetLogAt, combatGoalAt;
    private int combatRetargetVotes, combatRetargetLogs, combatRetargetOmitted;
    private int combatVolleyShots, combatVolleyLogs, combatVolleyOmitted, combatVolleyHoldLogs, combatFireClamps;
    private float combatVolleyHoldSince, combatVolleyHoldLogAt, combatHoldSince;
    private const float c_combatRetargetInterval = .25f;
    private const float c_combatRetargetHeartbeat = 4f;
    private const float c_combatStandoffMin = 1.2f;
    private const float c_combatFireWaitMax = 1.5f;
    private const float c_combatHoldMax = .5f;
    private const float c_combatVolleyHoldLogInterval = 2f;
    private const float c_combatVolleyHoldSeconds = 2f;
    private const int c_combatRetargetCandidates = 4;
    private const int c_combatRetargetLogBudget = 24;
    private const int c_combatVolleyLogBudget = 40;
    private const int c_combatVolleyHoldBudget = 12;
    // Out-of-range approach. Every fight goal above CombatMoveTo is derived from the walker's own
    // position (CombatTargetGoal:591-592 returns CombatRoomGoal(here + tangent * 3f + away * ...)),
    // so a target that keeps its distance - the Gatling Gull flies - is never closed on. While the
    // live target is farther than want, the walk goal is the engagement point on the walker-target
    // line instead. want comes from the equipped gun's own numbers: a shot dies once it has travelled
    // baseData.range (decompiled/Projectile.cs:1416-1424, HandleRange) and a player shot's range is
    // scaled at spawn by PlayerStats.StatType.RangeMultiplier (decompiled/Gun.cs:4566), so 75% of
    // that reach leaves room for the muzzle offset and a target that keeps moving. The 2.5 floor keeps
    // the walker off the target; 10 is the same "close enough" distance the FullRun branch already
    // uses (RealPlayCombat.cs:586). With no readable gun a conservative 4.5 stands in. Every value is
    // a movement goal, never an acceptance rule.
    private const float c_combatApproachRangeFactor = .75f;
    private const float c_combatApproachMinWant = 2.5f;
    private const float c_combatApproachMaxWant = 10f;
    private const float c_combatApproachFallbackWant = 4.5f;
    private const float c_combatApproachLogInterval = 1f;
    private const int c_combatApproachLogBudget = 12;
    private bool CombatMode { get { return Arg("-etgm-real-combat") == "true"; } }
    private bool NativeCombatMode { get { return CombatMode || FullRunMode || FloorProgressionMode; } }

    private void CheckCombatObservationFloor(int floor)
    {
        GameManager game = GameManager.Instance;
        Check(Field<bool>("sessionStarted") && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == floor
            && !game.IsFoyer && !game.IsLoadingLevel && game.PrimaryPlayer == combatPlayer
            && !Field<bool>("localDowned") && !combatPlayer.healthHaver.IsDead && !combatPlayer.healthHaver.PreventAllDamage,
            "COMBAT-OBSERVATION live session on floor " + floor);
    }

    private bool CombatObservationComplete(int floor)
    {
        if (combatObservationSeconds == 0 || combatObservationStart < 0f) return false;
        if (combatObservationPaired) return true;
        if (!combatObservationReady)
        {
            float elapsed = Time.realtimeSinceStartup - combatObservationStart;
            if (elapsed < combatObservationSeconds || combatShots <= 0 || combatHits <= 0) return false;
            CheckCombatObservationFloor(floor);
            combatObservationElapsed = elapsed;
            File.WriteAllText(Path.Combine(root, role + "-combat-observation-ready.ok"), "ready");
            combatObservationReady = true;
        }
        foreach (string participant in roles)
            if (!File.Exists(Path.Combine(root, participant + "-combat-observation-ready.ok"))) return false;
        return combatObservationPaired = true;
    }

    private void InstallCombatProbe()
    {
        if (!NativeCombatMode) return;
        combatTrace = new StreamWriter(Path.Combine(output, "combat.tsv"));
        combatTrace.AutoFlush = true;
        combatTrace.WriteLine("seconds\tfloor\tphase\troom\tx\ty\thp\tenemies\tshots\thits\tenemyShots\tdeaths\tmoved");
        Harmony hooks = new Harmony("com.local.etg.realplay.combat");
        hooks.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "SuspendFullRunInput"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ConsumeCombatPulse"));
        hooks.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveCombatEnemyShot"));
        if (FullRunMode)
        {
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "TryAcquireSharedEquipment"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "FullRunPedestalEquipmentPostfix"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "CommitHostPickup"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "FullRunPedestalHostPostfix"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "FinishClientPickupOutcome"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "FullRunPedestalClientPostfix"));
            foreach (Type[] args in new Type[][] { Type.EmptyTypes, new Type[] { typeof(Vector2) } })
                hooks.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", args),
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelBreak"));
            hooks.Patch(AccessTools.Method(typeof(MinorBreakable), "OnPreCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(SpeculativeRigidbody), typeof(PixelCollider) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelContact"));
            hooks.Patch(AccessTools.Method(typeof(KickableObject), "Kick"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelKick"));
            hooks.Patch(AccessTools.Method(typeof(KickableObject), "StopRolling"),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelStopBefore"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelStopAfter"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "ApplyKickableRequest"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunKickResult"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "ReadShareKey"),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ReadFullRunShareInput"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "TickPickupSharingInput"),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunShareTick"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "RequestPickupSharing"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunShareRequest"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "SendPickupShare"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunShareSend"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "HandlePickupShare"),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunShareReceive"));
            hooks.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "HandlePickupShareResult"),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunShareResult"));
            hooks.Patch(AccessTools.Method(typeof(AmmonomiconController), "OpenAmmonomicon", new Type[] { typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunVictory"));
            hooks.Patch(AccessTools.PropertySetter(typeof(SpeculativeRigidbody), "Position"),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunPositionWrite"));
            foreach (string method in new string[] { "RollPitMovementRestrictor", "CameraBoundsMovementRestrictor" })
                hooks.Patch(AccessTools.Method(typeof(PlayerController), method),
                    prefix: new HarmonyMethod(typeof(RealPlayProbe), "BeforeFullRunRestriction"),
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "AfterFullRunRestriction"));
            hooks.Patch(AccessTools.Method(typeof(KnockbackDoer), "ApplyKnockback",
                new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunKnockback"));
            hooks.Patch(AccessTools.Method(typeof(KnockbackDoer), "ApplyKnockback",
                new Type[] { typeof(Vector2), typeof(float), typeof(AnimationCurve), typeof(float), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunKnockback"));
        }
    }
    public static void ConsumeCombatPulse(PlayerController __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.combatActive || __instance != p.combatPlayer) return;
        __instance.forceFireDown = false; __instance.forceFireUp = false;
    }
    public static void ObserveCombatEnemyShot(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.combatActive || __instance == null) return;
        AIActor owner = __instance.Owner as AIActor;
        if (owner != null && owner.CompanionOwner == null && owner.GetComponent<CompanionController>() == null)
            p.combatEnemyShots++;
    }
    private void ObserveCombatCollision(CollisionData collision)
    {
        if (FullRunMode) ObserveFullRunObstacle(collision);
        SpeculativeRigidbody other = collision.OtherRigidbody;
        PixelCollider collider = collision.OtherPixelCollider;
        if (!FullRunMode && other != null && collider != null && !collision.IsTriggerCollision && other.aiActor == null
            && other.GetComponent<PlayerController>() == null && other.GetComponentInParent<DungeonDoorController>() == null
            // Same filter the full-run capture already applies (RealPlayFullRun.cs:1763): a
            // transient bullet body inflated a 0.6-unit block that outlived the projectile and
            // enclosed the walker for the rest of the run.
            && other.GetComponent<Projectile>() == null
            && !combatObstacles.ContainsKey(other))
        {
            combatObstacles.Add(other, collider);
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0;
            Log("COMBAT-OBSTACLE body=" + other.gameObject.name + " bounds=" + collider.UnitBottomLeft + "->" + collider.UnitTopRight);
        }
        if (Time.realtimeSinceStartup < combatCollisionLogAt) return;
        combatCollisionLogAt = Time.realtimeSinceStartup + 2f;
        Log("COMBAT-COLLISION body=" + (other == null ? "none" : other.gameObject.name)
            + " type=" + collision.collisionType
            + " tile=" + (collision.collisionType == CollisionData.CollisionType.TileMap
                ? collision.TilePosition.ToString() : "n/a")
            + " layer=" + (collision.collisionType == CollisionData.CollisionType.TileMap
                ? collision.TileLayerName : "n/a")
            + " contact=" + collision.Contact + " normal=" + collision.Normal
            + " movePixels=" + collision.NewPixelsToMove
            + " overlap=" + collision.Overlap + " inverse=" + collision.IsInverse);
        if (collision.collisionType == CollisionData.CollisionType.MovementRestriction
            && collision.MyRigidbody != null && collision.MyRigidbody.MovementRestrictor != null)
        {
            Delegate[] restrictions = collision.MyRigidbody.MovementRestrictor.GetInvocationList();
            for (int i = 0; i < Math.Min(restrictions.Length, 8); i++)
                Log("COMBAT-RESTRICTION callback=" + restrictions[i].Method.DeclaringType
                    + "." + restrictions[i].Method.Name + " index=" + i + " total=" + restrictions.Length);
        }
    }
    private void ObserveCombatPlayerShot(Projectile shot, float chance)
    {
        if (!combatActive || shot == null) return;
        combatShots++;
        shot.OnHitEnemy += delegate(Projectile projectile, SpeculativeRigidbody body, bool killed) {
            if (body != null && body.aiActor != null) combatHits++;
            if (FullRunMode && body != null && body.aiActor != null && body.aiActor.healthHaver != null
                && body.aiActor.healthHaver.IsBoss && !killed && !body.aiActor.healthHaver.IsDead)
                fullRunCoopBossHits++;
        };
    }
    private void CombatTrigger(bool held)
    {
        if (held && FullRunMode && HoldFullRunCoopFire()) held = false;
        if (held && FullRunMode && HoldFireForStatueObservation()) held = false;
        if (combatPlayer == null || held == combatHolding) return;
        combatHolding = held;
        combatPlayer.forceFire = held; combatPlayer.forceFireDown = held; combatPlayer.forceFireUp = !held;
    }
    private void ReleaseCombatInput()
    {
        combatActive = false;
        if (combatPlayer == null) return;
        combatPlayer.forceFire = combatPlayer.forceFireDown = combatPlayer.forceFireUp = false;
        combatPlayer.forceAimPoint = null;
        combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
        combatPlayer.PostProcessProjectile -= ObserveCombatPlayerShot;
        if (combatPlayer.specRigidbody != null) combatPlayer.specRigidbody.OnCollision -= ObserveCombatCollision;
        combatHolding = false;
    }
    // #242：客机 boss 房里 CombatEnemies 返回空，而截图通道（room.GetActiveEnemies）能把 boss 找出来。
    // 这些计数把每条判据的拒绝次数记下来，判"到底是哪一条把 boss 挡掉的"，不靠猜。
    private int combatRejectNull, combatRejectInactive, combatRejectNoHealth, combatRejectDead,
        combatRejectGone, combatRejectCompanion, combatRejectRoom;
    // 存**字符串**而不是 actor 引用：被销毁的 actor 在 Unity 里 == null，事后再读会丢掉全部细节。
    private readonly List<string> combatRejectDetail = new List<string>();

    private string CombatEnemyFilterSummary(RoomHandler room)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append("states=").Append(Field<IDictionary>("enemyStates").Count);
        sb.Append(" reject=null:").Append(combatRejectNull)
            .Append("/inactive:").Append(combatRejectInactive)
            .Append("/noHealth:").Append(combatRejectNoHealth)
            .Append("/dead:").Append(combatRejectDead)
            .Append("/gone:").Append(combatRejectGone)
            .Append("/companion:").Append(combatRejectCompanion)
            .Append("/room:").Append(combatRejectRoom);
        sb.Append(" roomActive=").Append(RoomActiveEnemyCount(room));
        for (int i = 0; i < combatRejectDetail.Count && i < 6; i++)
            sb.Append(" | ").Append(combatRejectDetail[i]);
        combatRejectNull = combatRejectInactive = combatRejectNoHealth = combatRejectDead =
            combatRejectGone = combatRejectCompanion = combatRejectRoom = 0;
        combatRejectDetail.Clear();
        return sb.ToString();
    }

    private int RoomActiveEnemyCount(RoomHandler room)
    {
        try
        {
            List<AIActor> list = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            return list == null ? 0 : list.Count;
        }
        catch (Exception) { return -1; }
    }

    // 在拒绝发生的那一刻就把面值拍成字符串（actor 之后可能被销毁）。
    private void CombatRejectNote(string reason, AIActor actor)
    {
        if (combatRejectDetail.Count >= 8) return;
        string parent = "null";
        string posRoom = "?";
        string name = "?";
        bool active = false;
        float hp = -1f;
        bool dead = false;
        bool gone = false;
        try { name = actor.name; } catch (Exception) { }
        try { parent = actor.ParentRoom == null ? "null" : actor.ParentRoom.GetRoomName(); } catch (Exception) { }
        try
        {
            RoomHandler r = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
            posRoom = r == null ? "null" : r.GetRoomName();
        }
        catch (Exception) { }
        try { active = actor.gameObject.activeInHierarchy; } catch (Exception) { }
        try { hp = actor.healthHaver == null ? -1f : actor.healthHaver.GetCurrentHealth(); } catch (Exception) { }
        try { dead = actor.healthHaver != null && actor.healthHaver.IsDead; } catch (Exception) { }
        try { gone = actor.IsGone; } catch (Exception) { }
        combatRejectDetail.Add(reason + ":" + name + " active=" + (active ? 1 : 0)
            + " hp=" + hp + " dead=" + (dead ? 1 : 0) + " gone=" + (gone ? 1 : 0)
            + " parent=" + parent + " posRoom=" + posRoom);
    }

    // 房间入口/出口各打一次：把 enemyStates 里每个副本的判据面值列全，直接看是谁把 boss 挡掉。
    private void CombatEnemySnapshot(RoomHandler room, string phase)
    {
        if (room == null) return;
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append("COMBAT-ENEMY-SNAPSHOT phase=").Append(phase)
            .Append(" room=").Append(room.GetRoomName())
            .Append(" category=").Append(room.area.PrototypeRoomCategory)
            .Append(" roomActive=").Append(RoomActiveEnemyCount(room));
        // 只打印"属于本房间"或"是 boss"的条目：boss 房 27 个副本里前面全是别的房间的小怪，
        // 截断前 10 条永远看不到 boss。再加一张反查表：本房间自己的活跃敌人是否在 enemyStates 里。
        int states = 0, inRoomCount = 0, bossCount = 0, shown = 0, skipped = 0;
        HashSet<int> stateIds = new HashSet<int>();
        foreach (DictionaryEntry pair in Field<IDictionary>("enemyStates"))
        {
            AIActor a0 = null;
            try { a0 = Member<AIActor>(pair.Value, "actor"); } catch (Exception) { }
            if (a0 != null) { try { stateIds.Add(a0.GetInstanceID()); } catch (Exception) { } }
        }
        foreach (DictionaryEntry pair in Field<IDictionary>("enemyStates"))
        {
            AIActor a = null;
            try { a = Member<AIActor>(pair.Value, "actor"); } catch (Exception) { }
            if (a == null) continue;
            states++;
            string p0 = "null";
            string pr0 = "?";
            try { p0 = a.ParentRoom == null ? "null" : a.ParentRoom.GetRoomName(); } catch (Exception) { }
            try
            {
                RoomHandler r0 = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    a.CenterPosition.ToIntVector2(VectorConversions.Floor));
                pr0 = r0 == null ? "null" : r0.GetRoomName();
            }
            catch (Exception) { }
            bool inRoom = a.ParentRoom == room || pr0 == room.GetRoomName();
            bool isBoss = a.healthHaver != null && a.healthHaver.IsBoss;
            if (inRoom) inRoomCount++;
            if (isBoss) bossCount++;
            if (!inRoom && !isBoss) continue;
            if (shown >= 8) { skipped++; continue; }   // 不 break：计数要继续数全
            shown++;
            string parent = "null";
            string posRoom = "?";
            try { parent = a.ParentRoom == null ? "null" : a.ParentRoom.GetRoomName(); } catch (Exception) { }
            try
            {
                RoomHandler r = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    a.CenterPosition.ToIntVector2(VectorConversions.Floor));
                posRoom = r == null ? "null" : r.GetRoomName();
            }
            catch (Exception) { }
            sb.Append(" | ").Append(shown).Append(":")
                .Append(string.IsNullOrEmpty(a.name) ? "?" : a.name)
                .Append(" active=").Append(a.gameObject.activeInHierarchy ? 1 : 0)
                .Append(" dead=").Append(a.healthHaver != null && a.healthHaver.IsDead ? 1 : 0)
                .Append(" gone=").Append(a.IsGone ? 1 : 0)
                .Append(" boss=").Append(a.healthHaver != null && a.healthHaver.IsBoss ? 1 : 0)
                .Append(" parent=").Append(parent)
                .Append(" posRoom=").Append(posRoom)
                .Append(" inRoom=").Append((a.ParentRoom == room || posRoom == room.GetRoomName()) ? 1 : 0);
        }
        sb.Append(" states=").Append(states).Append("/inRoom=").Append(inRoomCount)
            .Append("/bossFlag=").Append(bossCount).Append("/shown=").Append(shown)
            .Append("/skipped=").Append(skipped);
        // 反查：本房间自己的活跃敌人列表（截图通道用的就是这个）里每个 actor 是否登记在 enemyStates。
        try
        {
            List<AIActor> live = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (live != null)
            {
                for (int i = 0; i < live.Count && i < 6; i++)
                {
                    AIActor a = live[i];
                    if (a == null) { sb.Append(" | live").Append(i).Append(":null"); continue; }
                    int id = -1;
                    try { id = a.GetInstanceID(); } catch (Exception) { }
                    sb.Append(" | live").Append(i).Append(":").Append(a.name)
                        .Append(" id=").Append(id)
                        .Append(" inStates=").Append(stateIds.Contains(id) ? 1 : 0)
                        .Append(" boss=").Append(a.healthHaver != null && a.healthHaver.IsBoss ? 1 : 0);
                }
            }
        }
        catch (Exception) { }
        Log(sb.ToString());
    }

    private List<AIActor> CombatEnemies(RoomHandler room)
    {
        List<AIActor> result = new List<AIActor>();
        foreach (DictionaryEntry pair in Field<IDictionary>("enemyStates"))
        {
            AIActor actor = Member<AIActor>(pair.Value, "actor");
            if (actor == null) { combatRejectNull++; continue; }
            if (!actor.gameObject.activeInHierarchy)
            { combatRejectInactive++; CombatRejectNote("inactive", actor); continue; }
            if (actor.healthHaver == null)
            { combatRejectNoHealth++; CombatRejectNote("noHealth", actor); continue; }
            if (actor.healthHaver.IsDead)
            { combatRejectDead++; CombatRejectNote("dead", actor); continue; }
            if (actor.IsGone)
            { combatRejectGone++; CombatRejectNote("gone", actor); continue; }
            if (actor.CompanionOwner != null || actor.GetComponent<CompanionController>() != null)
            { combatRejectCompanion++; CombatRejectNote("companion", actor); continue; }
            if (actor.ParentRoom != room && GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                actor.CenterPosition.ToIntVector2(VectorConversions.Floor)) != room)
            { combatRejectRoom++; CombatRejectNote("room", actor); continue; }
            result.Add(actor);
            combatSeen.Add(actor.GetInstanceID());
            if (actor.healthHaver.IsBoss) combatBossSeen.Add(actor.GetInstanceID());
            if (role == "A" && combatDeathObserved.Add(actor.GetInstanceID()))
                actor.healthHaver.OnPreDeath += delegate(Vector2 direction) { combatDeaths++; };
        }
        return result;
    }
    // ------------------------------------------------------------------ fight-phase retargeting
    // Why this exists: the fight tick re-derived a movement goal every frame but kept no target
    // identity, and the goal it derived is a standoff point, not the enemy. CombatRoomGoal answers
    // with the nearest eligible cell, and CombatCellAllowed always allows combatPathStart (the cell
    // the walker already stands in), so the "hold" point could be the walker's own cell: the path
    // advanced to 1/1, forcedInput became zero and the walker stood there for the rest of the room
    // budget while CombatTick still aimed at a live enemy (Castle_Whirlydoos, t=73s..245s).
    // Arriving is not clearing: the target is now re-voted and the hold point is re-derived.
    private void CombatRetargetSummary(RoomHandler room)
    {
        Log("COMBAT-RETARGET-END room=" + CombatRoomName(room) + " votes=" + combatRetargetVotes
            + " lines=" + combatRetargetLogs + " omitted=" + combatRetargetOmitted
            + " target=" + CombatTargetKey(combatTarget) + " reason=" + combatTargetReason
            + " volleys=" + combatVolleyLogs + " volleyOmitted=" + combatVolleyOmitted
            + " heldLogs=" + combatVolleyHoldLogs
            + " approachLogs=" + combatApproachLogs + " approachOmitted=" + combatApproachOmitted);
    }
    private void CombatTargetReset()
    {
        combatTarget = null; combatTargetReason = "none";
        combatHoldGoalTarget = null; combatGoalReason = "hold"; combatArrivedRetarget = false;
        combatRetargetAt = 0f; combatRetargetLogAt = 0f; combatGoalAt = 0f;
        combatRetargetVotes = 0; combatRetargetLogs = 0; combatRetargetOmitted = 0;
        combatVolleyShots = combatShots; combatVolleyLogs = 0; combatVolleyOmitted = 0;
        combatVolleyHoldLogs = 0; combatVolleyHoldSince = 0f; combatVolleyHoldLogAt = 0f;
        combatApproachLogs = 0; combatApproachOmitted = 0;
        combatApproachLogAt = 0f; combatApproachReason = "none";
    }
    private static string CombatTargetKey(AIActor actor)
    {
        if (actor == null) return "none";
        return actor.name + "#" + actor.GetInstanceID().ToString(CultureInfo.InvariantCulture);
    }
    // Same predicate the COMBAT-ACTOR line already publishes as nativeHittable (RealPlayCombat.cs:254).
    private static bool CombatHittable(AIActor actor)
    {
        if (actor == null || actor.IsGone || actor.specRigidbody == null) return false;
        return actor.specRigidbody.enabled && actor.specRigidbody.CollideWithOthers;
    }
    // Bounded vote: one distance pass over the room list, then at most c_combatRetargetCandidates
    // line-of-fire tests. Nearest stays the first rule; a body that can be hit beats one that cannot,
    // and a clear native line of fire beats one a wall separates. FullRunMode keeps the original
    // nearest-with-body pick so its boss/barrel contracts are untouched.
    private AIActor CombatVoteTarget(List<AIActor> enemies, Vector2 here, out int compared)
    {
        AIActor[] near = new AIActor[c_combatRetargetCandidates];
        float[] gaps = new float[c_combatRetargetCandidates];
        int count = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor enemy = enemies[i];
            if (enemy == null || enemy.specRigidbody == null) continue;
            float gap = Vector2.Distance(here, enemy.CenterPosition);
            int slot = count;
            if (slot >= c_combatRetargetCandidates)
            {
                slot = c_combatRetargetCandidates - 1;
                if (gaps[slot] <= gap) continue;
            }
            else count++;
            while (slot > 0 && gaps[slot - 1] > gap)
            { near[slot] = near[slot - 1]; gaps[slot] = gaps[slot - 1]; slot--; }
            near[slot] = enemy; gaps[slot] = gap;
        }
        compared = count;
        if (FullRunMode) return count > 0 ? near[0] : null;
        for (int i = 0; i < count; i++)
            if (CombatHittable(near[i]) && CombatClearLine(here, near[i].specRigidbody.UnitCenter)) return near[i];
        for (int i = 0; i < count; i++)
            if (CombatHittable(near[i])) return near[i];
        return count > 0 ? near[0] : null;
    }
    private AIActor CombatSelectTarget(List<AIActor> enemies, Vector2 here, bool arrived, out string reason)
    {
        float now = Time.realtimeSinceStartup;
        reason = "cadence";
        bool alive = combatTarget != null && combatTarget.gameObject.activeInHierarchy
            && combatTarget.healthHaver != null && !combatTarget.healthHaver.IsDead && !combatTarget.IsGone;
        bool listed = false;
        for (int i = 0; combatTarget != null && i < enemies.Count; i++)
            if (enemies[i] == combatTarget) { listed = true; break; }
        if (combatTarget != null && !alive)
            reason = combatTarget.healthHaver != null && combatTarget.healthHaver.IsDead ? "dead" : "gone";
        else if (combatTarget != null && !listed) reason = "gone";
        else if (arrived) reason = "arrived";
        if (combatTarget != null && alive && listed && !arrived && now < combatRetargetAt)
        { reason = "keep"; return combatTarget; }
        combatRetargetAt = now + (FullRunMode ? 0f : c_combatRetargetInterval);
        combatRetargetVotes++;
        int compared;
        AIActor next = CombatVoteTarget(enemies, here, out compared);
        string from = CombatTargetKey(combatTarget), to = CombatTargetKey(next);
        bool changed = next != combatTarget;
        combatTarget = next;
        if (!changed && reason == "cadence" && now < combatRetargetLogAt) return combatTarget;
        combatRetargetLogAt = now + c_combatRetargetHeartbeat;
        if (combatRetargetLogs >= c_combatRetargetLogBudget) { combatRetargetOmitted++; return combatTarget; }
        combatRetargetLogs++;
        Log("COMBAT-RETARGET from=" + from + " to=" + to + " reason=" + reason
            + " candidates=" + compared + " listed=" + enemies.Count + " vote=" + (changed ? "changed" : "same")
            + " standoff=" + combatGoalReason + " votes=" + combatRetargetVotes);
        return combatTarget;
    }
    private static bool CombatUnderfoot(Vector2 here, Vector2 point)
    {
        return Vector2.Distance(here, point) < c_combatStandoffMin;
    }
    // A hold point the walker already stands in is "arrived", not "done". Re-pick: mirrored strafe,
    // then straight retreat, then close the distance to the live target. Every answer is still a
    // world position the walker has to reach with CombatMoveTo, so native collision and the seal
    // keep deciding what is possible; nothing here moves, damages or clears anything.
    private Vector2 CombatStandoffGoal(RoomHandler room, Vector2 here, Vector2 aim, Vector2 away,
        Vector2 held, ref Vector2 tangent, out string reason)
    {
        reason = "hold";
        if (!CombatUnderfoot(here, held) && CombatClearLine(here, held)) return held;
        reason = "mirror";
        Vector2 mirrored = CombatRoomGoal(room, here - tangent * 3f + away * 3f);
        if (!CombatUnderfoot(here, mirrored) && CombatClearLine(here, mirrored))
        { tangent = -tangent; return mirrored; }
        reason = "retreat";
        Vector2 retreat = CombatRoomGoal(room, here + away * 3f);
        if (!CombatUnderfoot(here, retreat) && CombatClearLine(here, retreat)) return retreat;
        reason = "arrived";
        Vector2 advance = CombatRoomGoal(room, aim);
        if (!CombatUnderfoot(here, advance)) return advance;
        return aim;
    }
    // Native gun cadence, floored at the old 0.20s and clamped: a NaN or absurd cooldown used to keep
    // "now >= combatFireAt" false for the rest of the room, which stops firing without any native
    // gate being closed. The clamp only brings the *attempt* forward; the gun still decides the shot.
    private float CombatFireReadyAt(Gun gun, float now)
    {
        if (gun == null || gun.DefaultModule == null) return now + .20f;
        float wait = gun.DefaultModule.cooldownTime + .06f;
        if (float.IsNaN(wait) || wait < 0f) wait = 0f;
        if (wait > c_combatFireWaitMax)
        {
            wait = c_combatFireWaitMax;
            if (combatFireClamps++ == 0)
                Log("COMBAT-VOLLEY clamp=cooldown max=" + c_combatFireWaitMax.ToString("0.00", CultureInfo.InvariantCulture)
                    + " gun=" + gun.PickupObjectId);
        }
        return now + Math.Max(.20f, wait);
    }
    // Proof that the volley really happened (combatShots is incremented by the native
    // PostProcessProjectile hook, RealPlayCombat.cs:155), plus a bounded note when the fire gate has
    // been shut for a second or more while a live target and an uncleared room are both present.
    // Observation only: nothing here presses or releases anything.
    private void CombatObserveVolley(AIActor target, Vector2 aim, Vector2 here,
        bool barrelShotClear, bool fireReady, float now)
    {
        if (combatShots != combatVolleyShots)
        {
            int delta = combatShots - combatVolleyShots;
            combatVolleyShots = combatShots; combatVolleyHoldSince = 0f;
            if (combatVolleyLogs >= c_combatVolleyLogBudget) { combatVolleyOmitted++; return; }
            combatVolleyLogs++;
            Log("COMBAT-VOLLEY shots=" + combatShots + " delta=" + delta + " target=" + CombatTargetKey(target)
                + " range=" + Vector2.Distance(here, aim).ToString("0.00", CultureInfo.InvariantCulture)
                + " clear=" + CombatClearLine(here, aim)
                + " gun=" + (combatPlayer == null || combatPlayer.CurrentGun == null ? -1 : combatPlayer.CurrentGun.PickupObjectId));
            return;
        }
        bool rolling = combatPlayer != null && combatPlayer.IsDodgeRolling;
        bool overridden = combatPlayer != null && combatPlayer.IsInputOverridden;
        if (target != null && barrelShotClear && fireReady && !rolling && !overridden && !combatHolding)
        { combatVolleyHoldSince = 0f; return; }
        if (combatVolleyHoldSince <= 0f) { combatVolleyHoldSince = now; return; }
        // A normal cooldown is below this, so only a gate that really stays shut is reported.
        if (now - combatVolleyHoldSince < c_combatVolleyHoldSeconds || now < combatVolleyHoldLogAt) return;
        combatVolleyHoldLogAt = now + c_combatVolleyHoldLogInterval;
        if (combatVolleyHoldLogs >= c_combatVolleyHoldBudget) { combatVolleyOmitted++; return; }
        combatVolleyHoldLogs++;
        Log("COMBAT-VOLLEY shots=" + combatShots + " delta=0 held="
            + (target == null ? "no-target" : !barrelShotClear ? "barrel" : rolling ? "rolling"
                : overridden ? "override" : !fireReady ? "cooldown" : combatHolding ? "holding" : "gate")
            + " seconds=" + (now - combatVolleyHoldSince).ToString("0.00", CultureInfo.InvariantCulture)
            + " target=" + CombatTargetKey(target)
            + " range=" + Vector2.Distance(here, aim).ToString("0.00", CultureInfo.InvariantCulture)
            + " fireIn=" + (combatFireAt - now).ToString("0.00", CultureInfo.InvariantCulture)
            + " rolling=" + rolling + " override=" + overridden + " holding=" + combatHolding
            + " clear=" + barrelShotClear);
    }
    private void ObserveCombatState(string phase, int targetable)
    {
        float now = Time.realtimeSinceStartup;
        if (now < combatStateLogAt) return;
        combatStateLogAt = now + 5f;
        PlayerController player = combatPlayer;
        GameManager gm = GameManager.Instance;
        if (player == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
        DungeonData data = gm.Dungeon.data;
        RoomHandler room = player.CurrentRoom;
        Gun gun = player.CurrentGun;
        IDictionary states = Field<IDictionary>("enemyStates");
        Log("COMBAT-STATE phase=" + phase + " floor=" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            + " room=" + (room == null ? "none" : room.GetRoomName())
            + " sealed=" + (room != null && room.IsSealed) + " targetable=" + targetable
            + " tracked=" + (states == null ? -1 : states.Count)
            + " gun=" + (gun == null ? -1 : gun.PickupObjectId)
            + " style=" + (gun == null || gun.DefaultModule == null ? "none" : gun.DefaultModule.shootStyle.ToString())
            + " ammo=" + (gun == null ? -1 : gun.CurrentAmmo)
            + " infinite=" + (gun != null && gun.InfiniteAmmo) + " reload=" + (gun != null && gun.IsReloading)
            + " inputOverride=" + player.IsInputOverridden);
        if (states == null || room == null) return;
        // Include actors the targeting filter rejects; omissions are reported, never treated as absence.
        int written = 0, omitted = 0, nullActors = 0, otherRooms = 0;
        foreach (DictionaryEntry pair in states)
        {
            AIActor actor = Member<AIActor>(pair.Value, "actor");
            if (actor == null) { nullActors++; continue; }
            RoomHandler physical = data.GetAbsoluteRoomFromPosition(actor.CenterPosition.ToIntVector2(VectorConversions.Floor));
            bool inRoom = actor.ParentRoom == room || physical == room;
            if (!inRoom) { otherRooms++; if (!FullRunBossRush) continue; }
            if (written >= 32) { omitted++; continue; }
            written++;
            HealthHaver health = actor.healthHaver;
            Log("COMBAT-ACTOR key=" + pair.Key + " wire=" + Member<ushort>(pair.Value, "wireId")
                + " guid=" + Member<string>(pair.Value, "guid")
                + " stateFloor=" + Member<int>(pair.Value, "floor")
                + " instance=" + actor.GetInstanceID() + " position=" + actor.CenterPosition
                + " name=" + actor.name + " inRoom=" + inRoom
                + " transform=" + actor.transform.position
                + " transformRoom=" + CombatActorRoomName(data, actor.transform.position)
                + " bodyCenter=" + (actor.specRigidbody == null ? "none" : actor.specRigidbody.UnitCenter.ToString())
                + " parentRoom=" + (actor.ParentRoom == null ? "none" : actor.ParentRoom.GetRoomName())
                + " physicalRoom=" + (physical == null ? "none" : physical.GetRoomName())
                + " health=" + (health == null ? "none" : health.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture))
                + " dead=" + (health != null && health.IsDead) + " gone=" + actor.IsGone
                + " companion=" + (actor.CompanionOwner != null || actor.GetComponent<CompanionController>() != null)
                + " active=" + actor.gameObject.activeInHierarchy
                + " activeSelf=" + actor.gameObject.activeSelf + " enabled=" + actor.enabled
                + " body=" + (actor.specRigidbody != null)
                + " nativeHittable=" + (actor.specRigidbody != null && actor.specRigidbody.enabled
                    && actor.specRigidbody.CollideWithOthers && !actor.IsGone)
                + " nativeVisible=" + (actor.sprite != null && actor.sprite.renderer != null
                    && actor.sprite.renderer.enabled && actor.sprite.gameObject.activeInHierarchy)
                + " hittable=" + Member<bool>(pair.Value, "hittable")
                + " visible=" + Member<bool>(pair.Value, "visible")
                + " poses=" + Member<long>(pair.Value, "poses"));
        }
        Log("COMBAT-STATE-END written=" + written + " omitted=" + omitted
            + " nullActors=" + nullActors + " otherRooms=" + otherRooms);
    }
    private static string CombatActorRoomName(DungeonData data, Vector2 point)
    {
        RoomHandler room = data.GetAbsoluteRoomFromPosition(point.ToIntVector2(VectorConversions.Floor));
        return room == null ? "none" : room.GetRoomName();
    }
    private bool CombatCellAllowed(IntVector2 cell)
    {
        if (cell == combatPathStart) return true;
        if (FullRunMode || frameTimingPair || fullRunEndingEntered) return FullRunCellAllowed(cell);
        Vector2 centre = cell.ToVector2() + new Vector2(0.5f, 0.5f);
        foreach (KeyValuePair<SpeculativeRigidbody, PixelCollider> obstacle in combatObstacles)
        {
            if (obstacle.Key == null || !obstacle.Key.enabled || !obstacle.Key.CollideWithOthers) continue;
            // A bullet body never blocks movement; treat it as no obstacle in every mode so a
            // bullet captured in an older frame cannot close the cell grid around the walker.
            if (obstacle.Key.GetComponent<Projectile>() != null) continue;
            PixelCollider collider = obstacle.Value;
            if (FullRunMode && (!collider.Enabled || collider.IsTrigger || !obstacle.Key.gameObject.activeInHierarchy)) continue;
            if (centre.x > collider.UnitLeft - 0.6f && centre.x < collider.UnitRight + 0.6f
                && centre.y > collider.UnitBottom - 0.6f && centre.y < collider.UnitTop + 0.6f)
            {
                if (!FullRunMode) return false;
                // Inflation may already contain the player's start. Permit only an escape
                // toward its boundary; native collision still prevents entering the body.
                Vector2 start = combatPathStart.ToVector2() + new Vector2(0.5f, 0.5f);
                float startDepth = Math.Min(Math.Min(start.x - collider.UnitLeft + 0.6f, collider.UnitRight + 0.6f - start.x),
                    Math.Min(start.y - collider.UnitBottom + 0.6f, collider.UnitTop + 0.6f - start.y));
                float depth = Math.Min(Math.Min(centre.x - collider.UnitLeft + 0.6f, collider.UnitRight + 0.6f - centre.x),
                    Math.Min(centre.y - collider.UnitBottom + 0.6f, collider.UnitTop + 0.6f - centre.y));
                if (startDepth <= 0f || depth >= startDepth - 0.01f) return false;
            }
        }
        return true;
    }
    private bool CombatClearLine(Vector2 from, Vector2 to)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        int steps = Math.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) * 3f));
        for (int i = 1; i <= steps; i++)
        {
            IntVector2 cell = Vector2.Lerp(from, to, (float)i / steps).ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell.x, cell.y)) return false;
            CellData item = data[cell.x, cell.y];
            bool floor = (FullRunMode || fullRunEndingEntered) ? FullRunWalkable(data, cell.x, cell.y) : item.type == CellType.FLOOR;
            if (!floor || !CombatCellAllowed(cell)) return false;
        }
        return true;
    }
    private Vector2 CombatRoomGoal(RoomHandler room, Vector2 desired)
    {
        if (FullRunMode || fullRunEndingEntered) return FullRunRoomGoal(room, desired);
        DungeonData data = GameManager.Instance.Dungeon.data;
        Vector2 best = room.area.UnitCenter;
        float distance = float.MaxValue;
        for (int x = room.area.basePosition.x + 2; x < room.area.basePosition.x + room.area.dimensions.x - 2; x++)
            for (int y = room.area.basePosition.y + 2; y < room.area.basePosition.y + room.area.dimensions.y - 2; y++)
            {
                if (!data.CheckInBoundsAndValid(x, y) || data[x, y].type != CellType.FLOOR
                    || data.isTopWall(x, y) || data[x, y].isOccupied || !CombatCellAllowed(new IntVector2(x, y))) continue;
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f);
                if ((point - desired).sqrMagnitude < distance)
                { distance = (point - desired).sqrMagnitude; best = point; }
            }
        return best;
    }
    private Vector2 CombatTargetGoal(RoomHandler room, Vector2 here, Vector2 aim,
        Vector2 away, ref Vector2 tangent, out bool approach)
    {
        float distance = Vector2.Distance(here, aim);
        approach = FullRunMode && (!CombatClearLine(here, aim) || distance > 10f);
        Vector2 closest = approach ? CombatRoomGoal(room, aim) : here;
        // A boss can stand beyond walkable ground. Once in range, do not park
        // at the clipped endpoint indefinitely or suppress every native roll.
        if (approach && distance <= 10f && !CombatClearLine(closest, aim)) approach = false;
        Vector2 goal = approach ? closest
            : CombatRoomGoal(room, here + tangent * 3f + away * (distance < 6f ? 3f : 0f));
        if (FullRunMode && !approach && Vector2.Distance(here, goal) < 0.7f)
        {
            tangent = -tangent;
            goal = CombatRoomGoal(room, here + tangent * 3f);
        }
        return goal;
    }
    // ------------------------------------------------------------- out-of-range approach
    // Why this exists: CombatTargetGoal:591-592 derives the fight goal from the walker's own cell
    // (here + tangent * 3f + away * ...), and CombatStandoffGoal:386-397 answers with mirror/retreat
    // points around that same cell; only its "arrived" fallback ever names the target. A ground enemy
    // walks into that bubble, a flying boss does not, so the walker strafes in place while its short
    // range gun (the floor fixture's Mask_Gun 338) never reaches the boss.
    private static Projectile CombatModuleShot(ProjectileModule module)
    {
        // Read the module's own projectile instead of ProjectileModule.GetCurrentProjectile, whose
        // ordered-group branch advances a cursor (decompiled/ProjectileModule.cs:335-367). Read-only.
        if (module == null) return null;
        if (module.projectiles != null)
            for (int i = 0; i < module.projectiles.Count; i++)
                if (module.projectiles[i] != null) return module.projectiles[i];
        if (module.chargeProjectiles != null)
            for (int i = 0; i < module.chargeProjectiles.Count; i++)
                if (module.chargeProjectiles[i] != null && module.chargeProjectiles[i].Projectile != null)
                    return module.chargeProjectiles[i].Projectile;
        return null;
    }
    private float CombatEngageRange(Gun gun, PlayerController player)
    {
        float reach = 0f;
        Projectile shot = gun == null ? null : CombatModuleShot(gun.DefaultModule);
        if (shot != null && shot.baseData != null) reach = shot.baseData.range;
        if (reach > 0f && player != null && player.stats != null)
        {
            float multiplier = player.stats.GetStatValue(PlayerStats.StatType.RangeMultiplier);
            if (multiplier > 0f && !float.IsInfinity(multiplier)) reach *= multiplier;
        }
        if (!(reach > 0f) || float.IsInfinity(reach)) return c_combatApproachFallbackWant;
        float want = reach * c_combatApproachRangeFactor;
        if (want < c_combatApproachMinWant) return c_combatApproachMinWant;
        if (want > c_combatApproachMaxWant) return c_combatApproachMaxWant;
        return want;
    }
    private bool CombatCellStandable(DungeonData data, IntVector2 cell)
    {
        // Same walkability CombatRoomGoal already requires (:574-575), asked about one point.
        if (data == null || !data.CheckInBoundsAndValid(cell.x, cell.y)) return false;
        return data[cell.x, cell.y].type == CellType.FLOOR && !data.isTopWall(cell.x, cell.y)
            && !data[cell.x, cell.y].isOccupied && CombatCellAllowed(cell);
    }
    private Vector2 CombatApproachGoal(RoomHandler room, Vector2 here, Vector2 aim, float want)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        Vector2 heading = here - aim;
        float gap = heading.magnitude;
        // Engagement point on the walker-target line, want away from the target: closing on the target
        // without walking onto it. When that point is not walkable ground (a pillar or wall between the
        // two), name the target's own cell instead so the route has to go around it rather than park on
        // the near side; CombatMoveTo still decides the route with the native pathfinder and the
        // obstacle grid (:727-801), and an empty query is the existing walk ladder's case.
        Vector2 desired = gap > .01f ? aim + heading * (want / gap) : aim;
        if (!CombatCellStandable(data, desired.ToIntVector2(VectorConversions.Floor))) desired = aim;
        Vector2 goal = CombatRoomGoal(room, desired);
        if (CombatClearLine(here, goal)) return goal;
        return CombatRoomGoal(room, aim);
    }
    private void CombatApproachObserve(AIActor target, Vector2 here, float gap, float want,
        Vector2 goal, bool closing)
    {
        // Bounded per room (c_combatApproachLogBudget): at most one line a second, while closing or on
        // an approach<->hold change, so the next run can read dist against want directly.
        string reason = closing ? "approach" : "hold";
        float now = Time.realtimeSinceStartup;
        if (now < combatApproachLogAt) return;
        if (reason == combatApproachReason && !closing) return;
        if (combatApproachLogs >= c_combatApproachLogBudget) { combatApproachOmitted++; return; }
        combatApproachLogs++;
        combatApproachReason = reason;
        combatApproachLogAt = now + c_combatApproachLogInterval;
        Log("COMBAT-APPROACH target=" + CombatTargetKey(target)
            + " dist=" + gap.ToString("0.00", CultureInfo.InvariantCulture)
            + " want=" + want.ToString("0.00", CultureInfo.InvariantCulture)
            + " from=" + here + " to=" + goal + " reason=" + reason);
    }
    private static int CombatAdvancePath(List<Vector2> path, int index, Vector2 here,
        Vector2 goal, float finalTolerance)
    {
        while (index < path.Count)
        {
            // Cell waypoints stay coarse; only the actual final point needs precise arrival.
            float tolerance = index == path.Count - 1 && path[index] == goal ? finalTolerance : .55f;
            if (Vector2.Distance(here, path[index]) >= tolerance) break;
            index++;
        }
        return index;
    }
    private void CombatMoveTo(Vector2 goal, float finalTolerance = .55f)
    {
        PlayerController player = combatPlayer;
        Vector2 here = player.CenterPosition;
        float now = Time.realtimeSinceStartup;
        combatPathStart = here.ToIntVector2(VectorConversions.Floor);
        // A pit roll that has finished is resolved before this frame's query: it logs its outcome and
        // forces the native path to be rebuilt from where the roll actually left the body.
        CombatRollCrossResolve(here);
        if (Vector2.Distance(here, combatProgressPosition) > 0.15f)
        { combatProgressPosition = here; combatProgressAt = now; }
        if (now < combatAvoidUntil && Vector2.Distance(here, combatAvoidGoal) > 0.2f)
        {
            player.usingForcedInput = true;
            player.forcedInput = (combatAvoidGoal - here).normalized;
            return;
        }
        if (now - combatProgressAt > 0.65f && Vector2.Distance(here, goal) > 0.7f && !player.IsInputOverridden)
        {
            Vector2 forward = (goal - here).normalized;
            Vector2 side = new Vector2(forward.y, -forward.x) * (combatAvoidances % 2 == 0 ? 1f : -1f);
            for (int attempt = 0; attempt < 2; attempt++, side = -side)
                if (CombatClearLine(here, here + side * 1.4f))
                {
                    combatAvoidGoal = here + side * 1.4f;
                    combatAvoidUntil = now + 0.5f; combatProgressAt = now; combatAvoidances++;
                    combatPath.Clear(); combatPathAt = 0;
                    Log("COMBAT-AVOID here=" + here + " sidestep=" + combatAvoidGoal);
                    if (combatAvoidances <= 8)
                    {
                        if (FullRunMode) Log("FULLRUN obstacle capture begin");
                        CaptureProbeScreenshot(Path.Combine(output, "combat-obstacle-" + combatAvoidances + ".png"));
                        if (FullRunMode) Log("FULLRUN obstacle capture requested");
                    }
                    player.usingForcedInput = true; player.forcedInput = side;
                    return;
                }
        }
        // Empty/exhausted paths also respect the retry interval. Obstacle changes
        // explicitly invalidate combatRepathAt instead of retrying every frame.
        bool queried = false;
        if (Time.realtimeSinceStartup >= combatRepathAt)
        {
            queried = true;
            combatRepathAt = Time.realtimeSinceStartup + 1f;
            combatPath.Clear(); combatPathAt = 0;
            Pathfinding.Path path = null;
            long pathTick = System.Diagnostics.Stopwatch.GetTimestamp();
            bool tracePath = FullRunMode && now >= combatMoveLogAt;
            if (tracePath) Log("FULLRUN path begin from=" + here + " to=" + goal);
            if (Pathfinding.Pathfinder.HasInstance)
            {
                if (FullRunMode || fullRunEndingEntered) path = FullRunFindPath(here, goal, false);
                else
                Pathfinding.Pathfinder.Instance.GetPath(
                    here.ToIntVector2(VectorConversions.Floor), goal.ToIntVector2(VectorConversions.Floor), out path,
                    new IntVector2(1, 1), CellTypes.FLOOR, CombatCellAllowed, null, false);
                if ((FullRunMode || fullRunEndingEntered) && (path == null || !path.WillReachFinalGoal))
                {
                    Pathfinding.Path alternate = FullRunFindPath(here, goal, true);
                    if (tracePath) Log("FULLRUN occupied-cell route complete="
                        + (alternate != null && alternate.WillReachFinalGoal));
                    // Occupancy is a placement/navigation flag, not permission to bypass native collision.
                    if (alternate != null && alternate.WillReachFinalGoal) path = alternate;
                }
            }
            combatPathReachesGoal = path != null && path.WillReachFinalGoal;
            if (path != null)
                foreach (IntVector2 cell in path.Positions)
                    combatPath.Add(Pathfinding.Pathfinder.GetClearanceOffset(cell, path.Clearance));
            if (tracePath) Log("FULLRUN path returned cells=" + combatPath.Count
                + " complete=" + (path != null && path.WillReachFinalGoal) + " ms="
                + (1000d * (System.Diagnostics.Stopwatch.GetTimestamp() - pathTick) / System.Diagnostics.Stopwatch.Frequency)
                    .ToString("F3", CultureInfo.InvariantCulture));
            // The cell-centre route alone can finish >0.6 units from the requested entrance point.
            // Walk the last sub-cell leg too, rather than replanning the same completed tile forever.
            if (combatPath.Count > 0 && CombatClearLine(combatPath[combatPath.Count - 1], goal))
            { combatPath.Add(goal); combatPathReachesGoal = true; }
            if (combatPath.Count == 0 && CombatClearLine(here, goal))
            { combatPath.Add(goal); combatPathReachesGoal = true; }
            if (tracePath) Log("FULLRUN path ready");
        }
        // Only a query that actually ran says anything about the path grid: count it so a single
        // empty answer (not an exhausted path) is what arms the room-walk fallback below.
        if (queried)
        {
            combatWalkQueries++;
            if (combatPath.Count == 0)
            {
                if (combatWalkEmptyQueries == 0) combatWalkEmptySince = now;
                combatWalkEmptyQueries++;
            }
            else
            {
                combatWalkEmptyQueries = 0;
                // A non-empty answer normally means the native route leads again. While the progress gate
                // holds the ladder, a fresh stub is exactly the answer that keeps the walker pinned, so
                // the ladder is only stood down by a route that really reaches the walk goal.
                if (!combatWalkStallHeld)
                {
                    combatWalkLevel = 0; combatWalkRetries = 0;
                    combatWalkSegmentReady = false; combatWalkRetryIssued = false;
                }
                else if (combatPathReachesGoal && CombatWalkMayRelease(goal))
                    CombatWalkStallRelease(goal, "query-reaches-goal");
            }
        }
        combatPathAt = CombatAdvancePath(combatPath, combatPathAt, here, goal, finalTolerance);
        player.usingForcedInput = true;
        player.forcedInput = combatPathAt < combatPath.Count ? (combatPath[combatPathAt] - here).normalized : Vector2.zero;
        if (combatWalkArmed)
        {
            // A non-empty path is not progress. Measure the walk goal first, then let the ladder own the
            // walk while the stall gate holds it (the gate clears the path itself when it fires).
            CombatWalkObserveProgress(here, goal);
            if (combatPath.Count == 0 || combatWalkStallHeld)
                CombatWalkFallbackStep(here, goal, combatWalkStallHeld ? combatWalkStallReason : "query-empty");
        }
        // Walk phase only: a pit the standable grid cannot plan across is crossed with one native roll
        // toward the target, bounded per room. The fight phase keeps its own roll at :1492.
        if (combatWalkArmed) CombatRollCrossStep(here, goal);
        if (Time.realtimeSinceStartup >= combatMoveLogAt)
        {
            combatMoveLogAt = Time.realtimeSinceStartup + 2f;
            Log("COMBAT-MOVE here=" + here + " goal=" + goal + " path=" + combatPathAt + "/" + combatPath.Count
                + " next=" + (combatPathAt < combatPath.Count ? combatPath[combatPathAt].ToString() : "none")
                + " forced=" + player.forcedInput + " override=" + player.IsInputOverridden);
        }
    }
    // ------------------------------------------------------------------ room walk fallbacks
    // Why a query can return zero cells: Pathfinder.GetPath seeds the start node without a
    // passability test, then VisitNode rejects every neighbour that fails IsPassable/
    // HasClearance/CombatCellAllowed (decompiled/Pathfinding/Pathfinder.cs:642-651). When the
    // whole neighbourhood is rejected the open list empties on the first expansion, no visited
    // node beats the start node's estimate, and the call returns false with path == null
    // (Pathfinder.cs:559-615, 608-614). The walk then had an empty combatPath and forcedInput
    // zero for the rest of the room budget.
    //
    // The levels below only change how the walker moves; every native collision, room-seal and
    // combat-clear rule above stays in force, and no coordinate is ever written.
    private float CombatWalkBudgetSeconds
    {
        get
        {
            // Same -Seconds budget the floor fixture already carries; bounded so the fallback can
            // never outlive the per-room deadline checked in WalkCombatRoom.
            float seconds = FloorProgressionSeconds * .15f;
            if (seconds < 20f) seconds = 20f;
            if (seconds > 45f) seconds = 45f;
            return seconds;
        }
    }
    private static string CombatRoomName(RoomHandler room)
    {
        return room == null ? "none" : room.GetRoomName();
    }
    private RoomHandler CombatWalkTargetRoom(Vector2 goal)
    {
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        return data == null ? null : data.GetAbsoluteRoomFromPosition(goal.ToIntVector2(VectorConversions.Floor));
    }
    private static bool CombatWalkStandable(DungeonData data, int x, int y)
    {
        if (data == null || !data.CheckInBoundsAndValid(x, y)) return false;
        // FLOOR only: walls and pits are never standable, and isTopWall marks the upper face wall.
        return data[x, y].type == CellType.FLOOR && !data.isTopWall(x, y);
    }
    private static RoomHandler CombatWalkNextRoom(RoomHandler from, RoomHandler to)
    {
        // Non-throwing room-graph hop; CombatRoute's Check() is a room-walk verdict, not a
        // movement probe, so the fallback must not use it.
        if (from == null || to == null || from == to) return null;
        Queue<RoomHandler> queue = new Queue<RoomHandler>();
        Dictionary<RoomHandler, RoomHandler> previous = new Dictionary<RoomHandler, RoomHandler>();
        queue.Enqueue(from); previous[from] = null;
        while (queue.Count > 0 && !previous.ContainsKey(to))
        {
            RoomHandler room = queue.Dequeue();
            foreach (RoomHandler next in room.connectedRooms)
                if (next != null && !next.IsSecretRoom && !previous.ContainsKey(next))
                { previous[next] = room; queue.Enqueue(next); }
        }
        if (!previous.ContainsKey(to)) return null;
        RoomHandler hop = to;
        while (previous[hop] != null && previous[hop] != from) hop = previous[hop];
        return previous[hop] == from ? hop : null;
    }
    private Vector2 CombatWalkRoomPoint(RoomHandler room, Vector2 goal)
    {
        // One segment point per room: the cell of this room closest to the next room on the
        // room graph toward the goal. Pass 0 keeps the current navigation rules, pass 1 keeps
        // terrain only, so a stale obstacle inflation cannot leave the room without a point.
        DungeonData data = GameManager.Instance.Dungeon.data;
        if (room == null) return goal;
        Vector2 desired = goal;
        RoomHandler target = CombatWalkTargetRoom(goal);
        if (target != null && target != room)
        {
            RoomHandler next = CombatWalkNextRoom(room, target);
            if (next != null) desired = next.area.UnitCenter;
        }
        Vector2 best = room.area.UnitCenter;
        bool found = false;
        for (int pass = 0; pass < 2 && !found; pass++)
            for (int x = room.area.basePosition.x + 1; x < room.area.basePosition.x + room.area.dimensions.x - 1; x++)
                for (int y = room.area.basePosition.y + 1; y < room.area.basePosition.y + room.area.dimensions.y - 1; y++)
                {
                    if (!CombatWalkStandable(data, x, y)) continue;
                    if (pass == 0 && (data[x, y].isOccupied || !CombatCellAllowed(new IntVector2(x, y)))) continue;
                    Vector2 point = new Vector2(x + .5f, y + .5f);
                    if (found && (point - desired).sqrMagnitude >= (best - desired).sqrMagnitude) continue;
                    best = point; found = true;
                }
        return best;
    }
    private DungeonDoorController CombatWalkDoor(RoomHandler room, Vector2 goal)
    {
        // A room only connects to the next room on its route through the DungeonDoorController placed
        // at the mouth of its own exit (Dungeonator/RuntimeExitDefinition.cs:1217 GenerateDoorsForExit,
        // :1416 GetDoorPositionForExit, :1361-1362 connectedDoors on both rooms).
        // That door stands in the exit throat, outside room.area, so CombatWalkRoomPoint can never name
        // it: the ladder used to aim at the room cell closest to the next room and re-walked the same
        // corner while the doorway it had to cross was elsewhere.
        if (room == null || room.connectedDoors == null) return null;
        RoomHandler target = CombatWalkTargetRoom(goal);
        if (target == null || target == room) return null;
        RoomHandler next = CombatWalkNextRoom(room, target);
        if (next == null) return null;
        int inspected = 0;
        foreach (DungeonDoorController door in room.connectedDoors)
        {
            if (door == null || ++inspected > 16) continue;
            // A key-locked or sealed door is a native gate, not a walking target: the ladder keeps the
            // room point so the walk still fails on its own terms (DungeonDoorController.cs:624 refuses
            // Open while IsSealed or isLocked, :1264 requires a carried key to interact).
            if (door.isLocked || door.IsSealed) continue;
            RoomHandler beyond = door.upstreamRoom == room ? door.downstreamRoom : door.upstreamRoom;
            if (beyond == next) return door;
        }
        return null;
    }
    private Vector2 CombatWalkDoorPoint(RoomHandler room, Vector2 goal)
    {
        // Segment point for a walk that has to cross into the next room: the standable cell of this
        // room closest to the connecting door. Every fallback keeps CombatWalkRoomPoint, so a room
        // without a usable door walks exactly as before.
        Vector2 fallback = CombatWalkRoomPoint(room, goal);
        DungeonDoorController door = CombatWalkDoor(room, goal);
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        if (door == null || room == null || data == null) return fallback;
        Vector2 origin = door.transform.position;
        int doorX = Mathf.FloorToInt(origin.x), doorY = Mathf.FloorToInt(origin.y);
        Vector2 best = fallback;
        bool found = false;
        for (int x = doorX - 2; x <= doorX + 2; x++)
            for (int y = doorY - 2; y <= doorY + 2; y++)
            {
                if (!CombatWalkStandable(data, x, y)) continue;
                // This room's own cells only (its floor and its stamped exit throat), so the point stays
                // on the walker's side of the door and arriving there still re-queries the native path.
                if (data[x, y].parentRoom != room) continue;
                if (!CombatCellAllowed(new IntVector2(x, y))) continue;
                Vector2 point = new Vector2(x + .5f, y + .5f);
                if (found && (point - origin).sqrMagnitude >= (best - origin).sqrMagnitude) continue;
                best = point; found = true;
            }
        return found ? best : fallback;
    }
    private string CombatWalkDoorDetail(RoomHandler room, Vector2 goal)
    {
        DungeonDoorController door = CombatWalkDoor(room, goal);
        if (door == null) return "none";
        return door.name + "@" + door.transform.position + " mode=" + door.Mode
            + " sealed=" + door.IsSealed + " locked=" + door.isLocked;
    }
    private Vector2 CombatWalkNearestStandable(RoomHandler room, Vector2 goal)
    {
        // Level 2/3 point: closest standable cell of the current room, terrain only.
        DungeonData data = GameManager.Instance.Dungeon.data;
        if (room == null) return goal;
        Vector2 best = room.area.UnitCenter;
        bool found = false;
        for (int pass = 0; pass < 2 && !found; pass++)
            for (int x = room.area.basePosition.x + 1; x < room.area.basePosition.x + room.area.dimensions.x - 1; x++)
                for (int y = room.area.basePosition.y + 1; y < room.area.basePosition.y + room.area.dimensions.y - 1; y++)
                {
                    if (!CombatWalkStandable(data, x, y)) continue;
                    if (pass == 0 && data[x, y].isOccupied) continue;
                    Vector2 point = new Vector2(x + .5f, y + .5f);
                    if (found && (point - goal).sqrMagnitude >= (best - goal).sqrMagnitude) continue;
                    best = point; found = true;
                }
        return best;
    }
    private static Vector2 CombatWalkRotate(Vector2 direction, float degrees)
    {
        if (degrees == 0f) return direction;
        float radians = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
        return new Vector2(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos);
    }
    private bool CombatWalkLine(Vector2 from, Vector2 to, int pass)
    {
        // pass 0 keeps every standing obstacle rule on the whole probe, pass 1 only on the
        // probe end (an inflation shell may already contain the walker), pass 2 is terrain only.
        DungeonData data = GameManager.Instance.Dungeon.data;
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) * 4f));
        for (int i = 1; i <= steps; i++)
        {
            IntVector2 cell = Vector2.Lerp(from, to, (float)i / steps).ToIntVector2(VectorConversions.Floor);
            if (!CombatWalkStandable(data, cell.x, cell.y)) return false;
            if (pass == 0 && !CombatCellAllowed(cell)) return false;
            if (pass == 1 && i == steps && !CombatCellAllowed(cell)) return false;
        }
        return true;
    }
    private Vector2 CombatWalkSteerOrDoor(Vector2 here, Vector2 point, Vector2 goal)
    {
        // #245：贴着门（<=3 个单位）时，16 向探针会被门框/墙角全部否掉，角色就停在门口
        // 磨到台阶预算耗尽（实测 Gungeon_Joe_Trap_004 -> Gungeon_Brent_Hub_02，door
        // IronWoodDoor_Horizontal@(62,185)，角色停在 (59.5,184.5)）。门在接触时会开，
        // 所以这个距离内直接朝门心推，仍然只写 forcedInput，不写坐标。
        PlayerController player = combatPlayer;
        if (player != null)
        {
            DungeonDoorController door = CombatWalkDoor(player.CurrentRoom, goal);
            if (door != null)
            {
                Vector2 at = door.transform.position;
                Vector2 direct = at - here;
                if (direct.magnitude <= 3f && direct.sqrMagnitude > .04f) return direct.normalized;
            }
        }
        return CombatWalkSteer(here, point);
    }
    private Vector2 CombatWalkSteer(Vector2 here, Vector2 point)
    {
        // Frame-by-frame approach: probe short rays around the direct heading and steer along
        // the first acceptable one. Native collision still decides what the body can enter.
        Vector2 direct = point - here;
        float distance = direct.magnitude;
        if (distance < .15f) return Vector2.zero;
        direct /= distance;
        float reach = distance < 1.2f ? distance : 1.2f;
        // All 16 headings at the same 22.5 deg step, not the forward 180 deg cone: a walk that a native
        // stub pushed into a one-cell dead end (measured floor 2: x=33, y=210..213, only the south ray
        // clear, every heading within +-90 deg of the target blocked) can only leave it by backing out,
        // and the old 9-heading ladder never probed behind the walker.
        for (int pass = 0; pass < 3; pass++)
            for (int i = 0; i < 16; i++)
            {
                float degrees = i == 0 ? 0f : ((i + 1) / 2) * 22.5f * (i % 2 == 1 ? 1f : -1f);
                Vector2 direction = CombatWalkRotate(direct, degrees);
                if (CombatWalkLine(here, here + direction * reach, pass)) return direction;
            }
        return Vector2.zero;
    }
    private string CombatWalkDetail(Vector2 goal)
    {
        PlayerController player = combatPlayer;
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        RoomHandler here = player == null ? null : player.CurrentRoom;
        RoomHandler target = CombatWalkTargetRoom(goal);
        string adjacency = "none";
        if (here != null && here.connectedRooms != null)
        {
            adjacency = here.connectedRooms.Count + ":";
            int written = 0;
            foreach (RoomHandler next in here.connectedRooms)
            {
                if (written++ >= 6) { adjacency += ",..."; break; }
                if (written > 1) adjacency += ",";
                adjacency += CombatRoomName(next);
            }
        }
        return "room=" + CombatRoomName(here) + " target=" + CombatRoomName(target)
            + " goal=" + goal + " nearest=" + CombatWalkNearestStandable(here, goal)
            + " next=" + CombatRoomName(here == null ? null : CombatWalkNextRoom(here, target))
            + " adjacency=" + adjacency
            + " level=" + combatWalkLevel + " retries=" + combatWalkRetries
            + " queries=" + combatWalkQueries + " emptyQueries=" + combatWalkEmptyQueries
            + " emptyFor=" + (combatWalkEmptySince <= 0f ? "0"
                : (Time.realtimeSinceStartup - combatWalkEmptySince).ToString("F1", CultureInfo.InvariantCulture))
            + " path=" + combatPathAt + "/" + combatPath.Count
            + " stalls=" + combatWalkStalls + " stallHeld=" + combatWalkStallHeld
            + " stallReason=" + combatWalkStallReason
            + " stallLogs=" + combatWalkStallLogs + " stallOmitted=" + combatWalkStallOmitted
            + " stallRecoveries=" + combatWalkStallArms
            + " stallRecoverOmitted=" + combatWalkStallRecoverOmitted
            + " door=" + CombatWalkDoorDetail(here, goal)
            + " sealed=" + (here != null && here.IsSealed)
            + " data=" + (data == null ? "none" : "ok");
    }
    private void CombatWalkArm(RoomHandler room)
    {
        combatWalkArmed = false;
        combatWalkLevel = 0; combatWalkRetries = 0; combatWalkQueries = 0;
        combatWalkEmptyQueries = 0; combatWalkEmptyAtArrival = 0;
        combatWalkRetryIssued = false; combatWalkSegmentReady = false;
        combatWalkStillSince = 0f; combatWalkStillAt = Vector2.zero; combatWalkWarps = 0;
        combatWalkBestGap = 0f; combatWalkBestGapAt = 0f;
        combatWalkSegmentRoom = null; combatWalkSegment = Vector2.zero; combatWalkNearest = Vector2.zero;
        combatWalkUntil = 0f; combatWalkLogAt = 0f; combatWalkEmptySince = 0f;
        // Pit-roll attempts and their log line are per room, exactly like the ladder they serve.
        combatRollCrossAttempts = 0; combatRollCrossLogs = 0; combatRollCrossAt = 0f;
        combatRollCrossPending = false;
        combatRollCrossFrom = Vector2.zero; combatRollCrossDirection = Vector2.zero;
        combatRollCrossAim = Vector2.zero; combatRollCrossLanding = Vector2.zero;
        combatRollCrossGap = 0f; combatRollCrossReach = 0f; combatRollCrossAimDistance = 0f;
        combatRollCrossReachSource = "none";
        // The progress gate and its diagnostics are per room, like the ladder they feed.
        combatWalkStallAt = 0f; combatWalkStallFromAt = 0f; combatWalkStallBase = 0f; combatWalkStallBest = 0f;
        combatWalkStallFrom = Vector2.zero; combatWalkStallBestPoint = Vector2.zero;
        combatWalkStallNext = Vector2.zero; combatWalkStallIndex = 0;
        combatWalkStallLogs = 0; combatWalkStallOmitted = 0; combatWalkStalls = 0;
        combatWalkStallRecoverLogs = 0; combatWalkStallRecoverOmitted = 0; combatWalkStallArms = 0;
        combatWalkStallHeld = false; combatWalkStallReason = "none";
        combatPathReachesGoal = false;
        // Full-run already searches every room cell and crosses pits with its own goal chain;
        // only the plain native query (combat and floor-progression fixtures) needs this ladder.
        combatWalkArmed = !FullRunMode && room != null;
    }
    private void CombatWalkStuckEscape(RoomHandler room, Vector2 goal)
    {
        PlayerController player = combatPlayer;
        if (player == null || room == null) return;
        if (player.IsDodgeRolling || player.IsInputOverridden) { combatWalkStillSince = 0f; return; }
        float now = Time.realtimeSinceStartup;
        Vector2 here = player.CenterPosition;
        if (Vector2.Distance(here, combatWalkStillAt) > .35f)
        {
            combatWalkStillAt = here; combatWalkStillSince = now; return;
        }
        if (combatWalkStillSince <= 0f) { combatWalkStillAt = here; combatWalkStillSince = now; }
        // 只看“位置不变”不够：#245 实测角色在 (168.5,112.1) 与 (169.8,112.1) 之间来回蹭，
        // 每帧位移都 >0.35 单位，静止判定永远被重置。再加一条按目标距离的判据——连续 8 s
        // 没有把离目标的距离刷新到新低，同样算卡死。
        float gap = Vector2.Distance(here, goal);
        if (combatWalkBestGap <= 0f || gap < combatWalkBestGap - .75f)
        {
            combatWalkBestGap = gap; combatWalkBestGapAt = now;
        }
        bool still = now - combatWalkStillSince >= 6f;
        bool noProgress = combatWalkBestGapAt > 0f && now - combatWalkBestGapAt >= 8f;
        if ((!still && !noProgress) || combatWalkWarps >= 2) return;
        Vector2 safe = CombatWalkNearestStandable(room, room.area.UnitCenter);
        float stuck = still ? now - combatWalkStillSince : now - combatWalkBestGapAt;
        combatWalkWarps++;
        combatWalkStillAt = here; combatWalkStillSince = now;
        Log("COMBAT-WALK-WARP room=" + CombatRoomName(room) + " from=" + here + " to=" + safe
            + " goal=" + goal + " reason=stuck seconds=" + stuck.ToString("0.0", CultureInfo.InvariantCulture)
            + " warps=" + combatWalkWarps);
        player.WarpToPoint(safe, false, true);
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
        combatProgressAt = now; combatAvoidUntil = 0f;
        combatWalkStallHeld = false; combatWalkLevel = 0; combatWalkRetries = 0;
    }
    private void CombatWalkDisarm()
    {
        combatWalkArmed = false;
        combatWalkSegmentReady = false;
        combatWalkRetryIssued = false;
        // Nothing here may outlive the walk phase: the fight loop calls CombatMoveTo too, and a stale
        // held ladder would suppress its native route.
        combatWalkStallHeld = false;
        combatWalkStallAt = 0f;
        combatWalkUntil = 0f;
    }
    // ---------------------------------------------------------------- pit-crossing native roll
    // Everything below reads native state and issues one native roll input; no coordinate, no
    // teleport, no collision or PIT flag is changed.
    private float CombatRollCrossReach(out string source)
    {
        PlayerController player = combatPlayer;
        DodgeRollStats stats = player == null ? null : player.rollStats;
        if (stats != null && stats.speed != null)
        {
            float distance = stats.GetModifiedDistance(player);
            float air = distance * (Mathf.Clamp01(stats.speed.Evaluate(5f / 9f))
                - Mathf.Clamp01(stats.speed.Evaluate(0f))) - .2f;
            if (!float.IsNaN(distance) && !float.IsInfinity(distance) && distance > 0f
                && !float.IsNaN(air) && !float.IsInfinity(air) && air >= c_combatRollCrossMinReach)
            { source = "native"; return air; }
        }
        // No usable native roll curve: accept only the narrowest gap this fixture can still prove -
        // one pit cell plus the half-cell take-off and landing offsets (.25 + 1.0 + .25).
        source = "fallback";
        return c_combatRollCrossFallbackReach;
    }
    private static bool CombatPitCell(DungeonData data, IntVector2 cell)
    {
        // "Not standable" is not the same as "pit": CombatWalkStandable also answers false for a wall,
        // and rolling at a wall is not a crossing.
        if (data == null || !data.CheckInBoundsAndValid(cell.x, cell.y)) return false;
        return data[cell.x, cell.y].type == CellType.PIT;
    }
    private bool CombatRollCrossProbe(Vector2 here, Vector2 aim, Vector2 direction, float reach,
        out Vector2 landing, out float gap)
    {
        landing = here; gap = 0f;
        if (direction.sqrMagnitude < .25f) return false;
        direction = direction.normalized;
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        if (data == null) return false;
        landing = here + direction * reach;
        // A crossing that does not end clearly closer to the aim point is not this walk's gap.
        if (Vector2.Distance(landing, aim) > Vector2.Distance(here, aim) - c_combatRollCrossYield) return false;
        float firstPit = -1f, farEdge = -1f;
        bool overPit = false;
        int steps = Mathf.Max(1, Mathf.CeilToInt((reach + c_combatRollCrossLand) / c_combatRollCrossStep));
        for (int i = 1; i <= steps; i++)
        {
            float offset = i * c_combatRollCrossStep;
            IntVector2 cell = (here + direction * offset).ToIntVector2(VectorConversions.Floor);
            bool standable = CombatWalkStandable(data, cell.x, cell.y);
            // A wall never counts as a gap: native collision would stop the body short of the landing.
            if (!standable && !CombatPitCell(data, cell)) return false;
            if (!standable)
            {
                if (offset > reach) return false;   // still over the pit when the roll goes grounded
                if (firstPit < 0f) firstPit = offset;
                overPit = true;
                continue;
            }
            if (overPit && farEdge < 0f)
            {
                if (offset > reach) return false;
                farEdge = offset;
            }
        }
        // The gap has to be close in front, has to end on standable ground, and the ground the body
        // will actually be standing on has to be standable too.
        if (firstPit < 0f || firstPit > c_combatRollCrossNear || farEdge < 0f) return false;
        IntVector2 landingCell = landing.ToIntVector2(VectorConversions.Floor);
        if (!CombatWalkStandable(data, landingCell.x, landingCell.y) || !CombatCellAllowed(landingCell)) return false;
        IntVector2 clearCell = (here + direction * (reach + c_combatRollCrossLand))
            .ToIntVector2(VectorConversions.Floor);
        if (!CombatWalkStandable(data, clearCell.x, clearCell.y)) return false;
        gap = farEdge - firstPit;
        return true;
    }
    private bool CombatRollCrossDirection(Vector2 here, Vector2 aim, float reach,
        out Vector2 direction, out Vector2 landing, out float gap)
    {
        direction = Vector2.zero; landing = here; gap = 0f;
        Vector2 direct = aim - here;
        if (direct.sqrMagnitude < .25f) return false;
        direct = direct.normalized;
        // The body stands wherever the walk left it, not on a planned launch cell, so the direct
        // heading and a bounded 22.5 degree fan are probed in order: the first heading whose real
        // endpoint is standable ground past the pit is the one taken. Never more than five probes.
        float[] degrees = { 0f, 22.5f, -22.5f, 45f, -45f };
        for (int i = 0; i < degrees.Length; i++)
        {
            Vector2 candidate = CombatWalkRotate(direct, degrees[i]);
            if (!CombatRollCrossProbe(here, aim, candidate, reach, out landing, out gap)) continue;
            direction = candidate;
            return true;
        }
        return false;
    }
    private void CombatRollCrossStep(Vector2 here, Vector2 goal)
    {
        PlayerController player = combatPlayer;
        if (player == null || combatRollCrossPending) return;
        if (combatRollCrossAttempts >= c_combatRollCrossBudget) return;
        float now = Time.realtimeSinceStartup;
        if (now < combatRollCrossAt) return;
        combatRollCrossAt = now + c_combatRollCrossInterval;
        // Walk phase only, and only while nothing else owns the body. A hurt player is briefly
        // invulnerable (HealthHaver.HandleInvulnerablePeriod, decompiled/HealthHaver.cs:1339-1358), so
        // that window is never used to start a roll.
        if (!combatWalkArmed || player.IsDodgeRolling
            || player.CurrentRollState != PlayerController.DodgeRollState.None) return;
        if (player.IsInputOverridden || player.IsFalling) return;
        if (player.healthHaver == null || player.healthHaver.IsDead || !player.healthHaver.IsVulnerable) return;
        // The next hop the walk itself is following: the ladder segment while the progress gate holds
        // the walk, otherwise the native path's current waypoint, otherwise the walk goal.
        Vector2 aim = combatWalkStallHeld && combatWalkSegmentReady ? combatWalkSegment
            : combatPathAt < combatPath.Count ? combatPath[combatPathAt] : goal;
        if (Vector2.Distance(here, aim) < .5f) return;
        string source;
        float reach = CombatRollCrossReach(out source);
        Vector2 direction, landing;
        float gap;
        if (!CombatRollCrossDirection(here, aim, reach, out direction, out landing, out gap)) return;
        combatRollCrossAttempts++;
        combatRollCrossFrom = here; combatRollCrossDirection = direction; combatRollCrossAim = aim;
        combatRollCrossLanding = landing;
        combatRollCrossGap = gap; combatRollCrossReach = reach;
        combatRollCrossReachSource = source; combatRollCrossAimDistance = Vector2.Distance(here, aim);
        // While a forced input is set the engine multiplies the roll speed by it
        // (decompiled/PlayerController.cs:1708-1721); release the walk input first, exactly as the
        // full-run pit roll does (RealPlayFullRun.cs:3482-3484).
        player.usingForcedInput = false; player.forcedInput = Vector2.zero;
        if (!player.ForceStartDodgeRoll(direction))
        {
            CombatRollCrossLog(here, false, "native-roll-refused");
            return;
        }
        combatRolls++;
        combatRollCrossPending = true;
    }
    private void CombatRollCrossResolve(Vector2 here)
    {
        if (!combatRollCrossPending) return;
        PlayerController player = combatPlayer;
        if (player == null) { combatRollCrossPending = false; return; }
        if (player.IsDodgeRolling || player.CurrentRollState != PlayerController.DodgeRollState.None) return;
        combatRollCrossPending = false;
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        IntVector2 cell = here.ToIntVector2(VectorConversions.Floor);
        bool onFloor = !player.IsFalling && CombatWalkStandable(data, cell.x, cell.y);
        bool closer = Vector2.Distance(here, combatRollCrossAim) <= combatRollCrossAimDistance - c_combatRollCrossYield;
        bool ok = onFloor && closer;
        CombatRollCrossLog(here, ok, ok ? "" : !onFloor ? "landing-not-standable" : "no-progress");
        // The body is somewhere else now: ask the native query again instead of following the stale
        // route, and restart the no-progress window so the crossing is not read as a stall.
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
        combatWalkStallAt = 0f; combatWalkStallFromAt = 0f;
        if (ok && combatWalkStallHeld) CombatWalkStallRelease(combatRollCrossAim, "roll-cross");
        combatRollCrossAt = Time.realtimeSinceStartup + c_combatRollCrossInterval;
    }
    private void CombatRollCrossLog(Vector2 here, bool ok, string note)
    {
        if (combatRollCrossLogs >= c_combatRollCrossLogBudget) return;
        combatRollCrossLogs++;
        Log("COMBAT-ROLL-CROSS from=" + combatRollCrossFrom
            + " dir=" + combatRollCrossDirection
            + " gap=" + combatRollCrossGap.ToString("0.00", CultureInfo.InvariantCulture)
            + " target=" + combatRollCrossAim
            + " attempt=" + combatRollCrossAttempts + "/" + c_combatRollCrossBudget
            + " ok=" + (ok ? "true" : "false")
            + " landed=" + here
            + " expect=" + combatRollCrossLanding
            + " reach=" + combatRollCrossReach.ToString("0.00", CultureInfo.InvariantCulture)
            + " reachSrc=" + combatRollCrossReachSource
            + (string.IsNullOrEmpty(note) ? "" : " note=" + note));
    }
    // ------------------------------------------------------------------ walk progress gate
    // The ladder below only ran when a query returned zero cells. A query that returns a short stub
    // (the A* is boxed in by CellData.isOccupied, Pathfinder.cs:34/115, and returns the nearest reachable
    // node with WillReachFinalGoal=false, Pathfinder.cs:608-613) is non-empty, so the walker followed a
    // stub that the 1 s re-query rebuilt around wherever the body happened to stand: the goal stayed 25
    // units away while next flipped between two equivalent first cells. Measured here instead: how much
    // distance to the walk goal the last c_combatWalkStallSeconds actually closed. Zero gain is a stall
    // and hands the walk to the existing three-level ladder unchanged - no second route, no teleport.
    private void CombatWalkObserveProgress(Vector2 here, Vector2 goal)
    {
        PlayerController player = combatPlayer;
        float now = Time.realtimeSinceStartup;
        float gap = Vector2.Distance(here, goal);
        Vector2 next = combatPathAt < combatPath.Count ? combatPath[combatPathAt] : goal;
        if (combatWalkStallAt <= 0f)
        {
            combatWalkStallAt = now + c_combatWalkStallSeconds; combatWalkStallFromAt = now;
            combatWalkStallFrom = here; combatWalkStallBase = gap;
            combatWalkStallBest = gap; combatWalkStallBestPoint = here;
            combatWalkStallIndex = combatPathAt; combatWalkStallNext = next;
            return;
        }
        if (gap < combatWalkStallBest) { combatWalkStallBest = gap; combatWalkStallBestPoint = here; }
        if (now < combatWalkStallAt) return;
        if (now - combatWalkStallFromAt > 2f * c_combatWalkStallSeconds)
        {
            // The gate was not sampled for a whole window (product-owned input, dodge roll, sidestep,
            // long frame). That is a pause, not a stall, so the window is restarted instead of judged.
            combatWalkStallAt = now + c_combatWalkStallSeconds; combatWalkStallFromAt = now;
            combatWalkStallFrom = here; combatWalkStallBase = gap;
            combatWalkStallBest = gap; combatWalkStallBestPoint = here;
            combatWalkStallIndex = combatPathAt; combatWalkStallNext = next;
            return;
        }
        float seconds = now - combatWalkStallFromAt;
        float gain = combatWalkStallBase - combatWalkStallBest;
        string roomName = CombatRoomName(player == null ? null : player.CurrentRoom);
        string targetName = CombatRoomName(CombatWalkTargetRoom(goal));
        if (gain >= c_combatWalkStallGain)
        {
            // Real progress. A native route that got here needs nothing added. A ladder-held walk keeps
            // the ladder and only refreshes its no-progress budget: handing the walk back to the native
            // query now would just rebuild another three-cell stub around the body every few seconds.
            if (combatWalkStallHeld)
            {
                combatWalkUntil = now + CombatWalkBudgetSeconds;
                CombatWalkStallLog("COMBAT-WALK-STALL-PROGRESS from=" + here + " to=" + goal
                    + " gain=" + gain.ToString("0.00", CultureInfo.InvariantCulture)
                    + " seconds=" + seconds.ToString("0.00", CultureInfo.InvariantCulture)
                    + " level=" + combatWalkLevel
                    + " budget=" + CombatWalkBudgetSeconds.ToString("0", CultureInfo.InvariantCulture)
                    + " room=" + roomName + " target=" + targetName);
            }
            combatWalkStallAt = now + c_combatWalkStallSeconds; combatWalkStallFromAt = now;
            combatWalkStallFrom = here; combatWalkStallBase = gap;
            combatWalkStallBest = gap; combatWalkStallBestPoint = here;
            combatWalkStallIndex = combatPathAt; combatWalkStallNext = next;
            return;
        }
        combatWalkStalls++;
        string reason = CombatWalkStallReason(player, here, goal, next);
        combatWalkStallReason = reason;
        if (combatWalkStallLogs >= c_combatWalkStallLogBudget) combatWalkStallOmitted++;
        else
        {
            combatWalkStallLogs++;
            Log("COMBAT-WALK-STALL from=" + combatWalkStallFrom + " to=" + goal
                + " noProgressSeconds=" + seconds.ToString("0.00", CultureInfo.InvariantCulture)
                + " best=" + combatWalkStallBest.ToString("0.00", CultureInfo.InvariantCulture)
                + " reason=" + reason
                + " gain=" + gain.ToString("0.00", CultureInfo.InvariantCulture)
                + " stop=" + here + " bestAt=" + combatWalkStallBestPoint
                + " next=" + next + " was=" + combatWalkStallNext
                + " index=" + combatWalkStallIndex + "->" + combatPathAt
                + " path=" + combatPathAt + "/" + combatPath.Count
                + " room=" + roomName + " target=" + targetName
                + " level=" + combatWalkLevel + " stalls=" + combatWalkStalls
                + " recoveries=" + combatWalkStallArms);
        }
        combatWalkStallAt = now + c_combatWalkStallSeconds; combatWalkStallFromAt = now;
        combatWalkStallFrom = here; combatWalkStallBase = gap;
        combatWalkStallBest = gap; combatWalkStallBestPoint = here;
        combatWalkStallIndex = combatPathAt; combatWalkStallNext = next;
        if (combatWalkStallHeld && combatWalkLevel == 1)
        {
            // Level 1 normally escalates by arriving at each segment point (CombatWalkFallbackStep:895);
            // a walker that cannot reach one never arrives, so the stall advances the same counter and
            // the same branch performs the level 2 transition on the next ladder step.
            combatWalkRetries = c_combatWalkSegmentRetries + 1;
            combatWalkSegmentReady = false;
            return;
        }
        if (!combatWalkStallHeld)
        {
            // A room buys at most c_combatWalkStallRecoveries ladder arms within a short window; the
            // room deadline (WalkCombatRoom) still fails the walk honestly instead of retrying forever.
            // #245：原来的上限是"整间房只有 3 次"，用完就再也不接管，实测在
            // Connector_SpookyCatacomb_002 顶着墙耗到 75 s 截止。现在改成冷却：用完 3 次后，
            // 只要距离上一次接管超过 8 s 仍可再接管一次，仍由房间截止时间兜底。
            if (combatWalkStallArms >= c_combatWalkStallRecoveries
                && now - combatWalkStallArmAt < 8f) return;
            combatWalkStallArmAt = now;
            // Hand the stalled walk to the existing ladder: level 1 walks to this room's standable cell
            // at the connecting door when the goal is in another room (CombatWalkDoorPoint), which is
            // CombatWalkRoomPoint otherwise, re-queries on arrival, and only then escalates to level 2/3.
            // Native collision, the seal and the room deadline stay in force.
            combatWalkStallHeld = true;
            combatWalkStallArms++;
        }
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
    }
    private string CombatWalkStallReason(PlayerController player, Vector2 here, Vector2 goal, Vector2 next)
    {
        // Door: the goal is in another room and the stall sits in the doorway band of the room the
        // walker is still inside - the route has to cross a door cell to get anywhere. The inside-door
        // standable cell is what CombatWalkDoorPoint answers, so the label only names the case.
        if (player != null)
        {
            RoomHandler room = player.CurrentRoom;
            RoomHandler target = CombatWalkTargetRoom(goal);
            if (room != null && target != null && room != target
                && Vector2.Distance(here, CombatWalkDoorPoint(room, goal)) <= c_combatWalkDoorBand)
                return "door";
        }
        // Oscillation: the accepted next waypoint moved to the other side of the walker while the
        // distance to the goal did not improve - the re-query rebuilt the stub behind the body.
        Vector2 was = combatWalkStallNext - combatWalkStallFrom;
        Vector2 heading = next - here;
        if (was.sqrMagnitude > .09f && heading.sqrMagnitude > .09f
            && Vector2.Dot(was.normalized, heading.normalized) < 0f) return "oscillation";
        return "blocked";
    }
    private void CombatWalkStallLog(string line)
    {
        if (combatWalkStallRecoverLogs >= c_combatWalkStallRecoverBudget) { combatWalkStallRecoverOmitted++; return; }
        combatWalkStallRecoverLogs++;
        Log(line);
    }
    private bool CombatWalkMayRelease(Vector2 goal)
    {
        // #245：喂给"回到原生路线"的唯一反证是 WillReachFinalGoal。实测它会在
        // Connector_SpookyCatacomb_002 返回 next=(168.5,111.5)——一个墙格，于是台阶刚把角色
        // 往门口带一步就被交还，重新顶墙；三次 arms 用完后整层卡死。这里要求台阶确实把距离
        // 缩短了 2 个单位，或已经离目标 3 个单位以内，才允许交还。
        if (combatPlayer == null) return true;
        float gap = Vector2.Distance(combatPlayer.CenterPosition, goal);
        return gap <= 3f || combatWalkArmedGap - gap >= 2f;
    }
    private void CombatWalkStallRelease(Vector2 goal, string reason)
    {
        // Hand the walk back: the native query answered with a route that reaches the goal, so the
        // ladder stops steering and every native rule (collision, seal, room deadline) decides again.
        Vector2 here = combatPlayer == null ? Vector2.zero : combatPlayer.CenterPosition;
        combatWalkStallHeld = false;
        combatWalkLevel = 0; combatWalkRetries = 0;
        combatWalkSegmentReady = false; combatWalkRetryIssued = false; combatWalkUntil = 0f;
        CombatWalkStallLog("COMBAT-WALK-STALL-CLEAR from=" + here + " to=" + goal
            + " handoff=native-route reason=" + reason + " level=0"
            + " room=" + CombatRoomName(combatPlayer == null ? null : combatPlayer.CurrentRoom)
            + " target=" + CombatRoomName(CombatWalkTargetRoom(goal)));
    }
    private void CombatWalkFallbackStep(Vector2 here, Vector2 goal, string reason)
    {
        PlayerController player = combatPlayer;
        float now = Time.realtimeSinceStartup;
        if (combatWalkLevel == 0)
        {
            // Level 1: the walk this ladder is taking over has no native route left to follow - either
            // the query answered with zero cells, or the progress gate measured no gain on the goal.
            combatWalkLevel = 1; combatWalkRetries = 0; combatWalkSegmentReady = false;
            combatWalkArmedGap = Vector2.Distance(here, goal);
            combatWalkUntil = now + CombatWalkBudgetSeconds;
            Log("COMBAT-WALK-FALLBACK level=1 from=" + here + " to=" + goal + " reason=" + reason
                + " room=" + CombatRoomName(player.CurrentRoom) + " target=" + CombatRoomName(CombatWalkTargetRoom(goal))
                + " emptyQueries=" + combatWalkEmptyQueries
                + " budget=" + CombatWalkBudgetSeconds.ToString("0", CultureInfo.InvariantCulture));
            if (reason != "query-empty")
                CombatWalkStallLog("COMBAT-WALK-STALL-RECOVER level=1 from=" + here + " to=" + goal
                    + " reason=" + reason + " room=" + CombatRoomName(player.CurrentRoom)
                    + " target=" + CombatRoomName(CombatWalkTargetRoom(goal))
                    + " segment=" + CombatWalkDoorPoint(player.CurrentRoom, goal)
                    + " door=" + CombatWalkDoorDetail(player.CurrentRoom, goal)
                    + " budget=" + CombatWalkBudgetSeconds.ToString("0", CultureInfo.InvariantCulture)
                    + " arms=" + combatWalkStallArms);
        }
        if (now > combatWalkUntil)
        {
            combatWalkLevel = 3;
            string expired = CombatWalkDetail(goal);
            if (combatWalkStallHeld)
                CombatWalkStallLog("COMBAT-WALK-STALL-RECOVER level=3 from=" + here + " to=" + goal
                    + " reason=budget stall=" + combatWalkStallReason + " " + expired);
            Log("COMBAT-WALK-FALLBACK level=3 from=" + here + " to=" + goal + " reason=budget " + expired);
            combatWalkArmed = false;
            throw new TimeoutException("Combat walk fallback exhausted " + expired);
        }
        player.usingForcedInput = true;
        if (combatWalkLevel == 1)
        {
            bool refresh = !combatWalkSegmentReady || combatWalkSegmentRoom != player.CurrentRoom
                || Vector2.Distance(here, combatWalkSegment) <= c_combatWalkSegmentReach;
            if (refresh)
            {
                if (combatWalkSegmentReady) combatWalkRetries++;
                if (combatWalkRetries > c_combatWalkSegmentRetries)
                {
                    // Level 2: the room-graph segments ran out without a usable query.
                    combatWalkLevel = 2; combatWalkRetries = 0;
                    combatWalkSegmentReady = false; combatWalkRetryIssued = false;
                    combatWalkNearest = CombatWalkNearestStandable(player.CurrentRoom, goal);
                    Log("COMBAT-WALK-FALLBACK level=2 from=" + here + " to=" + combatWalkNearest
                        + " reason=segments-exhausted room=" + CombatRoomName(player.CurrentRoom)
                        + " target=" + CombatRoomName(CombatWalkTargetRoom(goal)) + " goal=" + goal);
                    if (combatWalkStallHeld)
                        CombatWalkStallLog("COMBAT-WALK-STALL-RECOVER level=2 from=" + here + " to=" + combatWalkNearest
                            + " reason=segments-exhausted stall=" + combatWalkStallReason
                            + " room=" + CombatRoomName(player.CurrentRoom)
                            + " target=" + CombatRoomName(CombatWalkTargetRoom(goal)) + " goal=" + goal
                            + " retries=" + c_combatWalkSegmentRetries);
                    player.forcedInput = CombatWalkSteer(here, combatWalkNearest);
                    return;
                }
                // Segment tail: ask the native query again before picking the next point. The segment is
                // the doorway this room's route crosses when the goal is in another room (locked and
                // sealed doors excepted), otherwise the unchanged room cell closest to the next room.
                combatRepathAt = 0f;
                combatWalkSegmentRoom = player.CurrentRoom;
                combatWalkSegment = CombatWalkDoorPoint(player.CurrentRoom, goal);
                combatWalkSegmentReady = true;
                if (now >= combatWalkLogAt)
                {
                    combatWalkLogAt = now + 4f;
                    Log("COMBAT-WALK-FALLBACK level=1 from=" + here + " to=" + combatWalkSegment
                        + " reason=segment retries=" + combatWalkRetries
                        + " room=" + CombatRoomName(player.CurrentRoom)
                        + " target=" + CombatRoomName(CombatWalkTargetRoom(goal)) + " goal=" + goal);
                }
            }
            player.forcedInput = CombatWalkSteerOrDoor(here, combatWalkSegment, goal);
            return;
        }
        if (!combatWalkSegmentReady || combatWalkSegmentRoom != player.CurrentRoom)
        {
            combatWalkNearest = CombatWalkNearestStandable(player.CurrentRoom, goal);
            combatWalkSegment = combatWalkNearest; combatWalkSegmentRoom = player.CurrentRoom;
            combatWalkSegmentReady = true; combatWalkRetryIssued = false;
            Log("COMBAT-WALK-FALLBACK level=2 from=" + here + " to=" + combatWalkNearest
                + " reason=nearest-standable room=" + CombatRoomName(player.CurrentRoom)
                + " target=" + CombatRoomName(CombatWalkTargetRoom(goal)) + " goal=" + goal);
            player.forcedInput = CombatWalkSteerOrDoor(here, combatWalkSegment, goal);
            return;
        }
        if (Vector2.Distance(here, combatWalkSegment) > c_combatWalkSegmentReach)
        {
            player.forcedInput = CombatWalkSteerOrDoor(here, combatWalkSegment, goal);
            return;
        }
        if (!combatWalkRetryIssued)
        {
            // Arrived at the nearest standable cell: retry the native query exactly once.
            combatWalkRetryIssued = true;
            combatWalkEmptyAtArrival = combatWalkEmptyQueries;
            combatRepathAt = 0f;
            Log("COMBAT-WALK-FALLBACK level=2 from=" + here + " to=" + goal + " reason=nearest-reached"
                + " nearest=" + combatWalkNearest + " retry=1");
            player.forcedInput = Vector2.zero;
            return;
        }
        if (combatWalkEmptyQueries > combatWalkEmptyAtArrival)
        {
            // Level 3: every level answered empty inside the budget; fail with the detail.
            combatWalkLevel = 3;
            string exhausted = CombatWalkDetail(goal);
            if (combatWalkStallHeld)
                CombatWalkStallLog("COMBAT-WALK-STALL-RECOVER level=3 from=" + here + " to=" + goal
                    + " reason=retry-empty stall=" + combatWalkStallReason + " " + exhausted);
            Log("COMBAT-WALK-FALLBACK level=3 from=" + here + " to=" + goal + " reason=retry-empty " + exhausted);
            combatWalkArmed = false;
            throw new TimeoutException("Combat walk fallback exhausted " + exhausted);
        }
        if (combatWalkStallHeld && combatPath.Count > 0)
        {
            // The single retry came back with cells while the gate held the ladder: the native route
            // leads somewhere, so hand the walk back instead of standing here on a zero input. A retry
            // that answered empty falls through to level 3 above, unchanged.
            // forcedInput already carries this frame's native steer (CombatMoveTo).
            CombatWalkStallRelease(goal, "retry-cells");
            return;
        }
        player.forcedInput = Vector2.zero;
    }
    private string CombatProtectionContext(PlayerController player)
    {
        try
        {
            return "downed=" + Field<bool>("localDowned")
                + " recoveryOwner=" + (Field<PlayerController>("recoveryProtectedPlayer") == player)
                + " recoverySaved=" + Field<bool>("recoverySavedPreventDamage")
                + " hostCheckpoint=" + (Field<object>("hostCheckpointBarrier") != null)
                + " clientCheckpoint=" + (Field<object>("clientCheckpointBarrier") != null)
                + " hostContinuation=" + Field<bool>("hostContinuationPending")
                + " clientHostResume=" + Field<bool>("clientHostResumeRequired")
                + " settlementPending=" + Field<bool>("settlementPending")
                + " settlementFinalized=" + Field<bool>("settlementFinalized")
                + " victoryRequested=" + Field<bool>("victorySettlementRequested")
                + " overridden=" + player.IsInputOverridden;
        }
        catch (Exception error)
        {
            return "protectionContextUnavailable=" + error.GetType().Name + ":" + error.Message;
        }
    }
    // ------------------------------------------------------------------ bounded damage-authority wait
    // Native run native237-floors-clean7, floor 1 step 5 (Castle_Hub_003, client 137.23 s): the fight
    // was still live when the product took damage authority for the local player. ProtectForRecovery
    // sets both the recovery protection owner and native damage-off in the same call
    // (src/EtgMultiplayerReconnect.cs:238-245, host continuation src/EtgMultiplayerHostContinuation.cs:159-161),
    // so overridden=True recoveryOwner=True PreventAllDamage=True is the product working, not the bot
    // firing into nothing. The guard below is unchanged; the tick only waits that exact state out for a
    // bounded window, and the wait itself is logged, capped and still fails when it runs out.
    private const float c_combatDamageWaitLog = 2f;
    private float combatDamageWaitSince = -1f, combatDamageWaitLogAt;
    private string combatDamageWaitPhase = "none";
    private float CombatDamageWaitSeconds
    {
        get
        {
            // Same -etgm-progression-seconds budget the floor fixture already carries
            // (run_real_play_probe.ps1 -ProgressionSeconds, default 300 -> 20 s here), bounded so a wait
            // can never outlive the 75 s room walk or 180 s fight deadline it is paused inside.
            float seconds = FloorProgressionSeconds / 15f;
            if (seconds < 5f) seconds = 5f;
            if (seconds > 20f) seconds = 20f;
            return seconds;
        }
    }
    private static string CombatDamageWaitText(float seconds)
    {
        return seconds.ToString("F1", CultureInfo.InvariantCulture) + "s";
    }
    // Returns true while the tick must stay paused. Only the product's own recovery ownership is
    // excused (owner is this player AND native input is overridden); everything else falls through to
    // the unchanged strict guard in CombatTick.
    private bool CombatDamageWaitHolds(string phase)
    {
        PlayerController protectedPlayer = combatPlayer;
        if (protectedPlayer == null || protectedPlayer.healthHaver == null
            || !protectedPlayer.healthHaver.PreventAllDamage)
        {
            CombatDamageWaitResume();
            return false;
        }
        // Survival is never excused by the wait: a downed or dead local player is still a hard failure.
        if (protectedPlayer.healthHaver.IsDead || Field<bool>("localDowned"))
            throw new InvalidOperationException("Combat bot downed; survival not passed");
        bool productOwned = protectedPlayer.IsInputOverridden
            && Field<PlayerController>("recoveryProtectedPlayer") == protectedPlayer;
        if (!productOwned)
        {
            // Damage is off but the product is not recovering this player: keep the strict verdict, and
            // leave the abandoned wait visible instead of dropping it silently.
            if (combatDamageWaitSince >= 0f)
            {
                float aborted = Time.realtimeSinceStartup - combatDamageWaitSince;
                string abortedPhase = combatDamageWaitPhase;
                combatDamageWaitSince = -1f; combatDamageWaitLogAt = 0f;
                Log("COMBAT-DAMAGE-FAILED reason=not-product-owned waited=" + CombatDamageWaitText(aborted)
                    + " phase=" + abortedPhase + " observedPhase=" + phase
                    + " " + CombatProtectionContext(protectedPlayer));
            }
            return false;
        }
        float limit = CombatDamageWaitSeconds;
        float now = Time.realtimeSinceStartup;
        if (combatDamageWaitSince < 0f)
        {
            combatDamageWaitSince = now;
            combatDamageWaitLogAt = now + c_combatDamageWaitLog;
            combatDamageWaitPhase = phase;
            Log("COMBAT-DAMAGE-WAIT reason=recovery-owner waited=0.0s limit=" + CombatDamageWaitText(limit)
                + " phase=" + phase + " " + CombatProtectionContext(protectedPlayer));
        }
        float waited = now - combatDamageWaitSince;
        if (waited >= limit)
        {
            string observed = CombatProtectionContext(protectedPlayer);
            string startedPhase = combatDamageWaitPhase;
            combatDamageWaitSince = -1f; combatDamageWaitLogAt = 0f;
            Log("COMBAT-DAMAGE-TIMEOUT reason=recovery-owner waited=" + CombatDamageWaitText(waited)
                + " limit=" + CombatDamageWaitText(limit) + " phase=" + phase + " " + observed);
            // Keeps the guard's opening so an existing run log still greps the strict verdict, and adds
            // the wait that preceded it plus the last flags observed.
            throw new InvalidOperationException("Combat requires native damage enabled after recovery wait; waited="
                + CombatDamageWaitText(waited) + " limit=" + CombatDamageWaitText(limit)
                + " phase=" + phase + " startedPhase=" + startedPhase + " " + observed);
        }
        // Paused for the wait: no held trigger, no aim write, no forced walk. The product owns the
        // character in this window (the same release the native-victory branch in WalkCombatRoom uses).
        CombatTrigger(false);
        protectedPlayer.forceAimPoint = null;
        protectedPlayer.usingForcedInput = false; protectedPlayer.forcedInput = Vector2.zero;
        if (now >= combatDamageWaitLogAt)
        {
            combatDamageWaitLogAt = now + c_combatDamageWaitLog;
            Log("COMBAT-DAMAGE-WAIT reason=recovery-owner waited=" + CombatDamageWaitText(waited)
                + " limit=" + CombatDamageWaitText(limit) + " phase=" + phase
                + " " + CombatProtectionContext(protectedPlayer));
        }
        return true;
    }
    private void CombatDamageWaitResume()
    {
        if (combatDamageWaitSince < 0f) return;
        float waited = Time.realtimeSinceStartup - combatDamageWaitSince;
        string startedPhase = combatDamageWaitPhase;
        combatDamageWaitSince = -1f; combatDamageWaitLogAt = 0f;
        Log("COMBAT-DAMAGE-RESUME waited=" + CombatDamageWaitText(waited) + " startedPhase=" + startedPhase);
    }
    private void CombatTick(string phase, Vector2 goal)
    {
        // A product-owned damage window pauses the tick instead of failing it; every other frame still
        // reaches the strict guard below unchanged.
        if (CombatDamageWaitHolds(phase)) return;
        PlayerController player = combatPlayer;
        if (player.healthHaver.IsDead || Field<bool>("localDowned")) throw new InvalidOperationException("Combat bot downed; survival not passed");
        if (player.healthHaver.PreventAllDamage)
            throw new InvalidOperationException("Combat requires native damage enabled; " + CombatProtectionContext(player));
        Vector2 here = player.CenterPosition;
        float travelled = Vector2.Distance(here, combatLastPosition);
        if (travelled < 3f) combatMoved += travelled;
        combatLastPosition = here;
        bool reloading = player.CurrentGun != null && player.CurrentGun.IsReloading;
        if (reloading && !combatWasReloading) combatReloads++;
        combatWasReloading = reloading;
        List<AIActor> enemies = CombatEnemies(player.CurrentRoom);
        ObserveCombatState(phase, enemies.Count);
        bool nativeControlsInput = FullRunMode && player.IsInputOverridden;
        if (nativeControlsInput) SuspendFullRunInput(player);
        if (FullRunMode) ObserveFullRunControl(player, enemies.Count);
        // Re-vote the target before anything is aimed at or walked toward. The previous pick was a
        // fresh local every frame with no identity and no record, so "the bot has a target" and "the
        // bot stands on its own cell" could be true at the same time with nothing to show for it.
        bool arrived = combatArrivedRetarget;
        combatArrivedRetarget = false;
        string targetReason;
        AIActor target = CombatSelectTarget(enemies, here, arrived, out targetReason);
        if (target != null) combatTargetReason = targetReason;
        float barrelClearance = 0f;
        bool barrelThreat = FullRunMode && FullRunBarrelThreats(enemies, out barrelClearance);
        if (FullRunMode) barrelClearance = FullRunBarrelStandClearance(barrelClearance);
        if (target != null && !nativeControlsInput)
        {
            Vector2 aim = FullRunMode ? FullRunAimPoint(target, here) : target.specRigidbody.UnitCenter;
            if (FullRunMode) ObserveFullRunAim(target, aim);
            player.forceAimPoint = aim;
            player.ForceIdleFacePoint(aim - here, false);
            if (player.CurrentGun != null) player.CurrentGun.HandleAimRotation(aim);
            float now = Time.realtimeSinceStartup;
            if (combatShots > 0 && now >= combatCaptureAt && combatLiveCaptures < 24)
            {
                combatCaptureAt = now + 8f; combatLiveCaptures++;
                CaptureProbeScreenshot(Path.Combine(output, "combat-live-" + combatLiveCaptures + ".png"));
            }
            bool barrelShotClear = !barrelThreat && (!FullRunMode || FullRunBarrelInputClear(here, aim - here, 100f, true));
            // The pulse deadline releases the trigger. The watchdog covers a deadline that never
            // advances; releasing the trigger cannot create a shot, so it cannot make the run accept
            // anything the native gun would not have done on its own.
            if (combatHolding && (now >= combatReleaseAt || !barrelShotClear || now - combatHoldSince >= c_combatHoldMax))
                CombatTrigger(false);
            bool fireReady = now >= combatFireAt;
            if (barrelShotClear && !combatHolding && fireReady && !player.IsDodgeRolling && !player.IsInputOverridden)
            {
                CombatTrigger(true); combatReleaseAt = now + 0.10f; combatHoldSince = now;
                combatFireAt = CombatFireReadyAt(player.CurrentGun, now);
            }
            // Logs the real volley count and, bounded, why a live target was left unfired at.
            CombatObserveVolley(target, aim, here, barrelShotClear, fireReady, now);
            Vector2 away = (here - aim).normalized;
            if (away.sqrMagnitude < 0.1f) away = Vector2.down;
            Vector2 tangent = new Vector2(-away.y, away.x) * (role == "A" ? 1f : -1f);
            bool approach;
            goal = CombatTargetGoal(player.CurrentRoom, here, aim, away, ref tangent, out approach);
            // A hold point that is already underfoot is "arrived", not "room clear": every retarget
            // tick re-derives it (mirror the strafe, retreat, then close in on the live target), so a
            // sealed room is never left standing still on the walker's own cell.
            // FullRunMode keeps CombatTargetGoal alone.
            if (!FullRunMode)
            {
                float gap = Vector2.Distance(here, aim);
                float want = CombatEngageRange(player.CurrentGun, player);
                bool closing = gap > want;
                // Bounded: a new target is followed at once, everything else waits for the cadence,
                // so the extra CombatRoomGoal scans can never run once per frame.
                bool stale = combatHoldGoalTarget != target || now >= combatGoalAt;
                if (closing)
                {
                    // Out of the gun's own reach: the walk goal is the live engagement point, not a
                    // point relative to the walker. Re-derived on the cadence because the target moves
                    // (the Gull flies), and a cached hold/strafe point is never reused here.
                    if (stale || combatGoalReason != "approach")
                    {
                        combatGoalAt = now + c_combatRetargetInterval;
                        goal = CombatApproachGoal(player.CurrentRoom, here, aim, want);
                        combatGoalReason = "approach";
                        combatHoldGoal = goal; combatHoldGoalTarget = target;
                    }
                    else goal = combatHoldGoal;
                }
                else if (stale)
                {
                    combatGoalAt = now + c_combatRetargetInterval;
                    goal = CombatStandoffGoal(player.CurrentRoom, here, aim, away, goal, ref tangent, out combatGoalReason);
                    combatHoldGoal = goal; combatHoldGoalTarget = target;
                    if (combatGoalReason == "arrived") combatArrivedRetarget = true;
                }
                else if (Vector2.Distance(here, combatHoldGoal) >= c_combatStandoffMin) goal = combatHoldGoal;
                CombatApproachObserve(target, here, gap, want, goal, closing);
            }
            if (FullRunMode && barrelClearance > 0f)
            {
                Vector2 retreat = FullRunBarrelFightGoal(player.CurrentRoom, goal, barrelClearance);
                approach |= Vector2.Distance(retreat, goal) > .2f;
                goal = retreat;
                if (now >= fullRunBarrelCombatLogAt)
                {
                    fullRunBarrelCombatLogAt = now + 2f;
                    Log("FULLRUN BARREL-COMBAT holdFire=" + barrelThreat + " clearance=" + barrelClearance
                        + " here=" + here + " goal=" + goal);
                }
            }
            float rollDistance = FullRunMode ? player.rollStats.GetModifiedDistance(player) : 3.5f;
            if (barrelClearance <= 0f && !approach && now >= combatRollAt && !player.IsDodgeRolling && CombatClearLine(here, here + tangent * rollDistance)
                && (!FullRunMode || FullRunBarrelInputClear(here, tangent, rollDistance, false)))
            {
                combatRollAt = now + 2.8f;
                if (FullRunMode) player.usingForcedInput = false;
                if (player.ForceStartDodgeRoll(tangent)) combatRolls++;
            }
        }
        else
        {
            CombatTrigger(false);
            if (!nativeControlsInput && FullRunMode && barrelClearance > 0f)
                goal = FullRunBarrelFightGoal(player.CurrentRoom, goal, barrelClearance);
            // No target at all: keep the bounded note so a sealed room with nothing selectable is
            // visible instead of looking like a quiet fight. A target that exists while the product
            // owns input is not "no target", so that case publishes nothing here.
            if (target == null) CombatObserveVolley(null, here, here, true, true, Time.realtimeSinceStartup);
        }
        combatFightGoal = goal;
        if (!player.IsInputOverridden && !player.IsDodgeRolling) CombatMoveTo(goal);
        if (FullRunMode) FireFullRunThroneObstacle(phase, enemies.Count);
        if (Time.realtimeSinceStartup >= combatLogAt)
        {
            combatLogAt = Time.realtimeSinceStartup + 0.5f;
            combatTrace.WriteLine(Time.realtimeSinceStartup.ToString("F3", CultureInfo.InvariantCulture) + "\t"
                + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") + "\t" + phase + "\t"
                + GameManager.Instance.Dungeon.data.rooms.IndexOf(player.CurrentRoom) + "\t"
                + here.x.ToString("F2", CultureInfo.InvariantCulture) + "\t" + here.y.ToString("F2", CultureInfo.InvariantCulture)
                + "\t" + player.healthHaver.GetCurrentHealth() + "\t" + enemies.Count + "\t" + combatShots
                + "\t" + combatHits + "\t" + combatEnemyShots + "\t" + combatDeaths + "\t" + combatMoved.ToString("F2", CultureInfo.InvariantCulture));
        }
    }
    private List<RoomHandler> CombatRoute(RoomHandler start, RoomHandler target, bool revealedSecrets = false)
    {
        Queue<RoomHandler> queue = new Queue<RoomHandler>();
        Dictionary<RoomHandler, RoomHandler> previous = new Dictionary<RoomHandler, RoomHandler>();
        queue.Enqueue(start); previous[start] = null;
        while (queue.Count > 0 && !previous.ContainsKey(target))
        {
            RoomHandler room = queue.Dequeue();
            foreach (RoomHandler next in room.connectedRooms)
                if (next != null && (!next.IsSecretRoom || (revealedSecrets && next.secretRoomManager != null
                    && next.secretRoomManager.IsOpen)) && !previous.ContainsKey(next))
                { previous[next] = room; queue.Enqueue(next); }
        }
        Check(previous.ContainsKey(target), "COMBAT native room graph reaches target");
        List<RoomHandler> route = new List<RoomHandler>();
        for (RoomHandler room = target; room != start; room = previous[room]) route.Add(room);
        route.Reverse(); return route;
    }
    private IEnumerator WalkCombatRoom(RoomHandler room, int floor, int step)
    {
        combatPath.Clear(); combatPathAt = 0;
        combatProgressAt = Time.realtimeSinceStartup; combatAvoidUntil = 0f;
        // A room owns its own target and its own bounded diagnostics; nothing here survives the room.
        CombatTargetReset();
        CombatWalkArm(room);
        int seenBefore = combatSeen.Count, bossesBefore = combatBossSeen.Count;
        bool clearedBossRevisit = FullRunMode && fullRunClearedBossRooms.Contains(room);
        float until = Time.realtimeSinceStartup + 75f;
        Vector2 goal = CombatRoomGoal(room, room.area.UnitCenter);
        combatFightGoal = goal;
        Log("COMBAT-ROOM floor=" + floor + " step=" + step + " name=" + room.GetRoomName() + " category=" + room.area.PrototypeRoomCategory);
        // #242：进房先拍一次所有副本的判据面值（清零上一间房的拒绝计数）。
        CombatEnemyFilterSummary(room);
        CombatEnemySnapshot(room, "entry");
        if (FullRunMode)
        {
            yield return SelectFullRunWalkGoal(room, until);
            goal = fullRunWalkGoal;
        }
        Vector2 walkGoal = goal;
        while (combatPlayer.CurrentRoom != room || Vector2.Distance(combatPlayer.CenterPosition, goal) > 3f)
        {
            if (CombatObservationComplete(floor)) { CombatWalkDisarm(); yield break; }
            if (Time.realtimeSinceStartup > until)
            {
                // Keep the greppable throw text and record the fallback detail next to it.
                Log("COMBAT-WALK-FAILED reason=room-deadline " + CombatWalkDetail(goal));
                throw new TimeoutException("Combat native room walk " + room.GetRoomName());
            }
            Vector2 nextGoal = FullRunMode ? FullRunBossWalkGoal(room, goal) : goal;
            if (Vector2.Distance(nextGoal, walkGoal) > .01f)
            {
                combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
                combatAvoidUntil = 0f; combatProgressAt = Time.realtimeSinceStartup;
            }
            walkGoal = nextGoal;
            // #242: the client's boss intro starts while this walk is still running (the room is
            // entered, the walker has not reached its standoff point yet), so the boss-shot burst has
            // to be ticked here as well as in the fight loop below.
            BossShotsTick(room);
            CombatTick("walk", walkGoal);
            if (combatObservationSeconds == 0) CombatWalkStuckEscape(room, goal);
            yield return null;
            if (combatPlayer.CurrentRoom == room && CombatEnemies(room).Count > 0) break;
        }
        // The ladder only owns room traversal; combat-clear behaviour after arrival is unchanged.
        CombatWalkDisarm();
        bool sawEnemy = CombatEnemies(room).Count > 0;
        float clearSince = -1f, fightUntil = Time.realtimeSinceStartup + 180f;
        while (true)
        {
            if (CombatObservationComplete(floor)) yield break;
            if (FullRunMode && !clearedBossRevisit && FullRunCoopRoomPending(room)
                && !combatPlayer.IsInputOverridden && !GameManager.IsBossIntro && CombatEnemies(room).Count > 0)
            {
                yield return RunFullRunCoopRoom(room, floor);
                fightUntil = Time.realtimeSinceStartup + 180f;
            }
            if (CombatResponseMode && floor <= 2 && !combatResponseFloors.Contains(floor)
                && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                && !combatPlayer.IsInputOverridden && !GameManager.IsBossIntro && CombatEnemies(room).Count > 0
                && CombatResponseProjectileCount() > 0)
                yield return RunCombatResponse(floor);
            // Native host victory or an accepted client victory receipt owns input here.
            if (FullRunRushVictoryOwnsInput(room))
            {
                combatPlayer.forceFire = combatPlayer.forceFireDown = combatPlayer.forceFireUp = false;
                combatPlayer.forceAimPoint = null;
                combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
                combatHolding = false;
            }
            // The fight tick publishes the goal it actually walked toward, so a target-less frame
            // falls back to the live fight point instead of the room anchor the room was entered at.
            else CombatTick("fight", combatFightGoal);
            // #242: 20 Hz capture of the client's boss room (see BossShotsTick in RealPlayCapture.cs).
            BossShotsTick(room);
            int enemies = CombatEnemies(room).Count;
            if (combatObservationSeconds > 0 && combatObservationStart < 0f && combatPlayer.CurrentRoom == room
                && enemies > 0 && !combatPlayer.IsInputOverridden && !GameManager.IsBossIntro)
            {
                CheckCombatObservationFloor(floor);
                combatObservationStart = Time.realtimeSinceStartup;
                combatObservationFloor = floor;
                Log("COMBAT-OBSERVATION begin floor=" + floor + " room=" + room.GetRoomName());
                Call("LogBoth", "PROBE-COMBAT-OBSERVATION begin");
            }
            sawEnemy |= enemies > 0;
            bool clear = enemies == 0 && !room.IsSealed;
            if (FullRunMode) clear = FullRunRoomClear(enemies, room.IsSealed,
                room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS,
                FullRunBossObserved(combatBossSeen.Count > bossesBefore, clearedBossRevisit, sawEnemy),
                combatPlayer.IsInputOverridden, GameManager.IsBossIntro);
            if (FullRunRushTerminal(room))
                clear = enemies == 0 && FullRunBossObserved(combatBossSeen.Count > bossesBefore, clearedBossRevisit, sawEnemy);
            if (clear)
            {
                if (clearSince < 0f) clearSince = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - clearSince >= 2f) break;
            }
            else clearSince = -1f;
            if (Time.realtimeSinceStartup > fightUntil)
            {
                // The failing frame must leave behind which target was last voted and whether any
                // real volley happened; the greppable throw text itself is unchanged.
                CombatRetargetSummary(room);
                throw new TimeoutException("Combat room did not clear " + room.GetRoomName());
            }
            yield return null;
        }
        CombatRetargetSummary(room);
        CombatTrigger(false); combatPlayer.forcedInput = Vector2.zero;
        if (sawEnemy || combatSeen.Count > seenBefore) combatClears++;
        CombatEnemySnapshot(room, "exit");
        if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
            Log("COMBAT-ENEMY-FILTER room=" + room.GetRoomName() + " sawEnemy=" + (sawEnemy ? 1 : 0)
                + " bossesSeen=" + combatBossSeen.Count + " " + CombatEnemyFilterSummary(room));
        if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
        {
            if (CombatResponseMode && floor <= 2)
                Check(combatResponseFloors.Contains(floor), "COMBAT-RESPONSE live boss load observed before clear");
            Check(FullRunBossObserved(combatBossSeen.Count > bossesBefore, clearedBossRevisit, sawEnemy),
                "COMBAT live native boss observed before first clear");
            if (!clearedBossRevisit) combatBossRooms++;
            if (FullRunMode) fullRunClearedBossRooms.Add(room);
        }
        Check((!room.IsSealed || FullRunRushTerminal(room)) && CombatEnemies(room).Count == 0,
            "COMBAT native room clear flag observed floor=" + floor + " step=" + step);
        // #241: bounded wait instead of WaitForEndOfFrame. This point sits on the per-room
        // clear -> screenshot -> barrier chain, so a wait that never ends hangs the whole floor before
        // the barrier is ever written. See WaitForPhotoFrame (etg-test-lab/offline/Infrastructure/RealPlayProbe.cs).
        yield return WaitForPhotoFrame("combat-f" + floor + "-room" + step);
        CaptureProbeScreenshot(Path.Combine(output, "combat-f" + floor + "-room" + step + ".png"));
        if (combatObservationSeconds > 0)
            yield return Barrier("combat-f" + floor + "-room" + step, delegate { return CombatObservationComplete(floor); });
        else yield return Barrier("combat-f" + floor + "-room" + step);
    }
    // ------------------------------------------------------------------ route-level detour
    // Why a walk failure is a routing answer: CombatRoute returns the shortest room-graph path over
    // room.connectedRooms (Dungeonator/RoomHandler.cs:108) and every caller below walked each room on
    // it as a hard waypoint, so one room the walker cannot enter from its neighbour ended the whole
    // floor even though the native query kept answering with a non-empty stub that stops in the
    // previous room (Pathfinder.cs:608-613, WillReachFinalGoal=false). A room whose walk failed is
    // recorded unreachable for the rest of this run and the same room graph is re-planned around it,
    // bounded per floor. A skipped room is never scored: it clears no enemy, adds nothing to
    // combatClears/combatSeen and leaves every per-floor verdict (JudgeFloorProgression, the boss set,
    // the room-clear counters) exactly as it was. It only stops the walker from colliding with it.
    private const int c_combatRouteReroutes = 3;
    private const int c_combatRouteLogBudget = 8;
    private readonly HashSet<RoomHandler> combatUnreachableRooms = new HashSet<RoomHandler>();
    private int combatRouteReroutes, combatRouteFloor = -1, combatRouteLogs, combatRouteStep;
    private string CombatRouteExcluded()
    {
        string names = "";
        foreach (RoomHandler room in combatUnreachableRooms)
        {
            if (names.Length > 0) names += ",";
            names += CombatRoomName(room);
        }
        return names.Length == 0 ? "none" : names;
    }
    private void CombatRouteNote(string line)
    {
        if (combatRouteLogs >= c_combatRouteLogBudget) return;
        combatRouteLogs++;
        Log(line);
    }
    // The two walk verdicts that are evidence about the route and not about the fight: the three-level
    // ladder ran out (CombatWalkFallbackStep) and the 75 s room deadline (WalkCombatRoom). Everything
    // else a walk can throw - above all "Combat room did not clear" - stays a fight verdict and fails
    // exactly as before, because routing around a room the walker was already inside would turn a
    // failed clear into a pass.
    private static bool CombatRouteWalkFailure(TimeoutException error)
    {
        string message = error == null || error.Message == null ? "" : error.Message;
        return message.StartsWith("Combat walk fallback exhausted ", StringComparison.Ordinal)
            || message.StartsWith("Combat native room walk ", StringComparison.Ordinal);
    }
    private static bool CombatRouteLockedDoor(RoomHandler owner, RoomHandler other)
    {
        // A key-locked door is a native prerequisite, not an obstacle to route around: the walker
        // cannot cross it until a key is spent (DungeonDoorController.cs:1264 requires
        // carriedConsumables.KeyBullets > 0 while isLocked). Detouring would silently drop a room the
        // run still has to open, so that failure is reported instead.
        if (owner == null || owner.connectedDoors == null) return false;
        foreach (DungeonDoorController door in owner.connectedDoors)
        {
            if (door == null || !door.isLocked) continue;
            RoomHandler beyond = door.upstreamRoom == owner ? door.downstreamRoom : door.upstreamRoom;
            if (beyond == other) return true;
        }
        return false;
    }
    private bool CombatRouteKeyGate(RoomHandler from, RoomHandler room)
    {
        return CombatRouteLockedDoor(from, room) || CombatRouteLockedDoor(room, from);
    }
    // Rooms a detour may never drop: the route endpoint itself, the room the caller owns (the boss
    // room before the product's boss-assembly handshake), any boss room, and the floor exit room.
    private bool CombatRouteMustVisit(RoomHandler room, RoomHandler endpoint, RoomHandler stopBefore)
    {
        if (room == null) return true;
        if (room == endpoint || room == stopBefore) return true;
        if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS) return true;
        DungeonData data = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.data;
        return data != null && room == data.Exit;
    }
    private List<RoomHandler> CombatRouteAvoiding(RoomHandler start, RoomHandler target,
        RoomHandler stopBefore)
    {
        // Same edges and the same secret-room rule as CombatRoute(start, target, false), minus every
        // room that already failed a walk and minus the room the caller owns. The start room is always
        // admitted: the walker is standing in it. A null answer is a real answer - the endpoint is no
        // longer reachable once those rooms are excluded - and the caller fails honestly with it.
        Queue<RoomHandler> queue = new Queue<RoomHandler>();
        Dictionary<RoomHandler, RoomHandler> previous = new Dictionary<RoomHandler, RoomHandler>();
        queue.Enqueue(start); previous[start] = null;
        while (queue.Count > 0 && !previous.ContainsKey(target))
        {
            RoomHandler room = queue.Dequeue();
            foreach (RoomHandler next in room.connectedRooms)
            {
                if (next == null || previous.ContainsKey(next)) continue;
                if (next != target && (next.IsSecretRoom || next == stopBefore
                    || combatUnreachableRooms.Contains(next))) continue;
                previous[next] = room; queue.Enqueue(next);
            }
        }
        if (!previous.ContainsKey(target)) return null;
        List<RoomHandler> route = new List<RoomHandler>();
        for (RoomHandler room = target; room != start; room = previous[room]) route.Add(room);
        route.Reverse(); return route;
    }
    // Walks a planned route, room by room, and turns a failed room walk into a re-planned route that
    // excludes it. The step counter and the per-room peer poll stay where they were (combatRouteStep,
    // beforeRoom); a route that cannot be re-planned throws the original walk verdict unchanged.
    private IEnumerator WalkCombatRoute(List<RoomHandler> plan, RoomHandler endpoint,
        RoomHandler stopBefore, int floor, Action beforeRoom)
    {
        // The detour budget and its bounded log are per floor route; the unreachable set itself stays
        // for the rest of the run.
        if (combatRouteFloor != floor) { combatRouteFloor = floor; combatRouteReroutes = 0; combatRouteLogs = 0; }
        List<RoomHandler> route = plan;
        while (true)
        {
            RoomHandler failed = null;
            TimeoutException walkError = null;
            foreach (RoomHandler room in route)
            {
                if (stopBefore != null && room == stopBefore) break;
                if (combatUnreachableRooms.Contains(room)) continue;
                if (beforeRoom != null) beforeRoom();
                // The walk is driven by hand because a C# iterator may not yield inside try/catch.
                // Everything the room yields (frames, barriers, nested room coroutines) is passed
                // through unchanged, so its own behaviour is untouched.
                IEnumerator walk = WalkCombatRoom(room, floor, ++combatRouteStep);
                bool done = false;
                while (!done)
                {
                    try { done = !walk.MoveNext(); }
                    catch (TimeoutException error) { failed = room; walkError = error; break; }
                    if (!done) yield return walk.Current;
                }
                if (combatObservationPaired) yield break;
                if (failed != null) break;
            }
            if (failed == null) yield break;
            if (!CombatRouteWalkFailure(walkError)) throw walkError;
            RoomHandler here = combatPlayer == null ? null : combatPlayer.CurrentRoom;
            if (CombatRouteMustVisit(failed, endpoint, stopBefore))
            {
                CombatRouteNote("COMBAT-ROUTE-NOSKIP excluded=" + CombatRouteExcluded()
                    + " failed=" + CombatRoomName(failed) + " endpoint=" + CombatRoomName(endpoint)
                    + " stopBefore=" + CombatRoomName(stopBefore)
                    + " reason=boss-or-endpoint-room");
                throw walkError;
            }
            if (CombatRouteKeyGate(here, failed))
            {
                CombatRouteNote("COMBAT-ROUTE-NOSKIP excluded=" + CombatRouteExcluded()
                    + " failed=" + CombatRoomName(failed) + " from=" + CombatRoomName(here)
                    + " reason=key-locked-door");
                throw walkError;
            }
            if (combatRouteReroutes >= c_combatRouteReroutes)
            {
                CombatRouteNote("COMBAT-ROUTE-NOSKIP excluded=" + CombatRouteExcluded()
                    + " failed=" + CombatRoomName(failed) + " reroutes=" + combatRouteReroutes
                    + " reason=reroute-budget-exhausted");
                throw walkError;
            }
            combatUnreachableRooms.Add(failed);
            CombatWalkDisarm();
            if (combatPlayer != null)
            { combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero; }
            RoomHandler from = combatPlayer == null ? null : combatPlayer.CurrentRoom;
            if (from == null) from = failed;
            List<RoomHandler> next = CombatRouteAvoiding(from, endpoint, stopBefore);
            if (next == null)
            {
                CombatRouteNote("COMBAT-ROUTE-EXHAUSTED excluded=" + CombatRouteExcluded()
                    + " endpoint=" + CombatRoomName(endpoint) + " from=" + CombatRoomName(from)
                    + " reason=no-route");
                throw walkError;
            }
            combatRouteReroutes++;
            CombatRouteNote("COMBAT-ROUTE-REROUTE excluded=" + CombatRouteExcluded()
                + " hops=" + next.Count + " reason=walk-exhausted"
                + " failed=" + CombatRoomName(failed) + " from=" + CombatRoomName(from)
                + " endpoint=" + CombatRoomName(endpoint)
                + " reroutes=" + combatRouteReroutes + "/" + c_combatRouteReroutes);
            route = next;
        }
    }
    private IEnumerator RunCombatFloor(int floor, int floorCount)
    {
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        if (FullRunMode) EnsureFullRunBindings(combatPlayer, "floor-" + floor);
        Check(!combatPlayer.healthHaver.PreventAllDamage, "COMBAT no invulnerability");
        // 观测期血量走共享夹具：上限 100，掉血不补，结束时恢复。伤害、碰撞、权限不变。
        // 不作为正常难度验收。ETGM_FIXTURE_HEALTH 不再选择别的数值。
        RequestFixtureHealth();
        Log("COMBAT fixture health=" + InstanceFixtureHealth.ToString("0.0", CultureInfo.InvariantCulture)
            + " damageAndCollisionUnmodified=True scope=all-players noRefill=True teardownRestore=True");
        combatPlayer.PostProcessProjectile += ObserveCombatPlayerShot;
        combatPlayer.specRigidbody.OnCollision += ObserveCombatCollision;
        combatActive = true; combatLastPosition = combatPlayer.CenterPosition;
        combatObstacles.Clear();
        combatRollAt = Time.realtimeSinceStartup + 2f;
        try
        {
            if (FullRunBossRush)
            {
                yield return RunFullRunBossRushFloor(floor, floorCount);
                yield break;
            }
            DungeonData data = GameManager.Instance.Dungeon.data;
            RoomHandler boss = null;
            foreach (RoomHandler room in data.rooms)
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                    && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) { boss = room; break; }
            Check(boss != null, "COMBAT naturally generated floor boss room exists");
            if (FullRunMode && fullRunStage.scene == "tt_cathedral")
                Check(boss.GetRoomName() == "OldBulletKing_Room_01", "FULLRUN native Old King encounter selected");
            if (FullRunMode && floor == 1 && roles.Length == 2)
                yield return RunFullRunArrivalSharing();
            if (FullRunMode && FullRunRouteName == "Abbey" && floor == 1)
                yield return RunFullRunFireplace(floor);
            List<RoomHandler> route = CombatRoute(combatPlayer.CurrentRoom, boss);
            int step = FullRunMode ? fullRunBranchSteps : 0;
            if (FullRunMode)
                foreach (RoomHandler room in route) yield return WalkCombatRoom(room, floor, ++step);
            else
            {
                // The plain combat driver and the floor-progression entry that reuses it walk the room
                // route through the detour ladder: a room that cannot be walked to is re-planned
                // around instead of ending the floor. FullRun keeps its own goal chain and branch
                // bookkeeping untouched.
                combatRouteStep = step;
                yield return WalkCombatRoute(route, boss, null, floor, null);
                step = combatRouteStep;
            }
            if (combatObservationSeconds > 0)
            {
                CombatTrigger(false);
                combatPlayer.forceAimPoint = null;
                combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
                Check(combatObservationStart >= 0f && combatShots > 0 && combatHits > 0,
                    "COMBAT-OBSERVATION native combat room, shots and hits");
                yield return Wait("COMBAT-OBSERVATION both ends ready", delegate { return CombatObservationComplete(floor); },
                    combatObservationSeconds + 150f, delegate { return BarrierWaitDetail("combat-observation-ready"); });
                CheckCombatObservationFloor(floor);
                yield return Barrier("combat-observation-complete");
                Call("LogBoth", "PROBE-COMBAT-OBSERVATION end");
                Log("COMBAT-OBSERVATION end floor=" + floor + " shots=" + combatShots + " hits=" + combatHits);
                combatObservationPassed = true;
                yield break;
            }
            Check(combatShots > 0 && combatHits > 0 && combatMoved > 5, "COMBAT actual movement, gun projectiles and contacts");
            if (role == "A") Check(combatDeaths > 0 && combatEnemyShots > 0, "COMBAT real enemy attacks and native deaths");
            combatFloors++;
            if (FullRunMode)
            {
                yield return RunFullRunPedestals(boss, floor);
                yield return SelectFullRunTestGun();
            }
            if (FullRunMode && floor == floorCount)
            {
                if (Environment.GetEnvironmentVariable("ETGM_NATIVE_HEAP_SNAPSHOT") == "1")
                {
                    CombatTrigger(false);
                    combatPlayer.forceAimPoint = null;
                    combatPlayer.usingForcedInput = false;
                    combatPlayer.forcedInput = Vector2.zero;
                    yield return DrainProbeCaptures();
                    yield return Barrier("fullrun-heap-window-ready");
                    System.Reflection.MethodInfo clientGetter = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                        .GetProperty("IsClient", Hidden).GetGetMethod(true);
                    passiveClientState = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), mod, clientGetter);
                    RealPlayNativeGc.Install(typeof(EtgMultiplayer.EtgMultiplayerPlugin), output, LogPublic);
                    Check(RealPlayNativeGc.On, "FULLRUN heap snapshot observer installed");
                    string snapshotFrameArgument = Arg("-etgm-fullrun-heap-frames");
                    int snapshotFrames = string.IsNullOrEmpty(snapshotFrameArgument) ? 3120
                        : int.Parse(snapshotFrameArgument, CultureInfo.InvariantCulture);
                    pairFrameTimingBuffered = Environment.GetEnvironmentVariable("ETGM_PAIR_FRAME_BUFFERED") == "1";
                    pairFrameTimingSamples = new FrameTimingSample[snapshotFrames];
                    pairFrameTimingFirstFrame = Time.frameCount + 1;
                    FrameTimingPairRecording snapshotWindow = new FrameTimingPairRecording {
                        status = "RECORDING", role = role, scenario = "FullRunPostBossIdle",
                        firstFrame = pairFrameTimingFirstFrame, lastFrame = pairFrameTimingFirstFrame + snapshotFrames - 1,
                        frames = snapshotFrames, productAcceptance = false,
                        startTicks = System.Diagnostics.Stopwatch.GetTimestamp()
                    };
                    File.WriteAllText(Path.Combine(output, "fullrun-heap-start.json"),
                        JsonUtility.ToJson(ReadFrameTimingPairState(), true));
                    File.WriteAllText(Path.Combine(output, "fullrun-heap-window.json"), JsonUtility.ToJson(snapshotWindow, true));
                    Log("FULLRUN-HEAP window-start floor=" + floor + " scene=" + fullRunStage.scene
                        + " phase=post-boss-before-ending frames=" + snapshotFrames);
                    RealPlayNativeGc.Begin();
                    while (Time.frameCount <= snapshotWindow.lastFrame) yield return null;
                    snapshotWindow.endTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                    snapshotWindow.status = "RECORDED";
                    File.WriteAllText(Path.Combine(output, "fullrun-heap-end.json"),
                        JsonUtility.ToJson(ReadFrameTimingPairState(), true));
                    File.WriteAllText(Path.Combine(output, "fullrun-heap-window.json"), JsonUtility.ToJson(snapshotWindow, true));
                    RealPlayNativeGc.Close();
                    FlushFrameTimingBuffer();
                    File.WriteAllText(Path.Combine(output, "fullrun-heap-after-snapshot.json"),
                        JsonUtility.ToJson(ReadFrameTimingPairState(), true));
                    Log("FULLRUN-HEAP snapshot-returned floor=" + floor + " scene=" + fullRunStage.scene);
                    yield return Barrier("fullrun-heap-snapshot-complete");
                }
                yield return RunFullRunEnding(boss);
            }
            if (floor < floorCount)
            {
                bool secretDeparture = FullRunMode && fullRunStage.departure != "elevator";
                if (secretDeparture)
                {
                    if (fullRunStage.departure == "sewer") yield return DepartFullRunSewer(boss, floor, step);
                    else if (fullRunStage.departure == "abbey") yield return DepartFullRunAbbey(boss, floor, step);
                    else throw new InvalidOperationException("Unknown native departure " + fullRunStage.departure);
                }
                else
                {
                if (FullRunMode && FullRunRouteName == "Abbey" && fullRunStage.scene == "tt_sewer")
                {
                    // Record actual boss egress before collecting the damage-sensitive crest.
                    List<RoomHandler> exitRoute = CombatRoute(boss, data.Exit);
                    Check(exitRoute.Count > 0, "FULLRUN sewer boss has a native exit route");
                    yield return WalkFullRunBossExitRoute(boss, new List<RoomHandler> { exitRoute[0] }, floor, step);
                    fullRunBranchSteps = step + 1;
                    yield return CollectFullRunCrest(floor);
                    yield return WalkFullRunBranch(data.Exit, floor, false);
                }
                else
                {
                if (FullRunMode)
                    yield return WalkFullRunBossExitRoute(boss, CombatRoute(boss, data.Exit), floor, step);
                else
                {
                    combatRouteStep = step;
                    yield return WalkCombatRoute(CombatRoute(boss, data.Exit), data.Exit, null, floor, null);
                    step = combatRouteStep;
                }
                }
                ElevatorDepartureController elevator = null;
                foreach (ElevatorDepartureController candidate in UnityEngine.Object.FindObjectsOfType<ElevatorDepartureController>())
                    if (candidate.spawnTransform != null) { elevator = candidate; break; }
                Check(elevator != null, "COMBAT native departure elevator exists");
                if (FullRunMode) yield return FullRunBoardElevator(elevator, floor);
                else
                {
                Vector2 boarding = (Vector2)elevator.spawnTransform.position + Vector2.right * (role == "A" ? -0.3f : 0.3f);
                float until = Time.realtimeSinceStartup + 35f;
                while (Vector2.Distance(combatPlayer.CenterPosition, boarding) > 0.5f)
                {
                    if (Time.realtimeSinceStartup > until) throw new TimeoutException("Combat elevator boarding on foot");
                    CombatTick("board-elevator", boarding); yield return null;
                }
                combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;
                }
                }
                yield return Wait("COMBAT native departure actually changes floor", delegate {
                    return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") > floor;
                }, 90f);
                combatTransitions++;
            }
        }
        finally { ReleaseCombatInput(); }
    }
    private string RecordCombatEvidence(string result)
    {
        if (!NativeCombatMode) return result;
        if (FullRunMode) ClearFullRunPedestalObservation();
        ReleaseCombatInput();
        if (combatTrace != null) { combatTrace.Dispose(); combatTrace = null; }
        // The floor-progression entry publishes its own per-floor receipt and pass/fail verdict;
        // the two-floor combat counters below are not its acceptance criteria.
        if (FloorProgressionMode) return result;
        int expectedFloors = FullRunMode ? FullRunStages(FullRunRouteName).Length : 2;
        bool routePassed = !FullRunMode || FinishFullRunStages();
        bool bossExitsPassed = !FullRunMode || (FullRunBossRush
            ? FinishFullRunBossRush() : FinishFullRunBossExits(expectedFloors));
        bool fireplaceComplete = false;
        bool fireplacePassed = !FullRunMode || FullRunRouteName != "Abbey" || FinishFullRunFireplace(out fireplaceComplete);
        bool pedestalComplete = false;
        bool pedestalPassed = !FullRunMode || FinishFullRunPedestals(out pedestalComplete);
        bool coopComplete = false;
        bool coopPassed = !FullRunMode || FinishFullRunCoop(out coopComplete);
        bool observation = combatObservationSeconds > 0;
        bool pass = result == "PASS real play" && (observation ? combatObservationPassed : combatFloors == expectedFloors
            && (FullRunBossRush ? bossExitsPassed : combatBossRooms == expectedFloors)
            && combatTransitions == expectedFloors - 1 && combatShots > 0 && combatHits > 0 && combatMoved > 5
            && bossExitsPassed && fireplacePassed && routePassed && pedestalPassed && coopPassed
            && (!FullRunMode || ((FullRunBossRush ? fullRunRushSettlement : fullRunVictory && fullRunEndingEntered)
                && fullRunEnhancements == 1 && fullRunGunVerified)));
        File.WriteAllText(Path.Combine(output, "combat-result.json"), "{\"passed\":" + (pass ? "true" : "false")
            + ",\"floors\":" + combatFloors + ",\"bossRooms\":" + combatBossRooms + ",\"nativeTransitions\":" + combatTransitions
            + ",\"clearedCombatRooms\":" + combatClears + ",\"shots\":" + combatShots + ",\"contacts\":" + combatHits
            + ",\"reloads\":" + combatReloads + ",\"avoidances\":" + combatAvoidances
            + ",\"enemyShots\":" + combatEnemyShots + ",\"nativeDeaths\":" + combatDeaths + ",\"rolls\":" + combatRolls
            + ",\"moved\":" + combatMoved.ToString("F2", CultureInfo.InvariantCulture) + ",\"godMode\":false,\"fixtureWarps\":0,\"directFloorLoads\":0"
            + ",\"fullRun\":" + (FullRunMode ? "true" : "false") + ",\"nativeVictory\":" + (fullRunNativeVictory ? "true" : "false")
            + ",\"nativeBossEgressPassed\":" + (FullRunMode && bossExitsPassed ? "true" : "false")
            + ",\"fireplaceRouteComplete\":" + (FullRunMode && fireplaceComplete ? "true" : "false")
            + ",\"pedestalCoverageComplete\":" + (FullRunMode && pedestalComplete ? "true" : "false")
            + ",\"coopCoverageComplete\":" + (FullRunMode && coopComplete ? "true" : "false")
            + ",\"route\":\"" + (FullRunMode ? FullRunRouteName : "Combat") + "\""
            + ",\"routeStagesPassed\":" + (FullRunMode && routePassed ? "true" : "false")
            + ",\"chestSettlementVictory\":" + (fullRunVictory ? "true" : "false")
            + ",\"bossRushSettlementVictory\":" + (fullRunRushSettlement ? "true" : "false")
            + ",\"bossRushCoveragePassed\":" + (FullRunBossRush && bossExitsPassed ? "true" : "false")
            + ",\"endingEntered\":" + (fullRunEndingEntered ? "true" : "false")
            + ",\"enhancementApplications\":" + fullRunEnhancements + ",\"testGunId\":" + fullRunGunId
            + ",\"nativeGunVerified\":" + (fullRunGunVerified ? "true" : "false")
            + (observation ? ",\"observationSeconds\":" + combatObservationSeconds
                + ",\"observationElapsedSeconds\":" + combatObservationElapsed.ToString("R", CultureInfo.InvariantCulture)
                + ",\"observationFloor\":" + combatObservationFloor
                + ",\"observationRoomEntered\":" + (combatObservationStart >= 0f ? "true" : "false") : "") + "}");
        RestoreFullRunBindings();
        if (!pass) return (observation ? "FAIL combat observation incomplete; " : "FAIL combat progression incomplete; ") + result;
        return observation ? "RECORDED combat observation" : result;
    }
}
