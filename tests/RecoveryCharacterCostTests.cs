using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Object
    {
        public static FoyerCharacterSelectFlag[] flags = new FoyerCharacterSelectFlag[0];
        public static Target[] FindObjectsOfType<Target>() { return (Target[])(object)flags; }
        public static void Destroy(GameObject target) { target.destroyed = true; }
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            GameObject instance = new GameObject(prefab.name + "(Clone)");
            instance.transform.position = position;
            instance.player = new PlayerController { characterIdentity = prefab.player.characterIdentity, gameObject = instance };
            Foyer.Instance.created++;
            return instance;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 Lerp(Vector2 start, Vector2 end, float fraction)
        {
            return new Vector2 { x = start.x + (end.x - start.x) * fraction, y = start.y + (end.y - start.y) * fraction };
        }
    }
    public struct Vector3 { public float x, y, z; public Vector2 XY() { return new Vector2 { x = x, y = y }; } }
    public struct Quaternion { public static Quaternion identity; }
    public static class Mathf { public static float SmoothStep(float start, float end, float value) { return start + (end - start) * value; } }
    public sealed class WaitForSeconds { public WaitForSeconds(float seconds) { } }
    public static class Debug { public static void Log(object message) { } }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject
    {
        public readonly Transform transform = new Transform();
        public bool activeSelf = true, destroyed;
        public string name;
        public PlayerController player;
        public GameObject(string label) { name = label; }
        public void SetActive(bool value) { activeSelf = value; }
        public Target AddComponent<Target>() where Target : class, new()
        {
            Target component = new Target();
            FoyerCharacterSelectFlag flag = component as FoyerCharacterSelectFlag;
            if (flag != null) flag.gameObject = this;
            return component;
        }
        public Target GetComponent<Target>() where Target : class { return player as Target; }
    }
}

public enum PlayableCharacters { Pilot = 0, Eevee = 9, Gunslinger = 10 }
public enum TrackedStats { META_CURRENCY }
public sealed class SpeculativeRigidbody { public bool enabled = true; }
public sealed class CharacterSelectIdleDoer { public bool enabled; }
public class BraveBehaviour
{
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject("flag");
    public UnityEngine.Transform transform { get { return gameObject.transform; } }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public object sprite = new object();
    private readonly CharacterSelectIdleDoer idle = new CharacterSelectIdleDoer();
    public Target GetComponent<Target>() where Target : class
    {
        return typeof(Target) == typeof(SpeculativeRigidbody) ? specRigidbody as Target : idle as Target;
    }
}
public static class SpriteOutlineManager { public static void RemoveOutlineFromSprite(object sprite, bool deparent) { } }
public sealed class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public int registrations;
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { registrations++; }
}
public sealed class PlayerController
{
    public PlayableCharacters characterIdentity;
    public UnityEngine.GameObject gameObject;
    public string name { get { return gameObject.name; } }
    public int PlayerIDX;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly HashSet<string> inputOverrides = new HashSet<string>();
    public void SwapToAlternateCostume() { throw new Exception("Recovery must not select an alternate costume"); }
    public void SetInputOverride(string reason) { inputOverrides.Add(reason); }
    public void ClearInputOverride(string reason) { inputOverrides.Remove(reason); }
}
public sealed class CameraController
{
    public float OverrideRecoverySpeed;
    public UnityEngine.Vector2 OverridePosition;
    public void SetManualControl(bool manualControl) { }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static UnityEngine.GameObject PlayerPrefabForNewGame;
    public const float INVARIANT_DELTA_TIME = 0.1f;
    public readonly CameraController MainCameraController = new CameraController();
    public bool IsSelectingCharacter = true;
    public PlayerController PrimaryPlayer;
}
public static class BraveResources
{
    public static object Load(string path)
    {
        UnityEngine.GameObject prefab = new UnityEngine.GameObject(path);
        prefab.player = new PlayerController { gameObject = prefab,
            characterIdentity = (PlayableCharacters)Enum.Parse(typeof(PlayableCharacters), path.Substring(6)) };
        return prefab;
    }
}
public sealed class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public void ShowCoreUI(string reason) { Foyer.Instance.uiChanges++; }
}
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int meta, feeWrites, sessions, statReads;
    public void BeginNewSession(PlayerController player) { sessions++; }
    public float GetPlayerStatValue(TrackedStats stat) { statReads++; return meta; }
    public void RegisterStatChange(TrackedStats stat, float amount) { meta += (int)amount; feeWrites++; }
}
public static class CharacterSelectController
{
    public static string GetCharacterPathFromIdentity(PlayableCharacters character) { return "Player" + character; }
}
public sealed partial class FoyerCharacterSelectFlag : BraveBehaviour
{
    public string CharacterPrefabPath;
    public bool IsEevee, IsGunslinger, unlocked = true;
    private bool m_isAlternateCostume;
    public bool IsAlternateCostume { get { return m_isAlternateCostume; } set { m_isAlternateCostume = value; } }
    public bool visible { get { return gameObject.activeSelf; } }
    public bool rigidbody { get { return specRigidbody.enabled; } }
    public bool PrerequisitesFulfilled() { return unlocked; }
}
public sealed partial class Foyer
{
    public static bool DoMainMenu;
    public static Foyer Instance = new Foyer();
    public FoyerCharacterSelectFlag CurrentSelectedCharacterFlag;
    public bool IsCurrentlyPlayingCharacterSelect;
    public event Action<PlayerController> OnPlayerCharacterChanged;
    public readonly List<IEnumerator> routines = new List<IEnumerator>();
    public int created, uiChanges;
    public void StartCoroutine(IEnumerator routine)
    {
        if (routine.MoveNext()) routines.Add(routine);
    }
    public void CompleteCoroutines()
    {
        foreach (IEnumerator routine in routines.ToArray()) while (routine.MoveNext()) { }
        routines.Clear();
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RecoveryInventory { public byte character; }
        private sealed class ClientRecoveryJournal { public RecoveryInventory inventory; }
        private sealed class CheckpointPlayer { public RecoveryInventory inventory; }
        private sealed class HostCheckpoint
        {
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }
        private bool IsClient, hostContinuationPending;
        private HostCheckpoint continuingHostCheckpoint;
        private ClientRecoveryJournal pendingClientJournal;
        private bool recoverySelectingCharacter;
        private string recoveryError = "";
        private void SetRecoveryError(string message) { recoveryError = message; }
        private void LogBoth(string message) { }
        private static int checks, failures;
        private static void Check(string name, bool success)
        {
            checks++;
            if (!success) failures++;
            Console.WriteLine((success ? "PASS " : "FAIL ") + name);
        }
        private static FoyerCharacterSelectFlag Flag(PlayableCharacters character, bool unlocked)
        {
            return new FoyerCharacterSelectFlag { CharacterPrefabPath = CharacterSelectController.GetCharacterPathFromIdentity(character),
                IsEevee = character == PlayableCharacters.Eevee, IsGunslinger = character == PlayableCharacters.Gunslinger,
                unlocked = unlocked };
        }
        private static EtgMultiplayerPlugin Fresh(PlayableCharacters character, FoyerCharacterSelectFlag flag, int meta)
        {
            GameManager.Instance = new GameManager();
            GameStatsManager.Instance = new GameStatsManager { meta = meta };
            PhysicsEngine.Instance = new PhysicsEngine();
            Foyer.Instance = new Foyer();
            Foyer.Instance.OnPlayerCharacterChanged += flag.OnSelectedCharacterCallback;
            Foyer.DoMainMenu = false;
            UnityEngine.Object.flags = new[] { flag };
            return new EtgMultiplayerPlugin { pendingClientJournal = new ClientRecoveryJournal {
                inventory = new RecoveryInventory { character = (byte)character } } };
        }
        private static void TestSameHighlight(PlayableCharacters character)
        {
            FoyerCharacterSelectFlag saved = Flag(character, true);
            EtgMultiplayerPlugin client = Fresh(character, saved, 0);
            Foyer.Instance.CurrentSelectedCharacterFlag = saved;
            Check("highlight-alone-has-no-player-" + character, GameManager.Instance.PrimaryPlayer == null
                && Foyer.Instance.created == 0 && GameStatsManager.Instance.sessions == 0);
            client.SelectRecoveredCharacter();
            PlayerController restored = GameManager.Instance.PrimaryPlayer;
            Check("same-highlight-restores-saved-player-" + character, restored != null
                && restored.characterIdentity == character && Foyer.Instance.created == 1
                && GameStatsManager.Instance.sessions == 1 && client.recoverySelectingCharacter);
            Check("same-highlight-restores-without-fee-or-balance-gate-" + character,
                GameStatsManager.Instance.meta == 0 && GameStatsManager.Instance.feeWrites == 0
                && GameStatsManager.Instance.statReads == 0 && saved.IsEevee == (character == PlayableCharacters.Eevee)
                && saved.IsGunslinger == (character == PlayableCharacters.Gunslinger));
            Check("same-highlight-native-first-segment-complete-" + character, restored != null
                && !saved.visible && !saved.rigidbody && Foyer.Instance.uiChanges == 1
                && !GameManager.Instance.IsSelectingCharacter && !Foyer.Instance.IsCurrentlyPlayingCharacterSelect
                && restored.inputOverrides.Contains("extra foyer delay") && PhysicsEngine.Instance.registrations == 0);
            client.SelectRecoveredCharacter();
            Check("same-highlight-repeat-before-yield-keeps-player-" + character,
                restored != null && ReferenceEquals(restored, GameManager.Instance.PrimaryPlayer)
                && Foyer.Instance.created == 1 && GameStatsManager.Instance.sessions == 1 && GameStatsManager.Instance.feeWrites == 0);
            Foyer.Instance.CompleteCoroutines();
            client.recoverySelectingCharacter = false;
            client.SelectRecoveredCharacter();
            Check("same-highlight-repeat-after-yield-keeps-player-" + character,
                restored != null && ReferenceEquals(restored, GameManager.Instance.PrimaryPlayer)
                && Foyer.Instance.created == 1 && GameStatsManager.Instance.sessions == 1
                && GameStatsManager.Instance.feeWrites == 0 && restored.inputOverrides.Count == 0
                && PhysicsEngine.Instance.registrations == 1 && !client.recoverySelectingCharacter);
        }
        public static int Main()
        {
            foreach (PlayableCharacters character in new[] { PlayableCharacters.Eevee, PlayableCharacters.Gunslinger, PlayableCharacters.Pilot })
                TestSameHighlight(character);
            FoyerCharacterSelectFlag eevee = Flag(PlayableCharacters.Eevee, true);
            EtgMultiplayerPlugin client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Check("unlocked-low-balance-recovery-flag-admitted", ReferenceEquals(RecoveredCharacterFlag(
                new List<FoyerCharacterSelectFlag>(UnityEngine.Object.flags), client.pendingClientJournal.inventory), eevee)
                && GameStatsManager.Instance.statReads == 0);
            eevee.unlocked = false;
            Check("locked-recovery-flag-still-rejected", RecoveredCharacterFlag(
                new List<FoyerCharacterSelectFlag>(UnityEngine.Object.flags), client.pendingClientJournal.inventory) == null);
            eevee.unlocked = true;
            eevee.IsAlternateCostume = true;
            FoyerCharacterSelectFlag foreign = Flag(PlayableCharacters.Gunslinger, true);
            Check("alternate-and-foreign-recovery-flags-still-rejected", RecoveredCharacterFlag(
                new List<FoyerCharacterSelectFlag> { eevee, foreign }, client.pendingClientJournal.inventory) == null);
            eevee.IsAlternateCostume = false;
            client.SelectRecoveredCharacter();
            Check("client-restores-low-balance-eevee-without-fee", GameManager.Instance.PrimaryPlayer.characterIdentity
                == PlayableCharacters.Eevee && GameStatsManager.Instance.meta == 0 && GameStatsManager.Instance.feeWrites == 0
                && eevee.IsEevee && !eevee.IsGunslinger);
            client.SelectRecoveredCharacter();
            Check("client-repeated-selector-does-not-create-or-charge-twice", Foyer.Instance.created == 1
                && GameStatsManager.Instance.feeWrites == 0);
            Check("native-first-segment-creation-and-ui-retained", GameStatsManager.Instance.sessions == 1
                && Foyer.Instance.uiChanges == 1 && !eevee.visible && !eevee.rigidbody);
            Foyer.Instance.CompleteCoroutines();
            Check("fee-markers-restored-before-next-coroutine-segment", eevee.IsEevee && !eevee.IsGunslinger
                && Foyer.Instance.uiChanges == 1 && PhysicsEngine.Instance.registrations == 1
                && GameManager.Instance.PrimaryPlayer.inputOverrides.Count == 0);

            FoyerCharacterSelectFlag locked = Flag(PlayableCharacters.Eevee, false);
            client = Fresh(PlayableCharacters.Eevee, locked, 0);
            Foyer.Instance.CurrentSelectedCharacterFlag = locked;
            client.SelectRecoveredCharacter();
            Check("client-locked-character-not-granted", GameManager.Instance.PrimaryPlayer == null
                && client.recoveryError.Length > 0 && GameStatsManager.Instance.feeWrites == 0);
            UnityEngine.Object.flags = new FoyerCharacterSelectFlag[0];
            client.SelectRecoveredCharacter();
            Check("empty-foyer-waits-without-fee", GameManager.Instance.PrimaryPlayer == null && !client.recoverySelectingCharacter);
            eevee = Flag(PlayableCharacters.Eevee, true);
            client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            PlayerController existing = new PlayerController { characterIdentity = PlayableCharacters.Pilot };
            GameManager.Instance.PrimaryPlayer = existing;
            Foyer.Instance.CurrentSelectedCharacterFlag = eevee;
            client.SelectRecoveredCharacter();
            Check("existing-player-is-not-reselected", Foyer.Instance.created == 0
                && ReferenceEquals(existing, GameManager.Instance.PrimaryPlayer) && !client.recoverySelectingCharacter
                && GameStatsManager.Instance.sessions == 0 && GameStatsManager.Instance.feeWrites == 0);
            GameManager.Instance.PrimaryPlayer = null;
            Foyer.DoMainMenu = true;
            client.SelectRecoveredCharacter();
            Check("main-menu-selector-waits", Foyer.Instance.created == 0 && !client.recoverySelectingCharacter);
            Foyer.DoMainMenu = false;
            client.recoverySelectingCharacter = true;
            client.SelectRecoveredCharacter();
            Check("in-flight-selection-without-player-does-not-reenter", GameManager.Instance.PrimaryPlayer == null
                && Foyer.Instance.created == 0 && GameStatsManager.Instance.feeWrites == 0);
            client.recoverySelectingCharacter = false;
            client.pendingClientJournal = null;
            client.SelectRecoveredCharacter();
            Check("missing-journal-does-not-submit-highlight", GameManager.Instance.PrimaryPlayer == null && Foyer.Instance.created == 0);

            client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Foyer.Instance.CurrentSelectedCharacterFlag = Flag(PlayableCharacters.Pilot, true);
            client.SelectRecoveredCharacter();
            Check("different-highlight-restores-saved-player", GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Eevee
                && Foyer.Instance.created == 1 && GameStatsManager.Instance.feeWrites == 0);
            eevee = Flag(PlayableCharacters.Eevee, true);
            eevee.IsAlternateCostume = true;
            client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Foyer.Instance.CurrentSelectedCharacterFlag = eevee;
            client.SelectRecoveredCharacter();
            Check("same-highlight-alternate-not-granted", GameManager.Instance.PrimaryPlayer == null
                && Foyer.Instance.created == 0 && client.recoveryError.Length > 0 && !client.recoverySelectingCharacter);

            FoyerCharacterSelectFlag gunslinger = Flag(PlayableCharacters.Gunslinger, true);
            EtgMultiplayerPlugin host = Fresh(PlayableCharacters.Gunslinger, gunslinger, 0);
            Check("host-selector-restores-gunslinger-without-new-balance-gate", host.SelectCheckpointCharacter(
                (byte)PlayableCharacters.Gunslinger) && GameManager.Instance.PrimaryPlayer.characterIdentity
                == PlayableCharacters.Gunslinger && GameStatsManager.Instance.feeWrites == 0
                && gunslinger.IsGunslinger && !gunslinger.IsEevee && GameStatsManager.Instance.statReads == 0);
            eevee = Flag(PlayableCharacters.Eevee, true);
            EtgMultiplayerPlugin clientHost = Fresh(PlayableCharacters.Eevee, eevee, 0);
            Check("shared-client-host-selector-restores-eevee-without-fee", clientHost.SelectCheckpointCharacter(
                (byte)PlayableCharacters.Eevee) && GameStatsManager.Instance.meta == 0 && eevee.IsEevee);
            gunslinger = Flag(PlayableCharacters.Gunslinger, false);
            host = Fresh(PlayableCharacters.Gunslinger, gunslinger, 0);
            Check("host-locked-character-not-granted", !host.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger)
                && GameManager.Instance.PrimaryPlayer == null && GameStatsManager.Instance.feeWrites == 0);
            FoyerCharacterSelectFlag hostCore = Flag(PlayableCharacters.Pilot, true);
            host = Fresh(PlayableCharacters.Gunslinger, hostCore, 0);
            host.hostContinuationPending = true;
            host.continuingHostCheckpoint = new HostCheckpoint();
            host.continuingHostCheckpoint.players[0] = new CheckpointPlayer {
                inventory = new RecoveryInventory { character = (byte)PlayableCharacters.Eevee } };
            Check("locked-gunslinger-checkpoint-must-match-character", !host.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger)
                && GameManager.Instance.PrimaryPlayer == null);
            host.continuingHostCheckpoint.players[0].inventory.character = (byte)PlayableCharacters.Gunslinger;
            host.IsClient = true;
            Check("client-cannot-use-host-locked-gunslinger-exception", !host.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger)
                && GameManager.Instance.PrimaryPlayer == null);
            host.IsClient = false;
            Check("matching-host-checkpoint-retains-locked-gunslinger-exception", host.SelectCheckpointCharacter((byte)PlayableCharacters.Gunslinger)
                && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Gunslinger
                && Foyer.Instance.created == 1 && GameStatsManager.Instance.feeWrites == 0 && hostCore.visible && hostCore.rigidbody);

            eevee = Flag(PlayableCharacters.Eevee, true);
            Fresh(PlayableCharacters.Eevee, eevee, 5);
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, eevee));
            Check("normal-selection-eevee-fee-remains-five", GameStatsManager.Instance.meta == 0
                && GameStatsManager.Instance.feeWrites == 1 && eevee.IsEevee);
            gunslinger = Flag(PlayableCharacters.Gunslinger, true);
            Fresh(PlayableCharacters.Gunslinger, gunslinger, 7);
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, gunslinger));
            Check("normal-selection-gunslinger-fee-remains-seven", GameStatsManager.Instance.meta == 0
                && GameStatsManager.Instance.feeWrites == 1 && gunslinger.IsGunslinger);
            GameStatsManager.Instance.meta = 4;
            Check("normal-low-balance-eevee-still-unselectable", !eevee.CanBeSelected());
            GameStatsManager.Instance.meta = 6;
            Check("normal-low-balance-gunslinger-still-unselectable", !gunslinger.CanBeSelected());
            FoyerCharacterSelectFlag core = Flag(PlayableCharacters.Pilot, true);
            Fresh(PlayableCharacters.Pilot, core, 0);
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, core));
            Check("normal-core-character-still-free", GameStatsManager.Instance.feeWrites == 0);
            eevee = Flag(PlayableCharacters.Eevee, true);
            client = Fresh(PlayableCharacters.Eevee, eevee, 0);
            gunslinger = Flag(PlayableCharacters.Gunslinger, true);
            UnityEngine.Object.flags = new[] { eevee, gunslinger };
            Foyer.Instance.OnPlayerCharacterChanged += gunslinger.OnSelectedCharacterCallback;
            client.SelectRecoveredCharacter();
            Check("fee-scope-does-not-change-other-character-flag", gunslinger.IsGunslinger && gunslinger.visible
                && gunslinger.rigidbody && GameStatsManager.Instance.feeWrites == 0);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
