using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2 { x = left.x - right.x, y = left.y - right.y }; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2 { x = value.x, y = value.y }; }
    }
    public struct Vector3 { public float x, y, z; }
    public static class Time { public static float unscaledTime = 100f; }
    public class GameObject
    {
        public string name;
        public bool activeInHierarchy = true;
        public object component;
        public T GetComponent<T>() where T : class { return component as T; }
    }
    public class Renderer { public bool enabled = true; }
    public class Mesh
    {
        public void GetTriangles(List<int> values, int submesh) { values.Clear(); values.AddRange(triangles); }
        public int vertexCount = 4, subMeshCount = 1;
        public int[] triangles = { 0, 1, 2, 0, 2, 3 };
    }
    public class MeshFilter { public Mesh sharedMesh = new Mesh(); }
}

public class tk2dSpriteCollectionData { public string name; }
public class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public GameObject gameObject = new GameObject();
    public Renderer renderer = new Renderer();
    public MeshFilter filter = new MeshFilter();
    public T GetComponent<T>() where T : class { return filter as T; }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dTiledSprite : tk2dBaseSprite { }
public class BeamController { public Gun Gun; }
public class ChainLightningModifier
{
    public Projectile projectile;
    public GameObject LinkVFXPrefab;
}
public class Projectile
{
    public string name;
    public tk2dBaseSprite sprite;
    public tk2dBaseSprite[] sprites = new tk2dBaseSprite[0];
    public int spriteLookups;
    public Gun PossibleSourceGun;
    public ChainLightningModifier chainLightning;
    public object Owner;
    public SpeculativeRigidbody Shooter;
    public BeamController beam;
    public T GetComponent<T>() where T : class
    {
        if (sprite is T) return sprite as T;
        if (beam is T) return beam as T;
        foreach (tk2dBaseSprite child in sprites) if (child is T) return child as T;
        return chainLightning as T;
    }
    public T GetComponentInChildren<T>(bool includeInactive) where T : class
    {
        spriteLookups++;
        foreach (tk2dBaseSprite child in sprites) if (child is T) return child as T;
        return null;
    }
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
    {
        List<T> result = new List<T>();
        foreach (tk2dBaseSprite child in sprites) if (child is T) result.Add(child as T);
        return result.ToArray();
    }
}
public class PickupObject { public int PickupObjectId; }
public class Gun : PickupObject
{
    private static int nextInstance;
    private readonly int instance = ++nextInstance;
    private ProjectileVolleyData rawVolley;
    public ProjectileVolleyData modifiedVolley, alternateVolley;
    public ProjectileModule singleModule;
    public ProjectileVolleyData RawSourceVolley { get { return rawVolley; } set { rawVolley = value; } }
    public ProjectileVolleyData Volley { get { return modifiedVolley ?? rawVolley; } set { rawVolley = value; } }
    public ProjectileModule DefaultModule { get { return Volley != null ? Volley.projectiles[0] : singleModule; } }
    public GameObject shellCasing;
    public int shellsToLaunchOnFire, shellCasingOnFireFrameDelay;
    public string shootAnimation;
    public AIActor CurrentOwner;
    public Action<Projectile> PostProcessProjectile;
    public int GetInstanceID() { return instance; }
    public void Fire(Projectile projectile) { if (PostProcessProjectile != null) PostProcessProjectile(projectile); }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Automatic, Beam, Charged, Burst }
    public ShootStyle shootStyle;
    public class ChargeProjectile { public Projectile Projectile; }
    public List<Projectile> projectiles = new List<Projectile>();
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public Projectile finalProjectile;
    public ProjectileVolleyData finalVolley;
}
public class PlayerController { public Gun CurrentGun; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public List<PickupObject> Objects = new List<PickupObject>();
    public static int reads;
    public static PickupObject GetById(int id)
    {
        reads++;
        foreach (PickupObject pickup in Instance.Objects) if (pickup.PickupObjectId == id) return pickup;
        return null;
    }
}
public class AIActor
{
    public AIBulletBank bulletBank;
    public AIShooter aiShooter;
    public object CompanionOwner;
    public string EnemyGuid;
    public bool isBeholster;
    public BeholsterTentacleController[] tentacles = new BeholsterTentacleController[0];
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
    {
        List<T> result = new List<T>();
        foreach (BeholsterTentacleController tentacle in tentacles) if (tentacle is T) result.Add(tentacle as T);
        return result.ToArray();
    }
}
public class SpeculativeRigidbody { public AIActor aiActor; }
public class AIShooter { public Gun EquippedGun, CurrentGun; }
public class BeholsterTentacleController { public Gun Gun; public int GunId; public Projectile OverrideProjectile; }
public class AIBulletBank
{
    public class Entry { public GameObject BulletObject; }
    public List<Entry> Bullets = new List<Entry>();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if MAPPED_GUNS
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private static int PlayerShotSourceId(Projectile shot) { return shot.PossibleSourceGun == null ? -1 : shot.PossibleSourceGun.PickupObjectId; }
        private NetworkProjectile RentHostNetworkProjectile() { return new NetworkProjectile(); }
        private readonly List<NetworkProjectile> scratchSingleHostProjectile = new List<NetworkProjectile>();
        private static void MarkHostProjectileSent(NetworkProjectile shot, float now) { }
#endif
        private static Projectile FixtureResolveShot(EtgMultiplayerPlugin plugin, NetworkProjectile shot)
        {
#if MAPPED_GUNS
            return plugin.ResolvePlayerShotPrefab(shot);
#else
            return ResolvePlayerShotPrefab(shot);
#endif
        }
        private static bool FixtureCharged(EtgMultiplayerPlugin plugin, NetworkProjectile shot)
        {
#if MAPPED_GUNS
            return plugin.PlayerShotModelModuleCharged(shot);
#else
            return PlayerShotModelModuleCharged(shot);
#endif
        }
        private class NetworkProjectile
        {
            public byte kind, module, variant;
            public ushort template;
            public uint id, sourceMillis;
            public Projectile projectile;
            public int owner;
            public Vector3 position;
            public float angle;
        }
        private class PlayerShot { public NetworkProjectile frame; }
        private class EnemyState { public AIActor actor; public string guid; public int floor; }
        private const byte RoomChallengeProjectileKind = 4, ForgeHammerProjectileKind = 5;
        private readonly Dictionary<ProjectileResourceKey, Projectile> enemyBulletTemplates = new Dictionary<ProjectileResourceKey, Projectile>();
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<string> unknownProjectileTemplates = new HashSet<string>();
        private readonly Dictionary<int, ProjectileResourceKey> ownerResourceKeys = new Dictionary<int, ProjectileResourceKey>();
        private readonly Dictionary<ProjectileResourceKey, float> enemyBulletTemplateUse = new Dictionary<ProjectileResourceKey, float>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<ProjectileResourceKey> scratchReferencedResources = new HashSet<ProjectileResourceKey>();
        private readonly List<ProjectileResourceKey> Enumerable_cachedKeys = new List<ProjectileResourceKey>();
        private readonly List<float> Enumerable_cachedUse = new List<float>();
        private readonly List<int> Enumerable_cachedRefs = new List<int>();
        private long enemyBulletTemplateEvictions, enemyBulletTemplatePinned, ownerResourceIndexSize;
        private bool sessionStarted = true, hosting = true, IsClient, birthGroupOff = true, birthGroupScanCapture;
        private int hostFloorCounter = 1, birthGroupLateCaptures;
        private uint nextProjectileId;
        private readonly List<NetworkProjectile> emitted = new List<NetworkProjectile>();
        private const int BeholsterChildTentacles = 6;
        private bool IsBeholsterChildActor(AIActor actor) { return actor != null && actor.isBeholster; }
        private bool NativeReflectionQuarantined(Projectile projectile) { return false; }
        private void WatchProjectile(Projectile projectile) { }
        private void ReadHostProjectile(NetworkProjectile state) { }
        private uint SourceMillisNow() { return 100000; }
        private void BroadcastProjectileChunk(List<NetworkProjectile> states, int start, int count, uint sourceMillis)
        { for (int index = start; index < start + count; index++) emitted.Add(states[index]); }
        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis)
        { throw new NotSupportedException("birth group scheduling boundary"); }
        private void NoteRemoteProjectile(NetworkProjectile state, Projectile prefab) { }
        private string DeadEnemyGuid(int owner) { return null; }
        private int trapBulletIndexMisses;
        private static bool IsTrapOwner(int owner) { return owner < 0; }
        private Projectile ResolveRoomChallengeProjectile(NetworkProjectile state) { throw new NotSupportedException("room boundary"); }
        private Projectile ResolveForgeHammerProjectilePrefab(NetworkProjectile state) { throw new NotSupportedException("hammer boundary"); }
        private Projectile LookupTrapBulletPrefab(NetworkProjectile state) { throw new NotSupportedException("trap boundary"); }
        private bool EnsureTrapBulletIndex() { throw new NotSupportedException("trap index boundary"); }
        private AIActor ResolveEnemyTemplate(int owner)
        { EnemyState state; return enemyStates.TryGetValue(owner, out state) ? state.actor : null; }

        private class PlayerMeshFrame
        {
            public NetworkProjectile shot = new NetworkProjectile();
            public byte part;
            public float blackBullet, emissiveColorPower;
        }
        private class LocalPlayerMesh
        {
            public Projectile projectile;
            public tk2dBaseSprite sprite;
            public tk2dSpriteCollectionData collection;
            public PlayerMeshFrame frame;
        }
        private readonly Dictionary<MeshFilter, LocalPlayerMesh> localPlayerMeshes = new Dictionary<MeshFilter, LocalPlayerMesh>();
        private readonly HashSet<string> unresolvedPlayerMeshes = new HashSet<string>();
        private uint nextPlayerMeshId;
        private void ForgetLocalPlayerMesh(MeshFilter filter) { localPlayerMeshes.Remove(filter); }
        private readonly Dictionary<string, NetworkProjectile> playerShotTemplates = new Dictionary<string, NetworkProjectile>();
        private readonly HashSet<string> unknownPlayerShots = new HashSet<string>();
        private void LogBoth(string message) { }

        private const int MaxPeers = 3;
        private const float RemoteCasingVolleyWindow = 0.04f, RemoteCasingVolleyRadiusSqr = 1f;
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private int remoteCasingRetiredSkips, remoteCasingNoConfig, remoteCasingVolleys;
        private ushort casingGun;
        private GameObject casingPrefab;
        private int casingCount;
        private static float RemoteGunClipFps(Gun gun, string clip, out bool fallback) { fallback = false; return 12f; }
        private void RemoteCasingLog(string message) { }
        private void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } }
        private IEnumerator RemoteCasingRoutine(int slot, ushort gunId, GameObject prefab, int shells,
            int frames, float fps, bool fallback, float delay, Vector3 position, float angle)
        {
            casingGun = gunId; casingPrefab = prefab; casingCount += shells;
            yield break;
        }

        private static int checks, failures;
        private static readonly tk2dSpriteCollectionData atlas = new tk2dSpriteCollectionData { name = "projectiles" };
        private static readonly tk2dSpriteCollectionData trails = new tk2dSpriteCollectionData { name = "trails" };
        private static readonly tk2dSpriteCollectionData beams = new tk2dSpriteCollectionData { name = "beams" };

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static Projectile Prefab(string name, int frame, params tk2dBaseSprite[] children)
        {
            List<tk2dBaseSprite> sprites = new List<tk2dBaseSprite>();
            sprites.Add(new tk2dSprite { Collection = atlas, spriteId = frame });
            sprites.AddRange(children);
            return new Projectile { name = name, sprites = sprites.ToArray() };
        }

        private static ProjectileModule Module(params Projectile[] projectiles)
        {
            ProjectileModule module = new ProjectileModule();
            module.projectiles.AddRange(projectiles);
            return module;
        }

        private static ProjectileVolleyData Volley(params ProjectileModule[] modules)
        {
            ProjectileVolleyData volley = new ProjectileVolleyData();
            volley.projectiles.AddRange(modules);
            return volley;
        }

        private static Gun AddGun(int id, params Projectile[] projectiles)
        {
            Gun gun = new Gun { PickupObjectId = id, singleModule = Module(projectiles) };
            PickupObjectDatabase.Instance.Objects.Add(gun);
            return gun;
        }

        private static Gun SwappedGun(Gun databaseGun)
        {
            return new Gun { PickupObjectId = databaseGun.PickupObjectId, singleModule = databaseGun.singleModule,
                RawSourceVolley = databaseGun.alternateVolley, alternateVolley = databaseGun.RawSourceVolley,
                modifiedVolley = databaseGun.alternateVolley };
        }

        private static Projectile Live(Gun gun, Projectile prefab, string name, int frame)
        {
            List<tk2dBaseSprite> sprites = new List<tk2dBaseSprite>();
            foreach (tk2dBaseSprite source in prefab.sprites)
            {
                tk2dBaseSprite copy = source is tk2dTiledSprite ? (tk2dBaseSprite)new tk2dTiledSprite() : new tk2dSprite();
                copy.Collection = source.Collection; copy.spriteId = source.spriteId;
                sprites.Add(copy);
            }
            sprites[0].spriteId = frame;
            GameManager.Instance.PrimaryPlayer.CurrentGun = gun;
            return new Projectile { name = name, PossibleSourceGun = gun, sprites = sprites.ToArray(), sprite = sprites[0],
                beam = prefab.beam, chainLightning = prefab.chainLightning };
        }

        private static bool Resolves(EtgMultiplayerPlugin plugin, NetworkProjectile description, Projectile expected)
        {
            return description != null && ReferenceEquals(FixtureResolveShot(plugin, description), expected)
                && ReferenceEquals(plugin.ResolveProjectilePrefab(description, null), expected);
        }

        private static void AlternateWand()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile normal = Prefab("Hybrid_Magic_Gun_Projectile", 590);
            Projectile wand = Prefab("Hybrid_Magic_Wand_Projectile", 241,
                new tk2dTiledSprite { Collection = trails, spriteId = 358 });
            Gun databaseGun = AddGun(395, normal);
            databaseGun.alternateVolley = Volley(Module(wand));
            Gun runtimeGun = SwappedGun(databaseGun);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Projectile live = Live(runtimeGun, wand, wand.name + "(Clone)001", 241);
            NetworkProjectile description = plugin.DescribePlayerShot(live);
            Check(description != null && description.template == 395 && description.module == 1
                && description.kind == 1 && description.variant == 0 && Resolves(plugin, description, wand), "395-swapped-canonical-template");
            Check(ReferenceEquals(databaseGun.DefaultModule.projectiles[0], normal)
                && ReferenceEquals(runtimeGun.Volley.projectiles[0].projectiles[0], wand), "395-database-default-remains-distinct");
            plugin.CaptureLocalPlayerMesh(live, live.sprites[1], ref description);
            LocalPlayerMesh captured;
            bool found = plugin.localPlayerMeshes.TryGetValue(live.sprites[1].filter, out captured);
            Check(found && ReferenceEquals(plugin.ResolvePlayerMeshSprite(captured.frame).Collection, trails), "395-trail-capture-and-resolve");

#if LINK_MESH_1131
            GameObject linkPrefab = new GameObject { name = "ChainLink_LinkVFX",
                component = new tk2dTiledSprite { Collection = trails, spriteId = 359 } };
            Projectile chain = Prefab("ChainLink_Projectile", 602);
            chain.chainLightning = new ChainLightningModifier { LinkVFXPrefab = linkPrefab };
            AddGun(401, chain);
            NetworkProjectile chainDescription = new NetworkProjectile { template = 401, kind = 1, module = 0, variant = 0 };
            PlayerMeshFrame part33 = new PlayerMeshFrame { shot = chainDescription, part = 33 };
            Check(chainDescription != null && chainDescription.template == 401
                && ReferenceEquals(plugin.ResolvePlayerMeshSprite(part33).Collection, trails),
                "401-part33-link-prefab-resolves");
#endif
        }

        private static void AlternateBeams()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile normal = Prefab("Shellegun_Bullet_Projectile", 455);
            Projectile red = new Projectile { name = "Shellegun_Red_Beam", beam = new BeamController(),
                sprites = new tk2dBaseSprite[] { new tk2dTiledSprite { Collection = beams, spriteId = 42 } } };
            Projectile fake = new Projectile { name = "Shellegun_Fake_Beam", beam = new BeamController(),
                sprites = new tk2dBaseSprite[] { new tk2dTiledSprite { Collection = trails, spriteId = 455 } } };
            Gun databaseGun = AddGun(464, normal);
            ProjectileModule redModule = Module(red), fakeModule = Module(fake);
            redModule.shootStyle = fakeModule.shootStyle = ProjectileModule.ShootStyle.Beam;
            databaseGun.alternateVolley = Volley(redModule, fakeModule);
            Gun runtimeGun = SwappedGun(databaseGun);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Projectile[] prefabs = { red, fake };
            for (int index = 0; index < prefabs.Length; index++)
            {
                Projectile prefab = prefabs[index];
                Projectile live = Live(runtimeGun, prefab, prefab.name + "(Clone)", prefab.sprites[0].spriteId);
                NetworkProjectile description = plugin.DescribePlayerShot(live);
                Check(description != null && description.template == 464 && description.module == index + 1
                    && Resolves(plugin, description, prefab), "464-beam-template-" + index);
                plugin.CaptureLocalPlayerMesh(live, live.sprites[0], ref description);
                LocalPlayerMesh captured;
                bool found = plugin.localPlayerMeshes.TryGetValue(live.sprites[0].filter, out captured);
                Check(found && ReferenceEquals(plugin.ResolvePlayerMeshSprite(captured.frame).Collection, prefab.sprites[0].Collection),
                    "464-beam-mesh-" + index);
            }
        }

        private static void FinalVolleyCasing()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile flare = Prefab("Flare_Projectile", 293,
                new tk2dTiledSprite { Collection = trails, spriteId = 586 });
            AddGun(275, flare);
            Projectile fire = Prefab("Lawgiver_Fire_Projectile", 293,
                new tk2dTiledSprite { Collection = trails, spriteId = 586 });
            Gun lawgiver = AddGun(184, Prefab("Lawgiver_Normal_Projectile", 223));
            lawgiver.singleModule.finalVolley = Volley(Module(Prefab("Lawgiver_Explosive_Projectile", 210), fire));
            lawgiver.shellCasing = new GameObject { name = "ShellCasing" };
            lawgiver.shellsToLaunchOnFire = 1;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetworkProjectile description = plugin.DescribePlayerShot(Live(lawgiver, fire, fire.name + "(Clone)", 293));
            Check(description != null && description.template == 184 && description.module == 1 && description.variant == 1
                && Resolves(plugin, description, fire), "184-final-source-gun");
            if (description != null)
            {
                description.owner = 1;
                plugin.SpawnRemoteFireCasing(new PlayerShot { frame = description });
            }
            Check(plugin.casingGun == 184 && plugin.casingCount == 1 && ReferenceEquals(plugin.casingPrefab, lawgiver.shellCasing),
                "184-native-casing-selection");
        }

        private static void FinalProjectile()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile normal = Prefab("H4MMERProjectile", 89), final = Prefab("Hammer_Projectile", 585);
            Gun gun = AddGun(91, normal);
            gun.singleModule.finalProjectile = final;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetworkProjectile description = plugin.DescribePlayerShot(Live(gun, final, final.name + "(Clone)047", 586));
            Check(description != null && description.template == 91 && description.module == 0 && description.variant == 1
                && description.kind == 1 && Resolves(plugin, description, final), "91-final-projectile-appended");
            Check(Resolves(plugin, new NetworkProjectile { template = 91, kind = 1, module = 0, variant = 0 }, normal),
                "91-normal-index-preserved");
        }

        private static void ZorgunAliases()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile rpg = Prefab("RPG_Missile", 121), grenade = Prefab("Grenade_Projectile", 176), bore = Prefab("CerebralBoreProjectile", 382);
            AddGun(39, rpg); AddGun(19, grenade); AddGun(362, bore);
            Gun gun = AddGun(6, Prefab("Raiden_Projectile", 57));
            gun.singleModule.finalVolley = Volley(Module(rpg, grenade, bore));
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Projectile[] final = { rpg, grenade, bore };
            for (int index = 0; index < final.Length; index++)
            {
                NetworkProjectile description = plugin.DescribePlayerShot(Live(gun, final[index], final[index].name + "(Clone)", final[index].sprites[0].spriteId));
                Check(description != null && description.template == 6 && description.module == 1 && description.variant == index
                    && Resolves(plugin, description, final[index]), "6-source-before-alias-" + index);
            }
        }

        private static void OrdinaryIndicesAndCharge()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile normal = Prefab("Normal", 11), other = Prefab("Other", 12);
            Projectile chargeLow = Prefab("ChargeLow", 241), chargeHigh = Prefab("ChargeHigh", 241);
            Gun gun = AddGun(390, normal);
            ProjectileModule charged = Module(other);
            charged.shootStyle = ProjectileModule.ShootStyle.Charged;
            charged.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = chargeLow });
            charged.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = chargeHigh });
            gun.RawSourceVolley = Volley(gun.singleModule, charged);
            Projectile alternate = Prefab("Alternate", 25), finalMain = Prefab("FinalMain", 26), finalAlt = Prefab("FinalAlt", 27);
            ProjectileModule alternateModule = Module(alternate);
            gun.alternateVolley = Volley(alternateModule);
            gun.singleModule.finalVolley = Volley(Module(finalMain));
            alternateModule.finalVolley = Volley(Module(finalAlt));
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            EnemyState owner = new EnemyState { actor = new AIActor() };
            NetworkProjectile[] ordinary = {
                new NetworkProjectile { owner = 80, template = 390, kind = 1, module = 0, variant = 0 },
                new NetworkProjectile { owner = 80, template = 390, kind = 1, module = 1, variant = 0 },
                new NetworkProjectile { owner = 80, template = 390, kind = 2, module = 1, variant = 1 }
            };
            Projectile[] expected = { normal, other, chargeHigh };
            for (int index = 0; index < ordinary.Length; index++)
                Check(Resolves(plugin, ordinary[index], expected[index])
                    && ReferenceEquals(plugin.ResolveProjectilePrefab(ordinary[index], owner), expected[index]), "shared-enemy-original-index-" + index);
            Projectile[] appended = { alternate, finalMain, finalAlt };
            for (int index = 0; index < appended.Length; index++)
            {
                NetworkProjectile description = plugin.DescribePlayerShot(Live(gun, appended[index], appended[index].name + "(Clone)", 25));
                Check(description != null && description.module == index + 2 && Resolves(plugin, description, appended[index]),
                    "main-alternate-final-order-" + index);
            }
            Gun runtime = new Gun { PickupObjectId = 390, singleModule = gun.singleModule,
                RawSourceVolley = gun.RawSourceVolley, modifiedVolley = Volley(charged, gun.singleModule) };
            NetworkProjectile result = plugin.DescribePlayerShot(Live(runtime, chargeHigh, "ChargeHigh(Clone)", 241));
            Check(result != null && result.kind == 2 && result.variant == 1 && Resolves(plugin, result, chargeHigh),
                "990-charge-name-before-identical-frame");
            result = plugin.DescribePlayerShot(Live(runtime, chargeHigh, "ChargeHigh(Clone)048", 242));
            Check(result != null && result.module == 1 && result.kind == 2 && result.variant == 1
                && Resolves(plugin, result, chargeHigh), "charge-runtime-reorder-canonical-name");
            Check(result != null && FixtureCharged(plugin, result), "model-uses-canonical-charged-module");
            charged.projectiles.Add(chargeLow);
            result = new EtgMultiplayerPlugin().DescribePlayerShot(Live(runtime, chargeLow, "ChargeLow(Clone)", 241));
            Check(result != null && result.kind == 2 && result.variant == 0, "charged-list-priority-preserved");
        }

        private static void StrengthRegression()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile normal = Prefab("Source", 10), named = Prefab("Derived", 20);
            Gun source = AddGun(10, normal), later = AddGun(20, named);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            NetworkProjectile result = plugin.DescribePlayerShot(Live(source, named, "Derived(Clone)123", 10));
            Check(result != null && result.template == 20 && Resolves(plugin, result, named), "990-global-name-before-source-frame");
            result = plugin.DescribePlayerShot(Live(source, named, "RuntimeRenamed", 20));
            Check(result != null && result.template == 20 && Resolves(plugin, result, named), "990-global-frame-before-source-atlas");
            result = plugin.DescribePlayerShot(Live(source, normal, "UnknownDerived", 99));
            Check(result != null && result.template == 10, "990-atlas-fallback-retained");
            later.RawSourceVolley = Volley(source.singleModule, later.singleModule);
            result = new EtgMultiplayerPlugin().DescribePlayerShot(Live(later, named, "Derived(Clone)", 10));
            Check(result != null && result.module == 1 && Resolves(plugin, result, named), "990-later-module-name-before-frame");
            Check(PlayerShotRecordSize == 52, "77-record-size-unchanged");
            Check(WireProtocol.Revision == 255, "wire255-unchanged");
#if MAPPED_GUNS
            Check(WireProtocol.CompatibilityRevision == 388 && PluginVersion == "0.388.8", "compat-plugin-current");
#else
            Check(PluginVersion == "0." + WireProtocol.CompatibilityRevision + ".0", "compat-plugin-current");
#endif
        }

        private static AIActor AddEnemy(EtgMultiplayerPlugin plugin, Gun gun, int owner)
        {
            AIActor actor = new AIActor { EnemyGuid = "fixture-enemy-" + owner,
                aiShooter = new AIShooter { CurrentGun = gun, EquippedGun = gun } };
            gun.CurrentOwner = actor;
            plugin.enemyStates[owner] = new EnemyState { actor = actor, guid = actor.EnemyGuid, floor = plugin.hostFloorCounter };
            return actor;
        }

        private static NetworkProjectile Registered(EtgMultiplayerPlugin plugin, Projectile projectile)
        {
            uint id;
            NetworkProjectile state;
            return plugin.hostProjectileIds.TryGetValue(projectile, out id) && plugin.hostProjectiles.TryGetValue(id, out state) ? state : null;
        }

        private static bool SameTuple(NetworkProjectile left, NetworkProjectile right)
        {
            return left != null && right != null && left.template == right.template && left.kind == right.kind
                && left.module == right.module && left.variant == right.variant;
        }

        private static void CacheRoundTrip(EtgMultiplayerPlugin plugin, NetworkProjectile enemy, NetworkProjectile player,
            Projectile prefab, PlayerMeshFrame mesh, string label)
        {
            Check(SameTuple(enemy, player), label + "-30-77-tuple");
            if (enemy == null || player == null)
            {
                Check(false, label + "-30-to-79-cache");
                Check(false, label + "-77-to-30-cache");
                return;
            }
            Projectile resolved = plugin.ResolveProjectilePrefab(enemy, plugin.enemyStates[enemy.owner]);
            Check(ReferenceEquals(resolved, prefab), label + "-registered-resolves");
            plugin.RememberBulletTemplate(enemy, resolved);
            ProjectileResourceKey enemyKey, playerKey;
            bool keysMatch = plugin.ResolveResourceKey(enemy, out enemyKey) && plugin.ResolveResourceKey(player, out playerKey)
                && enemyKey.Equals(playerKey);
            int before = PickupObjectDatabase.reads;
            tk2dBaseSprite sprite = mesh == null ? null : plugin.ResolvePlayerMeshSprite(mesh);
            int part = mesh != null ? mesh.part : 0;
            tk2dBaseSprite expected = prefab.sprites[part == 0 ? 0 : part - 1];
            Check(keysMatch && sprite != null && ReferenceEquals(sprite, expected) && PickupObjectDatabase.reads == before,
                label + "-30-to-79-cache");
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            receiver.RememberBulletTemplate(player, FixtureResolveShot(receiver, player));
            before = PickupObjectDatabase.reads;
            Check(ReferenceEquals(receiver.ResolveProjectilePrefab(enemy, null), prefab) && PickupObjectDatabase.reads == before,
                label + "-77-to-30-cache");
        }

        private static void EnemyAndBeholsterSwap()
        {
            for (int route = 0; route < 2; route++)
            {
                PickupObjectDatabase.Instance.Objects.Clear();
                Projectile wand = Prefab("Hybrid_Magic_Wand_Projectile", 241,
                    new tk2dTiledSprite { Collection = trails, spriteId = 358 });
                Gun gun = AddGun(395, Prefab("Hybrid_Magic_Gun_Projectile", 590));
                gun.alternateVolley = Volley(Module(wand));
                Gun runtime = SwappedGun(gun);
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                int owner = 70 + route;
                AIActor actor = AddEnemy(plugin, runtime, owner);
                NetworkProjectile ordinary = new NetworkProjectile { owner = owner, template = 395, kind = 1, module = 0, variant = 0 };
                Projectile normal = gun.singleModule.projectiles[0];
                plugin.RememberBulletTemplate(ordinary, plugin.ResolveProjectilePrefab(ordinary, plugin.enemyStates[owner]));
                Projectile shot = Live(runtime, wand, wand.name + "(Clone)001", 241);
                shot.Owner = actor;
                if (route == 0) plugin.CaptureEnemyProjectile(shot);
                else
                {
                    BeholsterTentacleController tentacle = new BeholsterTentacleController { Gun = runtime, GunId = 395 };
                    plugin.AttachBeholsterProjectileSource(actor, owner, tentacle, 0);
                    runtime.Fire(shot);
                }
                NetworkProjectile state = Registered(plugin, shot);
                string label = route == 0 ? "enemy-swap" : "beholster-swap";
                Check(state != null && state.template == 395 && state.kind == 1 && state.module == 1 && state.variant == 0
                    && state.owner == owner && plugin.emitted.Count == 1 && ReferenceEquals(plugin.emitted[0], state), label + "-registration");
                Projectile player = Live(runtime, wand, wand.name + "(Clone)002", 241);
                NetworkProjectile description = plugin.DescribePlayerShot(player);
                plugin.CaptureLocalPlayerMesh(player, player.sprites[1], ref description);
                LocalPlayerMesh captured;
                plugin.localPlayerMeshes.TryGetValue(player.sprites[1].filter, out captured);
                CacheRoundTrip(plugin, state, description, wand, captured != null ? captured.frame : null, label);
                int before = PickupObjectDatabase.reads;
                Check(ReferenceEquals(plugin.ResolveProjectilePrefab(ordinary, plugin.enemyStates[owner]), normal)
                    && PickupObjectDatabase.reads == before, label + "-default-cache-keeps-original-index");
            }
        }

        private static void EnemyAndBeholsterCharge()
        {
            for (int route = 0; route < 2; route++)
            {
                PickupObjectDatabase.Instance.Objects.Clear();
                Projectile charge = Prefab("Mjolnir_Charged_Projectile", 241);
                Gun gun = AddGun(390, Prefab("Ordinary", 323));
                ProjectileModule charged = Module(Prefab("ChargeFallback", 200));
                charged.shootStyle = ProjectileModule.ShootStyle.Charged;
                charged.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = Prefab("Mjolnir_Uncharged_Projectile", 241) });
                charged.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = charge });
                gun.RawSourceVolley = Volley(gun.singleModule, charged);
                Gun runtime = new Gun { PickupObjectId = 390, singleModule = gun.singleModule,
                    RawSourceVolley = gun.RawSourceVolley, modifiedVolley = Volley(charged, gun.singleModule) };
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                int owner = 80 + route;
                AIActor actor = AddEnemy(plugin, runtime, owner);
                Projectile shot = Live(runtime, charge, charge.name + "(Clone)007", 242);
                shot.Owner = actor;
                if (route == 0) plugin.CaptureEnemyProjectile(shot);
                else
                {
                    BeholsterTentacleController tentacle = new BeholsterTentacleController { Gun = runtime, GunId = 390 };
                    plugin.AttachBeholsterProjectileSource(actor, owner, tentacle, 0);
                    runtime.Fire(shot);
                }
                NetworkProjectile state = Registered(plugin, shot);
                string label = route == 0 ? "enemy-charge" : "beholster-charge";
                Check(state != null && state.kind == 2 && state.module == 1 && state.variant == 1 && plugin.emitted.Count == 1,
                    label + "-registration");
                NetworkProjectile description = plugin.DescribePlayerShot(Live(runtime, charge, charge.name + "(Clone)008", 242));
                CacheRoundTrip(plugin, state, description, charge, new PlayerMeshFrame { shot = description }, label);
                Check(state != null && FixtureCharged(plugin, state), label + "-model-module");
            }
        }

        private static void EnemyNameAndFrameContracts()
        {
            for (int route = 0; route < 2; route++)
            {
                PickupObjectDatabase.Instance.Objects.Clear();
                Projectile noSprite = new Projectile { name = "NoSpritePrefab" };
                Projectile visible = Prefab("VisiblePrefab", 45);
                visible.sprite = visible.sprites[0];
                Gun gun = AddGun(410, noSprite, visible);
                Gun runtime = new Gun { PickupObjectId = 410, singleModule = gun.singleModule };
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AIActor actor = AddEnemy(plugin, runtime, 90 + route);
                BeholsterTentacleController tentacle = new BeholsterTentacleController { Gun = runtime, GunId = 410 };
                if (route == 1) plugin.AttachBeholsterProjectileSource(actor, 91, tentacle, 0);
                Projectile nameOnly = new Projectile { name = "NoSpritePrefab(Clone)047", Owner = actor };
                string label = route == 0 ? "enemy" : "beholster";
                if (route == 0) plugin.CaptureEnemyProjectile(nameOnly); else runtime.Fire(nameOnly);
                NetworkProjectile state = Registered(plugin, nameOnly);
                Check(state != null && state.kind == 1 && state.variant == 0 && Resolves(plugin, state, noSprite)
                    && noSprite.spriteLookups == 0 && nameOnly.spriteLookups == 0, label + "-name-without-sprite");
                Projectile renamed = Live(runtime, visible, "RuntimeRenamed", 45);
                renamed.Owner = actor;
                if (route == 0) plugin.CaptureEnemyProjectile(renamed); else runtime.Fire(renamed);
                state = Registered(plugin, renamed);
                Check(state != null && state.variant == 1 && Resolves(plugin, state, visible), label + "-frame-fallback");
                Projectile noMatch = Live(runtime, visible, "DifferentFrame", 99);
                noMatch.Owner = actor;
                if (route == 0) plugin.CaptureEnemyProjectile(noMatch); else runtime.Fire(noMatch);
                Check(Registered(plugin, noMatch) == null, label + "-no-atlas-only-fallback");
                Projectile asleep = Prefab("UnawakenedPrefab", 60);
                gun.singleModule.projectiles.Add(asleep);
                Projectile asleepShot = new Projectile { name = asleep.name + "(Clone)", Owner = actor };
                if (route == 0) plugin.CaptureEnemyProjectile(asleepShot); else runtime.Fire(asleepShot);
                state = Registered(plugin, asleepShot);
                Check(state != null && state.variant == 2 && Resolves(plugin, state, asleep)
                    && asleep.sprite == null && asleep.spriteLookups == 0, label + "-unawakened-prefab-name");
                Projectile beamed = Live(runtime, visible, visible.name + "(Clone)", 45);
                beamed.Owner = actor; beamed.beam = new BeamController();
                if (route == 0) plugin.CaptureEnemyProjectile(beamed); else runtime.Fire(beamed);
                Check(Registered(plugin, beamed) == null && plugin.DescribePlayerShot(beamed) != null, label + "-beam-admission-only-at-30");
            }
        }

        private static void OrdinaryEnemyIndices()
        {
            for (int route = 0; route < 2; route++)
            {
                PickupObjectDatabase.Instance.Objects.Clear();
                Projectile first = Prefab("OrdinaryFirst", 12), second = Prefab("OrdinarySecond", 13),
                    charge = Prefab("OrdinaryCharge", 14);
                Gun gun = AddGun(430, first);
                ProjectileModule other = Module(second);
                other.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = charge });
                gun.RawSourceVolley = Volley(gun.singleModule, other);
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AIActor actor = AddEnemy(plugin, gun, 110 + route);
                if (route == 1)
                    plugin.AttachBeholsterProjectileSource(actor, 111, new BeholsterTentacleController { Gun = gun, GunId = 430 }, 0);
                Projectile[] prefabs = { first, second, charge };
                for (int index = 0; index < prefabs.Length; index++)
                {
                    Projectile shot = Live(gun, prefabs[index], prefabs[index].name + "(Clone)", prefabs[index].sprites[0].spriteId);
                    shot.Owner = actor;
                    if (route == 0) plugin.CaptureEnemyProjectile(shot); else gun.Fire(shot);
                    NetworkProjectile state = Registered(plugin, shot);
                    Check(state != null && state.template == 430 && state.module == (index == 0 ? 0 : 1)
                        && state.kind == (index == 2 ? 2 : 1) && state.variant == 0 && Resolves(plugin, state, prefabs[index]),
                        "ordinary-capture-index-" + route + "-" + index);
                }
            }
        }

        private static void BankAndOverridePriority()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile prefab = Prefab("SharedName", 52);
            Gun gun = AddGun(91, prefab);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AIActor actor = AddEnemy(plugin, gun, 100);
            actor.bulletBank = new AIBulletBank();
            actor.bulletBank.Bullets.Add(new AIBulletBank.Entry { BulletObject = new GameObject { component = prefab } });
            Projectile shot = Live(gun, prefab, prefab.name + "(Clone)", 52);
            shot.Owner = actor;
            plugin.CaptureEnemyProjectile(shot);
            NetworkProjectile state = Registered(plugin, shot);
            Check(state != null && state.kind == 0 && state.template == 0
                && ReferenceEquals(plugin.ResolveProjectilePrefab(state, plugin.enemyStates[100]), prefab), "bank-kind0-priority");
            actor.isBeholster = true;
            actor.tentacles = new BeholsterTentacleController[6];
            actor.tentacles[0] = new BeholsterTentacleController { Gun = gun, GunId = 91, OverrideProjectile = prefab };
            for (int index = 1; index < 6; index++) actor.tentacles[index] = new BeholsterTentacleController { GunId = 900 + index };
            plugin.AttachBeholsterProjectileSource(actor, 100, actor.tentacles[0], 0);
            Projectile overrideShot = Live(gun, prefab, prefab.name + "(Clone)002", 52);
            overrideShot.Owner = actor;
            gun.Fire(overrideShot);
            state = Registered(plugin, overrideShot);
            Check(state != null && state.kind == 3 && state.template == 91 && state.variant == 0
                && ReferenceEquals(plugin.ResolveProjectilePrefab(state, plugin.enemyStates[100]), prefab), "beholster-kind3-priority");
        }

        private static void OwnerlessAiShooterCapture()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile bankPrefab = Prefab("8x8_enemy_projectile_dark", 52);
            Projectile gunPrefab = Prefab("DirectAim_Bullet", 53);
            Gun gun = AddGun(433, gunPrefab);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AIActor wizard = new AIActor { EnemyGuid = "c4fba8def15e47b297865b18e36cbef8", bulletBank = new AIBulletBank() };
            wizard.bulletBank.Bullets.Add(new AIBulletBank.Entry { BulletObject = new GameObject { component = bankPrefab } });
            plugin.enemyStates[120] = new EnemyState { actor = wizard, guid = wizard.EnemyGuid, floor = plugin.hostFloorCounter };
            AIActor gunner = AddEnemy(plugin, gun, 121);
            SpeculativeRigidbody wizardBody = new SpeculativeRigidbody { aiActor = wizard };

            Projectile bankShot = Live(null, bankPrefab, bankPrefab.name + "(Clone)", 52);
            bankShot.Shooter = wizardBody;
            plugin.CaptureEnemyProjectile(bankShot);
            NetworkProjectile state = Registered(plugin, bankShot);
            Check(bankShot.Owner == null && state != null && state.owner == 120 && state.kind == 0 && state.template == 0
                && plugin.emitted.Count == 1 && ReferenceEquals(plugin.emitted[0], state)
                && ReferenceEquals(plugin.ResolveProjectilePrefab(state, plugin.enemyStates[120]), bankPrefab),
                "enemy-ownerless-shooter-bank-capture");

            Projectile gunShot = Live(null, gunPrefab, gunPrefab.name + "(Clone)", 53);
            gunShot.Shooter = new SpeculativeRigidbody { aiActor = gunner };
            plugin.CaptureEnemyProjectile(gunShot);
            state = Registered(plugin, gunShot);
            Check(gunShot.Owner == null && state != null && state.owner == 121 && state.kind == 1 && state.template == 433
                && ReferenceEquals(plugin.ResolveProjectilePrefab(state, plugin.enemyStates[121]), gunPrefab),
                "enemy-ownerless-shooter-gun-capture");

            AIActor unregistered = new AIActor { EnemyGuid = wizard.EnemyGuid, bulletBank = wizard.bulletBank };
            Projectile unregisteredShot = Live(null, bankPrefab, bankPrefab.name + "(Clone)001", 52);
            unregisteredShot.Shooter = new SpeculativeRigidbody { aiActor = unregistered };
            plugin.CaptureEnemyProjectile(unregisteredShot);
            Check(Registered(plugin, unregisteredShot) == null, "enemy-ownerless-unregistered-shooter-rejected");

            wizard.CompanionOwner = new object();
            Projectile companionShot = Live(null, bankPrefab, bankPrefab.name + "(Clone)002", 52);
            companionShot.Shooter = wizardBody;
            plugin.CaptureEnemyProjectile(companionShot);
            Check(Registered(plugin, companionShot) == null, "enemy-ownerless-companion-shooter-rejected");

            wizard.CompanionOwner = null;
            Projectile playerOwnedShot = Live(null, bankPrefab, bankPrefab.name + "(Clone)003", 52);
            playerOwnedShot.Owner = new PlayerController();
            playerOwnedShot.Shooter = wizardBody;
            plugin.CaptureEnemyProjectile(playerOwnedShot);
            Check(Registered(plugin, playerOwnedShot) == null, "player-owner-not-recaptured-from-ai-shooter");
        }

        private static void NullModuleSlots()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile main = Prefab("NullSlotMain", 10), alternate = Prefab("NullSlotAlternate", 20),
                final = Prefab("NullSlotFinal", 30), alternateFinal = Prefab("NullSlotAlternateFinal", 40);
            Gun gun = AddGun(420, main);
            ProjectileModule alternateModule = Module(alternate);
            gun.RawSourceVolley = Volley(null, gun.singleModule, null);
            gun.alternateVolley = Volley(null, alternateModule, null);
            gun.singleModule.finalVolley = Volley(null, Module(final), null);
            alternateModule.finalVolley = Volley(null, Module(alternateFinal));
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Projectile[] prefabs = { main, alternate, final, alternateFinal };
            int[] indices = { 1, 4, 7, 10 };
            for (int index = 0; index < prefabs.Length; index++)
            {
                NetworkProjectile state = plugin.DescribePlayerShot(Live(gun, prefabs[index], prefabs[index].name + "(Clone)", prefabs[index].sprites[0].spriteId));
                Check(state != null && state.module == indices[index] && Resolves(plugin, state, prefabs[index]), "null-slot-stable-index-" + index);
            }
            foreach (byte index in new byte[] { 0, 2, 3, 5, 6, 8, 9, 11 })
            {
                NetworkProjectile state = new NetworkProjectile { template = 420, kind = 1, module = index };
                Check(FixtureResolveShot(plugin, state) == null && plugin.ResolveProjectilePrefab(state, null) == null,
                    "null-slot-or-end-unresolved-" + index);
            }
            Gun emptyMain = AddGun(421, main);
            emptyMain.singleModule = null;
            emptyMain.alternateVolley = Volley(Module(alternate));
            NetworkProjectile afterEmpty = plugin.DescribePlayerShot(Live(emptyMain, alternate, alternate.name + "(Clone)", 20));
            Check(afterEmpty != null && afterEmpty.template == 421 && afterEmpty.module == 1 && Resolves(plugin, afterEmpty, alternate),
                "null-single-main-keeps-alternate-offset");
        }

        private static void RepeatedModuleSlots()
        {
            PickupObjectDatabase.Instance.Objects.Clear();
            Projectile normal = Prefab("RepeatedMain", 10), final = Prefab("RepeatedFinal", 20);
            Gun gun = AddGun(422, normal);
            ProjectileModule shared = gun.singleModule;
            shared.finalVolley = Volley(null, Module(final));
            gun.RawSourceVolley = Volley(shared, shared);
            gun.alternateVolley = Volley(shared);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            foreach (byte module in new byte[] { 0, 1, 2 })
                Check(Resolves(plugin, new NetworkProjectile { template = 422, kind = 1, module = module }, normal),
                    "repeated-main-alternate-slot-" + module);
            foreach (byte module in new byte[] { 4, 6, 8 })
                Check(Resolves(plugin, new NetworkProjectile { template = 422, kind = 1, module = module }, final),
                    "repeated-final-volley-slot-" + module);
            NetworkProjectile description = plugin.DescribePlayerShot(Live(gun, final, final.name + "(Clone)", 20));
            Check(description != null && description.template == 422 && description.module == 4
                && Resolves(plugin, description, final), "repeated-final-first-canonical-slot");
        }

        public static int Main()
        {
            Console.WriteLine("BOUNDARY actual 30/77/79 capture, registration, resolver, resource key/cache insertion and hits, model and casing selector; Unity/DB, physics/lifecycle/transport scheduling and boss admission are fixtures; no native execution.");
            AlternateWand(); AlternateBeams(); FinalVolleyCasing(); FinalProjectile(); ZorgunAliases();
            OrdinaryIndicesAndCharge(); StrengthRegression();
            EnemyAndBeholsterSwap(); EnemyAndBeholsterCharge(); EnemyNameAndFrameContracts();
            OrdinaryEnemyIndices(); BankAndOverridePriority(); OwnerlessAiShooterCapture(); NullModuleSlots(); RepeatedModuleSlots();
            Console.WriteLine("SHOT-VARIANT-CATALOG checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
