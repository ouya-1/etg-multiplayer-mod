using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private RoomHandler navigationFrom;
    private RoomHandler navigationTarget;
    private RoomClearWitness roomClearWitness;
    private int navigationSetupCount;
    private int navigationFloor;
    private bool lastDoorTraversalWitness;
    private bool lastNativeLegOk;
    private double nativeMoveSeconds;

    private sealed class RoomClearWitness
    {
        public RoomHandler room;
        public int expectedDeaths;
        public int clearEvents;
        public bool sealedSeen;
        public readonly HashSet<int> seen = new HashSet<int>();
        public readonly HashSet<int> dead = new HashSet<int>();
        public readonly List<Action> detach = new List<Action>();
        public void Dispose()
        {
            foreach (Action action in detach) action();
            detach.Clear();
        }
    }

    private IEnumerator PrepareNativeNavigation(string id)
    {
        PlayerController player = ScenarioOracle.Player();
        Vector2 staging;
        navigationFloor = ScenarioOracle.NetworkFloor();
        if (id == "HUB-01")
        {
            navigationFrom = ScenarioOracle.Room(TestDungeonFactory.HubRoomName);
            navigationTarget = ScenarioOracle.Room("T01");
            staging = ExactAnchor(TestDungeonFactory.HubRoomName, "spawn" + Array.IndexOf(Roles, role));
        }
        else if (id == "T04-01")
        {
            navigationFrom = ScenarioOracle.Room("T00G1");
            navigationTarget = ScenarioOracle.Room("T04");
            Check(navigationFrom != null && navigationTarget != null, "T04 navigation rooms exist");
            if (failed) yield break;
            RuntimeExitDefinition exit = navigationFrom.GetExitDefinitionForConnectedRoom(navigationTarget);
            Check(exit != null && exit.linkedDoor != null, "T04 has a genuine entry door");
            if (failed) yield break;
            Vector2 a, b;
            exit.GetExitLine(navigationFrom, out a, out b);
            staging = (a + b) * 0.5f
                - DungeonData.GetIntVector2FromDirection(exit.GetDirectionFromRoom(navigationFrom)).ToVector2() * 3f;
            InstallRoomClearWitness(navigationTarget);
        }
        else
        {
            observedElevator = FindRunElevator();
            Check(observedElevator != null && observedElevator.spawnTransform != null, "native F1 departure elevator exists");
            if (failed) yield break;
            navigationFrom = ScenarioOracle.Room("T01");
            navigationTarget = ScenarioOracle.Room("EXIT");
            RuntimeExitDefinition exit = navigationFrom.GetExitDefinitionForConnectedRoom(navigationTarget);
            Check(exit != null && exit.linkedDoor != null, "native exit room has a real entry door");
            if (failed) yield break;
            Vector2 a, b;
            exit.GetExitLine(navigationFrom, out a, out b);
            staging = (a + b) * 0.5f
                - DungeonData.GetIntVector2FromDirection(exit.GetDirectionFromRoom(navigationFrom)).ToVector2() * 3f;
            nativeDeparture = nativeBoarded = false;
        }
        Check(player != null && navigationFrom != null && navigationTarget != null, "native navigation prerequisites");
        if (failed) yield break;
        IntVector2 cell = staging.ToIntVector2(VectorConversions.Floor);
        DungeonData data = GameManager.Instance.Dungeon.data;
        Check(data.CheckInBoundsAndValid(cell.x, cell.y) && data[cell].type == CellType.FLOOR
            && navigationFrom.area.Contains(cell), "navigation setup is a native floor cell outside the destination");
        if (failed) yield break;
        player.WarpToPoint(staging, false, true);
        CountSetupTeleport();
        player.SetInputOverride("etgm-four-test-case");
        yield return CoordinatedStage(currentCaseId, currentRoomId, "navigation-setup",
            delegate { return player.CurrentRoom == navigationFrom; }, 15f, false);
        navigationSetupCount = setupTeleports;
        observations.Observe(currentCaseKey, "setup-teleport", role,
            "room=" + navigationFrom.GetRoomName() + " point=" + staging, Time.realtimeSinceStartup);
    }

    private IEnumerator RunHubDoorCase()
    {
        PlayerController player = ScenarioOracle.Player();
        yield return WalkTowards(player, navigationFrom, navigationTarget, 25f, null);
        Check(lastDoorTraversalWitness, role + " native Hub -> T01 entry event and CurrentRoom");
        if (failed) yield break;
        nativeDoorWalks++;
        yield return CoordinatedStage(currentCaseId, currentRoomId, "door-out", delegate { return true; }, 15f, false);
        yield return Capture("hub-door-out");
        foreach (string other in ActiveRoles())
        {
            if (other == role) continue;
            int slot = Array.IndexOf(Roles, other);
            yield return WaitForProduct("independent visible body after door entry " + other, delegate
            {
                string detail;
                return ScenarioOracle.GhostBodyVisible(Map("ghosts")[slot] as GameObject, out detail);
            }, 3f);
        }
        yield return CoordinatedStage(currentCaseId, currentRoomId, "door-out-observed", delegate { return true; }, 15f, false);
        yield return WalkTowards(player, navigationTarget, navigationFrom, 25f, null);
        Check(lastDoorTraversalWitness, role + " native T01 -> Hub return entry");
        if (lastDoorTraversalWitness) nativeDoorWalks++;
        Check(setupTeleports == navigationSetupCount, "no setup teleport during either native traversal");
        yield return CoordinatedStage(currentCaseId, currentRoomId, "door-return", delegate { return true; }, 15f, false);
        yield return Capture("hub-door-return");
        WriteDungeonCaseTrace("HUB-01", "roundTrip=" + lastDoorTraversalWitness
            + " nativeDoorWalks=" + nativeDoorWalks + " setupTeleports=" + setupTeleports);
    }

    private void InstallRoomClearWitness(RoomHandler room)
    {
        TestDungeonFactory.TestRoomSpec spec = TestDungeonFactory.CurrentSpecs().Find(
            delegate(TestDungeonFactory.TestRoomSpec s) { return s.Id == "T04"; });
        RoomClearWitness witness = new RoomClearWitness { room = room, expectedDeaths = spec.Document.enemies.Length };
        foreach (TestDungeonAssets.Wave wave in spec.Document.reinforcements) witness.expectedDeaths += wave.enemies.Length;
        roomClearWitness = witness;
        Action<AIActor> register = delegate(AIActor actor)
        {
            if (actor == null || actor.healthHaver == null || !witness.seen.Add(actor.GetInstanceID())) return;
            int identity = actor.GetInstanceID();
            HealthHaver health = actor.healthHaver;
            Action<Vector2> death = delegate(Vector2 direction) {
                witness.dead.Add(identity);
                observations.Observe(currentCaseKey, "native-enemy-death", identity.ToString(),
                    "hp=" + health.GetCurrentHealth() + " dead=" + health.IsDead, Time.realtimeSinceStartup);
            };
            health.OnDeath += death;
            witness.detach.Add(delegate { if (health != null) health.OnDeath -= death; });
            observations.Observe(currentCaseKey, "native-enemy-registered", identity.ToString(),
                "guid=" + actor.EnemyGuid + " at=" + actor.CenterPosition, Time.realtimeSinceStartup);
        };
        Action<bool> seal = delegate(bool value) { witness.sealedSeen |= value; };
        Action clear = delegate { witness.clearEvents++; };
        room.OnEnemyRegistered += register;
        room.OnSealChanged += seal;
        room.OnEnemiesCleared += clear;
        witness.detach.Add(delegate { room.OnEnemyRegistered -= register; room.OnSealChanged -= seal; room.OnEnemiesCleared -= clear; });
        List<AIActor> initial = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (initial != null) foreach (AIActor enemy in initial) register(enemy);
        caseRestores.Add(witness.Dispose);
    }

    private IEnumerator RunEnemyRoomCase()
    {
        PlayerController player = ScenarioOracle.Player();
        RoomHandler room = navigationTarget;
        RoomClearWitness witness = roomClearWitness;
        yield return WalkTowards(player, navigationFrom, room, 20f, null);
        Check(lastDoorTraversalWitness, "T04 entered through a native door, not setup teleport");
        if (failed) yield break;
        nativeDoorWalks++;
        yield return CoordinatedStage(currentCaseId, currentRoomId, "combat-entered", delegate { return true; }, 15f, false);
        yield return WaitForProduct("T04 sealed with live native enemies", delegate { return room.IsSealed; }, 5f);
        witness.sealedSeen |= room.IsSealed;
        float until = Time.realtimeSinceStartup + 45f;
        float attackAt = 0f;
        while (Time.realtimeSinceStartup < until)
        {
            List<AIActor> live = ScenarioOracle.Enemies(room);
            if (role == "A" && live.Count == 0 && witness.dead.Count >= witness.expectedDeaths && witness.clearEvents > 0) break;
            if (role != "A" && File.Exists(CaseFile("host-native-clear.txt"))) break;
            if (live.Count > 0 && player != null && player.CurrentGun != null && Time.realtimeSinceStartup >= attackAt)
            {
                Gun gun = player.CurrentGun;
                AimNativeGun(player, gun, live[0].CenterPosition);
                if (gun.ClipShotsRemaining == 0) gun.Reload();
                else gun.Attack();
                attackAt = Time.realtimeSinceStartup + 0.12f;
            }
            SampleNativeShots();
            yield return null;
        }
        if (player.CurrentGun != null) player.CurrentGun.CeaseAttack(false, null);
        if (role == "A")
        {
            bool allWaves = witness.dead.Count == witness.expectedDeaths && witness.seen.Count == witness.expectedDeaths
                && witness.clearEvents > 0 && ScenarioOracle.Enemies(room).Count == 0;
            WriteOnce(CaseFile("host-native-clear.txt"), currentCaseKey + "\n" + allWaves + "\n"
                + "nativeDeaths=" + witness.dead.Count + " registered=" + witness.seen.Count
                + " expected=" + witness.expectedDeaths + " clearEvents=" + witness.clearEvents);
            CheckProduct(allWaves, "native shots killed initial enemy and reinforcement before final native clear");
        }
        yield return CoordinatedStage(currentCaseId, currentRoomId, "combat-finished",
            delegate { return File.Exists(CaseFile("host-native-clear.txt")); }, 15f, false);
        yield return WaitForProduct("T04 native enemies empty and real door unsealed", delegate
        {
            return ScenarioOracle.Enemies(room).Count == 0 && !room.IsSealed && NativeDoorsUnsealed(room);
        }, 15f);
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
            if (actor != null && (actor.ParentRoom == room
                || room.area.Contains(((Vector2)actor.transform.position).ToIntVector2(VectorConversions.Floor))))
                observations.Observe(currentCaseKey, "native-clear-body-audit", actor.GetInstanceID().ToString(),
                    actor.name + " guid=" + actor.EnemyGuid + " at=" + actor.transform.position
                    + " hp=" + (actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth() : -1)
                    + " " + ScenarioOracle.DescribeBody(ScenarioOracle.EnemyBody(actor)), Time.realtimeSinceStartup);
        string[] host = File.ReadAllText(CaseFile("host-native-clear.txt")).Split('\n');
        bool hostDeaths = host.Length > 2 && host[0] == currentCaseKey && host[1] == "True";
        bool clearSucceeded = R1Outcome.NativeClear(witness.sealedSeen, hostDeaths,
            ScenarioOracle.Enemies(room).Count == 0, !room.IsSealed && NativeDoorsUnsealed(room),
            ScenarioOracle.NetworkFloor() == navigationFloor);
        CheckProduct(clearSucceeded, "T04 clear requires real native death, empty room, unsealed doors and unchanged floor");
        if (clearSucceeded) clearedRooms++;
        if (!room.IsSealed && NativeDoorsUnsealed(room))
        {
            yield return WalkTowards(player, room, navigationFrom, 20f, null);
            CheckProduct(lastDoorTraversalWitness, "T04 cleared door is actually traversable back to its connector");
            if (lastDoorTraversalWitness) nativeDoorWalks++;
        }
        Check(setupTeleports == navigationSetupCount, "T04 setup was not reused as an entry/clear witness");
        yield return Capture("enemy-clear");
        WriteDungeonCaseTrace("T04-01", "sealed=" + witness.sealedSeen + " deaths=" + witness.dead.Count
            + " clearEvents=" + witness.clearEvents + " clearSucceeded=" + clearSucceeded + " counted=" + clearedRooms);
    }

    private static bool NativeDoorsUnsealed(RoomHandler room)
    {
        if (room == null || room.connectedRooms == null || room.connectedRooms.Count == 0) return false;
        foreach (RoomHandler neighbor in room.connectedRooms)
        {
            RuntimeExitDefinition exit = room.GetExitDefinitionForConnectedRoom(neighbor);
            if (exit == null || exit.linkedDoor == null || exit.linkedDoor.IsSealed || exit.linkedDoor.isLocked) return false;
        }
        return true;
    }

    private IEnumerator RunElevatorCase()
    {
        PlayerController player = ScenarioOracle.Player();
        Dungeon beforeDungeon = GameManager.Instance.Dungeon;
        GlobalDungeonData.ValidTilesets beforeTileset = beforeDungeon.tileIndices.tilesetId;
        int beforeNativeFloor = GameManager.Instance.CurrentFloor;
        Vector2 platform = observedElevator.spawnTransform.position;
        yield return WalkTowards(player, navigationFrom, navigationTarget, 20f, null);
        Check(lastDoorTraversalWitness, "native T01 -> exit-room entry before boarding");
        if (failed) yield break;
        nativeDoorWalks++;
        yield return NativeWalkLeg(player, platform + Vector2.down * 4.5f, 8f);
        Check(lastNativeLegOk, "walked to staging outside the elevator platform");
        if (failed) yield break;
        yield return WaitForProduct("native elevator arrival enabled its platform", delegate {
            return observedElevator.gameObject.activeInHierarchy && observedElevator.elevatorFloor.activeInHierarchy;
        }, 8f);
        yield return Capture("elevator-before-boarding");
        yield return CoordinatedStage(currentCaseId, currentRoomId, "elevator-arrived",
            delegate { return true; }, 20f, false);
        player.ClearInputOverride("etgm-four-test-case");
        elevatorTraversalKey = currentCaseKey + "/native-boarding-" + role;
        if (role != "A")
        {
            yield return NativeWalkLeg(player, platform + Vector2.right * ((Array.IndexOf(Roles, role) - 2f) * 0.5f), 8f);
            yield return WaitForProduct("walked body enters the actual four-player elevator gate " + role,
                delegate { return nativeBoarded; }, 3f);
        }
        yield return CoordinatedStage(currentCaseId, currentRoomId, "clients-on-platform",
            delegate { return true; }, 20f, false);
        if (failed) yield break;
        if (role == "A") yield return NativeWalkLeg(player, platform, 8f);
        yield return WaitForProduct("F1->F2 actual native floor and tileset change", delegate
        {
            return GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && GameManager.Instance.CurrentFloor == beforeNativeFloor + 1
                && GameManager.Instance.Dungeon != beforeDungeon
                && GameManager.Instance.Dungeon.tileIndices.tilesetId != beforeTileset
                && ScenarioOracle.NetworkFloor() == navigationFloor + 1
                && RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON);
        }, 60f);
        bool hostDeparted = File.Exists(CaseFile("native-departure.txt"))
            && File.ReadAllText(CaseFile("native-departure.txt")).StartsWith(currentCaseKey + "\n", StringComparison.Ordinal);
        bool sceneChanged = GameManager.HasInstance && GameManager.Instance.Dungeon != beforeDungeon
            && GameManager.Instance.Dungeon.tileIndices.tilesetId != beforeTileset;
        bool descended = R1Outcome.NativeDescent(navigationFloor, ScenarioOracle.NetworkFloor(),
            nativeBoarded && hostDeparted && (role != "A" || nativeDeparture), sceneChanged,
            RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON));
        CheckProduct(descended, "native walk-in + Host close/depart animation + independent floor/tileset/roster evidence"
            + " boarded=" + nativeBoarded + " hostAnimation=" + hostDeparted + " localDeparture=" + nativeDeparture);
        Check(setupTeleports == navigationSetupCount, "setup teleport did not board or descend the elevator");
        if (descended) descendedFloors++;
        if (!sceneChanged) yield break;
        Dictionary<string, RoomHandler> rooms = TestDungeonFactory.MapGeneratedRooms();
        List<TestDungeonFactory.TestRoomSpec> specs = TestDungeonFactory.CurrentSpecs();
        string hash;
        List<string> problems = TestRoomManifest.Validate(rooms, specs, out hash);
        Check(problems.Count == 0, "F2 loads all nine rooms with native doors and matching resource cells");
        foreach (string problem in problems) Log("DUNGEON-INVALID F2 " + problem);
        TestRoomManifest.WriteManifest(Path.Combine(directory, "room-manifest-f2.tsv"), rooms, specs, hash, 2,
            GameManager.Instance.Dungeon.tileIndices.tilesetId.ToString());
        // The next native floor has a new generation seed and tileset. Its
        // actual layout hash is compared across roles, not to the F1 seed.
        WriteOnce(CaseFile("f2-layout-" + role + ".txt"), hash);
        yield return CoordinatedStage(currentCaseId, currentRoomId, "f2-layout-written", delegate { return true; }, 15f, false);
        foreach (string other in ActiveRoles())
            Check(File.ReadAllText(CaseFile("f2-layout-" + other + ".txt")) == hash, "F2 actual layout matches " + other);
        WriteDungeonCaseTrace("HUB-02", "boarded=" + nativeBoarded + " hostNativeAnimation=" + hostDeparted
            + " nativeDeparture=" + nativeDeparture + " descended=" + descendedFloors + " f2Layout=" + hash);
    }

    private IEnumerator WalkTowards(PlayerController player, RoomHandler from, RoomHandler to, float budgetSeconds,
        Action<RoomHandler> onArrival)
    {
        lastDoorTraversalWitness = false;
        if (!from.connectedRooms.Contains(to)) { Check(false, "Missing native room connection"); yield break; }
        RuntimeExitDefinition exit = from.GetExitDefinitionForConnectedRoom(to);
        if (exit == null || exit.linkedDoor == null) { Check(false, "Missing linked native door"); yield break; }
        int teleports = setupTeleports;
        string key = currentCaseKey + "/door-" + (++nativeTraversalOrdinal);
        nativeTraversalKey = key;
        try
        {
            Vector2 destination = to.GetCellAdjacentToExit(exit).ToCenterVector2()
                - DungeonData.GetIntVector2FromDirection(exit.GetDirectionFromRoom(to)).ToVector2() * 3f;
            Pathfinding.Path nativePath;
            bool pathFound = Pathfinding.Pathfinder.Instance.GetPath(player.CenterPosition.ToIntVector2(VectorConversions.Floor),
                destination.ToIntVector2(VectorConversions.Floor), out nativePath, IntVector2.One, CellTypes.FLOOR, null, null, true);
            float deadline = Time.realtimeSinceStartup + budgetSeconds;
            if (pathFound && nativePath != null)
            {
                foreach (IntVector2 cell in nativePath.Positions)
                {
                    yield return NativeWalkLeg(player, Pathfinding.Pathfinder.GetClearanceOffset(cell, nativePath.Clearance),
                        Mathf.Min(4f, deadline - Time.realtimeSinceStartup));
                    if (!lastNativeLegOk) break;
                }
            }
            else
            {
                Vector2 a, b, c, d;
                exit.GetExitLine(from, out a, out b);
                exit.GetExitLine(to, out c, out d);
                Vector2 outward = DungeonData.GetIntVector2FromDirection(exit.GetDirectionFromRoom(from)).ToVector2();
                Vector2 inward = DungeonData.GetIntVector2FromDirection(exit.GetDirectionFromRoom(to)).ToVector2();
                Vector2[] points = { (a + b) * 0.5f - outward * 3f,
                    (a + b) * 0.5f + outward * 2f, (c + d) * 0.5f - inward * 3f };
                foreach (Vector2 point in points)
                {
                    yield return NativeWalkLeg(player, point, deadline - Time.realtimeSinceStartup);
                    if (!lastNativeLegOk) break;
                }
            }
            yield return YieldUnscaled(0.3f);
            lastDoorTraversalWitness = player.CurrentRoom == to && setupTeleports == teleports
                && observations.Find(key, "native-room-entry", to.GetRoomName()) != null;
            observations.Observe(key, "native-door-result", role, "from=" + from.GetRoomName()
                + " to=" + to.GetRoomName() + " door=" + exit.linkedDoor.GetInstanceID()
                + " witness=" + lastDoorTraversalWitness, Time.realtimeSinceStartup);
            if (onArrival != null) onArrival(player.CurrentRoom);
        }
        finally { nativeTraversalKey = null; }
    }

    private IEnumerator NativeWalkLeg(PlayerController player, Vector2 target, float seconds)
    {
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        lastNativeLegOk = false;
        if (player == null || seconds <= 0f || player.usingForcedInput) yield break;
        IEnumerator movement = (IEnumerator)typeof(PlayerController).GetMethod("HandleForcedMove", Hidden)
            .Invoke(player, new object[] { target, false, false, 0f, seconds, null });
        try
        {
            while (player != null && Time.realtimeSinceStartup < until)
            {
                SampleNativeBoarding(player);
                if (elevatorTraversalKey != null && nativeBoarded) { lastNativeLegOk = true; break; }
                if ((player.CenterPosition - target).sqrMagnitude < 0.20f) { lastNativeLegOk = true; break; }
                if (!movement.MoveNext()) break;
                yield return movement.Current;
            }
        }
        finally
        {
            IDisposable disposable = movement as IDisposable;
            if (disposable != null) disposable.Dispose();
            if (player != null) { player.usingForcedInput = false; player.forcedInput = Vector2.zero; }
            nativeMoveSeconds += Time.realtimeSinceStartup - started;
        }
        Log("NATIVE-LEG target=" + target + " actual=" + (player != null ? player.CenterPosition.ToString() : "<next floor>")
            + " reached=" + lastNativeLegOk);
    }

    private void WriteDungeonCaseTrace(string caseId, string detail)
    {
        File.AppendAllText(Path.Combine(directory, "dungeon-cases-" + role + ".tsv"),
            caseId + "\t" + role + "\t" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            + "\t" + detail + Environment.NewLine);
    }
}
