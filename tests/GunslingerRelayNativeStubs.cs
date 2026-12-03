using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { value.destroyed = true; }
        public static void DontDestroyOnLoad(Object value) { }
    }
    public sealed class GameObject : Object
    {
        public string name;
        public PlayerController player;
        public T GetComponent<T>() where T : class { return player as T; }
    }
    public struct Vector3 { public static Vector3 zero { get { return new Vector3(); } } }
    public struct Color { public static Color red { get { return new Color(); } } }
    public static class Time { public static float unscaledTime = 10f, realtimeSinceStartup = 10f; }
    public static class Mathf
    {
        public static int Min(int left, int right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
    public sealed class Material { public Material(object shader) { } }
    public static class Shader { public static object Find(string name) { return name; } }
    public static class Cursor { public static bool visible; }
    public sealed class WaitForSeconds { public WaitForSeconds(float duration) { } }
    public static class Debug { public static void Log(object value) { } public static void LogWarning(object value) { } }
}
public enum PlayableCharacters { Pilot = 0, Convict = 1, Robot = 2, Eevee = 9, Gunslinger = 10 }
public enum ChallengeModeType { None, Challenge }
public enum GungeonFlags { GUNSLINGER_UNLOCKED, TONIC_ACTIVE_IN_FOYER, BOWLER_ACTIVE_IN_FOYER }
public enum CharacterSpecificGungeonFlags { CLEARED_BULLET_HELL, KILLED_PAST }
public enum TrackedStats { ENEMIES_KILLED, TIME_PLAYED }
public enum TrackedMaximums { MOST_ENEMIES_KILLED }
public enum PlayerInputState { AllInput, NoInput }
public sealed class SpeculativeRigidbody
{
    public enum RegistrationState { Unknown, Registered }
    public RegistrationState PhysicsRegistration = RegistrationState.Registered;
}
public sealed class HealthHaver { public bool IsAlive = true; }
public sealed class PlayerController : UnityEngine.Object
{
    public GameObject gameObject;
    public PlayableCharacters characterIdentity;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsUsingAlternateCostume, UsingAlternateStartingGuns, IsGhost;
    public PlayerInputState CurrentInputState;
    public List<int> startingGunIds = new List<int> { 10 }, guns = new List<int>();
    public HashSet<string> inputs = new HashSet<string>();
    public PlayerController(PlayableCharacters character)
    { characterIdentity = character; gameObject = new GameObject { player = this, name = "Player" + character }; guns.Add(10); }
    public void SetInputOverride(string tag) { inputs.Add(tag); }
    public void ClearInputOverride(string tag) { inputs.Remove(tag); }
}
public sealed class EncounterTrackable : UnityEngine.Object { }
public sealed class Gun
{
    public static bool ActiveReloadActivated, ActiveReloadActivatedPlayerTwo;
    public T GetComponent<T>() where T : class { return null; }
}
public static class PickupObjectDatabase { public static object GetById(int id) { return new Gun(); } }
public sealed class GameStats
{
    public float kills, time;
    public void AddStats(GameStats other) { kills += other.kills; time += other.time; }
    public float GetStatValue(TrackedStats stat) { return stat == TrackedStats.ENEMIES_KILLED ? kills : time; }
    public void SetMax(TrackedMaximums stat, float value) { }
}
public partial class GameStatsManager
{
    public static GameStatsManager Instance;
    public bool isTurboMode, rainbowRunToggled;
    public int CurrentEeveeEquipSeed, flagWrites, clearedHell;
    public Action onClearedHell;
    private PlayableCharacters m_sessionCharacter;
    private GameStats m_sessionStats, m_savedSessionStats;
    private readonly List<int> m_sessionSynergies = new List<int>();
    private readonly Dictionary<PlayableCharacters, GameStats> m_characterStats = new Dictionary<PlayableCharacters, GameStats>();
    private readonly List<int> m_singleProcessedEncounterTrackables = new List<int>();
    private sealed class Encounter { public int differentiator; }
    private readonly Dictionary<string, Encounter> m_encounteredTrackables = new Dictionary<string, Encounter>();
    private readonly Dictionary<string, Encounter> m_encounteredRooms = new Dictionary<string, Encounter>();
    private readonly Dictionary<string, int> m_encounteredFlows = new Dictionary<string, int>();
    private readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public bool IsInSession { get { return m_sessionStats != null; } }
    public GameStats Session { get { return m_sessionStats; } }
    public GameStats SavedSession { get { return m_savedSessionStats; } }
    public PlayableCharacters SessionCharacter { get { return m_sessionCharacter; } }
    public void SeedOldSession(PlayableCharacters character)
    {
        m_sessionCharacter = character; m_sessionStats = new GameStats { kills = 37, time = 900 };
        m_savedSessionStats = new GameStats { kills = 9, time = 200 }; m_characterStats[character] = new GameStats();
    }
    public float LifetimeKills(PlayableCharacters character)
    { return m_characterStats.ContainsKey(character) ? m_characterStats[character].kills : 0f; }
    public bool GetFlag(GungeonFlags flag) { return flags.Contains(flag); }
    public void SeedUnlock(bool unlocked) { if (unlocked) flags.Add(GungeonFlags.GUNSLINGER_UNLOCKED); }
    public void SetFlag(GungeonFlags flag, bool value) { flagWrites++; if (value) flags.Add(flag); else flags.Remove(flag); }
    public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags flag, bool value)
    { if (flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL && value) { clearedHell++; if (onClearedHell != null) onClearedHell(); } else flagWrites++; }
    public void SetStat(TrackedStats stat, float value)
    { if (stat == TrackedStats.TIME_PLAYED) m_sessionStats.time = value; else m_sessionStats.kills = value; }
    private int QueryEncounterableDifferentiator(EncounterTrackable item) { return 1; }
    private void HandleEncounteredObject(EncounterTrackable item) { }
    private void SetEncounterableDifferentiator(EncounterTrackable item, int value) { }
}
public static class BraveResources
{
    public static object Load(string name) { return new PlayerController(PlayableCharacters.Gunslinger).gameObject; }
}
public static class ResourceCache
{
    public static object Acquire(string name)
    {
        if (name != "PlayerEevee") throw new InvalidOperationException("Unexpected fixture resource: " + name);
        return new PlayerController(PlayableCharacters.Eevee).gameObject;
    }
}
public static class BraveUtility
{
    public enum LogVerbosity { IMPORTANT }
    public static void Log(string message, Color color, LogVerbosity verbosity) { }
}
public sealed class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public int passes, fades;
    public void RegisterAdditionalRenderPass(Material pass) { passes++; }
    public void FadeToBlack(float duration) { fades++; }
}
public sealed class ChallengeManager : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public static ChallengeModeType ChallengeModeType;
}
public static class SetExoticPlayerFlag { public static void SetGunGame(bool doEffects) { } }
public static class SaveManager { public static int deletes; public static void DeleteCurrentSlotMidGameSave() { deletes++; } }
public static class PickupObject { public static bool RatBeatenAtPunchout; }
public static class BraveCameraUtility { public static object OverrideAspect; }
public static class SuperReaperController { public static bool PreventShooting; }
public static class BossKillCam { public static bool BossDeathCamRunning; public static void ClearPerLevelData() { } }
public static class Exploder { public static Action OnExplosionTriggered; }
public static class MetaInjectionData { public static void ClearBlueprint() { } }
public static class RewardManifest { public static void ClearManifest(object manager) { } }
public sealed class RewardManager { public float AdditionalHeartTierMagnificence; }
public static class BossManager { public static bool HasOverriddenCoreBoss; }
public static class RoomHandler { public static bool HasGivenRoomChestRewardThisRun; }
public static class PassiveItem { public static Dictionary<int, int> ActiveFlagItems = new Dictionary<int, int>(); }
public static class SecretHandshakeItem { public static int NumActive; }
public static class BaseShopController { public static bool HasLockedShopProcedurally; }
public static class Chest
{
    public static bool HasDroppedResourcefulRatNoteThisSession, DoneResourcefulRatMimicThisSession, HasDroppedSerJunkanThisSession;
    public static void ToggleCoopChests(bool coopDead) { }
}
public static class PlayerItem { public static bool AllowDamageCooldownOnActive; }
public static class AIActor { public static float HealthModifier; }
public static class Projectile { public static float BaseEnemyBulletSpeedMultiplier; public static void ResetGlobalProjectileDepth() { } }
public static class BasicBeamController { public static void ResetGlobalBeamHeight() { } }
public static class StaticReferenceManager { public static void ForceClearAllStaticMemory() { } }
public sealed class CameraController : UnityEngine.Object { public bool enabled; }
public sealed class Dungeon { public bool IsGenerating; }
public sealed class DungeonFlowLevelEntry { public bool forceUseIfAvailable; public string flowPath; }
public sealed class GameLevelDefinition
{
    public string dungeonSceneName, dungeonPrefabPath;
    public List<DungeonFlowLevelEntry> flowEntries = new List<DungeonFlowLevelEntry>();
}
public class NativeBehaviour
{
    public GameObject gameObject = new GameObject();
    public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
    public T GetComponentInChildren<T>() where T : class { return null; }
}
public partial class GameManager : NativeBehaviour
{
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum LevelOverrideState { NONE, FOYER, TUTORIAL, END_TIMES }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsCoopPast, IsGunslingerPast, SKIP_FOYER, PVP_ENABLED;
    public static bool IsTurboMode { get { return GameStatsManager.Instance.isTurboMode; } }
    public static bool ForceQuickRestartAlternateCostumeP1, ForceQuickRestartAlternateGunP1,
        ForceQuickRestartAlternateCostumeP2, ForceQuickRestartAlternateGunP2;
    public static GameObject LastUsedPlayerPrefab, LastUsedCoopPlayerPrefab;
    public GameObject PlayerPrefabForNewGame, CoopPlayerPrefabForNewGame;
    public GameMode CurrentGameMode;
    public GameType CurrentGameType;
    public LevelOverrideState CurrentLevelOverrideState;
    public int TargetQuickRestartLevel = -1, LastShortcutFloorLoaded;
    public bool IsLoadingFirstShortcutFloor, IsFoyer, throwOnLoad;
    private bool m_paused, m_loadingLevel, m_preventUnpausing, m_forceSeedUpdate;
    private int m_currentRunSeed = 123, nextLevelIndex = 7;
    private PlayerController[] m_players;
    private PlayerController m_player, m_secondaryPlayer;
    private GameLevelDefinition m_lastLoadedLevelDefinition;
    public PlayerController PrimaryPlayer { get { return m_player; } }
    public PlayerController SecondaryPlayer { get { return m_secondaryPlayer; } }
    public bool IsLoadingLevel { get { return m_loadingLevel; } set { m_loadingLevel = value; } }
    public bool IsPaused { get { return m_paused; } }
    public int CurrentRunSeed { get { return m_currentRunSeed; } set { m_currentRunSeed = value; } }
    public CameraController MainCameraController = new CameraController();
    public RewardManager RewardManager = new RewardManager();
    public Dungeon Dungeon = new Dungeon();
    public string InjectedLevelName, loadedScene;
    public int loads, clearLevelCalls;
    public GameMode loadedMode;
    public int loadedShortcut;
    public bool loadedFirst, playersClearedBeforeLoad;
    public Action onLoad;
    public readonly List<GameLevelDefinition> dungeonFloors = new List<GameLevelDefinition>(), customFloors = new List<GameLevelDefinition>();
    public void SeedPlayers(PlayerController primary, PlayerController secondary, bool array)
    { m_player = primary; m_secondaryPlayer = secondary; m_players = array ? new[] { primary, secondary } : null; }
    public void SetNextLevelIndex(int index) { nextLevelIndex = index; }
    public void InitializeForRunWithSeed(int seed) { m_currentRunSeed = seed; }
    public void ForceUnpause() { m_paused = false; }
    public void ClearPerLevelData() { clearLevelCalls++; }
    public void FlushAudio() { }
    public GameLevelDefinition GetLevelDefinitionFromName(string scene)
    { return dungeonFloors.Find(level => level.dungeonSceneName == scene) ?? customFloors.Find(level => level.dungeonSceneName == scene); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LoadNextLevel()
    {
        playersClearedBeforeLoad = m_player == null && m_secondaryPlayer == null;
        if (onLoad != null) onLoad();
        if (throwOnLoad) throw new InvalidOperationException("fixture loader failure");
        loadedScene = dungeonFloors[nextLevelIndex].dungeonSceneName; nextLevelIndex++;
        loadedMode = CurrentGameMode; loadedShortcut = LastShortcutFloorLoaded; loadedFirst = IsLoadingFirstShortcutFloor;
        loads++;
        m_player = new PlayerController(PlayerPrefabForNewGame.GetComponent<PlayerController>().characterIdentity);
        m_secondaryPlayer = CurrentGameType == GameType.COOP_2_PLAYER
            ? new PlayerController(CoopPlayerPrefabForNewGame.GetComponent<PlayerController>().characterIdentity) : null;
        m_players = m_secondaryPlayer == null ? new[] { m_player } : new[] { m_player, m_secondaryPlayer };
        IsLoadingFirstShortcutFloor = false; m_loadingLevel = false;
    }
    public void LoadCustomLevel(string scene) { loadedScene = scene; loads++; }
    public void LoadCustomFlowForDebug(string flow, string prefab, string scene) { LoadCustomLevel(scene); }
    private void InstantLoadBossRushFloor(int floor) { LoadNextLevel(); }
}
public partial class InfinilichDeathController
{
    public void RunRelayProjection() { IEnumerator routine = OnDeathExplosionsCR(); while (routine.MoveNext()) { } }
}
