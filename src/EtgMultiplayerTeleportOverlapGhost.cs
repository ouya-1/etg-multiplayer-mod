using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static partial void OnTeleportedObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnDrillObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnChallengeObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnNpcBlocknerObstacleReinitialized(object obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnForgeHammerObstacleReinitialized(SpeculativeRigidbody obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle);
        }

        static partial void OnChallengeZoneBoxReinitialized(object obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnGunSoulWorldObstacleReinitialized(object obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnPastSceneObstacleReinitialized(object obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnNpcShopKeeperReenabled(object obstacle)
        {
            RegisterTeleportedObstaclePlayerGhost(obstacle as SpeculativeRigidbody);
        }

        static partial void OnHeroSacrificePlayerRestored(object playerBody)
        {
            RegisterTeleportedPlayerObstacleGhost(playerBody as SpeculativeRigidbody);
        }

        static partial void OnCoopPastDuelPlayerRestored(object playerBody)
        {
            RegisterTeleportedPlayerObstacleGhost(playerBody as SpeculativeRigidbody);
        }

        static partial void OnTeleportedPlayerReinitialized(SpeculativeRigidbody playerBody)
        {
            RegisterTeleportedPlayerObstacleGhost(playerBody);
        }

        private static bool HasSolidColliderOverlap(
            SpeculativeRigidbody obstacle, SpeculativeRigidbody playerBody, bool requireObstacleLayer)
        {
            List<PixelCollider> obstacleColliders = obstacle.PixelColliders;
            List<PixelCollider> playerColliders = playerBody.PixelColliders;
            if (obstacleColliders == null || playerColliders == null) return false;
            for (int i = 0; i < obstacleColliders.Count; i++)
            {
                PixelCollider a = obstacleColliders[i];
                if (a == null || !a.Enabled || a.IsTrigger) continue;
                if (requireObstacleLayer && !TeleportOverlapRules.IsPlayerBlockingObstacleLayer((int)a.CollisionLayer))
                    continue;
                for (int j = 0; j < playerColliders.Count; j++)
                {
                    PixelCollider b = playerColliders[j];
                    if (b == null || !b.Enabled || b.IsTrigger) continue;
                    bool canCollide = a.CanCollideWith(b, true);
                    bool overlaps = canCollide && a.Overlaps(b);
                    if (TeleportOverlapRules.ColliderPairQualifiesForOverlapCheck(
                        a.Enabled, a.IsTrigger, b.Enabled, b.IsTrigger, canCollide, overlaps))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void RegisterTeleportedObstaclePlayerGhost(SpeculativeRigidbody obstacle)
        {
            try
            {
                if (obstacle == null || !obstacle.enabled || obstacle.PixelColliders == null) return;
                if (!GameManager.HasInstance || GameManager.Instance == null) return;
                PlayerController[] players = GameManager.Instance.AllPlayers;
                if (players == null) return;
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerController player = players[i];
                    if (player == null) continue;
                    SpeculativeRigidbody playerBody = player.specRigidbody;
                    if (playerBody == null || playerBody == obstacle
                        || !playerBody.enabled || playerBody.PixelColliders == null) continue;
                    bool overlaps = HasSolidColliderOverlap(obstacle, playerBody, false);
                    if (TeleportOverlapRules.ShouldRegisterMutualGhostException(
                        true, obstacle.enabled, true, playerBody.enabled, overlaps))
                    {
                        obstacle.RegisterGhostCollisionException(playerBody);
                        playerBody.RegisterGhostCollisionException(obstacle);
                    }
                }
            }
            catch (Exception) { }
        }

        internal static void RegisterTeleportedPlayerObstacleGhost(SpeculativeRigidbody playerBody)
        {
            try
            {
                if (playerBody == null || !playerBody.enabled || playerBody.PixelColliders == null) return;
                if (!PhysicsEngine.HasInstance || PhysicsEngine.Instance == null) return;
                int obstacleMask = CollisionMask.LayerToMask(
                    CollisionLayer.LowObstacle, CollisionLayer.HighObstacle, CollisionLayer.PlayerBlocker);
                List<SpeculativeRigidbody> overlaps = PhysicsEngine.Instance.GetOverlappingRigidbodies(
                    playerBody, obstacleMask, false);
                if (overlaps == null) return;
                for (int i = 0; i < overlaps.Count; i++)
                {
                    SpeculativeRigidbody obstacle = overlaps[i];
                    if (obstacle == null || obstacle == playerBody
                        || !obstacle.enabled || obstacle.PixelColliders == null) continue;
                    bool isEnemy = obstacle.aiActor != null;
                    bool isProjectile = obstacle.projectile != null;
                    bool isPlayer = obstacle.gameActor is PlayerController;
                    bool hasOverlap = !isEnemy && !isProjectile && !isPlayer
                        && HasSolidColliderOverlap(obstacle, playerBody, true);
                    if (TeleportOverlapRules.ShouldRegisterPlayerObstacleGhostException(
                        true, playerBody.enabled, true, obstacle.enabled, false,
                        isEnemy, isProjectile, isPlayer, hasOverlap))
                    {
                        playerBody.RegisterGhostCollisionException(obstacle);
                        obstacle.RegisterGhostCollisionException(playerBody);
                    }
                }
            }
            catch (Exception) { }
        }
    }
}
