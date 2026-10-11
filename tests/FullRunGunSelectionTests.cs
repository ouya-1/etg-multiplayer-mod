using System;
using System.Collections;
using System.Collections.Generic;

public class DungeonData {}
public class Dungeon { public DungeonData data = new DungeonData(); }
public class RoomHandler { public bool IsSealed; }
public class HealthHaver { public bool IsDead; }
public class Components
{
    public List<object> components = new List<object>();
    public T GetComponent<T>() where T : class
    { foreach (object component in components) if (component is T) return component as T; return null; }
}
public class Gun : Components
{
    public int PickupObjectId;
    public bool InfiniteAmmo = true, StarterGunForAchievement = true, AppliesHoming;
    public ProjectileVolleyData Volley;
    public object barrelOffset = new object();
    private ProjectileModule singleModule = new ProjectileModule();
    public ProjectileModule DefaultModule
    {
        get { return Volley != null ? Volley.projectiles[0] : singleModule; }
        set { singleModule = value; }
    }
}
public class ProjectileVolleyData
{
    public bool ModulesAreTiers;
    public List<ProjectileModule> projectiles = new List<ProjectileModule>();
}
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Charged }
    public ShootStyle shootStyle;
    public bool usesOptionalFinalProjectile;
    public List<Projectile> projectiles = new List<Projectile> { new Projectile() };
}
public class Projectile : Components {}
public class CurvedProjectile : Projectile {}
public class BounceProjModifier {}
public class HomingModifier {}
public class ExplosiveModifier {}
public class Flag { public bool Value; }
public class GunInventory
{
    public bool ForceNoGun;
    public Flag GunLocked = new Flag();
    public List<Gun> AllGuns = new List<Gun>();
}
public class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost, IsFalling, IsInputOverridden;
    public RoomHandler CurrentRoom = new RoomHandler();
    public GunInventory inventory = new GunInventory();
    public Gun CurrentGun;
}
public class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
public class ResponseBinding { public float value; }
public class GungeonActions { public object GunDownAction = new object(); }
public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float value) {} }

public class RealPlayProbe
{
    bool fullRunGunVerified = true, bindingsCurrent = true;
    int fullRunGunId = 338;
    PlayerController combatPlayer;
    GungeonActions fullRunActions = new GungeonActions();
    Dictionary<object, ResponseBinding> fullRunBindings = new Dictionary<object, ResponseBinding>();
    void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    void AssertFullRunBindings(PlayerController player) { Check(bindingsCurrent, "bindings"); }
    void Log(string message) {}
    /* METHODS */
    static int checks;
    static void Expect(bool value, string name)
    { checks++; if (!value) throw new Exception("FAIL " + name); }
    static RealPlayProbe Setup()
    {
        var p = new RealPlayProbe { combatPlayer = new PlayerController() };
        GameManager.Instance = new GameManager { PrimaryPlayer = p.combatPlayer };
        p.combatPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 338 });
        p.combatPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 208 });
        p.combatPlayer.CurrentGun = p.combatPlayer.inventory.AllGuns[1];
        p.fullRunBindings.Add(p.fullRunActions.GunDownAction, new ResponseBinding());
        return p;
    }
    static string Run(IEnumerator routine, int limit)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        try
        {
            for (int i = 0; i < limit && stack.Count > 0; i++)
            {
                IEnumerator current = stack.Peek();
                if (!current.MoveNext()) { ((IDisposable)stack.Pop()).Dispose(); continue; }
                if (current.Current is IEnumerator) stack.Push((IEnumerator)current.Current);
            }
            return stack.Count == 0 ? "done" : "unbounded";
        }
        catch (InvalidOperationException ex) { return ex.Message; }
        finally { while (stack.Count > 0) ((IDisposable)stack.Pop()).Dispose(); }
    }
    static void Tests()
    {
        RealPlayProbe p = Setup();
        var data = GameManager.Instance.Dungeon.data;
        var player = p.combatPlayer;
        var target = player.inventory.AllGuns[0];
        Expect(FullRunGunSelectionReady(data, player, target), "valid native state");
        Action[] invalidate = {
            () => GameManager.Instance = null,
            () => GameManager.Instance.Dungeon = null,
            () => GameManager.Instance.Dungeon.data = new DungeonData(),
            () => GameManager.Instance.IsLoadingLevel = true,
            () => GameManager.Instance.PrimaryPlayer = new PlayerController(),
            () => player.healthHaver = null, () => player.healthHaver.IsDead = true,
            () => player.IsGhost = true, () => player.IsFalling = true,
            () => player.IsInputOverridden = true, () => player.CurrentRoom = null,
            () => player.CurrentRoom.IsSealed = true, () => player.inventory = null,
            () => player.inventory.ForceNoGun = true, () => player.inventory.GunLocked.Value = true,
            () => player.inventory.AllGuns.Remove(target)
        };
        for (int i = 0; i < invalidate.Length; i++)
        {
            p = Setup(); data = GameManager.Instance.Dungeon.data; player = p.combatPlayer;
            target = player.inventory.AllGuns[0]; invalidate[i]();
            Expect(!FullRunGunSelectionReady(data, player, target), "admission guard " + i);
        }
        p = Setup(); player = p.combatPlayer; data = GameManager.Instance.Dungeon.data;
        target = player.inventory.AllGuns[0];
        Expect(!FullRunGunSelectionReady(null, player, target)
            && !FullRunGunSelectionReady(data, null, target)
            && !FullRunGunSelectionReady(data, player, null), "null admission");
        Expect(!FullRunGunSelectionReady(data, player, new Gun { PickupObjectId = 338 }),
            "exact owned instance");
        player.CurrentGun = target;
        Expect(Run(p.SelectFullRunTestGun(), 10) == "done"
            && p.fullRunBindings[p.fullRunActions.GunDownAction].value == 0, "already selected has no input");
        p = Setup(); var routine = p.SelectFullRunOwnedGun(p.combatPlayer.inventory.AllGuns[0]);
        var binding = p.fullRunBindings[p.fullRunActions.GunDownAction];
        Expect(routine.MoveNext() && binding.value == 1 && p.combatPlayer.CurrentGun.PickupObjectId == 208,
            "press does not directly equip");
        Expect(routine.MoveNext() && binding.value == 0, "release clears binding");
        p.combatPlayer.CurrentGun = p.combatPlayer.inventory.AllGuns[0]; // Native input boundary.
        Expect(!routine.MoveNext(), "observed native selection completes");
        p = Setup(); routine = p.SelectFullRunOwnedGun(p.combatPlayer.inventory.AllGuns[0]); routine.MoveNext();
        ((IDisposable)routine).Dispose();
        Expect(p.fullRunBindings[p.fullRunActions.GunDownAction].value == 0, "cancel clears binding");
        p = Setup();
        Expect(Run(p.SelectFullRunTestGun(), 100) == "FULLRUN native gun selection bounded",
            "ignored input is bounded");
        p = Setup(); routine = p.SelectFullRunOwnedGun(p.combatPlayer.inventory.AllGuns[0]); routine.MoveNext(); routine.MoveNext();
        GameManager.Instance.Dungeon.data = new DungeonData();
        Expect(Run(routine, 10) == "FULLRUN native gun selection admission", "world change aborts");
        p = Setup(); p.bindingsCurrent = false;
        Expect(Run(p.SelectFullRunTestGun(), 10) == "bindings", "stale binding rejected");
        p = Setup(); p.combatPlayer.inventory.AllGuns.RemoveAt(0);
        Expect(Run(p.SelectFullRunTestGun(), 10) == "FULLRUN existing test gun uniquely retained",
            "missing gun is not granted");
        p = Setup(); p.combatPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 338 });
        Expect(Run(p.SelectFullRunTestGun(), 10) == "FULLRUN existing test gun uniquely retained",
            "ambiguous gun rejected");
        p = Setup(); p.combatPlayer.inventory.AllGuns[0].InfiniteAmmo = false;
        Expect(Run(p.SelectFullRunTestGun(), 10) == "FULLRUN existing test gun uniquely retained",
            "changed attributes rejected");
        p = Setup(); p.fullRunGunVerified = false;
        Expect(Run(p.SelectFullRunTestGun(), 10) == "FULLRUN test gun was initially verified",
            "unverified initial weapon rejected");
        StarterChecks();
    }
    static void StarterChecks()
    {
        Expect(!FullRunBarrelGunEligible(null), "missing starter rejected");
        Expect(FullRunBarrelGunEligible(new Gun()), "ordinary starter admitted");
        Action<Gun>[] invalidate = {
            g => g.StarterGunForAchievement = false, g => g.InfiniteAmmo = false,
            g => g.AppliesHoming = true, g => g.Volley = new ProjectileVolleyData(),
            g => g.DefaultModule = null, g => g.barrelOffset = null,
            g => g.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged,
            g => g.DefaultModule.usesOptionalFinalProjectile = true,
            g => g.DefaultModule.projectiles = null, g => g.DefaultModule.projectiles.Clear(),
            g => g.DefaultModule.projectiles.Add(new Projectile()),
            g => g.DefaultModule.projectiles[0] = null,
            g => g.DefaultModule.projectiles[0] = new CurvedProjectile(),
            g => g.components.Add(new BounceProjModifier()),
            g => g.components.Add(new HomingModifier()),
            g => g.DefaultModule.projectiles[0].components.Add(new BounceProjModifier()),
            g => g.DefaultModule.projectiles[0].components.Add(new HomingModifier()),
            g => g.DefaultModule.projectiles[0].components.Add(new ExplosiveModifier())
        };
        for (int i = 0; i < invalidate.Length; i++)
        {
            Gun gun = new Gun(); invalidate[i](gun);
            Expect(!FullRunBarrelGunEligible(gun), "starter guard " + i);
        }
        Gun runtime = new Gun();
        var effective = new ProjectileModule();
        runtime.Volley = new ProjectileVolleyData();
        runtime.Volley.projectiles.Add(effective);
        Expect(FullRunBarrelGunEligible(runtime), "native single-module modified volley admitted");
        Expect(runtime.Volley.projectiles.Count == 1 && runtime.DefaultModule == effective,
            "effective volley admission does not rewrite native module");
        runtime.Volley.projectiles.Add(new ProjectileModule());
        Expect(!FullRunBarrelGunEligible(runtime), "effective extra module rejected");
        runtime.Volley.projectiles.RemoveAt(1);
        runtime.Volley.ModulesAreTiers = true;
        Expect(!FullRunBarrelGunEligible(runtime), "effective tiered module rejected");
        runtime.Volley.ModulesAreTiers = false;
        runtime.Volley.projectiles[0] = null;
        Expect(!FullRunBarrelGunEligible(runtime), "effective null module rejected");
        runtime.Volley.projectiles[0] = effective;
        effective.projectiles[0].components.Add(new BounceProjModifier());
        Expect(!FullRunBarrelGunEligible(runtime), "effective bounce projectile rejected");
        effective.projectiles[0].components.Clear();
        effective.projectiles[0].components.Add(new HomingModifier());
        Expect(!FullRunBarrelGunEligible(runtime), "effective homing projectile rejected");
        effective.projectiles[0].components.Clear();
        effective.projectiles[0].components.Add(new ExplosiveModifier());
        Expect(!FullRunBarrelGunEligible(runtime), "effective explosive projectile rejected");
        runtime.Volley.projectiles = null;
        Expect(!FullRunBarrelGunEligible(runtime), "effective missing module list rejected");
        RealPlayProbe p = Setup();
        Gun starter = p.combatPlayer.inventory.AllGuns[1];
        p.combatPlayer.CurrentGun = p.combatPlayer.inventory.AllGuns[0];
        IEnumerator routine = p.SelectFullRunOwnedGun(starter);
        Expect(routine.MoveNext() && p.combatPlayer.CurrentGun != starter, "starter uses native input");
        Expect(routine.MoveNext(), "starter release wait");
        p.combatPlayer.CurrentGun = starter;
        Expect(!routine.MoveNext(), "starter observed selection");
        p = Setup(); starter = p.combatPlayer.inventory.AllGuns[1];
        p.combatPlayer.CurrentGun = p.combatPlayer.inventory.AllGuns[0];
        routine = p.SelectFullRunOwnedGun(starter); routine.MoveNext(); routine.MoveNext();
        p.combatPlayer.inventory.AllGuns.Remove(starter);
        Expect(Run(routine, 10) == "FULLRUN native gun selection admission", "removed starter aborts");
        Expect(p.fullRunBindings[p.fullRunActions.GunDownAction].value == 0, "removed starter leaves input released");
        p = Setup();
        Expect(Run(p.SelectFullRunOwnedGun(new Gun()), 10) == "FULLRUN native gun selection admission",
            "unowned starter never starts");
    }
    public static int Main()
    {
        try { Tests(); Console.WriteLine("PASS checks=" + checks); return 0; }
        catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
    }
}
