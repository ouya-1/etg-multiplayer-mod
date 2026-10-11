using System;
using System.Collections.Generic;

public class Projectile
{
    public object Owner;
    public float damage = .5f;
    public bool collidesWithPlayer = true;
}
public class SpeculativeRigidbody { public Projectile projectile; }
public class MinorBreakable { public bool IsBroken; }
public static class PhysicsEngine { public static bool SkipCollision; }

public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool sessionStarted = true, IsClient = true, replayingEnvironment;
    public bool sceneReady = true;
    public int requests;
    public readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
    private const byte EnvironmentMinor = 1;
    private bool EnvironmentSceneReady() { return sceneReady; }
    private void SendEnvironmentRequest(MinorBreakable target, byte kind, float damage) { requests++; }
    // SOURCE_METHODS
}

public static class ReplicaMinorCollisionTests
{
    private static int checks;
    private static void Check(bool value, string text)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + text);
    }
    private static void Contact(MinorBreakable minor, SpeculativeRigidbody other)
    {
        // Native MinorBreakable.OnPreCollision reaches Break for eligible projectiles.
        if (EtgMultiplayerPlugin.MinorProjectileCollisionPrefix(minor, other)
            && EtgMultiplayerPlugin.MinorBreakPrefix(minor)) minor.IsBroken = true;
    }
    private static EtgMultiplayerPlugin Reset()
    {
        PhysicsEngine.SkipCollision = false;
        return EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
    }
    private static void Run()
    {
        foreach (object owner in new object[] { new object(), null })
        {
            foreach (bool ready in new[] { false, true })
            {
                var p = Reset();
                p.sceneReady = ready;
                var projectile = new Projectile { Owner = owner };
                var body = new SpeculativeRigidbody { projectile = projectile };
                var minor = new MinorBreakable();
                p.remoteProjectileIds.Add(projectile, 7);
                Contact(minor, body);
                Check(p.requests == 0, "replica contact never requests world destruction");
                Check(!minor.IsBroken, "replica contact retains local environment until host state");
                Check(PhysicsEngine.SkipCollision, "replica contact does not locally consume the bullet");
                Check(projectile.damage == .5f && projectile.collidesWithPlayer,
                    "replica contact preserves player damage and hit flag");
                Check(p.remoteProjectileIds.ContainsKey(projectile), "replica remains registered");
                p.replayingEnvironment = true;
                if (EtgMultiplayerPlugin.MinorBreakPrefix(minor)) minor.IsBroken = true;
                Check(minor.IsBroken && p.requests == 0, "authoritative destruction still replays");
            }
        }
        var plugin = Reset();
        var local = new Projectile { Owner = new object() };
        Contact(new MinorBreakable(), new SpeculativeRigidbody { projectile = local });
        Check(plugin.requests == 1 && !PhysicsEngine.SkipCollision, "local projectile keeps native request path");
        var unrelatedEnemy = new Projectile { Owner = new object() };
        Contact(new MinorBreakable(), new SpeculativeRigidbody { projectile = unrelatedEnemy });
        Check(plugin.requests == 2, "unregistered enemy is not classified by owner type");
        plugin.remoteProjectileIds.Add(local, 8);
        plugin.remoteProjectileIds.Remove(local);
        Contact(new MinorBreakable(), new SpeculativeRigidbody { projectile = local });
        Check(plugin.requests == 3 && !PhysicsEngine.SkipCollision, "removed registration is not sticky");
        foreach (int mode in new[] { 0, 1, 2 })
        {
            plugin = Reset();
            var shot = new Projectile();
            plugin.remoteProjectileIds.Add(shot, 9);
            if (mode == 0) EtgMultiplayerPlugin.Instance = null;
            if (mode == 1) plugin.sessionStarted = false;
            if (mode == 2) plugin.IsClient = false;
            var minor = new MinorBreakable();
            Contact(minor, new SpeculativeRigidbody { projectile = shot });
            Check(minor.IsBroken && !PhysicsEngine.SkipCollision, "offline and host keep native collision");
        }
        plugin = Reset();
        Check(EtgMultiplayerPlugin.MinorProjectileCollisionPrefix(new MinorBreakable(), null),
            "null other body passes through");
        Check(EtgMultiplayerPlugin.MinorProjectileCollisionPrefix(new MinorBreakable(), new SpeculativeRigidbody()),
            "player body and non-projectile contact pass through");
        var tracked = new Projectile();
        plugin.remoteProjectileIds.Add(tracked, 11);
        Check(EtgMultiplayerPlugin.MinorProjectileCollisionPrefix(null,
            new SpeculativeRigidbody { projectile = tracked }), "non-minor target passes through");
        Check(!PhysicsEngine.SkipCollision, "unrelated contacts do not change collision state");
        PhysicsEngine.SkipCollision = true;
        EtgMultiplayerPlugin.MinorProjectileCollisionPrefix(new MinorBreakable(), new SpeculativeRigidbody());
        Check(PhysicsEngine.SkipCollision, "unrelated contacts preserve another native skip decision");
    }
    public static int Main()
    {
        try { Run(); Console.WriteLine("PASS checks=" + checks); return 0; }
        catch (Exception error) { Console.WriteLine("FAIL: " + error.Message); return 1; }
    }
}
