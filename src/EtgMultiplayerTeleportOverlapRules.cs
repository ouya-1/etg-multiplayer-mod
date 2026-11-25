namespace EtgMultiplayer
{
    /// <summary>
    /// Pure helper rules for registering mutual ghost collision exceptions when a teleported
    /// solid obstacle lands overlapping a player collider.
    /// </summary>
    internal static class TeleportOverlapRules
    {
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
    }
}
