using System;

public sealed class Projectile
{
    public string name;
    public Sprite sprite;
}

public sealed class Sprite
{
    public object Collection;
    public int spriteId;
}

public partial class EtgMultiplayerPlugin
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (value) return;
        Console.Error.WriteLine("FAIL " + name);
        throw new InvalidOperationException(name);
    }

    public static int Main()
    {
        Projectile prefab = new Projectile { name = "8x8_enemy_projectile_dark",
            sprite = new Sprite { Collection = new object(), spriteId = 0 } };
        Projectile live = new Projectile { name = prefab.name,
            sprite = new Sprite { Collection = prefab.sprite.Collection, spriteId = 4 } };
        Check(!ProjectileMatches(null, live, false), "null prefab");
        Check(!ProjectileMatches(prefab, null, false), "null instance");
        Check(ProjectileMatches(prefab, live, true), "exact native name");
        live.name += "(Clone)";
        Check(ProjectileMatches(prefab, live, true), "ordinary clone");

        foreach (int count in new[] { 1, 6, 14, 45, 99, 100, 999, 1000, 12345, int.MaxValue })
        {
            live.name = prefab.name + "(Clone)" + count.ToString("#000");
            Check(ProjectileMatches(prefab, live, true), "pooled animated bullet " + count);
            Check(ProjectileMatches(prefab, live, false), "pooled fallback pass " + count);
        }
        foreach (string suffix in new[] { "0", "1", "01", "000", "0000", "-001", "+001",
            "001extra", "001(Clone)", "001 ", " 001", "0.1", "1e3", "001/1", "\u0660\u0660\u0661" })
        {
            live.name = prefab.name + "(Clone)" + suffix;
            Check(!ProjectileMatches(prefab, live, true), "reject suffix " + suffix);
        }
        foreach (string name in new[] { "", null, "8x8_enemy_projectile_dark001",
            "8x8_enemy_projectile_dark_extra(Clone)001", "8x8_enemy_projectile_dark(clone)001",
            "8X8_enemy_projectile_dark(Clone)001", "8x8_enemy_projectile_dark(CloneX)001" })
        {
            live.name = name;
            Check(!ProjectileMatches(prefab, live, true), "reject different name " + name);
        }
        live.name = "renamed";
        live.sprite.spriteId = prefab.sprite.spriteId;
        Check(!ProjectileMatches(prefab, live, true), "name-only pass excludes sprite fallback");
        Check(ProjectileMatches(prefab, live, false), "existing sprite fallback retained");
        live.sprite.Collection = new object();
        Check(!ProjectileMatches(prefab, live, false), "different collection excluded");
        live.sprite = null;
        Check(!ProjectileMatches(prefab, live, false), "missing sprite excluded");
        live.name = prefab.name + "(Clone)006";
        Check(ProjectileMatches(prefab, live, true), "pooled identity without sprite");
        Check(prefab.sprite.spriteId == 0 && prefab.name == "8x8_enemy_projectile_dark"
            && live.sprite == null, "matching does not mutate projectile");
        Console.WriteLine("PROJECTILE_TEMPLATE PASS checks=" + checks);
        return 0;
    }
}
