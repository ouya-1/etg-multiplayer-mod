using System;
using System.Collections.Generic;
public sealed class BulletKingIntroDoer { }
public sealed class DraGunIntroDoer { }
// #116 pre-existing harness gap: HasMirroredBossChildren refers to the #93 type, which is on main.
public sealed class AdvancedDraGunIntroDoer { }
// #95 N2: the mech's two parts are mirrored through this controller (same shape as the
// Meduzi crawl / MineFlayer countdown entries, which are matched by GUID instead).
public sealed class MetalGearRatController { }
public sealed class HighPriestIntroDoer { }
public sealed class TankTreaderController { }
public sealed class BossStatueController { }
public sealed class BossDoorMimicIntroDoer { }
public sealed class AIActor
{
    public string EnemyGuid = "ordinary";
    public readonly HashSet<Type> Components = new HashSet<Type>();
    public T GetComponent<T>() where T : class, new() { return Components.Contains(typeof(T)) ? new T() : null; }
}
public partial class EtgMultiplayerPlugin
{
    private static int checks;
    private static void Check(bool result, string name)
    { if (!result) throw new Exception("FAIL " + name); checks++; }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
    private static int Run()
    {
        Check(!HasMirroredBossChildren(null), "missing actor rejected");
        Check(!HasMirroredBossChildren(new AIActor()), "ordinary enemy unchanged");
        foreach (Type component in new[] { typeof(BulletKingIntroDoer), typeof(DraGunIntroDoer),
            typeof(TankTreaderController), typeof(BossStatueController), typeof(HighPriestIntroDoer),
            typeof(BossDoorMimicIntroDoer), typeof(AdvancedDraGunIntroDoer),
            typeof(MetalGearRatController) })
        {
            AIActor actor = new AIActor(); actor.Components.Add(component);
            Check(HasMirroredBossChildren(actor), "child pose included " + component.Name);
        }
        Check(HasMirroredBossChildren(new AIActor { EnemyGuid = "5729c8b5ffa7415bb3d01205663a33ef" }), "existing GUID coverage retained");
        Check(HasMirroredBossChildren(new AIActor { EnemyGuid = "c367f00240a64d5d9f3c26484dc35833" }), "Meduzi authored crawl pose included");
        Check(HasMirroredBossChildren(new AIActor { EnemyGuid = "566ecca5f3b04945ac6ce1f26dedbf4f" }), "MineFlayer countdown ring GUID included");
        Check(!HasMirroredBossChildren(new AIActor { EnemyGuid = "566ecca5f3b04945ac6ce1f26dedbf4e" }), "near-miss GUID not admitted");
        Check(HasMirroredBossChildren(new AIActor { EnemyGuid = "5e0af7f7d9de4755a68d2fd3bbc15df4" }), "Cannonbalrog authored eyes included");
        Check(!HasMirroredBossChildren(new AIActor { EnemyGuid = "5e0af7f7d9de4755a68d2fd3bbc15df5" }), "near-miss Cannonbalrog GUID not admitted");
        Console.WriteLine("BOSS_CHILD_COVERAGE PASS checks=" + checks);
        return 0;
    }
}
