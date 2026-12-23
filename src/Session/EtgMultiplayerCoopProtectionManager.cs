using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class CoopProtectionManager
    {
        private PlayerController coopProtectedPlayer;
        private int coopProtectedPlayerId;
        private bool coopSavedPreventDamage;
        private bool coopSavedCollisions;
        private Color coopSavedColor;

        internal PlayerController Player { get { return coopProtectedPlayer; } }
        internal int PlayerId { get { return coopProtectedPlayerId; } }
        internal bool SavedPreventDamage { get { return coopSavedPreventDamage; } }
        internal bool SavedCollisions { get { return coopSavedCollisions; } }
        internal Color SavedColor { get { return coopSavedColor; } }

        internal void Protect(PlayerController player, PlayerController recoveryOwner, bool recoveryDamage)
        {
            if (coopProtectedPlayer == player) return;
            coopProtectedPlayer = player;
            coopProtectedPlayerId = player.GetInstanceID();
            // Overlapping protections must inherit the original value, not temporary invulnerability.
            coopSavedPreventDamage = recoveryOwner == player
                ? recoveryDamage : player.healthHaver.PreventAllDamage;
            coopSavedCollisions = player.specRigidbody.CollideWithOthers;
            coopSavedColor = player.sprite != null ? player.sprite.color : Color.white;
        }

        internal bool MatchesRecoverySnapshot(PlayerController owner, int ownerId, bool damage, bool collisions, Color color)
        {
            return ReferenceEquals(coopProtectedPlayer, owner)
                && coopProtectedPlayerId == ownerId && coopSavedPreventDamage == damage
                && coopSavedCollisions == collisions && coopSavedColor.Equals(color);
        }

        // Publish only after RequireClientRecoveryCompletion has validated the staged recovery.
        internal void PublishDownedRecovery(PlayerController player, int playerId, bool damage, bool collisions, Color color)
        {
            coopProtectedPlayer = player;
            coopProtectedPlayerId = playerId;
            coopSavedPreventDamage = damage;
            coopSavedCollisions = collisions;
            coopSavedColor = color;
        }

        internal bool ReleaseGodMode(PlayerController player)
        {
            if (player == coopProtectedPlayer)
            {
                coopSavedPreventDamage = false;
                return true;
            }
            return false;
        }

        // The identity expires independently of the saved native values.
        internal void ClearIdentity()
        {
            coopProtectedPlayer = null;
            coopProtectedPlayerId = 0;
        }
    }
}
