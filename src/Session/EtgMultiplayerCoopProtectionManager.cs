using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CoopProtectionManager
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

            internal bool MatchesRecoverySnapshot(ClientRecoveryCompletion completion)
            {
                return ReferenceEquals(coopProtectedPlayer, completion.coopOwner)
                    && coopProtectedPlayerId == completion.coopOwnerId && coopSavedPreventDamage == completion.coopDamage
                    && coopSavedCollisions == completion.coopCollisions && coopSavedColor.Equals(completion.coopColor);
            }

            // Publish only after RequireClientRecoveryCompletion has validated the staged recovery.
            internal void PublishDownedRecovery(ClientRecoveryCompletion completion)
            {
                coopProtectedPlayer = completion.player;
                coopProtectedPlayerId = completion.playerId;
                coopSavedPreventDamage = completion.nextCoopDamage;
                coopSavedCollisions = completion.nextCoopCollisions;
                coopSavedColor = completion.nextCoopColor;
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
}
