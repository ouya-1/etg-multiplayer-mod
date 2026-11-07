using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool frameTimingPair, lightRecording;
    private bool pairCombat;
    private RoomHandler pairCombatRoom;
    private readonly List<AIActor> pairCombatActors = new List<AIActor>();
    private IDictionary pairCombatProjectiles;
    private PairCombatSample[] pairCombatSamples;
    private int pairCombatFirstFrame;

    private void ConfigureFrameTimingPair()
    {
        pairCombat = Arg("-etgm-pair-scenario") == "Combat";
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = int.Parse(Arg("-etgm-pair-fps"), CultureInfo.InvariantCulture);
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
        public int frame, actors, nativeAi, projectileStates;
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
            if (actor != null && actor.gameObject.activeInHierarchy && actor.healthHaver != null
                && !actor.healthHaver.IsDead && !actor.IsGone
                && (actor.ParentRoom == pairCombatRoom || manager.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor)) == pairCombatRoom))
            {
                sample.actors++;
                if (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled) sample.nativeAi++;
            }
        pairCombatSamples[index] = sample;
    }

    private IEnumerator EnterPairCombatRoom()
    {
        string selectionPath = Path.Combine(root, "pair-combat-room.json");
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
                if (candidate.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL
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
        foreach (RoomHandler room in CombatRoute(combatPlayer.CurrentRoom, pairCombatRoom))
        {
            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
            combatProgressAt = Time.realtimeSinceStartup; combatAvoidUntil = 0f;
            CombatWalkArm(room);
            Vector2 goal = CombatRoomGoal(room, room.area.UnitCenter);
            float deadline = Time.realtimeSinceStartup + 60f;
            while (combatPlayer.CurrentRoom != room || Vector2.Distance(combatPlayer.CenterPosition, goal) > 1f)
            {
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("pair natural combat room walk " + room.GetRoomName());
                Check(!combatPlayer.healthHaver.IsDead && !combatPlayer.IsGhost, "pair alive during native combat walk");
                CombatMoveTo(goal);
                yield return null;
            }
        }
        ReleaseCombatInput();
        combatWalkArmed = false;
        yield return Barrier("pair-combat-room");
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
        pairCombatProjectiles = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        yield return Barrier("pair-combat-load-ready");
        CaptureProbeScreenshot(Path.Combine(output, "pair-combat-start.png"));
        yield return DrainProbeCaptures();
        yield return Barrier("pair-combat-capture-complete");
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
        yield return Barrier("pair-floor-one");
        CaptureProbeScreenshot(Path.Combine(output, "pair-floor-one.png"));
        yield return DrainProbeCaptures();
        yield return Barrier("pair-capture-complete");
        if (pairCombat) yield return EnterPairCombatRoom();
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = int.Parse(Arg("-etgm-pair-fps"), CultureInfo.InvariantCulture);
        int frames = int.Parse(Arg("-etgm-pair-frames"), CultureInfo.InvariantCulture);
        FrameTimingPairRecording recording = new FrameTimingPairRecording {
            status = "RECORDING", role = role, scenario = pairCombat ? "Combat" : "Idle", firstFrame = Time.frameCount + 1, frames = frames,
            productAcceptance = false, startTicks = System.Diagnostics.Stopwatch.GetTimestamp()
        };
        recording.lastFrame = recording.firstFrame + frames - 1;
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
        File.WriteAllText(Path.Combine(output, "frame-timing-pair-end.json"), JsonUtility.ToJson(ReadFrameTimingPairState(), true));
        recording.endTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        recording.status = "RECORDED";
        File.WriteAllText(Path.Combine(output, "frame-timing-pair.json"), JsonUtility.ToJson(recording, true));
        if (pairCombat)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "pair-combat-load.tsv")))
            {
                writer.WriteLine("frame\tisClient\tsessionStarted\tloading\tsameRoom\tinputOverridden\tdead\tghost\thealth\tinitialActorsAlive\tnativeAiEnabled\tprojectileStates");
                foreach (PairCombatSample sample in pairCombatSamples)
                    writer.WriteLine(sample.frame + "\t" + sample.isClient + "\t" + sample.sessionStarted + "\t" + sample.loading
                        + "\t" + sample.sameRoom + "\t" + sample.inputOverridden + "\t" + sample.dead + "\t" + sample.ghost
                        + "\t" + sample.health.ToString("R", CultureInfo.InvariantCulture) + "\t" + sample.actors
                        + "\t" + sample.nativeAi + "\t" + sample.projectileStates);
            }
            CaptureProbeScreenshot(Path.Combine(output, "pair-combat-end.png"));
            yield return DrainProbeCaptures();
        }
    }
}
