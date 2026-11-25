using System;
using System.Collections.Generic;

public enum CollisionLayer
{
    PlayerHitBox,
    PlayerCollider,
    EnemyHitBox,
    EnemyCollider,
    Projectile,
    LowObstacle,
    HighObstacle,
    Pickup,
    BulletBlocker,
    EnemyBlocker,
    PlayerBlocker,
    MovingPlatform,
    BulletBreakable,
    BeamBlocker,
    TileBlocker,
    EnemyBulletBlocker,
    Trap
}

public static class CollisionMask
{
    public static int LayerToMask(params CollisionLayer[] layers)
    {
        int mask = 0;
        for (int i = 0; i < layers.Length; i++) mask |= (1 << (int)layers[i]);
        return mask;
    }
}

public class PixelCollider
{
    public bool Enabled = true;
    public bool IsTrigger = false;
    public bool AllowCollide = true;
    public bool DoesOverlap = false;
    public CollisionLayer CollisionLayer = CollisionLayer.LowObstacle;

    public bool CanCollideWith(PixelCollider other, bool ignoreFrameSpecificExceptions)
    {
        return Enabled && other != null && other.Enabled && AllowCollide && other.AllowCollide;
    }

    public bool Overlaps(PixelCollider other)
    {
        return DoesOverlap && other != null && other.DoesOverlap;
    }
}

public class AIActor { }
public class Projectile { }
public class GameActor { }

public class SpeculativeRigidbody
{
    public bool enabled = true;
    public AIActor aiActor = null;
    public Projectile projectile = null;
    public GameActor gameActor = null;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public readonly List<SpeculativeRigidbody> GhostCollisionExceptions = new List<SpeculativeRigidbody>();

    public void RegisterGhostCollisionException(SpeculativeRigidbody other)
    {
        if (other != null && !GhostCollisionExceptions.Contains(other))
            GhostCollisionExceptions.Add(other);
    }
}

public class PlayerController : GameActor
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public PlayerController() { specRigidbody.gameActor = this; }
}

public class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly List<SpeculativeRigidbody> RegisteredBodies = new List<SpeculativeRigidbody>();

    public List<SpeculativeRigidbody> GetOverlappingRigidbodies(
        SpeculativeRigidbody specRigidbody, int? overrideLayerMask = null, bool includeTriggers = false)
    {
        List<SpeculativeRigidbody> results = new List<SpeculativeRigidbody>();
        if (specRigidbody == null) return results;
        for (int r = 0; r < RegisteredBodies.Count; r++)
        {
            SpeculativeRigidbody candidate = RegisteredBodies[r];
            if (candidate == null || candidate == specRigidbody) continue;
            bool matched = false;
            for (int i = 0; i < specRigidbody.PixelColliders.Count && !matched; i++)
            {
                PixelCollider a = specRigidbody.PixelColliders[i];
                if (a == null || !a.Enabled || (!includeTriggers && a.IsTrigger)) continue;
                for (int j = 0; j < candidate.PixelColliders.Count; j++)
                {
                    PixelCollider b = candidate.PixelColliders[j];
                    if (b == null || !b.Enabled || (!includeTriggers && b.IsTrigger)) continue;
                    if (overrideLayerMask.HasValue)
                    {
                        int bit = CollisionMask.LayerToMask(b.CollisionLayer);
                        if ((overrideLayerMask.Value & bit) != bit) continue;
                    }
                    else if (!a.CanCollideWith(b, true)) continue;
                    if (a.Overlaps(b))
                    {
                        matched = true;
                        break;
                    }
                }
            }
            if (matched && !results.Contains(candidate)) results.Add(candidate);
        }
        return results;
    }
}

public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController[] AllPlayers = new PlayerController[0];
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static partial void OnTeleportedObstacleReinitialized(SpeculativeRigidbody obstacle);
        static partial void OnDrillObstacleReinitialized(SpeculativeRigidbody obstacle);
        static partial void OnChallengeObstacleReinitialized(SpeculativeRigidbody obstacle);
        static partial void OnNpcBlocknerObstacleReinitialized(object obstacle);
        static partial void OnForgeHammerObstacleReinitialized(SpeculativeRigidbody obstacle);
        static partial void OnChallengeZoneBoxReinitialized(object obstacle);
        static partial void OnGunSoulWorldObstacleReinitialized(object obstacle);
        static partial void OnPastSceneObstacleReinitialized(object obstacle);
        static partial void OnNpcShopKeeperReenabled(object obstacle);
        static partial void OnHeroSacrificePlayerRestored(object playerBody);
        static partial void OnCoopPastDuelPlayerRestored(object playerBody);
        static partial void OnTeleportedPlayerReinitialized(SpeculativeRigidbody playerBody);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static SpeculativeRigidbody MakeBody(
            CollisionLayer layer, bool overlaps = true, bool allowCollide = true, bool isTrigger = false)
        {
            SpeculativeRigidbody body = new SpeculativeRigidbody();
            body.PixelColliders.Add(new PixelCollider
            {
                Enabled = true,
                IsTrigger = isTrigger,
                AllowCollide = allowCollide,
                DoesOverlap = overlaps,
                CollisionLayer = layer
            });
            return body;
        }

        public static int RunOverlapTests()
        {
            // 1. Overlapping solid non-trigger pair registers mutual ghost collision exceptions
            GameManager.Instance = new GameManager();
            PhysicsEngine.Instance = new PhysicsEngine();
            PlayerController p1 = new PlayerController();
            p1.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                Enabled = true,
                IsTrigger = false,
                AllowCollide = true,
                DoesOverlap = true,
                CollisionLayer = CollisionLayer.PlayerCollider
            });
            GameManager.Instance.AllPlayers = new PlayerController[] { p1 };

            SpeculativeRigidbody barrel = MakeBody(CollisionLayer.LowObstacle);
            OnTeleportedObstacleReinitialized(barrel);
            Require(barrel.GhostCollisionExceptions.Count == 1 && barrel.GhostCollisionExceptions[0] == p1.specRigidbody,
                "Barrel should add p1 to GhostCollisionExceptions");
            Require(p1.specRigidbody.GhostCollisionExceptions.Count == 1 && p1.specRigidbody.GhostCollisionExceptions[0] == barrel,
                "Player should add barrel to GhostCollisionExceptions");

            // Calling again while still overlapping stays idempotent
            OnTeleportedObstacleReinitialized(barrel);
            Require(barrel.GhostCollisionExceptions.Count == 1 && p1.specRigidbody.GhostCollisionExceptions.Count == 1,
                "Duplicate ghost exceptions must not accumulate");
            Console.WriteLine("PASS overlapping-solid-mutual-ghost");

            // 2. Drill / Challenge / NpcBlockner / ForgeHammer partial hooks all forward correctly
            SpeculativeRigidbody drillChest = MakeBody(CollisionLayer.HighObstacle);
            SpeculativeRigidbody challengePot = MakeBody(CollisionLayer.LowObstacle);
            SpeculativeRigidbody blocknerNpc = MakeBody(CollisionLayer.PlayerBlocker);
            SpeculativeRigidbody forgeHammer = MakeBody(CollisionLayer.HighObstacle);
            OnDrillObstacleReinitialized(drillChest);
            OnChallengeObstacleReinitialized(challengePot);
            OnNpcBlocknerObstacleReinitialized(blocknerNpc);
            OnForgeHammerObstacleReinitialized(forgeHammer);
            Require(drillChest.GhostCollisionExceptions.Count == 1
                && challengePot.GhostCollisionExceptions.Count == 1
                && blocknerNpc.GhostCollisionExceptions.Count == 1
                && forgeHammer.GhostCollisionExceptions.Count == 1,
                "All four obstacle partial hooks must register mutual ghost exceptions");
            Console.WriteLine("PASS per-file-obstacle-hooks");

            // 3. Non-overlapping pair leaves solid collision untouched
            SpeculativeRigidbody distant = MakeBody(CollisionLayer.LowObstacle, overlaps: false);
            p1.specRigidbody.GhostCollisionExceptions.Clear();
            OnTeleportedObstacleReinitialized(distant);
            Require(distant.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Non-overlapping obstacle must preserve normal solid collision");
            Console.WriteLine("PASS non-overlapping-solid-preserved");

            // 4. Layer-masked, trigger, or disabled collider does not register exception
            SpeculativeRigidbody masked = MakeBody(CollisionLayer.LowObstacle, allowCollide: false);
            OnTeleportedObstacleReinitialized(masked);
            Require(masked.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Non-colliding layer pair must not register ghost exception");

            SpeculativeRigidbody triggerOnly = MakeBody(CollisionLayer.LowObstacle, isTrigger: true);
            OnTeleportedObstacleReinitialized(triggerOnly);
            Require(triggerOnly.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Trigger-only collider must not register ghost exception");

            SpeculativeRigidbody disabledBarrel = MakeBody(CollisionLayer.LowObstacle);
            disabledBarrel.enabled = false;
            OnTeleportedObstacleReinitialized(disabledBarrel);
            Require(disabledBarrel.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Disabled obstacle must not register ghost exception");

            p1.specRigidbody.enabled = false;
            SpeculativeRigidbody enabledBarrel = MakeBody(CollisionLayer.LowObstacle);
            OnTeleportedObstacleReinitialized(enabledBarrel);
            Require(enabledBarrel.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Disabled player body must not register ghost exception");
            Console.WriteLine("PASS guards-layer-trigger-disabled");

            // 5. Multiple local players: only overlapping player gets mutual exception
            p1.specRigidbody.enabled = true;
            p1.specRigidbody.GhostCollisionExceptions.Clear();
            PlayerController p2 = new PlayerController();
            p2.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                Enabled = true,
                IsTrigger = false,
                AllowCollide = true,
                DoesOverlap = false,
                CollisionLayer = CollisionLayer.PlayerCollider
            });
            GameManager.Instance.AllPlayers = new PlayerController[] { p1, p2 };
            OnTeleportedObstacleReinitialized(enabledBarrel);
            Require(enabledBarrel.GhostCollisionExceptions.Count == 1 && enabledBarrel.GhostCollisionExceptions[0] == p1.specRigidbody,
                "Only overlapping player should receive ghost exception");
            Require(p2.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Non-overlapping p2 must remain unaffected");
            Console.WriteLine("PASS selective-multiplayer-overlap");

            // 6. Player->Obstacle direction: overlapping LowObstacle/HighObstacle/PlayerBlocker registers mutual ghost,
            //    while enemies, projectiles, other players, non-blocking layers, and triggers are strictly excluded.
            p1.specRigidbody.GhostCollisionExceptions.Clear();
            SpeculativeRigidbody lowObs = MakeBody(CollisionLayer.LowObstacle);
            SpeculativeRigidbody highObs = MakeBody(CollisionLayer.HighObstacle);
            SpeculativeRigidbody blockerObs = MakeBody(CollisionLayer.PlayerBlocker);
            SpeculativeRigidbody enemy = MakeBody(CollisionLayer.LowObstacle);
            enemy.aiActor = new AIActor();
            SpeculativeRigidbody projectile = MakeBody(CollisionLayer.LowObstacle);
            projectile.projectile = new Projectile();
            SpeculativeRigidbody enemyLayer = MakeBody(CollisionLayer.EnemyCollider);
            SpeculativeRigidbody projectileLayer = MakeBody(CollisionLayer.Projectile);
            SpeculativeRigidbody bulletBlocker = MakeBody(CollisionLayer.BulletBlocker);
            SpeculativeRigidbody pickup = MakeBody(CollisionLayer.Pickup);
            SpeculativeRigidbody triggerObs = MakeBody(CollisionLayer.LowObstacle, isTrigger: true);
            PlayerController otherPlayer = new PlayerController();
            otherPlayer.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = true, CollisionLayer = CollisionLayer.LowObstacle
            });
            SpeculativeRigidbody farObs = MakeBody(CollisionLayer.HighObstacle, overlaps: false);

            PhysicsEngine.Instance.RegisteredBodies.AddRange(new[]
            {
                p1.specRigidbody, lowObs, highObs, blockerObs, enemy, projectile,
                enemyLayer, projectileLayer, bulletBlocker, pickup, triggerObs,
                otherPlayer.specRigidbody, farObs
            });

            OnTeleportedPlayerReinitialized(p1.specRigidbody);

            Require(p1.specRigidbody.GhostCollisionExceptions.Count == 3
                && p1.specRigidbody.GhostCollisionExceptions.Contains(lowObs)
                && p1.specRigidbody.GhostCollisionExceptions.Contains(highObs)
                && p1.specRigidbody.GhostCollisionExceptions.Contains(blockerObs),
                "Teleported player must register ghost exceptions only with overlapping LowObstacle/HighObstacle/PlayerBlocker solids");
            Require(lowObs.GhostCollisionExceptions.Contains(p1.specRigidbody)
                && highObs.GhostCollisionExceptions.Contains(p1.specRigidbody)
                && blockerObs.GhostCollisionExceptions.Contains(p1.specRigidbody),
                "Obstacles must receive mutual ghost exceptions from teleported player");
            Require(enemy.GhostCollisionExceptions.Count == 0 && enemyLayer.GhostCollisionExceptions.Count == 0,
                "Enemies must NEVER receive ghost collision exceptions on player warp/revive");
            Require(projectile.GhostCollisionExceptions.Count == 0 && projectileLayer.GhostCollisionExceptions.Count == 0,
                "Projectiles must NEVER receive ghost collision exceptions on player warp/revive");
            Require(otherPlayer.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Other players must NEVER receive ghost collision exceptions");
            Require(bulletBlocker.GhostCollisionExceptions.Count == 0 && pickup.GhostCollisionExceptions.Count == 0
                && triggerObs.GhostCollisionExceptions.Count == 0 && farObs.GhostCollisionExceptions.Count == 0,
                "Non-player-blocking, trigger, and non-overlapping obstacles must stay untouched");

            // Repeated player-side overlap registration must remain idempotent
            OnTeleportedPlayerReinitialized(p1.specRigidbody);
            Require(p1.specRigidbody.GhostCollisionExceptions.Count == 3,
                "Repeated player-side overlap registration must remain idempotent");

            // 7. Batch-3 obstacle and player restore partial hooks all dispatch properly
            SpeculativeRigidbody zoneBox = MakeBody(CollisionLayer.LowObstacle);
            SpeculativeRigidbody gunSoulObj = MakeBody(CollisionLayer.HighObstacle);
            SpeculativeRigidbody pastObj = MakeBody(CollisionLayer.PlayerBlocker);
            SpeculativeRigidbody shopKeeper = MakeBody(CollisionLayer.HighObstacle);
            OnChallengeZoneBoxReinitialized(zoneBox);
            OnGunSoulWorldObstacleReinitialized(gunSoulObj);
            OnPastSceneObstacleReinitialized(pastObj);
            OnNpcShopKeeperReenabled(shopKeeper);
            Require(zoneBox.GhostCollisionExceptions.Count == 1
                && gunSoulObj.GhostCollisionExceptions.Count == 1
                && pastObj.GhostCollisionExceptions.Count == 1
                && shopKeeper.GhostCollisionExceptions.Count == 1,
                "Batch-3 obstacle partial hooks must register mutual ghost exceptions");

            p1.specRigidbody.GhostCollisionExceptions.Clear();
            OnHeroSacrificePlayerRestored(p1.specRigidbody);
            Require(p1.specRigidbody.GhostCollisionExceptions.Count == 3
                && enemy.GhostCollisionExceptions.Count == 0
                && projectile.GhostCollisionExceptions.Count == 0,
                "HeroSacrifice restore hook must register obstacle-only ghost exceptions");

            p1.specRigidbody.GhostCollisionExceptions.Clear();
            OnCoopPastDuelPlayerRestored(p1.specRigidbody);
            Require(p1.specRigidbody.GhostCollisionExceptions.Count == 3
                && enemy.GhostCollisionExceptions.Count == 0
                && projectile.GhostCollisionExceptions.Count == 0,
                "CoopPastDuel restore hook must register obstacle-only ghost exceptions");
            Console.WriteLine("PASS player-side-obstacle-only-filtering");

            Console.WriteLine("SUMMARY PASS");
            return 0;
        }
    }
}

public static class TeleportOverlapGhostTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunOverlapTests(); }
}
