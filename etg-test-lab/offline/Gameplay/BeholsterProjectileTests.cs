using System;
using System.Collections.Generic;
using UnityEngine;

public class tk2dSpriteCollectionData { }
public class tk2dBaseSprite : UnityEngine.Component { public tk2dSpriteCollectionData Collection; public int spriteId; }
public class Projectile : UnityEngine.Component
{
    public string PrefabName;
    public bool Beam;
    public tk2dBaseSprite sprite;
}

public class BeamController : UnityEngine.Component { }
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class ProjectileVolley : ProjectileVolleyData { }
public class ChargeProjectile { public Projectile Projectile; }
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Charged }
    public ShootStyle shootStyle;
    public List<Projectile> projectiles = new List<Projectile>();
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public Projectile finalProjectile;
    public ProjectileVolleyData finalVolley;
}
public class Gun : UnityEngine.Component
{
    public int PickupObjectId;
    public GameActor CurrentOwner;
    public ProjectileVolleyData Volley, alternateVolley;
    public ProjectileModule DefaultModule;
    public ProjectileVolleyData RawSourceVolley { get { return Volley; } }
    public ProjectileModule singleModule { get { return DefaultModule; } }
    public Action<Projectile> PostProcessProjectile;
    public int CallbackCount { get { return PostProcessProjectile == null ? 0 : PostProcessProjectile.GetInvocationList().Length; } }
    public void Fire(Projectile shot) { if (PostProcessProjectile != null) PostProcessProjectile(shot); }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static object GetById(int id) { Gun gun; return Guns.TryGetValue(id, out gun) ? gun : null; }
}
public class GameActor : UnityEngine.Component { public object CompanionOwner; }
public class AIActor : GameActor { public string EnemyGuid; }
public class BeholsterController : UnityEngine.Component { }
public class BeholsterTentacleController : UnityEngine.Component
{ public Gun Gun; public int GunId; public Projectile OverrideProjectile; }

namespace UnityEngine
{
    public class Component : Object
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            return gameObject.GetComponentsInChildren<T>(includeInactive);
        }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            T[] components = GetComponentsInChildren<T>(includeInactive);
            return components.Length != 0 ? components[0] : null;
        }
    }
    public partial class Object
    {
        public string name;
        private readonly int instanceId;
        protected Object() { instanceId = ++UnityEngine.Object.lastId; }
        private static int lastId;
        public int GetInstanceID() { return instanceId; }
    }
    public class GameObject : Object
    {
        public List<GameObject> children = new List<GameObject>();
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this }; components[typeof(T)] = value; return value;
        }
        public T GetComponent<T>() where T : class
        {

            foreach (Component value in components.Values) if (value is T) return value as T;
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> result = new List<T>();
            T own = GetComponent<T>();
            if (own != null) result.Add(own);
            for (int i = 0; i < children.Count; i++) result.AddRange(children[i].GetComponentsInChildren<T>(includeInactive));
            return result.ToArray();
        }
    }
}

namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin
{
    private sealed class EnemyState { public AIActor actor; }
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private sealed class ProbeProjectileState
    {
        internal readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        internal readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
    }
    private readonly ProbeProjectileState projectilesState = new ProbeProjectileState();
    private const ushort NoRemoteGun = ushort.MaxValue;
    private sealed class ProbeWireMap
    {
        public bool reverseSix;
        public int ToWirePickupId(int local, bool gun)
        {
            return reverseSix && local >= 300 && local <= 305 ? 1105 - local : local;
        }
        public int FromWirePickupId(int wire, bool gun)
        {
            return reverseSix && wire >= 800 && wire <= 805 ? 1105 - wire : wire;
        }
    }
    private readonly ProbeWireMap pickupWireMap = new ProbeWireMap();
    private readonly Dictionary<Projectile, uint> localPlayerShots = new Dictionary<Projectile, uint>();
    public bool hosting = true, IsClient, sessionStarted = true;
    public readonly List<string> captures = new List<string>();
    private int registrations;
    private readonly List<string> registrationEvents = new List<string>();
    private const int BeholsterChildTentacles = 6;
    private const string BeholsterChildGuid = "4b992de5b4274168a8878ef9bf7ea36b";
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new InvalidOperationException("FAIL " + name);
    }
    private sealed class NetworkProjectile
    {
        public int owner;
        public ushort template;
        public byte kind, module, variant;
    }
    private readonly Dictionary<int, AIActor> enemyPrefabTemplates = new Dictionary<int, AIActor>();
    private AIActor ResolveEnemyTemplate(int owner) { AIActor value; return enemyPrefabTemplates.TryGetValue(owner, out value) ? value : null; }
    private bool IsBeholsterChildActor(AIActor actor)
    {
        return actor != null && actor.EnemyGuid == BeholsterChildGuid && actor.GetComponent<BeholsterController>() != null;
    }
    private bool TryFindEnemyActor(AIActor actor, out int id)
    {
        foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
            if (entry.Value.actor == actor) { id = entry.Key; return true; }
        id = -1; return false;
    }
    private readonly List<string> captureLogs = new List<string>();
    private void LogBoth(string message) { captureLogs.Add(message); }
    private void RegisterHostProjectile(Projectile shot, int owner, byte kind, ushort template, byte module, byte variant)
    {
        registrations++;
        registrationEvents.Add(registrations + "/" + shot.PrefabName);
        projectilesState.hostProjectileIds[shot] = (uint)registrations;
        captures.Add(owner + "/" + kind + "/" + template + "/" + module + "/" + variant);
    }
    private static bool ProjectileMatches(Projectile prefab, Projectile live, bool nameOnly)
    {
        return prefab != null && live != null && live.PrefabName == prefab.PrefabName;
    }

    private static GameObject Boss(string guid = BeholsterChildGuid)
    {
        GameObject go = new GameObject("boss");
        AIActor actor = go.AddComponent<AIActor>(); actor.EnemyGuid = guid;
        go.AddComponent<BeholsterController>();
        return go;
    }
    private static Gun AddGun(EtgMultiplayerPlugin plugin, GameObject boss, AIActor actor, int id, string projectileName)
    {
        GameObject child = new GameObject("tentacle" + id);
        boss.children.Add(child);
        Gun gun = child.AddComponent<Gun>();
        BeholsterTentacleController tentacle = child.AddComponent<BeholsterTentacleController>();
        tentacle.Gun = gun; tentacle.GunId = id;
        gun.CurrentOwner = actor; gun.PickupObjectId = id;
        Projectile prefab = child.AddComponent<Projectile>(); prefab.PrefabName = projectileName;
        gun.DefaultModule = new ProjectileModule(); gun.DefaultModule.projectiles.Add(prefab);
        PickupObjectDatabase.Guns[id] = gun;
        return gun;
    }
    private static Projectile Shot(string name, Gun owner)
    {
        Projectile prefab = null;
        if (owner.DefaultModule != null && owner.DefaultModule.projectiles.Count > 0) prefab = owner.DefaultModule.projectiles[0];
        if (prefab == null && owner.Volley != null)
            foreach (ProjectileModule module in owner.Volley.projectiles)
                if (module.projectiles.Count > 0) prefab = module.projectiles[0];
        Projectile shot = new Projectile { gameObject = new GameObject("shot") };
        shot.PrefabName = prefab == null ? name : prefab.PrefabName;
        return shot;
    }

    public static int Main()
    {
        AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs args) {
            Console.WriteLine("TEST-FAIL " + args.ExceptionObject.GetType().Name + " " + ((Exception)args.ExceptionObject).Message);
        };
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        GameObject boss = Boss(); AIActor actor = boss.GetComponent<AIActor>();
        plugin.enemyStates[42] = new EnemyState { actor = actor };
        List<Gun> guns = new List<Gun>();
        for (int i = 0; i < 6; i++) guns.Add(AddGun(plugin, boss, actor, 300 + i, "grenade" + i));
        plugin.AttachBeholsterProjectileSources(actor);
        Check(plugin.beholsterProjectileSources.Count == 6 && plugin.registrations == 0, "all six native guns attached");
        plugin.AttachBeholsterProjectileSources(actor);
        Check(plugin.beholsterProjectileSources.Count == 6, "attach is idempotent");
        Projectile shot = Shot("grenade3", guns[3]); guns[3].Fire(shot);
        Check(plugin.captures.Count == 1 && plugin.captures[0] == "42/1/303/0/0", "grenade uses exact native gun descriptor");
        guns[3].Fire(shot);
        Check(plugin.captures.Count == 1, "repeated native callback does not duplicate registration");

        Projectile mirror = Shot("grenade3(Clone)", guns[3]);
        gunPostProcessMirror(guns[3], mirror);
        Check(plugin.captures.Count == 2 && plugin.captures[1] == "42/1/303/0/0", "second shot captured once");

        Projectile chargedPrefab = new Projectile { gameObject = new GameObject("charge-prefab"), PrefabName = "charged" };
        Projectile charged = new Projectile { gameObject = new GameObject("charged-shot"), PrefabName = "charged" };
        guns[2].DefaultModule.projectiles.Clear();
        guns[2].DefaultModule.chargeProjectiles.Add(new ChargeProjectile { Projectile = chargedPrefab });
        guns[2].Fire(charged);
        Check(plugin.captures.Count == 3 && plugin.captures[2] == "42/2/302/0/0", "charge descriptor remains kind=2");

        Projectile volleyPrefab = new Projectile { gameObject = new GameObject("volley-prefab"), PrefabName = "homing" };
        Projectile volley = new Projectile { gameObject = new GameObject("volley-shot"), PrefabName = "homing" };
        guns[4].Volley = new ProjectileVolley();
        guns[4].Volley.projectiles.Add(new ProjectileModule());
        guns[4].Volley.projectiles.Add(new ProjectileModule());
        guns[4].Volley.projectiles[1].projectiles.Add(volleyPrefab);
        guns[4].Fire(volley);
        Check(plugin.captures[3] == "42/1/304/1/0", "homing shot retains exact volley module");

        Projectile playerShot = Shot("grenade0", guns[0]); plugin.localPlayerShots.Add(playerShot, 1);
        guns[0].Fire(playerShot);
        Check(plugin.captures.Count == 4, "player-owned channel is never stolen");
        Projectile beamed = Shot("grenade1", guns[1]);
        beamed.gameObject.AddComponent<BeamController>(); guns[1].Fire(beamed);
        Check(plugin.captures.Count == 4, "native beam stays out of projectile channel");
        plugin.IsClient = true; guns[3].Fire(Shot("client", guns[3])); plugin.IsClient = false;
        Check(plugin.captures.Count == 4, "client callback never registers authority shots");
        plugin.hosting = false; guns[3].Fire(Shot("not-host", guns[3])); plugin.hosting = true;
        Check(plugin.captures.Count == 4, "non-host callback never registers authority shots");
        guns[3].CurrentOwner = null;
        guns[3].Fire(Shot("unowned", guns[3]));
        Check(plugin.captures.Count == 4, "native callback must bind the owning Beholster");
        guns[3].CurrentOwner = actor;
        plugin.ReleaseBeholsterProjectileSources(actor.GetInstanceID());
        Check(plugin.beholsterProjectileSources.Count == 0, "retire releases all six sources");
        for (int i = 0; i < guns.Count; i++) Check(guns[i].CallbackCount == 0, "retire unsubscribes gun " + i);
        guns[5].Fire(Shot("grenade5", guns[5]));
        Check(plugin.captures.Count == 4 && plugin.registrations == 4 && plugin.registrationEvents.Count == 4, "released native gun cannot capture");

        plugin.AttachBeholsterProjectileSources(actor);
        plugin.ClearBeholsterProjectileSources();
        guns[0].Fire(Shot("grenade0", guns[0]));
        Check(plugin.captures.Count == 4 && plugin.beholsterProjectileSources.Count == 0, "floor clear releases callbacks");
        for (int i = 0; i < guns.Count; i++) Check(guns[i].CallbackCount == 0, "floor clear unsubscribes gun " + i);

        GameObject other = Boss("other-guid"); AIActor otherActor = other.GetComponent<AIActor>();
        plugin.enemyStates[9] = new EnemyState { actor = otherActor };
        for (int i = 0; i < 6; i++) AddGun(plugin, other, otherActor, 400 + i, "other" + i);
        plugin.AttachBeholsterProjectileSources(otherActor);
        Check(plugin.beholsterProjectileSources.Count == 0, "other enemy gun never enters Beholster channel");
        plugin.AttachBeholsterProjectileSources(null);
        Check(plugin.beholsterProjectileSources.Count == 0, "null actor safe");
        guns[3].DefaultModule.projectiles[0] = null;
        guns[3].Fire(Shot("changed(Clone)", guns[3]));
        Check(plugin.captures.Count == 4, "changed native gun never resolves the former template");

        EtgMultiplayerPlugin overrides = new EtgMultiplayerPlugin();
        GameObject overrideBoss = Boss(); AIActor overrideActor = overrideBoss.GetComponent<AIActor>();
        overrides.enemyStates[77] = new EnemyState { actor = overrideActor };
        overrides.enemyPrefabTemplates[77] = overrideActor;
        List<Gun> overrideGuns = new List<Gun>();
        for (int i = 0; i < 6; i++)
        {
            Gun gun = AddGun(overrides, overrideBoss, overrideActor, 300 + i, "stock-" + i);
            BeholsterTentacleController tentacle = gun.gameObject.GetComponent<BeholsterTentacleController>();
            Projectile exact = new Projectile { gameObject = new GameObject("override-" + i), PrefabName = "override-" + i };
            tentacle.OverrideProjectile = exact;
            gun.DefaultModule.projectiles[0] = exact;
            overrideGuns.Add(gun);
        }
        overrideBoss.children.Reverse();
        overrides.AttachBeholsterProjectileSources(overrideActor);
        Check(overrides.beholsterProjectileSources.Count == 6, "override sources attach regardless of hierarchy enumeration");
        for (int i = 0; i < 6; i++)
        {
            Projectile overrideShot = Shot("override-" + i, overrideGuns[i]);
            overrideGuns[i].Fire(overrideShot);
            Check(overrides.captures[i] == "77/3/" + (300 + i) + "/0/" + i,
                "override uses sorted tentacle identity " + i);
            NetworkProjectile state = new NetworkProjectile { owner = 77, template = (ushort)(300 + i), kind = 3, variant = (byte)i };
            Check(ReferenceEquals(overrides.ResolveBeholsterProjectilePrefab(state, overrides.enemyStates[77]),
                    overrideGuns[i].DefaultModule.projectiles[0]), "client selects exact override " + i);
            Check(ReferenceEquals(overrides.ResolveBeholsterProjectilePrefab(state, null),
                    overrideGuns[i].DefaultModule.projectiles[0]), "dead owner selects exact override " + i);
        }
        NetworkProjectile invalid = new NetworkProjectile { owner = 77, template = 300, kind = 3, variant = 1 };
        Check(overrides.ResolveBeholsterProjectilePrefab(invalid, overrides.enemyStates[77]) == null,
            "gun id must agree with sorted tentacle index");
        invalid.variant = 0; invalid.module = 1;
        Check(overrides.ResolveBeholsterProjectilePrefab(invalid, overrides.enemyStates[77]) == null,
            "override descriptor rejects unsupported module");
        invalid.module = 0; invalid.variant = 6;
        Check(overrides.ResolveBeholsterProjectilePrefab(invalid, overrides.enemyStates[77]) == null,
            "override descriptor rejects out-of-range tentacle");
        invalid.variant = 0;
        overrideActor.GetComponentsInChildren<BeholsterTentacleController>(true)[0].GunId = 301;
        Check(overrides.ResolveBeholsterProjectilePrefab(invalid, overrides.enemyStates[77]) == null,
            "ambiguous duplicate gun identity never substitutes another template");

        // A non-identity map must determine both payload and ordering. Attach the
        // same guns to two plugin instances, then release only one subscription set.
        overrideActor.GetComponentsInChildren<BeholsterTentacleController>(true)[0].GunId = 305;
        overrides.ClearBeholsterProjectileSources();
        overrides.pickupWireMap.reverseSix = true;
        overrides.AttachBeholsterProjectileSources(overrideActor);
        EtgMultiplayerPlugin second = new EtgMultiplayerPlugin();
        second.enemyStates[81] = new EnemyState { actor = overrideActor };
        second.AttachBeholsterProjectileSources(overrideActor);
        overrideGuns[0].Fire(Shot("first shared", overrideGuns[0]));
        Check(overrides.captures[6] == "77/3/805/0/5" && second.captures[0] == "81/3/300/0/0",
            "instances retain independent network owners, maps and sorted indices");
        NetworkProjectile remapped = new NetworkProjectile { owner = 77, template = 805, kind = 3, variant = 5 };
        Check(ReferenceEquals(overrides.ResolveBeholsterProjectilePrefab(remapped, null),
            overrideGuns[0].DefaultModule.projectiles[0]), "mapped wire id resolves through inverse map");
        second.ReleaseBeholsterProjectileSources(overrideActor.GetInstanceID());
        Check(overrideGuns[0].CallbackCount == 1 && second.beholsterProjectileSources.Count == 0 &&
            overrides.beholsterProjectileSources.Count == 6, "teardown cannot detach another instance");
        for (int i = 0; i < 13; i++) overrideGuns[0].Fire(Shot("repeat", overrideGuns[0]));
        Check(overrides.captureLogs.Count == 18 && overrides.captureLogs[17].EndsWith(" logs=12") &&
            second.captures.Count == 1, "capture logging caps at 12 per floor, not per gun");
        Projectile foreign = Shot("replica", overrideGuns[0]);
        overrides.projectilesState.remoteProjectileIds.Add(foreign, 9);
        int before = overrides.registrations;
        overrideGuns[0].Fire(foreign);
        overrideActor.CompanionOwner = new object();
        overrideGuns[0].Fire(Shot("companion", overrideGuns[0]));
        overrideActor.CompanionOwner = null;
        Check(overrides.registrations == before, "replica and companion callbacks rejected");
        Action<Projectile> stale = overrideGuns[0].PostProcessProjectile;
        overrides.ClearBeholsterProjectileSources();
        stale(Shot("stale", overrideGuns[0]));
        Check(overrides.registrations == before, "saved callback cannot resurrect a cleared source");
        overrideGuns[4].CurrentOwner = null;
        overrides.AttachBeholsterProjectileSources(overrideActor);
        Check(overrides.beholsterProjectileSources.Count == 0 && overrideGuns[0].CallbackCount == 0,
            "ownership preflight cannot partially subscribe five guns");
        overrideGuns[4].CurrentOwner = overrideActor;
        overrides.AttachBeholsterProjectileSources(overrideActor);
        overrideGuns[0].Fire(Shot("new floor", overrideGuns[0]));
        Check(overrides.captureLogs.Count == 19 && overrides.captureLogs[18].EndsWith(" logs=1"),
            "clear starts a fresh floor log budget");

        Console.WriteLine("BEHOLSTER_PROJECTILES PASS checks=" + checks);
        return 0;
    }

    private static void gunPostProcessMirror(Gun gun, Projectile shot) { gun.Fire(shot); }
} }
