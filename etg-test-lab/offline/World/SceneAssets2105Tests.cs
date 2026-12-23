using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace UnityEngine.SceneManagement
{
    public struct Scene { }
    public enum LoadSceneMode { Single, Additive }
    public static class SceneManager { public static event Action<Scene, LoadSceneMode> sceneLoaded; }
}

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static int SceneSearches, AssetSearches, Clones;
        private static class Data<T> { public static T[] Scene = new T[0], Assets = new T[0]; }
        public static void SceneObjects<T>(params T[] values) { Data<T>.Scene = values; }
        public static void Assets<T>(params T[] values) { Data<T>.Assets = values; }
        public static T[] FindObjectsOfType<T>() { SceneSearches++; return (T[])Data<T>.Scene.Clone(); }
        public static T FindObjectOfType<T>() { T[] all = FindObjectsOfType<T>(); return all.Length == 0 ? default(T) : all[0]; }
        public static T[] FindAssets<T>() { AssetSearches++; return (T[])Data<T>.Assets.Clone(); }
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        { Clones++; return new GameObject { scene = original.scene }; }
        public static void Destroy(Object value) { value.destroyed = true; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public sealed class Scene
    {
        public bool valid = true;
        public int RootQueries;
        public List<GameObject> Roots = new List<GameObject>();
        public bool IsValid() { return valid; }
        public void GetRootGameObjects(List<GameObject> result) { RootQueries++; result.Clear(); result.AddRange(Roots); }
    }
    public class GameObject : Object
    {
        public static GameObject Find(string name) { return null; }
        public static int ComponentQueries;
        public Scene scene = new Scene();
        public bool activeInHierarchy = true;
        public readonly List<Component> components = new List<Component>();
        public T GetComponent<T>() where T : Component
        {
            ComponentQueries++;
            foreach (Component value in components)
                if (value is T && value != null) return (T)value;
            return null;
        }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : Component
        {
            result.Clear();
            if (includeInactive || activeInHierarchy)
                foreach (Component value in components)
                    if (value is T && value != null) result.Add((T)value);
        }
        public T Add<T>(T value) where T : Component { value.gameObject = this; components.Add(value); return value; }
    }
    public class Transform
    {
        public Vector3 position;
        public GameObject Root;
        public T GetComponentInChildren<T>(bool includeInactive) where T : Component
        { return Root != null && (includeInactive || Root.activeInHierarchy) ? Root.GetComponent<T>() : null; }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public struct Vector2 { public static Vector2 one; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public struct Quaternion { public static Quaternion identity; }
    public class Texture : Object { }
    public class Shader : Object { }
    public class Material : Object { public Texture mainTexture; }
    public class AssetBundle : Object
    {
        public static int NameQueries, Loads;
        public bool isStreamedSceneAssetBundle;
        public string[] Names = new string[0];
        public GameObject Asset;
        public string[] GetAllAssetNames() { NameQueries++; return (string[])Names.Clone(); }
        public T LoadAsset<T>(string path) where T : Object { Loads++; return Asset as T; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Resources { public static T[] FindObjectsOfTypeAll<T>() { return Object.FindAssets<T>(); } }
}

namespace Dungeonator
{
    public class Dungeon : Component { public DungeonData data = new DungeonData(); }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class RoomHandler
    {
        public Transform hierarchyParent;
        public static readonly List<PileOfDarkSoulsPickup> unassignedInteractableObjects = new List<PileOfDarkSoulsPickup>();
    }
}
namespace HutongGames.PlayMaker
{
    public class PlayMakerFSM : MonoBehaviour { public TestFsm Fsm = new TestFsm(); public string FsmName; }
    public class TestFsm { public TestTransition[] GlobalTransitions = new TestTransition[0]; }
    public class TestTransition { public string EventName; }
}

public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer;
}
public class AIActor : Component { }
public class ResourcefulRatController : Component { public GameObject[] MouseTraps; }
public class ResourcefulRatBossRoomController : Component { }
public class MetalGearRatRoomController : Component { }
public class ResourcefulRatRewardRoomController : Component { }
public class BulletPastRoomController : Component
{
    public enum BulletRoomCategory { ROOM_A, ROOM_C }
    public BulletRoomCategory RoomIdentifier;
}
public class SpeculativeRigidbody : Component { public void Initialize() { } }
public static class EnemyDatabase
{
    public static AIActor Rat;
    public static int Reads;
    public static AIActor GetOrLoadByGuid(string guid) { Reads++; return Rat; }
}
public class BabyDragunController : Component { }
public class SkyRocket : Component { }
public class DungeonDoorController : Component { }
public class DungeonDoorSubsidiaryBlocker : Component { }
public class BossDoorMimicIntroDoer : Component { }
public static class DoorLordSceneWire
{
    public struct Frame { public float doorX, doorY, doorZ; }
}
public struct RatBossRoomFrame { public uint Sequence; public byte FlagsOrVariant; public float X, Y; }
public class PlayerController : Component { public int PlayerIDX; }
public class PileOfDarkSoulsPickup : Component { public int TargetPlayerID; }
public class tk2dSpriteCollectionData : Component
{
    public string spriteCollectionName;
    public tk2dSpriteCollectionData inst { get { return this; } }
    public Material[] materialInsts;
    public Texture[] textures;
}
public static class BraveResources { public static void Load(string name) { } }
public static class ResourceManager { public static Dictionary<string, AssetBundle> LoadedBundles = new Dictionary<string, AssetBundle>(); }
public static class ShaderCache { public static int Reads; public static Shader Acquire(string name) { Reads++; return null; } }
public class GameActorFireEffect { }
public class GoopDefinition : UnityEngine.Object { public GameActorFireEffect fireEffect; }
public class Foyer : UnityEngine.Object
{
    public static Foyer Instance = new Foyer();
    public static bool DoMainMenu;
    public FoyerCharacterSelectFlag CurrentSelectedCharacterFlag;
}
public class FoyerCharacterSelectFlag : Component
{
    public string CharacterPrefabPath;
    public bool IsAlternateCostume, Unlocked = true;
    public bool PrerequisitesFulfilled() { return Unlocked; }
}
public enum PlayableCharacters { Starting, Saved }
public static class CharacterSelectController { public static string GetCharacterPathFromIdentity(PlayableCharacters id) { return id.ToString(); } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private class RecoveryInventory { public int character; }
        private class ClientRecoveryJournal { public RecoveryInventory inventory = new RecoveryInventory { character = 1 }; }
        private ClientRecoveryJournal pendingClientJournal;
        private bool recoverySelectingCharacter;
        private FoyerCharacterSelectFlag selectedFlag;
        private int recoveryErrors, enemyResolverCalls;
        private static int checks, failures;

        private void ResolveEnemyResourcePrefab(string guid) { enemyResolverCalls++; }
        private static FieldInfo PastSceneField(Type type, string member) { return type.GetField(member); }
        private void LogBoth(string text) { }
        private void SetRecoveryError(string text) { recoveryErrors++; }
        private void StartRecoveryCharacterSelection(FoyerCharacterSelectFlag flag) { selectedFlag = flag; }
        private static void Check(bool pass, string name)
        {
            checks++;
            if (!pass) { failures++; Console.WriteLine("FAIL " + name); }
        }

        private static void TestAssets()
        {
            var plugin = new EtgMultiplayerPlugin();
            UnityEngine.Object.AssetSearches = UnityEngine.Object.SceneSearches = 0;
            UnityEngine.Object.SceneObjects<DungeonDoorController>();
            var doorScene = new DoorLordScene();
            var frame = new DoorLordSceneWire.Frame { doorX = 5f };
            Time.unscaledTime = 0f;
            Check(FindDoorLordDoor(doorScene, frame) == null && UnityEngine.Object.SceneSearches == 1, "door first miss at time zero");
            var far = new DungeonDoorController { name = "GungeonBossDoorFar" };
            var near = new DungeonDoorController { name = "GungeonBossDoorNear" };
            near.transform.position = new Vector3(5f, 0f, 0f);
            UnityEngine.Object.SceneObjects(far, near);
            Time.unscaledTime = 0.49f;
            Check(FindDoorLordDoor(doorScene, frame) == null && UnityEngine.Object.SceneSearches == 1, "door miss suppresses retries until due");
            Check(FindDoorLordDoor(new DoorLordScene(), frame) == near, "new door episode does not inherit cooldown");
            Time.unscaledTime = 0.5f;
            Check(FindDoorLordDoor(doorScene, frame) == near, "door retry preserves nearest selection");

            var prefab = new GameObject();
            int reads = GameObject.ComponentQueries;
            Check(!plugin.IsBabyDragunPrefab(prefab) && !plugin.IsBabyDragunPrefab(prefab)
                && GameObject.ComponentQueries == reads + 1, "Baby Dragun caches component miss by prefab reference");
            var replaced = new GameObject();
            replaced.Add(new BabyDragunController());
            Check(plugin.IsBabyDragunPrefab(replaced), "different prefab is independent of prior miss");
            prefab.Add(new BabyDragunController());
            Time.unscaledTime = 2.49f;
            Check(!plugin.IsBabyDragunPrefab(prefab), "prefab retry not early");
            Time.unscaledTime = 2.5f;
            Check(plugin.IsBabyDragunPrefab(prefab), "same prefab can gain the component later");

            Time.unscaledTime = 10f;
            var rocket = new RocketFrame { ownerGuid = "owner", template = "rocket" };
            var sceneRocket = new SkyRocket { name = "rocket" };
            UnityEngine.Object.Assets(sceneRocket);
            int assets = UnityEngine.Object.AssetSearches;
            Check(plugin.ResolveRocketTemplate(rocket) == null && plugin.ResolveRocketTemplate(rocket) == null
                && UnityEngine.Object.AssetSearches == assets + 1 && plugin.enemyResolverCalls == 1, "rocket ignores scene clones and caches miss");
            var template = new SkyRocket { name = "rocket" };
            template.gameObject.scene.valid = false;
            UnityEngine.Object.Assets(sceneRocket, template);
            Time.unscaledTime = 11.99f;
            Check(plugin.ResolveRocketTemplate(rocket) == null, "rocket miss held for full two seconds");
            Time.unscaledTime = 12f;
            Check(plugin.ResolveRocketTemplate(rocket) == template && plugin.ResolveRocketTemplate(rocket) == template,
                "late rocket prefab converges and stays cached");
            template.destroyed = true;
            var replacement = new SkyRocket { name = "rocket" };
            replacement.gameObject.scene.valid = false;
            UnityEngine.Object.Assets(replacement);
            Check(plugin.ResolveRocketTemplate(rocket) == replacement, "destroyed rocket hit does not poison a replacement");
            plugin.rocketTemplates.Clear();
            assets = UnityEngine.Object.AssetSearches;
            Check(plugin.ResolveRocketTemplate(rocket) == replacement && UnityEngine.Object.AssetSearches == assets + 1,
                "rocket cache reset forces a lookup on next floor");

            var bundle = new AssetBundle();
            ResourceManager.LoadedBundles["fixture"] = bundle;
            UnityEngine.Object.Assets<tk2dSpriteCollectionData>();
            UnityEngine.Object.Assets<Texture>();
            const string collection = "AtlasExact";
            assets = UnityEngine.Object.AssetSearches;
            int paths = AssetBundle.NameQueries;
            Check(plugin.ResolvePastSceneTexture(collection) == null && LoadPastSceneCollection(collection) == null
                && plugin.ResolvePastSceneTexture(collection) == null && UnityEngine.Object.AssetSearches == assets + 2
                && AssetBundle.NameQueries == paths + 1, "texture and collection share the miss instead of repeating resource and bundle scans");
            var texture = new Texture { name = "atlas0" };
            var fallbackAtlas = new Texture { name = "atlas0" };
            bundle.Names = new[] { "assets/sprites/atlasexact.prefab" };
            bundle.Asset = new GameObject();
            var loaded = bundle.Asset.Add(new tk2dSpriteCollectionData { spriteCollectionName = collection,
                textures = new[] { fallbackAtlas }, materialInsts = new[] { new Material { mainTexture = texture } } });
            Time.unscaledTime = 13.99f;
            Check(plugin.ResolvePastSceneTexture(collection) == null && AssetBundle.NameQueries == paths + 1, "late bundle does not cause early rescan");
            Time.unscaledTime = 14f;
            Check(plugin.ResolvePastSceneTexture(collection) == texture && LoadPastSceneCollection(collection) == loaded
                && AssetBundle.NameQueries == paths + 2, "late bundle uses exact collection material atlas");

            PastSceneVisual.ClearShaderCache();
            UnityEngine.Object.Assets<Shader>();
            int shaderReads = ShaderCache.Reads;
            Check(PastSceneVisual.FindLoadedShader("ShaderFixture") == null && PastSceneVisual.FindLoadedShader("ShaderFixture") == null
                && ShaderCache.Reads == shaderReads + 1, "shader miss cached before either lookup");
            var shader = new Shader { name = "ShaderFixture" };
            UnityEngine.Object.Assets(shader);
            Time.unscaledTime = 15.99f;
            Check(PastSceneVisual.FindLoadedShader(shader.name) == null, "shader retry not early");
            Time.unscaledTime = 16f;
            Check(PastSceneVisual.FindLoadedShader(shader.name) == shader && PastSceneVisual.FindLoadedShader(shader.name) == shader,
                "late shader found using exact loaded-resource fallback");
            PastSceneVisual.ClearShaderCache();
            Check(PastSceneVisual.FindLoadedShader(shader.name) == shader && ShaderCache.Reads == shaderReads + 3, "shader cache clears at reset");
        }

        private static void TestRat()
        {
            var plugin = new EtgMultiplayerPlugin();
            Time.unscaledTime = 0f;
            UnityEngine.Object.SceneObjects<ResourcefulRatController>();
            EnemyDatabase.Rat = null;
            ResourcefulRatController host = null;
            float retry = 0f;
            int calls = UnityEngine.Object.SceneSearches;
            Check(FindRatSceneController(ref host, ref retry) == null && FindRatSceneController(ref host, ref retry) == null
                && UnityEngine.Object.SceneSearches == calls + 1, "rat host missing controller is cooled down");
            var live = new ResourcefulRatController();
            UnityEngine.Object.SceneObjects(live);
            Time.unscaledTime = 0.5f;
            Check(FindRatSceneController(ref host, ref retry) == live && FindRatSceneController(ref host, ref retry) == live
                && UnityEngine.Object.SceneSearches == calls + 2, "rat host controller binds late and keeps identity");
            host.destroyed = true;
            var newer = new ResourcefulRatController();
            UnityEngine.Object.SceneObjects(newer);
            Check(FindRatSceneController(ref host, ref retry) == newer, "rat destroyed hit refreshes");

            Dungeon dungeon = GameManager.Instance.Dungeon = new Dungeon();
            var roomRoot = new GameObject { activeInHierarchy = false };
            var room = new RoomHandler { hierarchyParent = new Transform { Root = roomRoot } };
            dungeon.data.rooms.Add(room);
            plugin.ResolveClientRatBossRooms();
            ResourcefulRatBossRoomController sleeping = roomRoot.Add(new ResourcefulRatBossRoomController());
            roomRoot.Add(new MetalGearRatRoomController());
            roomRoot.Add(new ResourcefulRatRewardRoomController());
            plugin.ResolveClientRatBossRooms();
            Check(plugin.ratRoomCacheState.clientRatRoomController == null, "client room miss cools down without repeated hierarchy queries");
            Time.unscaledTime = 1f;
            plugin.ResolveClientRatBossRooms();
            Check(plugin.ratRoomCacheState.clientRatRoomController == sleeping && plugin.ratRoomCacheState.clientMechRoom == room && plugin.ratRoomCacheState.clientRewardRoom == room,
                "rat room retry sees inactive controllers");

            UnityEngine.Object.SceneObjects<BulletPastRoomController>();
            calls = UnityEngine.Object.SceneSearches;
            Check(plugin.FindHostBulletRoomCandidates().Length == 0 && plugin.FindHostBulletRoomCandidates().Length == 0
                && UnityEngine.Object.SceneSearches == calls + 1, "Bullet Room C miss is shared");
            var roomC = new BulletPastRoomController { RoomIdentifier = BulletPastRoomController.BulletRoomCategory.ROOM_C };
            var otherRoomC = new BulletPastRoomController { RoomIdentifier = BulletPastRoomController.BulletRoomCategory.ROOM_C };
            UnityEngine.Object.SceneObjects(new BulletPastRoomController(), roomC, otherRoomC);
            Time.unscaledTime = 1.5f;
            BulletPastRoomController[] rooms = plugin.FindHostBulletRoomCandidates();
            Check(rooms.Length == 3 && rooms[1] == roomC && rooms[2] == otherRoomC && plugin.FindHostBulletRoomCandidates() == rooms,
                "Bullet lookup preserves all candidates for original room identity checks without rescanning");

            UnityEngine.Object.SceneObjects<ResourcefulRatController>();
            plugin.ratRoomCacheState.clientPendingRatMouseTraps.Add(new PendingRatMouseTrap { Frame = new RatBossRoomFrame { Sequence = 20 } });
            plugin.ratRoomCacheState.clientRatMouseTrapSequences.Add(20);
            Time.unscaledTime = 90f;
            int reads = EnemyDatabase.Reads, clones = UnityEngine.Object.Clones;
            plugin.RetryClientRatMouseTraps(90f);
            for (int repeat = 0; repeat < 10000; repeat++) plugin.RetryClientRatMouseTraps(90.49f);
            Check(EnemyDatabase.Reads == reads + 1 && plugin.ratRoomCacheState.clientPendingRatMouseTraps[0].ExpiresAt == 110f,
                "10k pending ticks share one lookup and TTL starts when ready");
            EnemyDatabase.Rat = new AIActor();
            EnemyDatabase.Rat.gameObject.Add(new ResourcefulRatController { MouseTraps = new[] { new GameObject() } });
            Time.unscaledTime = 90.5f;
            plugin.RetryClientRatMouseTraps(90.5f);
            Check(plugin.ratRoomCacheState.clientPendingRatMouseTraps.Count == 0 && plugin.ratRoomCacheState.clientRatMouseTrapSequences.Contains(20)
                && UnityEngine.Object.Clones == clones + 1, "late mouse trap spawns once and retains dedup");
            plugin.ratRoomCacheState.clientPendingRatMouseTraps.Add(new PendingRatMouseTrap { ExpiresAt = 110f, Frame = new RatBossRoomFrame { Sequence = 21 } });
            plugin.ratRoomCacheState.clientRatMouseTrapSequences.Add(21);
            Time.unscaledTime = 110f;
            plugin.RetryClientRatMouseTraps(110f);
            Check(plugin.ratRoomCacheState.clientPendingRatMouseTraps.Count == 0 && !plugin.ratRoomCacheState.clientRatMouseTrapSequences.Contains(21)
                && UnityEngine.Object.Clones == clones + 1, "expired trap is retired before spawn; a later reconnect may resend");
        }

        private static PlayMakerFSM JailFsm()
        {
            return new PlayMakerFSM { Fsm = new TestFsm { GlobalTransitions = new[] { new TestTransition { EventName = "npcCellUnlocked" } } } };
        }

        private static void TestRecovery()
        {
            var plugin = new EtgMultiplayerPlugin();
            var floor = new Dungeon();
            Scene scene = floor.gameObject.scene;
            var jail = new GameObject { scene = scene, activeInHierarchy = false };
            scene.Roots.Add(jail);
            var initial = jail.Add(JailFsm());
            jail.Add(new PlayMakerFSM());
            plugin.CollectNpcJailFsms(floor, false);
            for (int repeat = 0; repeat < 10000; repeat++) plugin.CollectNpcJailFsms(floor, false);
            Check(scene.RootQueries == 1 && plugin.npcJailFsms.Count == 1 && plugin.npcJailFsms[0] == initial,
                "10k captures reuse one floor discovery including sleeping jail FSM");
            var spawned = jail.Add(JailFsm());
            plugin.TrackNpcJailFsm(spawned);
            plugin.TrackNpcJailFsm(spawned);
            plugin.TrackNpcJailFsm(JailFsm());
            Check(plugin.npcJailFsms.Count == 2 && scene.RootQueries == 1, "late FSM event registers only once and only in floor scene");
            var next = new Dungeon();
            plugin.CollectNpcJailFsms(next, false);
            Check(plugin.npcJailFsms.Count == 0 && next.gameObject.scene.RootQueries == 1, "jail floor change clears old references");
            plugin.ClearNpcJailFsmIndex();
            plugin.CollectNpcJailFsms(next, false);
            Check(next.gameObject.scene.RootQueries == 2, "explicit session reset clears the empty index");

            GameManager.Instance.Dungeon = floor;
            var localPlayer = new PlayerController { PlayerIDX = 1 };
            var inactivePile = new GameObject { scene = scene, activeInHierarchy = false };
            var pile = inactivePile.Add(new PileOfDarkSoulsPickup { TargetPlayerID = 1 });
            inactivePile.Add(new GunSoulRecoveryPile { id = 41 });
            int assets = UnityEngine.Object.AssetSearches;
            GunSoulRecoveryPileSeen(pile);
            GunSoulRecoveryPileSeen(pile);
            Check(HasLiveGunSoulRecoveryPile(41, localPlayer) && GunSoulRecoveryPile.LiveInstances.Count == 1,
                "native pile event is idempotent and preserves inactive owned pile");
            Check(!HasLiveGunSoulRecoveryPile(41, new PlayerController { PlayerIDX = 2 }), "pile is not adopted by another owner");
            for (int repeat = 0; repeat < 10000; repeat++) HasLiveGunSoulRecoveryPile(41, localPlayer);
            Check(UnityEngine.Object.AssetSearches == assets, "10k pile retry checks do not enumerate the heap");
            GameManager.Instance.Dungeon = next;
            Check(!HasLiveGunSoulRecoveryPile(41, localPlayer), "old pile cannot cross floor");
            GameManager.Instance.Dungeon = floor;
            Check(HasLiveGunSoulRecoveryPile(41, localPlayer), "same-floor reconnect sees original pile");
            GunSoulRecoveryPileRemoved(pile);
            Check(!HasLiveGunSoulRecoveryPile(41, localPlayer) && GunSoulRecoveryPile.LiveInstances.Count == 0, "destroy unregisters pile");

            Time.unscaledTime = 0f;
            UnityEngine.Object.SceneObjects<FoyerCharacterSelectFlag>();
            plugin.pendingClientJournal = new ClientRecoveryJournal();
            int scans = UnityEngine.Object.SceneSearches;
            plugin.SelectRecoveredCharacter();
            for (int repeat = 0; repeat < 10000; repeat++) plugin.SelectRecoveredCharacter();
            Check(UnityEngine.Object.SceneSearches == scans + 1 && plugin.recoveryErrors == 0,
                "10k reconnect waits share one empty foyer scan and do not report unavailable");
            var flag = new FoyerCharacterSelectFlag { CharacterPrefabPath = "Saved" };
            UnityEngine.Object.SceneObjects(flag);
            Time.unscaledTime = 0.25f;
            plugin.SelectRecoveredCharacter();
            Check(plugin.selectedFlag == flag && UnityEngine.Object.SceneSearches == scans + 2, "late valid selection resolves without changing admission");
        }

        private static void TestPressure()
        {
            var plugin = new EtgMultiplayerPlugin();
            var prefab = new GameObject();
            var rocket = new RocketFrame { ownerGuid = "pressure", template = "missing" };
            var door = new DoorLordScene();
            var effect = new GameActorFireEffect();
            UnityEngine.Object.SceneObjects<DungeonDoorController>();
            UnityEngine.Object.Assets<SkyRocket>();
            UnityEngine.Object.Assets<Texture>();
            UnityEngine.Object.Assets<GoopDefinition>();
            UnityEngine.Object.Assets<Shader>();
            Time.unscaledTime = 150f;
            plugin.IsBabyDragunPrefab(prefab);
            plugin.ResolveRocketTemplate(rocket);
            plugin.ResolvePastSceneTexture("pressure-atlas");
            PastSceneVisual.FindLoadedShader("pressure-shader");
            plugin.FindFriendlyFireGoop(effect);
            FindDoorLordDoor(door, new DoorLordSceneWire.Frame());
            int scenes = UnityEngine.Object.SceneSearches, assets = UnityEngine.Object.AssetSearches;
            int components = GameObject.ComponentQueries, paths = AssetBundle.NameQueries;
            var bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            var timer = new Stopwatch();
            Time.unscaledTime = 150.25f;
            long before = bytes();
            timer.Start();
            int unexpected = 0;
            for (int repeat = 0; repeat < 100000; repeat++)
            {
                if (plugin.IsBabyDragunPrefab(prefab)) unexpected++;
                if (plugin.ResolveRocketTemplate(rocket) != null) unexpected++;
                if (plugin.ResolvePastSceneTexture("pressure-atlas") != null) unexpected++;
                if (PastSceneVisual.FindLoadedShader("pressure-shader") != null) unexpected++;
                if (plugin.FindFriendlyFireGoop(effect) != null) unexpected++;
                if (FindDoorLordDoor(door, new DoorLordSceneWire.Frame()) != null) unexpected++;
            }
            timer.Stop();
            long allocated = bytes() - before;
            Console.WriteLine("SCENE-ASSETS-PRESSURE probes=600000 scene={0} resources={1} components={2} bundlePaths={3} bytes={4} ms={5:F3}",
                UnityEngine.Object.SceneSearches - scenes, UnityEngine.Object.AssetSearches - assets,
                GameObject.ComponentQueries - components, AssetBundle.NameQueries - paths, allocated, timer.Elapsed.TotalMilliseconds);
            Check(unexpected == 0 && allocated == 0 && UnityEngine.Object.SceneSearches == scenes && UnityEngine.Object.AssetSearches == assets
                && GameObject.ComponentQueries == components && AssetBundle.NameQueries == paths, "pressure steady negative hits are scan- and allocation-free");
            for (int count = 0; count < 10000; count++) plugin.FindFriendlyFireGoop(new GameActorFireEffect());
            Check(plugin.friendlyFireGoops.Count == 0 && UnityEngine.Object.AssetSearches == assets,
                "unknown goop effect instances share cooldown without retaining ephemeral keys");
            var goop = new GoopDefinition { fireEffect = effect };
            UnityEngine.Object.Assets(goop);
            Time.unscaledTime = 152f;
            Check(plugin.FindFriendlyFireGoop(effect) == goop && plugin.FindFriendlyFireGoop(effect) == goop, "late goop uses effect reference identity");
        }

        public static int RunSceneAssets2105()
        {
            TestAssets(); TestRat(); TestRecovery(); TestPressure();
            Console.WriteLine("SCENE-ASSETS-2105 checks={0} failures={1}", checks, failures);
            return failures;
        }
    }
}
