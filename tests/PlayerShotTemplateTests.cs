using System;
using System.Collections.Generic;

public class tk2dSpriteCollectionData { public string name; }
public class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
}
public class BeamController { public Gun Gun; }
public class Projectile
{
    public BeamController beam;
    public T GetComponent<T>() where T : class { return beam as T; }
    public string name;
    public tk2dBaseSprite sprite;
    public tk2dBaseSprite childSprite;
    public Gun PossibleSourceGun;
    public T GetComponentInChildren<T>(bool includeInactive) where T : class { return childSprite as T; }
}
public class PickupObject { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject
{
    public ProjectileVolleyData Volley;
    public ProjectileModule DefaultModule;
    public ProjectileVolleyData RawSourceVolley { get { return Volley; } }
    public ProjectileVolleyData alternateVolley;
    public ProjectileModule singleModule { get { return DefaultModule; } }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Charged }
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
    public static PickupObject GetById(int id)
    {
        foreach (PickupObject pickup in Instance.Objects)
        {
            Gun gun = pickup as Gun;
            if (gun != null && gun.PickupObjectId == id) return gun;
        }
        return null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const ushort NoRemoteGun=ushort.MaxValue;
        private static EtgMultiplayerPlugin End() {
            var p=new EtgMultiplayerPlugin();
#if WEAPON_WIRE
            p.pickupWireMap=CompatPickupWireMap.Build(PickupObjectDatabase.Instance.Objects,new CompatPickupCatalog());
#endif
            return p;
        }
#if WEAPON_WIRE
        private CompatPickupWireMap pickupWireMap;
#endif
        private class NetworkProjectile
        {
            public byte kind, module, variant;
            public ushort template;
        }
        private readonly Dictionary<string, NetworkProjectile> playerShotTemplates = new Dictionary<string, NetworkProjectile>();
        private readonly HashSet<string> unknownPlayerShots = new HashSet<string>();
        private void LogBoth(string message) { }
        private static int checks, failures;
        private static readonly tk2dSpriteCollectionData atlas = new tk2dSpriteCollectionData { name = "projectiles" };

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static Projectile Prefab(string name, int frame)
        {
            return new Projectile { name = name, childSprite = new tk2dBaseSprite { Collection = atlas, spriteId = frame } };
        }

        private static Gun AddGun(int id, Projectile prefab)
        {
            Gun gun = new Gun { PickupObjectId = id, DefaultModule = new ProjectileModule() };
            gun.DefaultModule.projectiles.Add(prefab);
            var slots=PickupObjectDatabase.Instance.Objects;
            while(slots.Count<=id)slots.Add(null);
            slots[id]=gun;
            return gun;
        }

        private int PlayerShotSourceId(Projectile p) { return p.PossibleSourceGun == null ? -1 : p.PossibleSourceGun.PickupObjectId; } // Native firing capture has its own fixture.
        private Projectile ResolveForTest(NetworkProjectile frame) { return ResolvePlayerShotPrefab(frame); }
        private static NetworkProjectile Describe(Gun source, string name, int frame)
        {
            GameManager.Instance.PrimaryPlayer.CurrentGun = source;
            Projectile live = Prefab(name, frame);
            live.sprite = live.childSprite;
            live.PossibleSourceGun = source;
            return End().DescribePlayerShot(live);
        }

        public static int Main()
        {
            Gun mjolnir = AddGun(390, Prefab("Thunderstrike_Projectile", 323));
            mjolnir.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
            mjolnir.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {
                Projectile = Prefab("Mjolnir_Uncharged_Projectile", 241) });
            mjolnir.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile {
                Projectile = Prefab("Mjolnir_Charged_Projectile", 241) });
            NetworkProjectile result = Describe(mjolnir, "Mjolnir_Charged_Projectile(Clone)", 241);
            Check(result != null && result.kind == 2 && result.variant == 1, "charged named prefab outranks earlier identical frame");
            result = Describe(mjolnir, "Mjolnir_Charged_Projectile(Clone)047", 241);
            Check(result != null && result.kind == 2 && result.variant == 1, "pool suffix retains charged identity");
            result = Describe(mjolnir, "Mjolnir_Charged_Projectile(Clone)048", 242);
            Check(result != null && result.variant == 1, "advanced animation frame retains named prefab");
            result = Describe(mjolnir, "Mjolnir_Uncharged_Projectile(Clone)", 241);
            Check(result != null && result.kind == 2 && result.variant == 0, "uncharged level remains selectable");

            PickupObjectDatabase.Instance.Objects.Clear();
            Gun source = AddGun(10, Prefab("Source", 10));
            Gun later = AddGun(20, Prefab("Derived", 20));
            result = Describe(source, "Derived(Clone)", 20);
            Check(result != null && result.template == 20, "database exact name outranks earlier collection fallback");
            result = Describe(source, "Derived(Clone)123", 10);
            Check(result != null && result.template == 20, "database exact name outranks source gun frame fallback");
            result = Describe(source, "RuntimeRenamed", 20);
            Check(result != null && result.template == 20, "database exact frame outranks earlier collection fallback");
            result = Describe(source, "UnknownDerived", 99);
            Check(result != null && result.template == 10, "collection compatibility remains available");
            later.Volley = new ProjectileVolleyData();
            later.Volley.projectiles.Add(source.DefaultModule);
            later.Volley.projectiles.Add(later.DefaultModule);
            result = Describe(later, "Derived(Clone)", 10);
            Check(result != null && result.template == 20 && result.module == 1, "later volley module name outranks first module frame");
            Check(End().ResolveForTest(result) == later.DefaultModule.projectiles[0], "selected descriptor resolves to actual prefab");
            later.PickupObjectId = -1;
            result = Describe(source, "Derived(Clone)", 20);
            Check(result != null && result.template == 10, "invalid gun id cannot enter wire description");
            Console.WriteLine("SHOT-TEMPLATES checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
