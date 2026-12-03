using System;
using System.Collections.Generic;

public sealed class Projectile
{
    public Action<Projectile> OnDestruction;
    public int deaths;
    public bool killedEarly, actors, projectiles;
    public void DieInAir(bool suppress, bool allowActors, bool allowProjectiles, bool early)
    {
        deaths++;
        killedEarly = early;
        actors = allowActors;
        projectiles = allowProjectiles;
        if (OnDestruction != null) OnDestruction(this);
    }
}
namespace EtgMultiplayer
{
    enum ProjectileReflectionPhase { Stable, AwaitingApplication, Retired }
    static class TxnState { public const byte Executing = 2; }
    sealed class Authority
    {
        public ProjectileReflectionPhase Phase;
        public void Retire(uint reason) { Phase = ProjectileReflectionPhase.Retired; }
    }
    sealed class Endpoint
    {
        public bool CanSimulate = true, closed;
        public byte ExecutionState;
        public void Close() { closed = true; }
    }
    public partial class EtgMultiplayerPlugin
    {
        sealed class HostProjectileReflection
        {
            public Projectile projectile;
            public uint id;
            public Authority authority = new Authority();
            public Endpoint endpoint = new Endpoint();
            public object pendingGrant = new object(), pendingGrantInvocation = new object(), pendingGrantChannel = new object();
        }
        sealed class NetworkProjectile { public Projectile projectile; }
        readonly Dictionary<Projectile, HostProjectileReflection> hostProjectileReflections = new Dictionary<Projectile, HostProjectileReflection>();
        readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        int callbacks, checks;
        void OnNetworkProjectileDestroyed(Projectile projectile) { callbacks++; RetireHostProjectileReflection(projectile, false); }
        void QuarantineUnsettledNativeReflection(HostProjectileReflection entry) { }
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(name);
        }
        HostProjectileReflection Entry()
        {
            Projectile projectile = new Projectile();
            HostProjectileReflection entry = new HostProjectileReflection { projectile = projectile, id = 1 };
            hostProjectileReflections[projectile] = entry;
            hostProjectileIds[projectile] = 1;
            hostProjectiles[1] = new NetworkProjectile { projectile = projectile };
            watchedProjectiles.Add(projectile);
            projectile.OnDestruction += OnNetworkProjectileDestroyed;
            return entry;
        }
        void Run()
        {
            HostProjectileReflection entry = Entry();
            entry.authority.Phase = ProjectileReflectionPhase.AwaitingApplication;
            entry.projectile.OnDestruction += delegate(Projectile projectile) {
                Check(!hostProjectileReflections.ContainsKey(projectile), "entry removed before destruction callback");
                Check(!hostProjectileIds.ContainsKey(projectile), "pool despawn cannot reenter world retirement");
                RetireHostProjectileReflection(projectile);
            };
            RetireHostProjectileReflection(entry.projectile);
            Check(entry.projectile.deaths == 1 && callbacks == 0, "one destruction without network callback reentry");
            Check(entry.projectile.killedEarly && !entry.projectile.actors && !entry.projectile.projectiles, "early death without spawned actors or projectiles");
            Check(!watchedProjectiles.Contains(entry.projectile), "watch released");
            Check(entry.endpoint.closed && entry.authority.Phase == ProjectileReflectionPhase.Retired
                && entry.pendingGrant == null && entry.pendingGrantInvocation == null && entry.pendingGrantChannel == null, "grant references released");
            entry = Entry();
            RetireHostProjectileReflection(entry.projectile);
            Check(entry.projectile.deaths == 0, "stable projectile survives");
            entry = Entry();
            entry.endpoint.CanSimulate = false;
            RetireHostProjectileReflection(entry.projectile, false);
            Check(entry.projectile.deaths == 0, "pool reuse and destroy callback never destroy");
            entry = Entry();
            entry.endpoint.CanSimulate = false;
            hostProjectileIds[entry.projectile] = 2;
            RetireHostProjectileReflection(entry.projectile);
            Check(entry.projectile.deaths == 0, "pooled replacement survives");
            entry = Entry();
            entry.endpoint.ExecutionState = TxnState.Executing;
            RetireHostProjectileReflection(entry.projectile);
            Check(entry.projectile.deaths == 1, "executing reflection retires");
            Console.WriteLine("H3_RETIREMENT checks=" + checks + " failures=0");
        }
        public static int Main()
        {
            try { new EtgMultiplayerPlugin().Run(); return 0; }
            catch (Exception error) { Console.WriteLine("FAIL " + error.Message); return 1; }
        }
    }
}
