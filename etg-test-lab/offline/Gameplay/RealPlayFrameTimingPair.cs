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
    private bool frameTimingPair, lightRecording;
    private bool pairCombat, pairBoss;
    private int pairFrameRate, pairFloor;
    private RoomHandler pairCombatRoom;
    private readonly List<AIActor> pairCombatActors = new List<AIActor>();
    private IDictionary pairCombatProjectiles;
    private PairCombatSample[] pairCombatSamples;
    private int pairCombatFirstFrame;
    private bool pairFrameTimingBuffered;
    private FrameTimingSample[] pairFrameTimingSamples;
    private int pairFrameTimingFirstFrame, pairFrameTimingCount, pairFrameTimingFlushedCount;
    private static readonly string pairPathDiagnosticRoom = Environment.GetEnvironmentVariable("ETGM_PAIR_PATH_DIAG_ROOM");
    private bool pairPathDiagnosticWritten;
    private static readonly bool pairMiddleRoll = Environment.GetEnvironmentVariable("ETGM_PAIR_MIDDLE_ROLL") == "1";
    private static readonly bool pairMiddlePhysics = Environment.GetEnvironmentVariable("ETGM_PAIR_MIDDLE_PHYSICS") == "1";
    private static readonly bool pairMiddleClearance = Environment.GetEnvironmentVariable("ETGM_PAIR_MIDDLE_CLEARANCE") == "1";

    private IEnumerator WalkPairMiddlePlatforms(float deadline)
    {
        RoomHandler room = combatPlayer.CurrentRoom;
        Vector2 origin = room.area.basePosition.ToVector2();
        CombatWalkDisarm();
        CombatTrigger(false);
        foreach (Vector2 offset in new Vector2[] { new Vector2(4.75f, 9.5f), new Vector2(10.75f, 9.5f) })
        {
            Vector2 launch = origin + offset;
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
            float nextClearanceLog = 0f;
            while (true)
            {
                while (Vector2.Distance(combatPlayer.CenterPosition, launch) > .12f)
                {
                    if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("pair middle platform launch walk");
                    CombatMoveTo(launch, .12f);
                    yield return null;
                }
                combatPlayer.usingForcedInput = false;
                combatPlayer.forcedInput = Vector2.zero;
                while (combatPlayer.IsInputOverridden || combatPlayer.IsDodgeRolling || combatPlayer.IsFalling
                    || !combatPlayer.healthHaver.IsVulnerable)
                {
                    if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("pair middle platform native roll readiness");
                    yield return null;
                }
                if (!pairMiddleClearance) break;
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("pair middle platform launch clearance");
                if (Vector2.Distance(combatPlayer.CenterPosition, launch) > .12f) continue;
                bool carrying = false;
                foreach (MovingPlatform platform in UnityEngine.Object.FindObjectsOfType<MovingPlatform>())
                    if (platform.specRigidbody != null && platform.specRigidbody.CarriedRigidbodies != null
                        && platform.specRigidbody.CarriedRigidbodies.Contains(combatPlayer.specRigidbody)) carrying = true;
                Vector2 here = combatPlayer.CenterPosition;
                Vector2 rollEnd = here + Vector2.right * combatPlayer.rollStats.GetModifiedDistance(combatPlayer);
                if (!carrying && FullRunRollPlatformsClear(here, rollEnd)) break;
                if (Time.realtimeSinceStartup >= nextClearanceLog)
                {
                    nextClearanceLog = Time.realtimeSinceStartup + 1f;
                    Log("PAIR-MIDDLE-CLEARANCE here=" + here + " rollEnd=" + rollEnd + " carrying=" + carrying
                        + " rejection=" + (carrying ? "actual-carrier" : fullRunRollRejection));
                }
                yield return null;
            }
            Vector2 start = combatPlayer.CenterPosition;
            string reachSource;
            float reach = CombatRollCrossReach(out reachSource);
            Vector2 expected;
            float gap;
            Check(CombatRollCrossProbe(start, start + Vector2.right * 8f, Vector2.right, reach, out expected, out gap),
                "pair middle platform original roll terrain admission");
            Check(combatPlayer.ForceStartDodgeRoll(Vector2.right), "pair middle platform native roll started");
            Log("PAIR-MIDDLE-ROLL start=" + start.ToString("F4") + " expectedAirEnd=" + expected.ToString("F4")
                + " reach=" + reach.ToString("R", CultureInfo.InvariantCulture) + " source=" + reachSource + " gap=" + gap
                + " totalDistance=" + combatPlayer.rollStats.GetModifiedDistance(combatPlayer));
            float nextRollTrace = 0f;
            SpeculativeRigidbody rollBody = combatPlayer.specRigidbody;
            Harmony physicsHooks = null;
            if (pairMiddlePhysics)
            {
                fullRunRollObservedBody = rollBody;
                fullRunRollPhysicsRows = 0;
                fullRunRollPositionWrites = 0;
                fullRunRollCarrierWrites = 0;
                fullRunRollKnockbacks = 0;
                fullRunRollRestrictions = 0;
                fullRunRollCollisions = 0;
                fullRunRollPreviousPost = rollBody.Position.UnitPosition;
                physicsHooks = new Harmony("com.local.etg.realplay.pair.middle.physics");
                physicsHooks.Patch(AccessTools.PropertySetter(typeof(SpeculativeRigidbody), "Position"),
                    prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunPositionWrite"));
                foreach (string method in new string[] { "RollPitMovementRestrictor", "CameraBoundsMovementRestrictor" })
                    physicsHooks.Patch(AccessTools.Method(typeof(PlayerController), method),
                        prefix: new HarmonyMethod(typeof(RealPlayProbe), "BeforeFullRunRestriction"),
                        postfix: new HarmonyMethod(typeof(RealPlayProbe), "AfterFullRunRestriction"));
                physicsHooks.Patch(AccessTools.Method(typeof(KnockbackDoer), "ApplyKnockback",
                    new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(bool) }),
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunKnockback"));
                physicsHooks.Patch(AccessTools.Method(typeof(KnockbackDoer), "ApplyKnockback",
                    new Type[] { typeof(Vector2), typeof(float), typeof(AnimationCurve), typeof(float), typeof(bool) }),
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunKnockback"));
                rollBody.OnPreMovement += ObserveFullRunPreMovement;
                rollBody.OnPostRigidbodyMovement += ObserveFullRunPostMovement;
                rollBody.OnCollision += ObserveFullRunRollCollision;
                Log("PAIR-MIDDLE-PHYSICS primary=" + rollBody.PrimaryPixelCollider.UnitBottomLeft
                    + "->" + rollBody.PrimaryPixelCollider.UnitTopRight + " health=" + combatPlayer.healthHaver.GetCurrentHealth()
                    + " lockedDirection=" + Member<Vector2>(combatPlayer, "lockedDodgeRollDirection"));
            }
            try
            {
                do
                {
                    if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("pair middle platform native roll finish");
                    if (Time.realtimeSinceStartup >= nextRollTrace)
                    {
                        nextRollTrace = Time.realtimeSinceStartup + .05f;
                        Log("PAIR-MIDDLE-ROLL trace frame=" + Time.frameCount + " center=" + combatPlayer.CenterPosition.ToString("F4")
                            + " body=" + rollBody.Position.UnitPosition.ToString("F4")
                            + " velocity=" + rollBody.Velocity.ToString("F4")
                            + " rolling=" + combatPlayer.IsDodgeRolling + " state=" + combatPlayer.CurrentRollState
                            + " timer=" + Member<float>(combatPlayer, "m_dodgeRollTimer") + " falling=" + combatPlayer.IsFalling
                            + " forced=" + combatPlayer.usingForcedInput + "/" + combatPlayer.forcedInput.ToString("F4")
                            + (pairMiddlePhysics ? " knockback=" + combatPlayer.knockbackComponent.ToString("F4")
                                + " immutable=" + combatPlayer.immutableKnockbackComponent.ToString("F4")
                                + " impartedVelocity=" + combatPlayer.ImpartedVelocity.ToString("F4")
                                + " impartedPixels=" + rollBody.ImpartedPixelsToMove : ""));
                    }
                    yield return null;
                } while (combatPlayer.IsDodgeRolling || combatPlayer.CurrentRollState != PlayerController.DodgeRollState.None);
            }
            finally
            {
                if (pairMiddlePhysics)
                {
                    fullRunRollObservedBody = null;
                    rollBody.OnPreMovement -= ObserveFullRunPreMovement;
                    rollBody.OnPostRigidbodyMovement -= ObserveFullRunPostMovement;
                    rollBody.OnCollision -= ObserveFullRunRollCollision;
                    physicsHooks.UnpatchSelf();
                }
            }
            Vector2 landed = combatPlayer.CenterPosition;
            IntVector2 cell = landed.ToIntVector2(VectorConversions.Floor);
            DungeonData data = GameManager.Instance.Dungeon.data;
            bool standable = CombatWalkStandable(data, cell.x, cell.y);
            Log("PAIR-MIDDLE-ROLL landed=" + landed.ToString("F4") + " floorCell=" + cell
                + " cellType=" + (data.CheckInBoundsAndValid(cell) ? data[cell].type.ToString() : "outside")
                + " standable=" + standable + " falling=" + combatPlayer.IsFalling
                + " rolling=" + combatPlayer.IsDodgeRolling + " state=" + combatPlayer.CurrentRollState
                + " timer=" + Member<float>(combatPlayer, "m_dodgeRollTimer")
                + " velocity=" + combatPlayer.specRigidbody.Velocity.ToString("F4") + " normalDamage=true");
            Check(!combatPlayer.IsFalling && standable,
                "pair middle platform actual floor landing");
        }
        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
    }

    private void RecordPairPathDiagnostic()
    {
        if (pairPathDiagnosticWritten || pairPathDiagnosticRoom == null || !combatWalkStallHeld
            || combatPlayer.CurrentRoom.GetRoomName() != pairPathDiagnosticRoom) return;
        pairPathDiagnosticWritten = true;
        Vector2 here = combatPlayer.CenterPosition;
        Vector2 aim = combatWalkSegmentReady ? combatWalkSegment
            : combatPathAt < combatPath.Count ? combatPath[combatPathAt] : combatFightGoal;
        string reachSource;
        float reach = CombatRollCrossReach(out reachSource);
        DungeonData data = GameManager.Instance.Dungeon.data;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "pair-path-diagnostic.tsv")))
        {
            writer.WriteLine("kind\tvalues");
            writer.WriteLine("sample\tframe=" + Time.frameCount + " seconds=" + Time.realtimeSinceStartup.ToString("R", CultureInfo.InvariantCulture)
                + " room=" + pairPathDiagnosticRoom + " here=" + here.ToString("F4") + " goal=" + combatFightGoal.ToString("F4")
                + " aim=" + aim.ToString("F4") + " path=" + combatPathAt + "/" + combatPath.Count
                + " reaches=" + combatPathReachesGoal + " ladder=" + combatWalkLevel + " attempts=" + combatRollCrossAttempts
                + " pending=" + combatRollCrossPending + " intervalRemaining=" + (combatRollCrossAt - Time.realtimeSinceStartup).ToString("R", CultureInfo.InvariantCulture)
                + " armed=" + combatWalkArmed + " rolling=" + combatPlayer.IsDodgeRolling + " rollState=" + combatPlayer.CurrentRollState
                + " overridden=" + combatPlayer.IsInputOverridden + " falling=" + combatPlayer.IsFalling
                + " dead=" + combatPlayer.healthHaver.IsDead + " vulnerable=" + combatPlayer.healthHaver.IsVulnerable
                + " reach=" + reach.ToString("R", CultureInfo.InvariantCulture) + " reachSource=" + reachSource);
            writer.WriteLine("scope\tone pre-window stall sample; candidate probes are read-only and do not prove a roll attempt or historical refusal");
            for (int index = 0; index < combatPath.Count; index++)
                writer.WriteLine("path\tindex=" + index + " point=" + combatPath[index].ToString("F4"));
            float[] angles = { 0f, 22.5f, -22.5f, 45f, -45f };
            Vector2 direct = (aim - here).normalized;
            foreach (float angle in angles)
            {
                Vector2 direction = CombatWalkRotate(direct, angle);
                Vector2 landing;
                float gap;
                bool accepted = CombatRollCrossProbe(here, aim, direction, reach, out landing, out gap);
                writer.WriteLine("rollCandidate\tangle=" + angle + " direction=" + direction.ToString("F4")
                    + " accepted=" + accepted + " landing=" + landing.ToString("F4") + " gap=" + gap.ToString("R", CultureInfo.InvariantCulture));
            }
            RoomHandler room = combatPlayer.CurrentRoom;
            for (int y = room.area.basePosition.y - 1; y <= room.area.basePosition.y + room.area.dimensions.y; y++)
                for (int x = room.area.basePosition.x - 1; x <= room.area.basePosition.x + room.area.dimensions.x; x++)
                {
                    if (!data.CheckInBoundsAndValid(x, y)) continue;
                    IntVector2 cell = new IntVector2(x, y);
                    writer.WriteLine("cell\tx=" + x + " y=" + y + " type=" + data[x, y].type + " topWall=" + data.isTopWall(x, y)
                        + " occupied=" + data[x, y].isOccupied + " parent=" + CombatRoomName(data[x, y].parentRoom)
                        + " nativeFloor=" + Pathfinding.Pathfinder.Instance.IsPassable(cell, new IntVector2(1, 1), CellTypes.FLOOR, false)
                        + " nativeFloorOccupied=" + Pathfinding.Pathfinder.Instance.IsPassable(cell, new IntVector2(1, 1), CellTypes.FLOOR, true)
                        + " fixture=" + FullRunCellAllowed(cell) + " validator=" + CombatCellAllowed(cell));
                }
            foreach (FullRunObstacle obstacle in fullRunObstacles.Values)
            {
                if (obstacle.body == null || obstacle.collider == null) continue;
                writer.WriteLine("obstacle\tbody=" + obstacle.body.name + " layer=" + obstacle.collider.CollisionLayer
                    + " min=" + obstacle.collider.UnitBottomLeft.ToString("F4") + " max=" + obstacle.collider.UnitTopRight.ToString("F4")
                    + " playerMin=" + obstacle.playerMin.ToString("F4") + " playerMax=" + obstacle.playerMax.ToString("F4")
                    + " enabled=" + obstacle.body.enabled + "/" + obstacle.collider.Enabled + " active=" + obstacle.body.gameObject.activeInHierarchy
                    + " collides=" + obstacle.body.CollideWithOthers + " trigger=" + obstacle.collider.IsTrigger);
            }
        }
        CaptureProbeScreenshot(Path.Combine(output, "pair-path-diagnostic.png"));
    }

    private struct FrameTimingSample
    {
        public float seconds;
        public double deltaMs;
        public DateTimeOffset wallClock;
        public int frame, gc0, gc1, gc2;
        public bool loading;
        public long heapBytes, heapSizeBytes;
    }

    private void ConfigureFrameTimingPair()
    {
        pairCombat = Arg("-etgm-pair-scenario") == "Combat";
        pairBoss = Arg("-etgm-pair-scenario") == "Boss";
        pairCombat |= pairBoss;
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        pairFrameRate = int.Parse(Arg("-etgm-pair-fps"), CultureInfo.InvariantCulture);
        pairFloor = int.Parse(Arg("-etgm-pair-floor") ?? "1", CultureInfo.InvariantCulture);
        Application.targetFrameRate = pairFrameRate;
    }

    [Serializable]
    private sealed class FrameTimingPairState
    {
        public bool isClient, sessionStarted, loading, foyer, inputOverridden;
        public int frame, floor, targetFrameRate, vSyncCount;
        public string scene, room, character, observedUtc;
        public float playerX, playerY, playerZ, cameraX, cameraY, cameraZ, health, cameraSize;
    }

    [Serializable]
    private sealed class FrameTimingPairRecording
    {
        public string status, role, scenario;
        public int firstFrame, lastFrame, frames;
        public bool productAcceptance;
        public long startTicks, endTicks;
    }

    [Serializable]
    private sealed class PairCombatRoom
    {
        public string name;
        public int baseX, baseY;
    }

    private struct PairCombatSample
    {
        public int frame, actors, nativeAi, projectileStates, bosses, nativeBossAi;
        public int bossPresent, bossGone, bossActive, bossLiving, bossInRoom, bossInstance;
        public bool isClient, sessionStarted, loading, sameRoom, inputOverridden, dead, ghost;
        public float health;
    }

    private void RecordPairCombatSample()
    {
        if (pairCombatSamples == null) return;
        int index = Time.frameCount - pairCombatFirstFrame;
        if (index < 0 || index >= pairCombatSamples.Length) return;
        GameManager manager = GameManager.Instance;
        PlayerController player = manager.PrimaryPlayer;
        PairCombatSample sample = new PairCombatSample {
            frame = Time.frameCount, isClient = passiveClientState(), sessionStarted = Field<bool>("sessionStarted"),
            loading = manager.IsLoadingLevel, sameRoom = player.CurrentRoom == pairCombatRoom,
            inputOverridden = player.IsInputOverridden, dead = player.healthHaver.IsDead,
            ghost = player.IsGhost, health = player.healthHaver.GetCurrentHealth(), projectileStates = pairCombatProjectiles.Count
        };
        foreach (AIActor actor in pairCombatActors)
        {
            if (actor == null || actor.healthHaver == null) continue;
            bool inRoom = actor.ParentRoom == pairCombatRoom || manager.Dungeon.data.GetAbsoluteRoomFromPosition(
                actor.CenterPosition.ToIntVector2(VectorConversions.Floor)) == pairCombatRoom;
            if (pairBoss && actor.healthHaver.IsBoss)
            {
                sample.bossPresent++;
                sample.bossInstance = sample.bossPresent == 1 ? actor.GetInstanceID() : 0;
                if (actor.IsGone) sample.bossGone++;
                if (actor.gameObject.activeInHierarchy) sample.bossActive++;
                if (!actor.healthHaver.IsDead) sample.bossLiving++;
                if (inRoom) sample.bossInRoom++;
            }
            if (actor.gameObject.activeInHierarchy && !actor.healthHaver.IsDead && !actor.IsGone && inRoom)
            {
                sample.actors++;
                if (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled) sample.nativeAi++;
                if (actor.healthHaver.IsBoss)
                {
                    sample.bosses++;
                    if (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled) sample.nativeBossAi++;
                }
            }
        }
        pairCombatSamples[index] = sample;
    }

    private IEnumerator EnterPairCombatRoom()
    {
        string floorSuffix = pairFloor == 1 ? "" : "-f" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
        string selectionPath = Path.Combine(root, "pair-combat-room" + floorSuffix + ".json");
        pairCombatRoom = null;
        pairCombatActors.Clear();
        if (role == "A")
        {
            Queue<RoomHandler> pending = new Queue<RoomHandler>();
            HashSet<RoomHandler> visited = new HashSet<RoomHandler>();
            RoomHandler entrance = GameManager.Instance.PrimaryPlayer.CurrentRoom;
            pending.Enqueue(entrance);
            visited.Add(entrance);
            while (pending.Count > 0 && pairCombatRoom == null)
            {
                RoomHandler candidate = pending.Dequeue();
                if (pairBoss ? candidate.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                    && candidate.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS
                    : candidate.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL
                    && candidate.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) pairCombatRoom = candidate;
                foreach (RoomHandler next in candidate.connectedRooms)
                    if (next != null && !next.IsSecretRoom && visited.Add(next)) pending.Enqueue(next);
            }
            Check(pairCombatRoom != null, "pair natural combat room exists");
            File.WriteAllText(selectionPath, JsonUtility.ToJson(new PairCombatRoom {
                name = pairCombatRoom.GetRoomName(), baseX = pairCombatRoom.area.basePosition.x, baseY = pairCombatRoom.area.basePosition.y
            }, true));
        }
        yield return Wait("pair combat room selected", delegate { return File.Exists(selectionPath); }, 30f);
        if (role == "B")
        {
            PairCombatRoom selection = JsonUtility.FromJson<PairCombatRoom>(File.ReadAllText(selectionPath));
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
                if (room.area.basePosition.x == selection.baseX && room.area.basePosition.y == selection.baseY) pairCombatRoom = room;
            Check(pairCombatRoom != null && pairCombatRoom.GetRoomName() == selection.name, "pair actual client combat room");
        }
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        combatPlayer.specRigidbody.OnCollision += ObserveFullRunObstacle;
        if ((pairBoss || Environment.GetEnvironmentVariable("ETGM_PAIR_COMBAT_DIAGNOSTIC_HEALTH") == "1") && combatTrace == null)
        {
            combatPlayer.ownerlessStatModifiers.Add(new StatModifier {
                statToBoost = PlayerStats.StatType.Health, modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 97f });
            combatPlayer.stats.RecalculateStats(combatPlayer, false, false);
            combatPlayer.healthHaver.ApplyHealing(100f);
            Log((pairBoss ? "PAIR-BOSS" : "PAIR-COMBAT") + " health=" + combatPlayer.healthHaver.GetCurrentHealth()
                + " max=" + combatPlayer.healthHaver.GetMaxHealth() + " gun=" + combatPlayer.CurrentGun.PickupObjectId
                + " damageEnabled=" + !combatPlayer.healthHaver.PreventAllDamage);
        }
        if (pairBoss && combatTrace == null)
        {
            HarmonyLib.Harmony inputHooks = new HarmonyLib.Harmony("com.local.etg.pair.boss-input");
            inputHooks.Patch(HarmonyLib.AccessTools.Method(typeof(PlayerController), "Update"),
                postfix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "ConsumeCombatPulse"));
            combatTrace = new StreamWriter(Path.Combine(output, "pair-boss-route.tsv"));
            combatTrace.WriteLine("seconds\tfloor\tphase\troom\tx\ty\thp\tenemies\tshots\thits\tenemyShots\tdeaths\tmoved");
        }
        if (pairBoss)
        {
            combatActive = true;
            combatLastPosition = combatPlayer.CenterPosition;
            combatPlayer.PostProcessProjectile += ObserveCombatPlayerShot;
        }
        yield return WalkPairCombatRoute(CombatRoute(combatPlayer.CurrentRoom, pairCombatRoom));
        ReleaseCombatInput();
        combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;
        combatWalkArmed = false;
        yield return Barrier("pair-combat-room" + floorSuffix);
        yield return Wait("pair materialized product combat actors", delegate {
            pairCombatActors.Clear();
            foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
            {
                AIActor actor = Member<AIActor>(entry.Value, "actor");
                if (actor != null && (actor.ParentRoom == pairCombatRoom || GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor)) == pairCombatRoom) && actor.healthHaver != null
                    && !actor.healthHaver.IsDead && !actor.IsGone && actor.gameObject.activeInHierarchy
                    && actor.CompanionOwner == null && actor.GetComponent<CompanionController>() == null) pairCombatActors.Add(actor);
            }
            return pairCombatActors.Count > 0;
        }, 15f);
        pairCombatProjectiles = StateField<IDictionary>("projectilesState",
            role == "A" ? "hostProjectiles" : "remoteProjectiles");
        if (pairBoss)
        {
            yield return Wait("pair native boss attacking", delegate {
                bool liveBoss = false;
                foreach (AIActor actor in pairCombatActors)
                    if (actor != null && actor.healthHaver.IsBoss && !actor.healthHaver.IsDead
                        && !actor.IsGone && actor.gameObject.activeInHierarchy) liveBoss = true;
                return liveBoss && !GameManager.IsBossIntro && !combatPlayer.IsInputOverridden && pairCombatProjectiles.Count > 0;
            }, 60f);
            foreach (AIActor actor in pairCombatActors)
                Log("PAIR-BOSS actor=" + actor.EnemyGuid + " name=" + actor.name + " boss=" + actor.healthHaver.IsBoss
                    + " nativeAi=" + (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled)
                    + " room=" + pairCombatRoom.GetRoomName());
        }
        yield return Barrier("pair-combat-load-ready" + floorSuffix);
        CaptureProbeScreenshot(Path.Combine(output, "pair-combat-start" + floorSuffix + ".png"));
        yield return DrainProbeCaptures();
        yield return Barrier("pair-combat-capture-complete" + floorSuffix);
    }

    private IEnumerator WalkPairCombatRoute(List<RoomHandler> route)
    {
        foreach (RoomHandler room in route)
        {
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
            combatProgressAt = Time.realtimeSinceStartup; combatAvoidUntil = 0f;
            CombatWalkArm(room);
            Vector2 goal = CombatRoomGoal(room, room.area.UnitCenter);
            float deadline = Time.realtimeSinceStartup + 60f;
            while (combatPlayer.CurrentRoom != room || ((!pairBoss || room == pairCombatRoom)
                && Vector2.Distance(combatPlayer.CenterPosition, goal) > 1f))
            {
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("pair natural combat room walk " + room.GetRoomName());
                if (combatPlayer.healthHaver.IsDead || combatPlayer.IsGhost)
                    throw new InvalidOperationException("pair downed during native combat walk");
                if (pairMiddleRoll && combatPlayer.CurrentRoom.GetRoomName() == "Gungeon_Joe_Trap_004"
                    && combatPlayer.CenterPosition.x < combatPlayer.CurrentRoom.area.basePosition.x + 5f)
                {
                    yield return WalkPairMiddlePlatforms(deadline);
                    CombatWalkArm(room);
                }
                if (pairBoss && room != pairCombatRoom) CombatTick("pair-boss-route", goal);
                else
                {
                    Vector2 walkGoal = pairBoss ? FullRunBossWalkGoal(room, goal) : goal;
                    if (pairBoss && (combatPlayer.IsInputOverridden || Vector2.Distance(walkGoal, combatPlayer.CenterPosition) < .05f))
                    {
                        combatPlayer.usingForcedInput = false;
                        combatPlayer.forcedInput = Vector2.zero;
                        combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
                    }
                    else CombatMoveTo(walkGoal);
                }
                RecordPairPathDiagnostic();
                yield return null;
            }
            if (pairBoss && room != pairCombatRoom)
            {
                CombatWalkDisarm();
                float fightDeadline = Time.realtimeSinceStartup + 180f;
                while (room.IsSealed || CombatEnemies(room).Count > 0)
                {
                    if (Time.realtimeSinceStartup >= fightDeadline)
                        throw new TimeoutException("pair natural route room clear " + room.GetRoomName());
                    CombatTick("pair-boss-route-fight", goal);
                    yield return null;
                }
                CombatTrigger(false);
                combatPlayer.forceAimPoint = null;
            }
        }
    }

    private FrameTimingPairState ReadFrameTimingPairState()
    {
        GameManager manager = GameManager.Instance;
        PlayerController player = manager.PrimaryPlayer;
        Camera camera = manager.MainCameraController.Camera;
        return new FrameTimingPairState {
            isClient = passiveClientState(), sessionStarted = Field<bool>("sessionStarted"),
            loading = manager.IsLoadingLevel, foyer = manager.IsFoyer, inputOverridden = player.IsInputOverridden,
            frame = Time.frameCount, floor = Field<int>(role == "A" ? "hostFloorCounter" : "myFloor"),
            targetFrameRate = Application.targetFrameRate, vSyncCount = QualitySettings.vSyncCount,
            scene = manager.GetLastLoadedLevelDefinition().dungeonSceneName, room = player.CurrentRoom.GetRoomName(),
            character = player.characterIdentity.ToString(), observedUtc = DateTime.UtcNow.ToString("o"),
            playerX = player.transform.position.x, playerY = player.transform.position.y, playerZ = player.transform.position.z,
            cameraX = camera.transform.position.x, cameraY = camera.transform.position.y, cameraZ = camera.transform.position.z,
            health = player.healthHaver.GetCurrentHealth(), cameraSize = camera.orthographicSize
        };
    }

    private IEnumerator RunFrameTimingPair()
    {
        GraphicsEvidence graphics = new GraphicsEvidence {
            requested = Arg("-etgm-graphics-threading") ?? "default", backendRequested = Arg("-etgm-graphics-backend") ?? "native",
            multithreaded = SystemInfo.graphicsMultiThreaded, deviceType = SystemInfo.graphicsDeviceType.ToString(),
            deviceName = SystemInfo.graphicsDeviceName, deviceVersion = SystemInfo.graphicsDeviceVersion, unityVersion = Application.unityVersion
        };
        File.WriteAllText(Path.Combine(output, "graphics-runtime.json"), JsonUtility.ToJson(graphics, true));
        yield return Wait("pair native main menu", delegate {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return Wait("pair native selector", delegate {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 30f);
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == "PlayerRogue" && !flag.IsAlternateCostume && flag.CanBeSelected()) { selected = flag; break; }
        Check(selected != null, "pair native Rogue selectable");
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return Wait("pair native player", delegate {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 30f);
        yield return Barrier("selected");
        yield return Wait("pair actual two-player foyer", delegate {
            return Field<byte>("lobbyFoyerMask") == 3 && Field<byte>("lobbyMembers") == 3;
        }, 45f);
        Check(passiveClientState() == (role == "B"), "pair actual client role");
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(int.Parse(Arg("-etgm-real-seed"), CultureInfo.InvariantCulture));
        FoyerGungeonDoor door = Field<FoyerGungeonDoor>("foyerPartyDoor");
        Check(door != null && door.specRigidbody != null, "pair native entrance registered");
        Vector2 entrance = door.specRigidbody.UnitCenter + Vector2.down * 1.5f + Vector2.right * (role == "A" ? -0.3f : 0.3f);
        combatPlayer = GameManager.Instance.PrimaryPlayer;
        combatPlayer.specRigidbody.OnCollision += ObserveFullRunObstacle;
        float until = Time.realtimeSinceStartup + 60f;
        while (GameManager.Instance.IsFoyer)
        {
            if (Time.realtimeSinceStartup >= until) throw new TimeoutException("pair native entrance walk");
            CombatMoveTo(entrance);
            yield return null;
        }
        combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;
        ReleaseCombatInput();
        yield return Wait("pair native floor one", delegate {
            GameManager manager = GameManager.Instance;
            return Field<bool>("sessionStarted") && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == 1
                && !manager.IsFoyer && !manager.IsLoadingLevel && manager.PrimaryPlayer != null
                && manager.PrimaryPlayer.CurrentRoom != null && !manager.PrimaryPlayer.IsInputOverridden && !manager.PrimaryPlayer.IsFalling
                && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                && (role == "A" ? Field<int>("hostGenAuthorityFloor") == 1 : Field<int>("lastFollowedFloor") == 1);
        }, 150f, delegate { return FloorWaitDetail(1); });
        string routeGunId = Environment.GetEnvironmentVariable("ETGM_PAIR_ROUTE_GUN_ID");
        if (pairBoss && routeGunId != null)
        {
            int id = int.Parse(routeGunId, CultureInfo.InvariantCulture);
            Gun prefab = PickupObjectDatabase.GetById(id) as Gun;
            Check(prefab != null, "pair route gun exists id=" + id);
            combatPlayer = GameManager.Instance.PrimaryPlayer;
            Gun starter = combatPlayer.CurrentGun;
            Projectile starterProjectile = starter.DefaultModule.projectiles[0];
            Log("PAIR-ROUTE-GUN starter=" + starter.PickupObjectId + " damage=" + starterProjectile.baseData.damage
                + " cooldown=" + starter.DefaultModule.cooldownTime + " range=" + starterProjectile.baseData.range);
            Gun acquired = combatPlayer.inventory.AddGunToInventory(prefab, true);
            Check(acquired != null && combatPlayer.CurrentGun == acquired, "pair native route gun equipped");
            Projectile projectile = acquired.DefaultModule.projectiles[0];
            Log("PAIR-ROUTE-GUN id=" + acquired.PickupObjectId + " name=" + acquired.name
                + " style=" + acquired.DefaultModule.shootStyle + " damage=" + projectile.baseData.damage
                + " cooldown=" + acquired.DefaultModule.cooldownTime + " range=" + projectile.baseData.range
                + " ammo=" + acquired.CurrentAmmo + " infinite=" + acquired.InfiniteAmmo
                + " phase=pre-window-native-combat");
        }
        yield return Barrier("pair-floor-one");
        CaptureProbeScreenshot(Path.Combine(output, "pair-floor-one.png"));
        yield return DrainProbeCaptures();
        yield return Barrier("pair-capture-complete");
        for (int floor = 1; floor < pairFloor; floor++)
        {
            yield return EnterPairCombatRoom();
            combatActive = true;
            combatPlayer.PostProcessProjectile += ObserveCombatPlayerShot;
            float fightDeadline = Time.realtimeSinceStartup + 240f;
            while (pairCombatRoom.IsSealed || CombatEnemies(pairCombatRoom).Count > 0 || GameManager.IsBossIntro)
            {
                if (Time.realtimeSinceStartup >= fightDeadline) throw new TimeoutException("pair prior floor boss clear " + floor);
                CombatTick("pair-prior-floor-boss", pairCombatRoom.area.UnitCenter);
                yield return null;
            }
            CombatTrigger(false);
            combatPlayer.forceAimPoint = null;
            yield return Barrier("pair-prior-floor-boss-cleared-f" + floor);
            combatPlayer.specRigidbody.OnCollision += ObserveFullRunObstacle;
            yield return WalkPairCombatRoute(CombatRoute(pairCombatRoom, GameManager.Instance.Dungeon.data.Exit));
            ElevatorDepartureController elevator = FindFloorProgressionElevator(GameManager.Instance.Dungeon.data);
            Check(elevator != null, "pair native departure elevator exists");
            yield return FullRunBoardElevator(elevator, floor);
            ReleaseCombatInput();
            combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;
            yield return Wait("pair native next floor", delegate {
                GameManager manager = GameManager.Instance;
                return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == floor + 1
                    && !manager.IsLoadingLevel && manager.PrimaryPlayer != null && manager.PrimaryPlayer.CurrentRoom != null
                    && !manager.PrimaryPlayer.IsInputOverridden && !manager.PrimaryPlayer.IsFalling
                    && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                    && (role == "A" ? Field<int>("hostGenAuthorityFloor") : Field<int>("lastFollowedFloor")) == floor + 1;
            }, 150f, delegate { return FloorWaitDetail(floor + 1); });
            combatObstacles.Clear();
            fullRunObstacles.Clear();
            yield return Barrier("pair-native-floor-f" + (floor + 1));
        }
        if (pairCombat) yield return EnterPairCombatRoom();
        if (pairBoss) { combatTrace.Dispose(); combatTrace = null; }
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = int.Parse(Arg("-etgm-pair-fps"), CultureInfo.InvariantCulture);
        int frames = int.Parse(Arg("-etgm-pair-frames"), CultureInfo.InvariantCulture);
        FrameTimingPairRecording recording = new FrameTimingPairRecording {
            status = "RECORDING", role = role, scenario = pairBoss ? "Boss" : pairCombat ? "Combat" : "Idle", firstFrame = Time.frameCount + 1, frames = frames,
            productAcceptance = false, startTicks = System.Diagnostics.Stopwatch.GetTimestamp()
        };
        recording.lastFrame = recording.firstFrame + frames - 1;
        pairFrameTimingBuffered = Environment.GetEnvironmentVariable("ETGM_PAIR_FRAME_BUFFERED") == "1";
        pairFrameTimingSamples = new FrameTimingSample[frames];
        pairFrameTimingFirstFrame = recording.firstFrame;
        Vector2[] combatGoals = new Vector2[8];
        if (pairCombat)
        {
            for (int index = 0; index < combatGoals.Length; index++)
            {
                float angle = index * Mathf.PI / 4f;
                combatGoals[index] = CombatRoomGoal(pairCombatRoom, pairCombatRoom.area.UnitCenter
                    + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 8f);
            }
            pairCombatSamples = new PairCombatSample[frames];
            pairCombatFirstFrame = recording.firstFrame;
        }
        File.WriteAllText(Path.Combine(output, "frame-timing-pair-start.json"), JsonUtility.ToJson(ReadFrameTimingPairState(), true));
        File.WriteAllText(Path.Combine(output, "frame-timing-pair.json"), JsonUtility.ToJson(recording, true));
        passiveRecorderReady = true;
        BeginSourceGap(recording.firstFrame, frames);
        RealPlayComponentNet.Begin(recording.firstFrame, frames, output, typeof(EtgMultiplayer.EtgMultiplayerPlugin));
        RealPlayTickSpans.Begin(recording.firstFrame, frames, output, typeof(EtgMultiplayer.EtgMultiplayerPlugin));
        RealPlayClientModules.Begin(recording.firstFrame, frames, output, typeof(EtgMultiplayer.EtgMultiplayerPlugin));
        RealPlayNativeGc.Begin();
        while (Time.frameCount <= recording.lastFrame)
        {
            if (pairCombat && !combatPlayer.healthHaver.IsDead && !combatPlayer.IsGhost && !combatPlayer.IsInputOverridden)
            {
                int elapsedFrames = Math.Max(0, Time.frameCount - recording.firstFrame);
                if (elapsedFrames % 120 == 0) { combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f; }
                Vector2 goal = combatGoals[(elapsedFrames / 120 + (role == "B" ? 4 : 0)) % combatGoals.Length];
                if (!combatPlayer.IsDodgeRolling) CombatMoveTo(goal);
                if (elapsedFrames % 60 == 30 && !combatPlayer.IsDodgeRolling)
                {
                    Vector2 direction = (goal - combatPlayer.CenterPosition).normalized;
                    combatPlayer.usingForcedInput = false;
                    combatPlayer.forcedInput = Vector2.zero;
                    combatPlayer.ForceStartDodgeRoll(direction);
                }
            }
            yield return null;
        }
        if (pairCombat) ReleaseCombatInput();
        RealPlayNativeGc.Close();
        RealPlayClientModules.Close();
        RealPlayTickSpans.Close();
        RealPlayComponentNet.Close();
        File.WriteAllText(Path.Combine(output, "frame-timing-pair-end.json"), JsonUtility.ToJson(ReadFrameTimingPairState(), true));
        recording.endTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        recording.status = "RECORDED";
        File.WriteAllText(Path.Combine(output, "frame-timing-pair.json"), JsonUtility.ToJson(recording, true));
        FlushFrameTimingBuffer();
        CloseSourceGap();
        if (Environment.GetEnvironmentVariable("ETGM_RECOVERY_CHALLENGE_LIFECYCLE") == "1")
            yield return RunRecoveryChallengeLifecycle();
        if (pairCombat)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "pair-combat-load.tsv")))
            {
                writer.WriteLine("frame\tisClient\tsessionStarted\tloading\tsameRoom\tinputOverridden\tdead\tghost\thealth\tinitialActorsAlive\tnativeAiEnabled\tprojectileStates"
                    + (pairBoss ? "\tbossActorsAlive\tnativeBossAiEnabled\tbossPresent\tbossGone\tbossActive\tbossLiving\tbossInRoom\tbossInstance" : ""));
                foreach (PairCombatSample sample in pairCombatSamples)
                    writer.WriteLine(sample.frame + "\t" + sample.isClient + "\t" + sample.sessionStarted + "\t" + sample.loading
                        + "\t" + sample.sameRoom + "\t" + sample.inputOverridden + "\t" + sample.dead + "\t" + sample.ghost
                        + "\t" + sample.health.ToString("R", CultureInfo.InvariantCulture) + "\t" + sample.actors
                        + "\t" + sample.nativeAi + "\t" + sample.projectileStates
                        + (pairBoss ? "\t" + sample.bosses + "\t" + sample.nativeBossAi + "\t" + sample.bossPresent
                            + "\t" + sample.bossGone + "\t" + sample.bossActive + "\t" + sample.bossLiving
                            + "\t" + sample.bossInRoom + "\t" + sample.bossInstance : ""));
            }
            CaptureProbeScreenshot(Path.Combine(output, "pair-combat-end.png"));
            yield return DrainProbeCaptures();
        }
        if (Environment.GetEnvironmentVariable("ETGM_RECOVERY_CHALLENGE_RESTART") == "1")
            yield return RunRecoveryChallengeRestart();
    }

    private int recoveryChallengeSceneCallbacks;
    private bool recoveryChallengeSceneInvalidated = true;
    private string recoveryChallengeSceneName;

    public static void ObserveRecoveryChallengeScene(UnityEngine.SceneManagement.Scene scene)
    {
        RealPlayProbe probe = instance;
        probe.recoveryChallengeSceneCallbacks++;
        probe.recoveryChallengeSceneName = scene.name;
        probe.recoveryChallengeSceneInvalidated &= !(bool)typeof(EtgMultiplayer.EtgMultiplayerPlugin)
            .GetField("recoveryChallengeNoneKnown", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
    }

    private IEnumerator RunRecoveryChallengeRestart()
    {
        List<string> results = new List<string>();
        ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
        yield return Wait("recovery restart challenge native Start", delegate {
            ChallengeManager current = ChallengeManager.Instance;
            return current != null && current.ChallengeMode == ChallengeModeType.ChallengeMode
                && (bool)typeof(ChallengeManager).GetField("m_init", Hidden).GetValue(current);
        }, 5f);
        ChallengeManager oldManager = ChallengeManager.Instance;
        int captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
        int native = (int)ChallengeManager.ChallengeModeType;
        results.Add("beforeRestart capture=" + captured + " native=" + native + " scene="
            + GameManager.Instance.GetLastLoadedLevelDefinition().dungeonSceneName);
        Check(captured == 1 && captured == native, "recovery restart positive mode before native restart");
        HarmonyLib.Harmony observation = new HarmonyLib.Harmony("com.local.etg.recovery.challenge-restart");
        observation.Patch(HarmonyLib.AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "RecoveryChallengeSceneLoaded"),
            postfix: new HarmonyLib.HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryChallengeScene"));
        try
        {
            yield return Barrier("recovery-challenge-restart-armed");
            if (role == "A") GameManager.Instance.QuickRestart();
            yield return Wait("recovery coordinated native foyer restart", delegate {
                return GameManager.HasInstance && GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel
                    && GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden
                    && oldManager == null && recoveryChallengeSceneCallbacks > 0;
            }, 90f);
            captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            native = (int)ChallengeManager.ChallengeModeType;
            results.Add("afterRestart capture=" + captured + " native=" + native + " oldDestroyed=" + (oldManager == null)
                + " scene=" + recoveryChallengeSceneName + " callbacks=" + recoveryChallengeSceneCallbacks
                + " callbackInvalidated=" + recoveryChallengeSceneInvalidated);
            Check(captured == 0 && captured == native && recoveryChallengeSceneInvalidated,
                "recovery native restart destroys old challenge and scene callback invalidates");
            ChallengeManager.ChallengeModeType = ChallengeModeType.GunslingKingTemporary;
            yield return Wait("recovery foyer replacement native Start", delegate {
                ChallengeManager current = ChallengeManager.Instance;
                return current != null && current.ChallengeMode == ChallengeModeType.GunslingKingTemporary
                    && (bool)typeof(ChallengeManager).GetField("m_init", Hidden).GetValue(current);
            }, 5f);
            captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            native = (int)ChallengeManager.ChallengeModeType;
            results.Add("foyerReplacement capture=" + captured + " native=" + native);
            Check(captured == 3 && captured == native, "recovery replacement after native scene reload");
            ChallengeManager replacement = ChallengeManager.Instance;
            ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            yield return Wait("recovery foyer replacement native destroy", delegate { return replacement == null; }, 5f);
            captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            native = (int)ChallengeManager.ChallengeModeType;
            results.Add("foyerReplacementDestroyed capture=" + captured + " native=" + native);
            Check(captured == 0 && captured == native, "recovery None after replacement native destroy");
            File.WriteAllLines(Path.Combine(output, "recovery-challenge-restart.txt"), results.ToArray());
        }
        finally { observation.UnpatchSelf(); }
    }

    private IEnumerator RunRecoveryChallengeLifecycle()
    {
        List<string> results = new List<string>();
        foreach (string name in new[] { "set_ChallengeModeType", "Start", "OnDestroy" })
        {
            System.Reflection.MethodInfo target = HarmonyLib.AccessTools.Method(typeof(ChallengeManager), name);
            HarmonyLib.Patches patches = HarmonyLib.Harmony.GetPatchInfo(target);
            bool installed = patches != null && patches.Owners.Contains(EtgMultiplayer.EtgMultiplayerPlugin.PluginGuid);
            results.Add("patch=" + name + " installed=" + installed);
            Check(installed, "recovery challenge native patch " + name);
        }
        for (int repeat = 0; repeat < 2; repeat++)
        {
            int captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            int native = (int)ChallengeManager.ChallengeModeType;
            results.Add("initial capture=" + captured + " native=" + native);
            Check(captured == native, "recovery challenge initial equality");
        }
        foreach (ChallengeModeType mode in new[] { ChallengeModeType.ChallengeMode,
            ChallengeModeType.ChallengeMegaMode, ChallengeModeType.GunslingKingTemporary })
        {
            ChallengeManager.ChallengeModeType = mode;
            int captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            int native = (int)ChallengeManager.ChallengeModeType;
            results.Add("setterImmediate request=" + (int)mode + " capture=" + captured + " native=" + native);
            Check(captured == native, "recovery challenge setter immediate equality " + mode);
            yield return null;
            yield return null;
            yield return Wait("recovery challenge native Start " + mode, delegate {
                ChallengeManager current = ChallengeManager.Instance;
                return current != null && current.ChallengeMode == mode
                    && (bool)typeof(ChallengeManager).GetField("m_init", Hidden).GetValue(current);
            }, 5f);
            captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            native = (int)ChallengeManager.ChallengeModeType;
            results.Add("started request=" + (int)mode + " capture=" + captured + " native=" + native);
            Check(captured == (int)mode && captured == native, "recovery challenge started equality " + mode);
            ChallengeManager.ChallengeModeType = mode;
            captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            Check(captured == (int)ChallengeManager.ChallengeModeType, "recovery challenge same mode " + mode);
            ChallengeManager manager = ChallengeManager.Instance;
            if (mode == ChallengeModeType.ChallengeMegaMode) ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            else UnityEngine.Object.Destroy(manager.gameObject);
            yield return Wait("recovery challenge native destroy " + mode, delegate { return manager == null; }, 5f);
            captured = Convert.ToInt32(Call("CaptureRecoveryChallengeMode"));
            native = (int)ChallengeManager.ChallengeModeType;
            results.Add("destroyed request=" + (int)mode + " capture=" + captured + " native=" + native);
            Check(captured == (int)ChallengeModeType.None && captured == native, "recovery challenge destroyed equality " + mode);
        }
        File.WriteAllLines(Path.Combine(output, "recovery-challenge-lifecycle.txt"), results.ToArray());
        Log("RECOVERY-CHALLENGE-LIFECYCLE native modes and destroy verified after fixed frame window");
    }
}
