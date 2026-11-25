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

        private static bool HasSolidColliderOverlap(SpeculativeRigidbody obstacle, SpeculativeRigidbody playerBody)
        {
            List<PixelCollider> obstacleColliders = obstacle.PixelColliders;
            List<PixelCollider> playerColliders = playerBody.PixelColliders;
            if (obstacleColliders == null || playerColliders == null) return false;
            for (int i = 0; i < obstacleColliders.Count; i++)
            {
                PixelCollider a = obstacleColliders[i];
                if (a == null || !a.Enabled || a.IsTrigger) continue;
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
                    bool overlaps = HasSolidColliderOverlap(obstacle, playerBody);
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
    }
}
