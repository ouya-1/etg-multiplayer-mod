namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for registering mutual ghost collision exceptions when a teleported
    /// solid obstacle or teleported player lands overlapping the other.
    /// </summary>
    internal static class TeleportOverlapRules
    {
        private const int LayerLowObstacle = 5;
        private const int LayerHighObstacle = 6;
        private const int LayerPlayerBlocker = 10;

        /// <summary>
        /// Returns true when both colliders are enabled solid non-triggers that can collide and currently overlap.
        /// </summary>
        internal static bool ColliderPairQualifiesForOverlapCheck(
            bool obstacleColliderEnabled,
            bool obstacleIsTrigger,
            bool playerColliderEnabled,
            bool playerIsTrigger,
            bool canCollide,
            bool overlaps)
        {
            return obstacleColliderEnabled && !obstacleIsTrigger
                && playerColliderEnabled && !playerIsTrigger
                && canCollide && overlaps;
        }

        /// <summary>
        /// Returns true when an obstacle and player body should receive mutual ghost collision exceptions.
        /// </summary>
        internal static bool ShouldRegisterMutualGhostException(
            bool obstacleValid,
            bool obstacleEnabled,
            bool playerValid,
            bool playerEnabled,
            bool hasSolidColliderOverlap)
        {
            return obstacleValid && obstacleEnabled && playerValid && playerEnabled && hasSolidColliderOverlap;
        }

        /// <summary>
        /// Returns true only for solid player-blocking obstacle CollisionLayer values
        /// (LowObstacle, HighObstacle, PlayerBlocker), excluding enemies and projectiles.
        /// </summary>
        internal static bool IsPlayerBlockingObstacleLayer(int collisionLayer)
        {
            return collisionLayer == LayerLowObstacle
                || collisionLayer == LayerHighObstacle
                || collisionLayer == LayerPlayerBlocker;
        }

        /// <summary>
        /// Returns true when a teleported/reinitialized player body and an overlapping non-enemy,
        /// non-projectile solid obstacle should receive mutual ghost collision exceptions.
        /// </summary>
        internal static bool ShouldRegisterPlayerObstacleGhostException(
            bool playerValid,
            bool playerEnabled,
            bool obstacleValid,
            bool obstacleEnabled,
            bool isSameBody,
            bool obstacleIsEnemy,
            bool obstacleIsProjectile,
            bool obstacleIsPlayer,
            bool hasBlockingObstacleOverlap)
        {
            return playerValid && playerEnabled
                && obstacleValid && obstacleEnabled
                && !isSameBody
                && !obstacleIsEnemy
                && !obstacleIsProjectile
                && !obstacleIsPlayer
                && hasBlockingObstacleOverlap;
        }
    }
}
