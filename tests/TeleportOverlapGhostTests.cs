using System;
using System.Collections.Generic;

public class PixelCollider
{
    public bool Enabled = true;
    public bool IsTrigger = false;
    public bool AllowCollide = true;
    public bool DoesOverlap = false;

    public bool CanCollideWith(PixelCollider other, bool ignoreFrameSpecificExceptions)
    {
        return Enabled && other != null && other.Enabled && AllowCollide && other.AllowCollide;
    }

    public bool Overlaps(PixelCollider other)
    {
        return DoesOverlap && other != null && other.DoesOverlap;
    }
}

public class SpeculativeRigidbody
{
    public bool enabled = true;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public readonly List<SpeculativeRigidbody> GhostCollisionExceptions = new List<SpeculativeRigidbody>();

    public void RegisterGhostCollisionException(SpeculativeRigidbody other)
    {
        if (other != null && !GhostCollisionExceptions.Contains(other))
            GhostCollisionExceptions.Add(other);
    }
}

public class PlayerController
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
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

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        public static int RunOverlapTests()
        {
            // 1. Overlapping solid non-trigger pair registers mutual ghost collision exceptions
            GameManager.Instance = new GameManager();
            PlayerController p1 = new PlayerController();
            p1.specRigidbody.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = true });
            GameManager.Instance.AllPlayers = new PlayerController[] { p1 };

            SpeculativeRigidbody barrel = new SpeculativeRigidbody();
            barrel.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = true });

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

            // 2. Non-overlapping pair leaves solid collision untouched
            SpeculativeRigidbody distant = new SpeculativeRigidbody();
            distant.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = false });
            p1.specRigidbody.GhostCollisionExceptions.Clear();
            OnTeleportedObstacleReinitialized(distant);
            Require(distant.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Non-overlapping obstacle must preserve normal solid collision");
            Console.WriteLine("PASS non-overlapping-solid-preserved");

            // 3. Layer-masked non-colliding pair does not register exception
            SpeculativeRigidbody masked = new SpeculativeRigidbody();
            masked.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = false, DoesOverlap = true });
            OnTeleportedObstacleReinitialized(masked);
            Require(masked.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Non-colliding layer pair must not register ghost exception");

            // 4. Trigger collider does not register exception
            SpeculativeRigidbody triggerOnly = new SpeculativeRigidbody();
            triggerOnly.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = true, AllowCollide = true, DoesOverlap = true });
            OnTeleportedObstacleReinitialized(triggerOnly);
            Require(triggerOnly.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Trigger-only collider must not register ghost exception");

            // 5. Disabled obstacle or disabled player body does not register exception
            SpeculativeRigidbody disabledBarrel = new SpeculativeRigidbody { enabled = false };
            disabledBarrel.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = true });
            OnTeleportedObstacleReinitialized(disabledBarrel);
            Require(disabledBarrel.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Disabled obstacle must not register ghost exception");

            p1.specRigidbody.enabled = false;
            SpeculativeRigidbody enabledBarrel = new SpeculativeRigidbody();
            enabledBarrel.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = true });
            OnTeleportedObstacleReinitialized(enabledBarrel);
            Require(enabledBarrel.GhostCollisionExceptions.Count == 0 && p1.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Disabled player body must not register ghost exception");
            Console.WriteLine("PASS guards-layer-trigger-disabled");

            // 6. Multiple local players: only overlapping player gets mutual exception
            p1.specRigidbody.enabled = true;
            p1.specRigidbody.GhostCollisionExceptions.Clear();
            PlayerController p2 = new PlayerController();
            p2.specRigidbody.PixelColliders.Add(new PixelCollider { Enabled = true, IsTrigger = false, AllowCollide = true, DoesOverlap = false });
            GameManager.Instance.AllPlayers = new PlayerController[] { p1, p2 };
            OnTeleportedObstacleReinitialized(enabledBarrel);
            Require(enabledBarrel.GhostCollisionExceptions.Count == 1 && enabledBarrel.GhostCollisionExceptions[0] == p1.specRigidbody,
                "Only overlapping player should receive ghost exception");
            Require(p2.specRigidbody.GhostCollisionExceptions.Count == 0,
                "Non-overlapping p2 must remain unaffected");
            Console.WriteLine("PASS selective-multiplayer-overlap");

            Console.WriteLine("SUMMARY PASS");
            return 0;
        }
    }
}

public static class TeleportOverlapGhostTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunOverlapTests(); }
}
