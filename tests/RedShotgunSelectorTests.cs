// Fixture for the g186 red shotgun selector regression (issue #36, parent #23).
//
// The lookup code under test is not restated here: tests/test_red_shotgun_selector.ps1 extracts
// `FindRedShotgunSource`, `FindRedShotgunSelector`, `ConfiguredSelector`, `IsRedShotgunScript` and
// `IsOriginalRedShotgunBullet` from the real tests/RealPlayRedShotgunInstance.cs and compiles them
// together with this file.
// Only the engine types those methods read are modelled, with the shapes taken from the decompiled
// game source: AttackBehaviorBase / ShootBehavior / ShootGunBehavior / AttackBehaviorGroup /
// BehaviorSpeculator (BehaviorSpeculator.cs, ShootBehavior.cs, ShootGunBehavior.cs,
// AttackBehaviorGroup.cs) and the EnemyDatabase entry access the real lookup uses.
//
// Engine stand-ins exercise the lookup decision, not Unity's native callbacks. The native run of
// the real entry stays the coordinator's; this fixture is not a native or Prefab confirmation.
using System;
using System.Collections.Generic;

public class AttackBehaviorBase { }

// The sibling classes that carry the selector. The shipped BulletShotgunMan prefab configures the
// original selector on a top-level ShootGunBehavior (verified from enemies_base_001); ShootBehavior
// is the class the older grouped shape nests.
public class ShootBehavior : AttackBehaviorBase { public BulletScriptSelector BulletScript; }
public class ShootGunBehavior : AttackBehaviorBase { public BulletScriptSelector BulletScript; }

public class AttackBehaviorGroup : AttackBehaviorBase
{
    public class AttackGroupItem { public AttackBehaviorBase Behavior; }
    public List<AttackGroupItem> AttackBehaviors = new List<AttackGroupItem>();
}

public class BehaviorSpeculator { public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>(); }

public class AIActor { public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator(); }

// The engine default bullet and the script base class. `Bullet` is a namespace-level class in the
// game (decompiled/Brave.BulletScript/Bullet.cs:8), so a plain bullet's own type has no declaring
// type, and `Script` derives from it. The original class fires `new Bullet()` (Bullet.Fire), so the
// default-bullet case below exercises exactly that judgment.
public class Bullet { }
public class Script : Bullet { }

// The two script classes the fixture resolves; only their names matter to the lookup.
public class BulletShotgunManRedBasicAttack1 : Script { }
public class BulletShotgunManBlueBasicAttack1 : Script { }

public class BulletScriptSelector
{
    public string scriptTypeName;
    public bool IsNull { get { return String.IsNullOrEmpty(scriptTypeName) || scriptTypeName == "null"; } }
    // Mirrors the real selector: the serialized name is resolved with Type.GetType, which searches
    // the calling assembly (Assembly-CSharp in the game, this fixture assembly here).
    public Script CreateInstance()
    {
        Type type = Type.GetType(scriptTypeName);
        return type == null ? null : (Script)Activator.CreateInstance(type);
    }
}

public class EnemyDatabaseEntry
{
    public string myGuid;
    public string name;
    public AIActor prefab;
    public T GetPrefab<T>() where T : class { return prefab as T; }
}

public class EnemyDatabase
{
    public static EnemyDatabase instance;
    public static bool HasInstance { get { return instance != null; } }
    public static EnemyDatabase Instance { get { return instance; } }
    public List<EnemyDatabaseEntry> Entries = new List<EnemyDatabaseEntry>();
}

public sealed partial class RealPlayProbe
{
    private static int checks, failures;

    private static void Check(bool ok, string name)
    {
        checks++;
        if (ok) { Console.WriteLine("PASS " + name); return; }
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    private static BulletScriptSelector Selector(string scriptTypeName)
    {
        return new BulletScriptSelector { scriptTypeName = scriptTypeName };
    }

    private static AIActor Actor(params AttackBehaviorBase[] behaviors)
    {
        AIActor actor = new AIActor();
        foreach (AttackBehaviorBase behavior in behaviors) actor.behaviorSpeculator.AttackBehaviors.Add(behavior);
        return actor;
    }

    // The shipped BulletShotgunMan shape: the original selector sits directly on the top-level
    // ShootGunBehavior, which the pre-g186 group-only walk never looked at.
    private static AIActor DirectActor()
    {
        return Actor(new ShootGunBehavior { BulletScript = Selector(RedShotgunScriptType) });
    }

    private static EnemyDatabaseEntry Entry(string name, string guid, AIActor prefab)
    {
        return new EnemyDatabaseEntry { name = name, myGuid = guid, prefab = prefab };
    }

    // The fail-first control: the same direct-configuration input, with the direct branch removed
    // from the real lookup text, must be missed. It is run as a separate compilation of the same
    // fixture so the normal cases above cannot pass by accident.
    public static int RunRedShotgunSelectorControl()
    {
        BulletScriptSelector found;
        string source;
        int matches;
        bool ok = FindRedShotgunSelector(DirectActor(), out found, out source, out matches);
        Check(!ok && matches == 0 && found == null && source == null,
            "without the direct-configuration branch the same input is missed (fail-first control)");
        Console.WriteLine("RED-SHOTGUN-SELECTOR-CONTROL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }

    public static int RunRedShotgunSelectorCases()
    {
        // 1. The shipped shape: a selector configured directly on a top-level ShootGunBehavior is
        //    discovered, with the direct configuration path recorded as its source.
        BulletScriptSelector found;
        string source;
        int matches;
        bool ok = FindRedShotgunSelector(DirectActor(), out found, out source, out matches);
        Check(ok && matches == 1 && found != null && found.scriptTypeName == RedShotgunScriptType
            && source == "AttackBehaviors[0].BulletScript",
            "direct-top-level-shootgun-behavior-is-found");

        // 2. The grouped shape keeps working, with the same source path it recorded before g186.
        AttackBehaviorGroup group = new AttackBehaviorGroup();
        group.AttackBehaviors.Add(new AttackBehaviorGroup.AttackGroupItem {
            Behavior = new ShootBehavior { BulletScript = Selector(RedShotgunScriptType) } });
        ok = FindRedShotgunSelector(Actor(group), out found, out source, out matches);
        Check(ok && matches == 1 && found != null && found.scriptTypeName == RedShotgunScriptType
            && source == "AttackBehaviors[0].AttackBehaviors[0].Behavior.BulletScript",
            "grouped-shoot-behavior-is-still-found");

        // 3. A different original script on the same direct shape is not this entry's selector.
        AIActor other = Actor(new ShootGunBehavior { BulletScript = Selector("BulletShotgunManBlueBasicAttack1") });
        ok = FindRedShotgunSelector(other, out found, out source, out matches);
        Check(!ok && matches == 0 && found == null,
            "a-different-original-script-is-not-this-selector");

        // 4. Source selection: the EnemyDatabase holds variants that configure the same original
        //    script, so only the verified red shotgun man identity (name + GUID from the shipped
        //    database) may be bound; the variant is not mistaken for this instance.
        EnemyDatabase database = new EnemyDatabase();
        EnemyDatabase.instance = database;
        database.Entries.Add(Entry("BulletShotgunMan_Pirate", "86dfc13486ee4f559189de53cfb84107", DirectActor()));
        database.Entries.Add(Entry("BulletmanTitan", "c4cf0620f71c4678bb8d77929fd4feff", DirectActor()));
        database.Entries.Add(Entry("BulletShotgunMan", "128db2f0781141bcb505d8f00f9e4d47", DirectActor()));
        AIActor prefab;
        string guid, name, failure;
        int candidates;
        ok = FindRedShotgunSource(out prefab, out guid, out name, out found, out source, out candidates, out failure);
        Check(ok && prefab != null && guid == "128db2f0781141bcb505d8f00f9e4d47"
            && name == "BulletShotgunMan" && found != null && found.scriptTypeName == RedShotgunScriptType
            && source == "AttackBehaviors[0].BulletScript" && candidates == 1,
            "the-verified-red-entry-is-bound-among-script-sharing-variants");

        // 5. Without the verified entry the lookup refuses instead of guessing a variant.
        database.Entries.RemoveAt(2);
        ok = FindRedShotgunSource(out prefab, out guid, out name, out found, out source, out candidates, out failure);
        Check(!ok && prefab == null && guid == null && failure != null,
            "a-missing-verified-entry-is-refused-not-guessed");

        // 6. The normal default bullet: the original class fires `new Bullet()` (no bullet type), so
        //    the shared judgment accepts the engine default and still refuses any other type.
        Check(IsOriginalRedShotgunBullet(new Bullet())
            && !IsOriginalRedShotgunBullet(new BulletShotgunManRedBasicAttack1())
            && !IsOriginalRedShotgunBullet(null),
            "the-normal-default-bullet-is-accepted-and-other-types-refused");

        Console.WriteLine("RED-SHOTGUN-SELECTOR checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
