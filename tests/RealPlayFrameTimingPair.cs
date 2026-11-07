using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool frameTimingPair, lightRecording;

    private void ConfigureFrameTimingPair()
    {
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
        public string status, role;
        public int firstFrame, lastFrame, frames;
        public bool productAcceptance;
        public long startTicks, endTicks;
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
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = int.Parse(Arg("-etgm-pair-fps"), CultureInfo.InvariantCulture);
        int frames = int.Parse(Arg("-etgm-pair-frames"), CultureInfo.InvariantCulture);
        FrameTimingPairRecording recording = new FrameTimingPairRecording {
            status = "RECORDING", role = role, firstFrame = Time.frameCount + 1, frames = frames,
            productAcceptance = false, startTicks = System.Diagnostics.Stopwatch.GetTimestamp()
        };
        recording.lastFrame = recording.firstFrame + frames - 1;
        File.WriteAllText(Path.Combine(output, "frame-timing-pair-start.json"), JsonUtility.ToJson(ReadFrameTimingPairState(), true));
        File.WriteAllText(Path.Combine(output, "frame-timing-pair.json"), JsonUtility.ToJson(recording, true));
        passiveRecorderReady = true;
        while (Time.frameCount <= recording.lastFrame) yield return null;
        File.WriteAllText(Path.Combine(output, "frame-timing-pair-end.json"), JsonUtility.ToJson(ReadFrameTimingPairState(), true));
        recording.endTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        recording.status = "RECORDED";
        File.WriteAllText(Path.Combine(output, "frame-timing-pair.json"), JsonUtility.ToJson(recording, true));
    }
}
