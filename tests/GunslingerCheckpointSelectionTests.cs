using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static readonly List<GameObject> objects = new List<GameObject>();
        public bool destroyed, destroyRequested;
        public string name;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static Target[] FindObjectsOfType<Target>() where Target : Component
        {
            List<Target> found = new List<Target>();
            foreach (GameObject owner in objects)
            {
                Target component = owner.GetComponent<Target>();
                if (!owner.destroyed && owner.activeSelf && component != null) found.Add(component);
            }
            return found.ToArray();
        }
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (GameStatsManager.Instance.sessionPrefab != prefab.GetComponent<PlayerController>())
                throw new InvalidOperationException("FAIL native BeginNewSession must precede instantiation");
            GameObject instance = new GameObject(prefab.name + "(Clone)");
            instance.activeSelf = prefab.activeSelf;
            instance.transform.position = position;
            instance.AddComponent<PlayerController>().characterIdentity = prefab.GetComponent<PlayerController>().characterIdentity;
            instance.AddComponent<SpeculativeRigidbody>();
            FixtureTrace.instantiations++;
            FixtureTrace.steps.Add("instantiate");
            return instance;
        }
        public static void Destroy(Object target)
        {
            target.destroyRequested = true;
            if (target.name == "CheckpointGunslingerSelection") FixtureTrace.selectionDestroys++;
        }
        public static void FinishDestruction()
        {
            foreach (GameObject owner in objects)
                if (owner.destroyRequested)
                {
                    owner.destroyed = true;
                    foreach (Component component in owner.components) component.destroyed = true;
                }
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public new string name { get { return gameObject.name; } }
        public Transform transform
        {
            get
            {
                if (gameObject.destroyed) throw new InvalidOperationException("FAIL selection used after destruction");
                return gameObject.transform;
            }
        }
        public Target GetComponent<Target>() where Target : class { return gameObject.GetComponent<Target>(); }
    }
    public sealed class GameObject : Object
    {
        public bool activeSelf = true;
        public readonly Transform transform = new Transform();
        public readonly List<Component> components = new List<Component>();
        public GameObject(string label) { name = label; objects.Add(this); }
        public void SetActive(bool active) { activeSelf = active; }
        public Target AddComponent<Target>() where Target : Component, new()
        {
            Target component = new Target { gameObject = this };
            components.Add(component);
            if (name == "CheckpointGunslingerSelection")
            {
                FixtureTrace.selectionCreates++;
                FixtureTrace.selectionAddedInactive = !activeSelf;
            }
            return component;
        }
        public Target GetComponent<Target>() where Target : class
        {
            foreach (Component component in components) if (component is Target) return component as Target;
            return null;
        }
    }
    public sealed class Transform { public Vector3 position; }
    public struct Vector3 { public float x, y, z; }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 Lerp(Vector2 start, Vector2 end, float amount) { return end; }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class VectorExtensions
    {
        public static Vector2 XY(this Vector3 value) { return new Vector2 { x = value.x, y = value.y }; }
    }
    public static class Mathf { public static float SmoothStep(float start, float end, float amount) { return amount; } }
    public static class Debug { public static void Log(object value) { } }
    public sealed class WaitForSeconds { public WaitForSeconds(float seconds) { } }
    public sealed class Coroutine { }
}

public static class FixtureTrace
{
    public static int instantiations, selectionCreates, selectionDestroys, characterChanges, activeFlagsAtChange;
    public static bool selectionAddedInactive, callbackSawPrimary;
    public static readonly List<string> steps = new List<string>();
    public static void Reset()
    {
        instantiations = selectionCreates = selectionDestroys = characterChanges = activeFlagsAtChange = 0;
        selectionAddedInactive = callbackSawPrimary = false;
        steps.Clear();
    }
}
public class BraveBehaviour : Component
{
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public object sprite = new object();
}
public sealed class SpeculativeRigidbody : Component { public bool enabled = true; }
public sealed class CharacterSelectIdleDoer : Component { public bool enabled = true; }
public sealed class PlayerSpaceshipController : Component { }
public sealed class PlayerController : BraveBehaviour
{
    public PlayableCharacters characterIdentity;
    public int PlayerIDX = -1, costumes;
    public readonly HashSet<string> inputOverrides = new HashSet<string>();
    public void SwapToAlternateCostume() { costumes++; }
    public void SetInputOverride(string reason) { inputOverrides.Add(reason); }
    public void ClearInputOverride(string reason) { inputOverrides.Remove(reason); }
}
public sealed class DungeonPrerequisite
{
    public bool fulfilled;
    public bool CheckConditionsFulfilled() { return fulfilled; }
}
public partial class FoyerCharacterSelectFlag : BraveBehaviour
{
    public string CharacterPrefabPath;
    public bool IsEevee, IsGunslinger;
    public bool m_isAlternateCostume;
    public bool IsAlternateCostume { get { return m_isAlternateCostume; } }
    public DungeonPrerequisite[] prerequisites = new DungeonPrerequisite[0];
}
public partial class Foyer : BraveBehaviour
{
    public static Foyer Instance;
    public static bool DoMainMenu, IsCurrentlyPlayingCharacterSelect;
    public FoyerCharacterSelectFlag CurrentSelectedCharacterFlag;
    public Action<PlayerController> OnPlayerCharacterChanged;
    public readonly List<IEnumerator> routines = new List<IEnumerator>();
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        if (routine.MoveNext()) routines.Add(routine);
        return new Coroutine();
    }
    public void FinishCoroutines()
    {
        while (routines.Count != 0)
            foreach (IEnumerator routine in routines.ToArray())
                if (!routine.MoveNext()) { routines.Remove(routine); ((IDisposable)routine).Dispose(); }
    }
}
public sealed class CameraController
{
    public float OverrideRecoverySpeed;
    public Vector2 OverridePosition;
    public bool manual = true;
    public void SetManualControl(bool manualControl) { manual = manualControl; }
}
public sealed class GameOptions { public PlayableCharacters LastPlayedCharacter = PlayableCharacters.Pilot; }
public partial class GameManager
{
    public static GameManager Instance;
    public static float INVARIANT_DELTA_TIME = 0.25f;
    public static GameOptions Options;
    private static GameObject m_playerPrefabForNewGame;
    public static GameObject LastUsedPlayerPrefab;
    public bool IsSelectingCharacter = true;
    public CameraController MainCameraController = new CameraController();
    private PlayerController primary;
    public PlayerController PrimaryPlayer
    {
        get { return primary; }
        set { primary = value; FixtureTrace.steps.Add("primary"); }
    }
}
public enum TrackedStats { META_CURRENCY }
public enum GungeonFlags { GUNSLINGER_UNLOCKED }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance;
    public int meta, feeWrites, unlockWrites, sessions;
    public bool gunslingerUnlocked;
    public PlayerController sessionPrefab;
    public void BeginNewSession(PlayerController player)
    {
        sessionPrefab = player; sessions++; FixtureTrace.steps.Add("begin-session");
    }
    public void RegisterStatChange(TrackedStats stat, float amount) { meta += (int)amount; feeWrites++; }
    public void SetFlag(GungeonFlags flag, bool value) { gunslingerUnlocked = value; unlockWrites++; }
}
public static class CharacterSelectController
{
    public static string GetCharacterPathFromIdentity(PlayableCharacters character)
    {
        if (character == PlayableCharacters.Pilot) return "PlayerRogue";
        return "Player" + character;
    }
}
public static class BraveResources
{
    public static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    public static GameObject Load(string path) { FixtureTrace.steps.Add("load:" + path); return prefabs[path]; }
}
public sealed class GameUIRoot
{
    public static GameUIRoot Instance;
    public int shown;
    public void ShowCoreUI(string reason) { shown++; }
}
public sealed class PhysicsEngine
{
    public static PhysicsEngine Instance;
    public readonly List<SpeculativeRigidbody> registrations = new List<SpeculativeRigidbody>();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { registrations.Add(body); }
}
public static class SpriteOutlineManager
{
    public static void RemoveOutlineFromSprite(object sprite, bool deparent) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RecoveryInventory { public byte character; }
        private sealed class CheckpointPlayer { public RecoveryInventory inventory; }
        private sealed class HostCheckpoint
        {
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private bool IsClient, hostContinuationPending;
        private HostCheckpoint continuingHostCheckpoint;
        private static int checks;
        private void LogBoth(string message) { }
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("FAIL " + label);
            Console.WriteLine("PASS " + label);
        }
        private static FoyerCharacterSelectFlag AddFlag(PlayableCharacters character, bool unlocked)
        {
            GameObject owner = new GameObject("Flag" + character);
            owner.transform.position = new Vector3 { x = 12f, y = 9f, z = 1f };
            owner.AddComponent<SpeculativeRigidbody>(); owner.AddComponent<CharacterSelectIdleDoer>();
            FoyerCharacterSelectFlag flag = owner.AddComponent<FoyerCharacterSelectFlag>();
            flag.CharacterPrefabPath = CharacterSelectController.GetCharacterPathFromIdentity(character);
            flag.IsGunslinger = character == PlayableCharacters.Gunslinger;
            flag.IsEevee = character == PlayableCharacters.Eevee;
            flag.prerequisites = new[] { new DungeonPrerequisite { fulfilled = unlocked } };
            if (flag.PrerequisitesFulfilled()) Foyer.Instance.OnPlayerCharacterChanged += flag.OnSelectedCharacterCallback;
            else UnityEngine.Object.Destroy(owner);
            return flag;
        }
        private static EtgMultiplayerPlugin Fresh(bool unlocked)
        {
            UnityEngine.Object.objects.Clear(); BraveResources.prefabs.Clear(); FixtureTrace.Reset();
            GameManager.Instance = new GameManager(); GameManager.Options = new GameOptions();
            GameManager.PlayerPrefabForNewGame = null; GameManager.LastUsedPlayerPrefab = null;
            GameStatsManager.Instance = new GameStatsManager { gunslingerUnlocked = unlocked };
            GameUIRoot.Instance = new GameUIRoot(); PhysicsEngine.Instance = new PhysicsEngine();
            Foyer.Instance = new GameObject("Foyer").AddComponent<Foyer>();
            Foyer.DoMainMenu = Foyer.IsCurrentlyPlayingCharacterSelect = false;
            foreach (PlayableCharacters character in new[] { PlayableCharacters.Pilot, PlayableCharacters.Gunslinger,
                PlayableCharacters.Eevee, PlayableCharacters.Robot })
            {
                string path = CharacterSelectController.GetCharacterPathFromIdentity(character);
                GameObject prefab = new GameObject(path); prefab.SetActive(false);
                prefab.AddComponent<PlayerController>().characterIdentity = character;
                BraveResources.prefabs.Add(path, prefab);
            }
            Foyer.Instance.CurrentSelectedCharacterFlag = AddFlag(PlayableCharacters.Pilot, true);
            AddFlag(PlayableCharacters.Gunslinger, unlocked);
            UnityEngine.Object.FinishDestruction();
            Foyer.Instance.OnPlayerCharacterChanged += delegate(PlayerController player) {
                FixtureTrace.characterChanges++;
                FixtureTrace.activeFlagsAtChange = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>().Length;
                FixtureTrace.callbackSawPrimary = ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)
                    && player.PlayerIDX == 0 && player.gameObject.activeSelf;
                FixtureTrace.steps.Add("character-changed");
            };
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hostContinuationPending = true,
                continuingHostCheckpoint = new HostCheckpoint() };
            plugin.continuingHostCheckpoint.players.Add(0, new CheckpointPlayer {
                inventory = new RecoveryInventory { character = (byte)PlayableCharacters.Gunslinger } });
            return plugin;
        }
        private static void TestLockedHost()
        {
            EtgMultiplayerPlugin plugin = Fresh(false);
            FoyerCharacterSelectFlag original = Foyer.Instance.CurrentSelectedCharacterFlag;
            int callbacks = Foyer.Instance.OnPlayerCharacterChanged.GetInvocationList().Length;
            Check(UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>().Length == 1,
                "fixture setup removes locked Gunslinger flag before recovery");
            Check(plugin.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger),
                "authorized host checkpoint selects locked Gunslinger without a live flag");
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(player != null && player.characterIdentity == PlayableCharacters.Gunslinger && player.PlayerIDX == 0
                && player.gameObject.activeSelf && player.transform.position.x == original.transform.position.x
                && GameStatsManager.Instance.sessions == 1 && FixtureTrace.instantiations == 1,
                "native selection creates and publishes checkpoint character at a Foyer position");
            Check(FixtureTrace.callbackSawPrimary && FixtureTrace.characterChanges == 1
                && FixtureTrace.steps.IndexOf("begin-session") < FixtureTrace.steps.IndexOf("instantiate")
                && FixtureTrace.steps.IndexOf("instantiate") < FixtureTrace.steps.IndexOf("primary")
                && FixtureTrace.steps.IndexOf("primary") < FixtureTrace.steps.IndexOf("character-changed")
                && ReferenceEquals(GameManager.LastUsedPlayerPrefab, BraveResources.prefabs["PlayerGunslinger"])
                && GameManager.PlayerPrefabForNewGame == null && GameManager.Options.LastPlayedCharacter == PlayableCharacters.Pilot,
                "native prefab session primary and character notification order is retained");
            Check(FixtureTrace.selectionCreates == 1 && FixtureTrace.selectionAddedInactive && FixtureTrace.selectionDestroys == 1
                && FixtureTrace.activeFlagsAtChange == 1 && UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>().Length == 1
                && Foyer.Instance.OnPlayerCharacterChanged.GetInvocationList().Length == callbacks
                && ReferenceEquals(Foyer.Instance.CurrentSelectedCharacterFlag, original),
                "temporary selection is inactive unregistered and scheduled for destruction");
            Check(GameStatsManager.Instance.meta == 0 && GameStatsManager.Instance.feeWrites == 0
                && GameStatsManager.Instance.unlockWrites == 0 && !GameStatsManager.Instance.gunslingerUnlocked,
                "locked continuation neither charges currency nor unlocks Gunslinger");
            Check(!GameManager.Instance.IsSelectingCharacter && !Foyer.IsCurrentlyPlayingCharacterSelect
                && GameUIRoot.Instance.shown == 1 && !GameManager.Instance.MainCameraController.manual
                && player.inputOverrides.Contains("extra foyer delay"),
                "native Foyer UI camera and input delay complete selection");
            UnityEngine.Object.FinishDestruction();
            Foyer.Instance.FinishCoroutines();
            Check(!player.inputOverrides.Contains("extra foyer delay") && PhysicsEngine.Instance.registrations.Contains(player.specRigidbody),
                "native coroutine tail completes after temporary selection destruction");
            foreach (GameObject owner in UnityEngine.Object.objects)
                if (owner.name == "CheckpointGunslingerSelection") Check(owner.destroyed, "temporary selection does not survive recovery");
            Check(!plugin.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger) && FixtureTrace.instantiations == 1
                && GameStatsManager.Instance.sessions == 1, "repeated selection does not replace an existing player");
        }
        private static void TestFallbackScope()
        {
            foreach (string state in new[] { "client", "not-pending", "no-checkpoint", "other-checkpoint", "other-character",
                "main-menu", "no-foyer", "no-flags" })
            {
                EtgMultiplayerPlugin plugin = Fresh(false);
                byte requested = (byte)PlayableCharacters.Gunslinger;
                if (state == "client") plugin.IsClient = true;
                if (state == "not-pending") plugin.hostContinuationPending = false;
                if (state == "no-checkpoint") plugin.continuingHostCheckpoint = null;
                if (state == "other-checkpoint") plugin.continuingHostCheckpoint.players[0].inventory.character = (byte)PlayableCharacters.Pilot;
                if (state == "other-character") requested = (byte)PlayableCharacters.Robot;
                if (state == "main-menu") Foyer.DoMainMenu = true;
                if (state == "no-foyer") Foyer.Instance = null;
                if (state == "no-flags")
                    foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
                        flag.gameObject.SetActive(false);
                Check(!plugin.SelectCheckpointCharacter(requested) && GameManager.Instance.PrimaryPlayer == null
                    && FixtureTrace.selectionCreates == 0 && FixtureTrace.instantiations == 0 && GameStatsManager.Instance.sessions == 0,
                    "fallback retains existing continuation and Foyer boundary " + state);
            }
        }
        private static void TestExistingFlags()
        {
            foreach (bool client in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(true); plugin.IsClient = client;
                if (client) { plugin.continuingHostCheckpoint = null; plugin.hostContinuationPending = false; }
                FoyerCharacterSelectFlag slinger = null;
                foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
                    if (flag.IsGunslinger) slinger = flag;
                Check(plugin.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger)
                    && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Gunslinger
                    && FixtureTrace.selectionCreates == 0 && !slinger.gameObject.activeSelf && slinger.IsGunslinger
                    && GameStatsManager.Instance.feeWrites == 0 && GameStatsManager.Instance.meta == 0,
                    "existing unlocked flag keeps native cost-free recovery " + client);
                Foyer.Instance.FinishCoroutines();
                GameStatsManager.Instance.meta = 20;
                slinger.OnSelectedCharacterCallback(GameManager.Instance.PrimaryPlayer);
                Check(GameStatsManager.Instance.meta == 13 && GameStatsManager.Instance.feeWrites == 1,
                    "existing flag retains ordinary native fee after recovery " + client);
            }
            EtgMultiplayerPlugin ordinary = Fresh(false);
            ordinary.continuingHostCheckpoint.players[0].inventory.character = (byte)PlayableCharacters.Pilot;
            Check(ordinary.SelectCheckpointCharacter((byte)PlayableCharacters.Pilot)
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Pilot
                && FixtureTrace.selectionCreates == 0, "ordinary checkpoint still uses existing Foyer flag");
        }
        public static int Main()
        {
            try
            {
                TestLockedHost(); TestFallbackScope(); TestExistingFlags();
                Console.WriteLine("GUNSLINGER_CHECKPOINT_SELECTION checks=" + checks + " failures=0 boundary=EXTRACTED_NATIVE_SELECTION_ENGINE_STANDINS");
                return 0;
            }
            catch (Exception error)
            {
                bool assertion = error.Message.StartsWith("FAIL ", StringComparison.Ordinal);
                Console.Error.WriteLine(assertion ? error.Message : "INFRA " + error);
                return assertion ? 1 : 2;
            }
        }
    }
}
