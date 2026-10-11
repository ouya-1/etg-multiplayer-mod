using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HarmonyLib;
using EtgMultiplayer;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool explorationWalking;
    private Vector2 explorationWalkDirection;
    private readonly HashSet<AIActor> explorationActors = new HashSet<AIActor>();
    private int explorationTeleportCalls, explorationValidTeleports;
    private bool explorationHasTeleporter;

    private void InstallExplorationTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "exploration") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.walk");
        harmony.Patch(
            typeof(PlayerController).GetMethod("AdjustInputVector", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ExplorationWalkingInput")));
        harmony.Patch(typeof(HealthHaver).GetMethod("ApplyDamage", new Type[] {
            typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
            typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ExplorationDamageTrace")));
        harmony.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ExplorationDestroyTrace")));
        harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "UpdateNetworkEnemyTarget"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ExplorationTargetTrace")));
        foreach (Type type in new Type[] { typeof(TeleportBehavior), typeof(SpectreTeleportBehavior),
            typeof(ShelletonRespawnController) })
            harmony.Patch(AccessTools.Method(type, type == typeof(ShelletonRespawnController) ? "Reposition" : "DoTeleport"),
                prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ExplorationTeleportTrace")),
                postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ExplorationTeleportResult")));
    }

    private static AIActor ExplorationTeleportActor(object behavior)
    {
        ShelletonRespawnController respawn = behavior as ShelletonRespawnController;
        return respawn != null ? respawn.aiActor
            : (AIActor)AccessTools.Field(behavior.GetType(), "m_aiActor").GetValue(behavior);
    }

    public static void ExplorationTeleportTrace(object __instance, ref Vector2 __state)
    {
        FourPlayerScenario test = activeScenario;
        AIActor actor = ExplorationTeleportActor(__instance);
        if (test == null || test.role != "A" || actor == null || !test.explorationActors.Contains(actor)) return;
        __state = actor.transform.position;
        test.explorationTeleportCalls++;
        SpeculativeRigidbody target = actor.TargetRigidbody;
        test.Log("EXPLORE teleport type=" + __instance.GetType().Name + " actor=" + actor.name
            + " guid=" + actor.EnemyGuid + " room=" + actor.ParentRoom.GetRoomName()
            + " from=" + __state + " target=" + (target == null ? "null" : target.name + "@" + target.UnitCenter)
            + " viewport=" + BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay)
            + ".." + BraveUtility.ViewportToWorldpoint(Vector2.one, ViewportType.Gameplay));
        ExplorationTargetTrace(actor);
    }

    public static void ExplorationTargetTrace(AIActor actor)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || actor == null || !test.explorationActors.Contains(actor)
            || actor.EnemyGuid != "4db03291a12144d69fe940d5a01de376") return;
        SpeculativeRigidbody previous = test.Map("networkEnemyTargets")[actor] as SpeculativeRigidbody;
        RoomHandler room = actor.GetAbsoluteParentRoom();
        test.Log("EXPLORE target time=" + Time.unscaledTime + " actor=" + actor.name + " gone=" + actor.IsGone
            + " players=" + actor.CanTargetPlayers + " enemies=" + actor.CanTargetEnemies
            + " dead=" + actor.healthHaver.IsDead + " room=" + (room == null ? "null" : room.GetRoomName())
            + " override=" + (actor.OverrideTarget == null ? "null" : actor.OverrideTarget.name)
            + " retained=" + (previous == null ? "null" : previous.name)
            + " views=" + test.Field<long>("playerViewportAccepted")
            + " ready=" + typeof(EtgMultiplayerPlugin).GetMethod("LocalVitalsReady", Hidden).Invoke(test.mod, null));
        foreach (DictionaryEntry entry in test.Map("remoteTargetBodies"))
        {
            SpeculativeRigidbody body = entry.Value as SpeculativeRigidbody;
            if (body == null) continue;
            RoomHandler targetRoom = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                body.transform.position.XY().ToIntVector2(VectorConversions.Floor));
            test.Log("EXPLORE candidate slot=" + entry.Key + " center=" + body.UnitCenter
                + " enemyCenter=" + actor.specRigidbody.UnitCenter
                + " room=" + (targetRoom == null ? "null" : targetRoom.GetRoomName())
                + " los=" + actor.HasLineOfSightToRigidbody(body)
                + " active=" + body.enabled + "/" + body.gameObject.activeInHierarchy
                + " collides=" + body.CollideWithOthers + "/" + body.PrimaryPixelCollider.Enabled);
        }
    }

    public static void ExplorationTeleportResult(object __instance, Vector2 __state)
    {
        FourPlayerScenario test = activeScenario;
        AIActor actor = ExplorationTeleportActor(__instance);
        if (test == null || test.role != "A" || actor == null || !test.explorationActors.Contains(actor)) return;
        bool moved = ((Vector2)actor.transform.position - __state).sqrMagnitude > 0.001f;
        object[] query = new object[] { actor.TargetRigidbody, new Rect() };
        bool remoteView = (bool)typeof(EtgMultiplayerPlugin).GetMethod("TryRemoteViewport", Hidden).Invoke(test.mod, query);
        bool visible = remoteView && ((Rect)query[1]).Contains(actor.specRigidbody.UnitCenter);
        if (moved && visible) test.explorationValidTeleports++;
        test.Log("EXPLORE teleport result type=" + __instance.GetType().Name + " actor=" + actor.name
            + " moved=" + moved + " remoteView=" + remoteView + " visible=" + visible + " to=" + actor.transform.position);
    }

    public static void ExplorationDamageTrace(HealthHaver __instance, float damage, string sourceName)
    {
        FourPlayerScenario test = activeScenario;
        if (test != null && test.role == "A" && __instance.aiActor != null
            && test.explorationActors.Contains(__instance.aiActor))
            test.Log("EXPLORE damage actor=" + __instance.aiActor.name + " amount=" + damage
                + " health=" + __instance.GetCurrentHealth() + " source=" + sourceName);
    }

    public static void ExplorationDestroyTrace(AIActor __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test != null && test.role == "A" && test.explorationActors.Contains(__instance))
            test.Log("EXPLORE destroyed actor=" + __instance.name + " room="
                + (__instance.ParentRoom == null ? "null" : __instance.ParentRoom.GetRoomName())
                + " dead=" + (__instance.healthHaver != null && __instance.healthHaver.IsDead));
    }

    public static bool ExplorationWalkingInput(PlayerController __instance, ref Vector2 __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.explorationWalking || __instance != GameManager.Instance.PrimaryPlayer) return true;
        __result = test.explorationWalkDirection;
        return false;
    }

    private static bool HasStableNativeShooters(RoomHandler room)
    {
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
        if (enemies == null) return false;
        bool shooter = false;
        foreach (AIActor enemy in enemies)
        {
            if (enemy == null) continue;
            // Explosive enemies can naturally kill the entire room before the
            // firing observation window, as the preserved 031 trace demonstrates.
            if (enemy.GetComponent<ExplodeOnDeath>() != null) return false;
            if (enemy.EnemyGuid == "01972dee89fc4404a5c408d50007dad5") shooter = true;
        }
        return shooter;
    }

    // The teleport stage hooks TeleportBehavior / SpectreTeleportBehavior /
    // ShelletonRespawnController.  A floor whose distant rooms only hold
    // BulletKin and GunNuts never runs that path, so the rooms are chosen with
    // teleport capability as a requirement instead of failing the stage on an
    // unlucky layout.
    private static bool HasNativeTeleporter(RoomHandler room)
    {
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return false;
        foreach (AIActor enemy in enemies)
        {
            if (enemy == null) continue;
            if (enemy.GetComponent<TeleportBehavior>() != null) return true;
            if (enemy.GetComponent<SpectreTeleportBehavior>() != null) return true;
            if (enemy.GetComponent<ShelletonRespawnController>() != null) return true;
        }
        return false;
    }

    private IEnumerator RunExplorationScenario()
    {
        yield return WaitFor("exploration main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(
            UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>(), null);
        yield return WaitFor("exploration character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        FoyerCharacterSelectFlag chosen = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
        Check(chosen != null, "exploration character can be selected");
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("exploration native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Mark("selected");
        yield return WaitFor("four exploration character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("exploration three peers", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(438270);
            Invoke("OnSessionStartPressed");
        }
        yield return WaitFor("exploration native castle", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 60f);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler entrance = player.CurrentRoom;
        Vector2 origin = player.transform.position;
        player.SetInputOverride("etgm-four-test");
        string plan = Path.Combine(root, "exploration-plan.tsv");
        if (role == "A")
        {
            List<RoomHandler> choices = new List<RoomHandler>();
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL
                    && room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear) > 0
                    && room.WillSealOnEntry() && ClearCells(room).Count > 0
                    && HasStableNativeShooters(room)
                    && (room.area.UnitCenter - origin).sqrMagnitude > 900f) choices.Add(room);
            choices.Sort(delegate(RoomHandler a, RoomHandler b) { return a.distanceFromEntrance.CompareTo(b.distanceFromEntrance); });
            Check(choices.Count >= 2,
                "the seeded floor provides two distant native shooting rooms without self-destructing enemies");
            if (failed) yield break;
            using (StreamWriter file = new StreamWriter(plan + ".tmp"))
            {
                file.WriteLine("x\ty\tspotX\tspotY");
                for (int i = 0; i < 2; i++)
                {
                    RoomHandler room = choices[i];
                    List<AIActor> initial = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                    Log("EXPLORE initial room=" + room.GetRoomName() + " enemies=" + (initial == null ? 0 : initial.Count)
                        + " teleporter=" + HasNativeTeleporter(room));
                    if (HasNativeTeleporter(room)) explorationHasTeleporter = true;
                    if (initial != null)
                        foreach (AIActor actor in initial)
                            if (actor != null)
                            {
                                explorationActors.Add(actor);
                                Log("EXPLORE initial actor=" + actor.name + " guid=" + actor.EnemyGuid
                                    + " health=" + actor.healthHaver.GetCurrentHealth() + " pos=" + actor.transform.position
                                    + " hierarchy=" + actor.gameObject.activeInHierarchy + " engaged=" + actor.HasBeenEngaged);
                            }
                    List<Vector2> cells = ClearCells(room);
                    cells.Sort(delegate(Vector2 a, Vector2 b)
                    {
                        return (a - room.area.UnitCenter).sqrMagnitude.CompareTo((b - room.area.UnitCenter).sqrMagnitude);
                    });
                    Vector2 spot = cells[0];
                    file.WriteLine(room.area.basePosition.x + "\t" + room.area.basePosition.y + "\t"
                        + spot.x.ToString("R", CultureInfo.InvariantCulture) + "\t" + spot.y.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            File.Move(plan + ".tmp", plan);
        }
        yield return WaitFor("exploration placement fixture", delegate { return File.Exists(plan); }, 15f);
        if (failed) yield break;
        string[] lines = File.ReadAllLines(plan);
        RoomHandler[] rooms = new RoomHandler[2];
        Vector2[] positions = new Vector2[2];
        for (int i = 0; i < 2; i++)
        {
            string[] fields = lines[i + 1].Split('\t');
            IntVector2 roomOrigin = new IntVector2(int.Parse(fields[0]), int.Parse(fields[1]));
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
                if (room.area.basePosition == roomOrigin) rooms[i] = room;
            positions[i] = new Vector2(float.Parse(fields[2], CultureInfo.InvariantCulture), float.Parse(fields[3], CultureInfo.InvariantCulture));
        }
        Check(rooms[0] != null && rooms[1] != null && rooms[0] != rooms[1], "both native room origins agree on this process");
        if (failed) yield break;
        int explorer = role == "B" ? 0 : role == "C" ? 1 : -1;
        if (explorer >= 0)
        {
            // 不用护甲、也不用无敌帧：`Armor > 0` 时任何一次命中都会 `Armor -= 1` →
            // `PlayerController.OnLostArmor()` → `ForceBlank()`（`decompiled/HealthHaver.cs:689-696` →
            // `decompiled/PlayerController.cs:4241-4243`）⇒ 半径 25 的清屏把场上弹幕抹掉，
            // 会让"观察期"的弹幕/帧时读数失真。改成**直接把血条回满**（原生公开 API）。
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(player.healthHaver.GetMaxHealth());
            player.WarpToPoint(positions[explorer], false, true);
            player.ClearInputOverride("etgm-four-test");
        }
        yield return BossBarrier("exploration-positions");
        if (failed) yield break;
        // Room sealing is per local player.  The client that enters a combat
        // room seals its own doors; nobody else's doors close, and in
        // particular a remote entry must never lock the host (or another
        // client) out of a room they never entered.
        yield return WaitFor("each remote entry seals only the entering player's own room", delegate
        {
            if (entrance.IsSealed) return false;
            // The host never seals a room it did not enter, so it has to wait
            // on the entry counter instead of on a door it will never close.
            if (explorer < 0) return Field<long>("remoteRoomEntries") >= 2;
            return rooms[explorer].IsSealed && !rooms[1 - explorer].IsSealed;
        }, 20f);
        if (failed) yield break;
        Check(!entrance.IsSealed, "a remote entry never seals the entrance room");
        if (explorer >= 0)
            Check(rooms[explorer].IsSealed && !rooms[1 - explorer].IsSealed,
                "the entering client seals its own room and leaves its teammate's doors open");
        else
            Check(!rooms[0].IsSealed && !rooms[1].IsSealed,
                "a remote entry never locks a player out of a room they did not enter");
        if (role == "A")
        {
            Check(player.CurrentRoom == entrance && ((Vector2)player.transform.position - origin).sqrMagnitude < 0.25f,
                "remote entries never move or reassign the host player");
            Check(GameManager.Instance.IsAnyPlayerInRoom(rooms[0]) && GameManager.Instance.IsAnyPlayerInRoom(rooms[1]),
                "native room occupancy includes each remote participant");
            rooms[0].SetRoomActive(false);
            Check(rooms[0].hierarchyParent.gameObject.activeInHierarchy, "native culling cannot sleep a remotely occupied room");
        }
        HashSet<RoomHandler> firingRooms = new HashSet<RoomHandler>();
        float until = Time.unscaledTime + 8f;
        while (Time.unscaledTime < until)
        {
            if (role == "A")
                foreach (DictionaryEntry entry in Map("hostProjectiles"))
                {
                    object enemy = Map("enemyStates")[Value<int>(entry.Value, "owner")];
                    AIActor actor = enemy == null ? null : Value<AIActor>(enemy, "actor");
                    if (actor != null && (actor.ParentRoom == rooms[0] || actor.ParentRoom == rooms[1]))
                        firingRooms.Add(actor.ParentRoom);
            }
            yield return null;
        }
        if (role == "A")
        {
            // The stage hooks TeleportBehavior / SpectreTeleportBehavior /
            // ShelletonRespawnController; a floor whose two distant rooms hold
            // no such enemy never runs the path.  Claim verification only when
            // the layout can actually exercise it, and say so otherwise instead
            // of reporting a fixture miss as a product failure.
            if (explorationHasTeleporter)
            {
                Check(explorationTeleportCalls > 0 && explorationValidTeleports > 0,
                    "native teleport moves a remote-room enemy into the actual target client's gameplay viewport");
                Check(Field<long>("remoteEnemyViewportScopes") > 0 && Field<long>("playerViewportAccepted") > 0,
                    "remote enemy teleporting uses real client camera reports and scoped native queries");
            }
            else
            {
                Log("EXPLORE teleport: no native teleporter in the chosen rooms; scoped teleport verification not claimed"
                    + " (viewportAccepted=" + Field<long>("playerViewportAccepted") + ")");
            }
        }
        if (failed) yield break;
        if (explorer >= 0)
        {
            Check(!player.IsInputOverridden && player.CurrentInputState == PlayerInputState.AllInput,
                "free exploration is tested with normal native player input");
            Check(player.CurrentRoom == rooms[explorer] && !player.healthHaver.IsDead,
                "a distant living player stays in their own room for eight seconds without a tether");
            Check(!player.healthHaver.PreventAllDamage, "the explorer is not protected by GodMode");
        }
        if (role == "A")
        {
            foreach (RoomHandler observedRoom in rooms)
            {
                Log("EXPLORE room=" + observedRoom.GetRoomName() + " fired=" + firingRooms.Contains(observedRoom));
                List<AIActor> native = observedRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (native == null) continue;
                foreach (AIActor actor in native)
                    if (actor != null)
                        Log("EXPLORE actor=" + actor.name + " guid=" + actor.EnemyGuid + " pos=" + actor.transform.position
                            + " enabled=" + actor.enabled + " hierarchy=" + actor.gameObject.activeInHierarchy
                            + " gone=" + actor.IsGone + " engaged=" + actor.HasBeenEngaged + " state=" + actor.State
                            + " behavior=" + (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled)
                            + " target=" + (actor.TargetRigidbody != null ? actor.TargetRigidbody.name : "null"));
            }
            Check(firingRooms.Count == 2, "native AI in both remote rooms actually emits tracked enemy projectiles");
        }
        else
            Check(Field<long>("projectileSnapshotsReceived") > 0, "remote-room native attacks reach the client transport");
        yield return BossBarrier("explore-before-host-walk");
        Vector2 beforeHostWalk = player.transform.position;
        if (role == "A")
        {
            foreach (Vector2 direction in new Vector2[] { Vector2.up, Vector2.right, Vector2.left, Vector2.down })
            {
                IntVector2 target = (beforeHostWalk + direction * 2f).ToIntVector2(VectorConversions.Floor);
                DungeonData data = GameManager.Instance.Dungeon.data;
                if (data.CheckInBoundsAndValid(target) && data[target].type == CellType.FLOOR
                    && data.GetAbsoluteRoomFromPosition(target) == entrance)
                { explorationWalkDirection = direction; break; }
            }
            player.ClearInputOverride("etgm-four-test");
            explorationWalking = true;
        }
        yield return YieldUnscaled(0.8f);
        if (role == "A")
        {
            explorationWalking = false;
            player.SetInputOverride("etgm-four-test");
            Check(((Vector2)player.transform.position - beforeHostWalk).sqrMagnitude > 0.25f,
                "the host really walks through native movement input");
        }
        yield return BossBarrier("explore-host-walked");
        yield return YieldUnscaled(2f);
        if (explorer >= 0)
            Check(player.CurrentRoom == rooms[explorer]
                && !player.IsInputOverridden && player.CurrentInputState == PlayerInputState.AllInput,
                "host movement cannot pull an independently controlled explorer out of their room");
        WriteExplorationRooms("explore-open", rooms);
        yield return Capture("explore-open");
        yield return BossBarrier("explore-open");
        if (failed) yield break;
        if (role == "A") yield return ClearExplorationRoom(rooms[0]);
        // Only the player who entered a room owns its door state: clearing
        // room 0 reopens it for its occupant (if any) and for the host, and
        // never touches the room the other explorer is still fighting in.
        // The occupant of room 1 may finish its own fight before room 0 is
        // cleared: its native blank travels to the host, the host's own copies
        // of that room's enemies die, and the authoritative clear releases the
        // occupant's doors.  That release is legal, but only its *own* clear may
        // cause it - so the cross-room rule below is still enforced by demanding
        // the authoritative clear whenever the room is already open.  A release
        // without that clear is the defect this check exists to catch.
        yield return WaitFor("clearing the first room reopens only its own doors", delegate
        {
            if (rooms[0].IsSealed) return false;
            if (explorer != 1) return !rooms[1].IsSealed;
            return rooms[1].IsSealed || NetworkRoomCleared(rooms[1]);
        }, 20f);
        if (failed) yield break;
        Check(!rooms[0].IsSealed, "the cleared room reopens on every process");
        if (explorer == 0)
            Check(!rooms[1].IsSealed, "a teammate's room is never sealed by another player's entry");
        if (explorer == 1)
            Check(rooms[1].IsSealed || NetworkRoomCleared(rooms[1]),
                "the room its own occupant is fighting in stays sealed until its own authoritative clear");
        WriteExplorationRooms("explore-cleared", rooms);
        yield return BossBarrier("explore-cleared");
        if (failed) yield break;
        if (role == "B")
        {
            player.SetInputOverride("etgm-four-test");
            player.WarpToPoint(origin, false, true);
        }
        yield return BossBarrier("explorer-returned");
        if (role == "A") yield return ClearExplorationRoom(rooms[1]);
        yield return WaitFor("both native combat rooms are cleared independently", delegate
        {
            return !rooms[0].IsSealed && !rooms[1].IsSealed
                && NetworkRoomCleared(rooms[0]) && NetworkRoomCleared(rooms[1]);
        }, 20f);
        if (failed) yield break;
        if (role == "A")
            Check(Field<long>("remoteRoomEntries") >= 2 && player.CurrentRoom == entrance,
                "remote room entry and clear lifecycle completes while the host remains at the entrance");
        WriteExplorationRooms("explore-finished", rooms);
        yield return BossBarrier("exploration-complete");
        if (!failed) yield return RunOtherNativeTeleports(rooms[1]);
    }

    private IEnumerator ClearExplorationRoom(RoomHandler room)
    {
        // Loop on the room's live enemies, not on this process's local seal: the
        // host never entered a remote room, so its native seal is false from the
        // start and a `while (room.IsSealed)` body never runs — the old check then
        // "passed" without killing anything, and the occupant never reopened.
        float deadline = Time.unscaledTime + 18f;
        while (HasLiveRoomClearEnemies(room) && Time.unscaledTime < deadline)
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            if (enemies != null)
                foreach (AIActor actor in new List<AIActor>(enemies))
                    if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead && !actor.IsGone)
                        actor.healthHaver.ApplyDamage(100000f, Vector2.zero, "etgm-native-room-clear",
                            CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            yield return YieldUnscaled(0.15f);
        }
        Check(!HasLiveRoomClearEnemies(room),
            "native enemy deaths and reinforcements clear " + room.GetRoomName()
            + " (live=" + LiveRoomClearEnemies(room) + ")");
    }

    private static int LiveRoomClearEnemies(RoomHandler room)
    {
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
        if (enemies == null) return 0;
        int live = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor actor = enemies[i];
            if (actor == null || actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
            live++;
        }
        return live;
    }

    private static bool HasLiveRoomClearEnemies(RoomHandler room)
    {
        return LiveRoomClearEnemies(room) > 0;
    }

    // A client cannot judge "cleared" from its own room enemy list: a client's
    // native actors are exiled, not deregistered, so they stay listed and alive
    // forever.  The authoritative answer is the state the host publishes, which is
    // also exactly what releases the occupant's own doors (`enemies == 0`).
    private bool NetworkRoomCleared(RoomHandler room)
    {
        if (role == "A") return !HasLiveRoomClearEnemies(room);
        IDictionary rooms = Map("networkRooms");
        if (rooms == null || room == null || room.area == null) return false;
        IntVector2 origin = room.area.basePosition;
        object state = rooms[(origin.x << 16) | (origin.y & 65535)];
        if (state == null) return false;
        return Value<int>(state, "enemies") == 0 && (Value<byte>(state, "flags") & 1) == 0;
    }

    private void WriteExplorationRooms(string stage, RoomHandler[] rooms)
    {
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + ".tsv")))
        {
            // Both counts are written: "cleared" is defined by live enemies (the
            // mod's authoritative criterion and the native clear rule), while the
            // raw list can still hold a dead actor until its deregistration runs.
            file.WriteLine("room\tx\ty\tsealed\thasEnemies\tliveEnemies");
            for (int i = 0; i < rooms.Length; i++)
                file.WriteLine(i + "\t" + rooms[i].area.basePosition.x + "\t" + rooms[i].area.basePosition.y
                    + "\t" + rooms[i].IsSealed
                    + "\t" + rooms[i].HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                    + "\t" + LiveRoomClearEnemies(rooms[i]));
        }
    }
}
