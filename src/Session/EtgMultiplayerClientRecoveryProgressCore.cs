namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ClientRecoveryProgressCore
        {
            private bool clientRecoveryApplied, recoverySelectingCharacter, clientRecoveryArkFactoryReset;
            private uint clientRecoveryCompletedEpoch;
            private float clientRecoveryTimer, recoveryHandshakeTimer;
            private PlayerController recoveryProtectedPlayer;
            private bool recoverySavedPreventDamage;
            private byte[] pendingRecoveryHandshakePacket;

            internal bool Applied { get { return clientRecoveryApplied; } }
            internal bool SelectingCharacter { get { return recoverySelectingCharacter; } }
            internal bool ArkFactoryReset { get { return clientRecoveryArkFactoryReset; } }
            internal uint CompletedEpoch { get { return clientRecoveryCompletedEpoch; } }
            internal PlayerController ProtectedPlayer { get { return recoveryProtectedPlayer; } }
            internal bool SavedPreventDamage { get { return recoverySavedPreventDamage; } }

            internal void Retire(System.Action retireGateAndPreparation)
            {
                clientRecoveryApplied = recoverySelectingCharacter = false;
                // Gate/preparation cleanup historically observes the previous completion.
                retireGateAndPreparation();
                clientRecoveryCompletedEpoch = 0;
            }

            internal void BeginCharacterSelection() { recoverySelectingCharacter = true; }
            internal void AcceptJournalRestore() { clientRecoveryApplied = true; }
            internal void RejectJournalReceipt() { clientRecoveryApplied = false; }
            internal void ClearInventoryPreparation() { clientRecoveryArkFactoryReset = false; }
            internal void RecordArkFactoryReset() { clientRecoveryArkFactoryReset = true; }
            internal void PublishCompletion(uint sessionEpoch) { clientRecoveryCompletedEpoch = sessionEpoch; }

            internal void Protect(PlayerController player, PlayerController coopPlayer, bool coopDamage)
            {
                recoveryProtectedPlayer = player;
                recoverySavedPreventDamage = coopPlayer == player ? coopDamage : player.healthHaver.PreventAllDamage;
            }

            internal PlayerController ReleaseProtection()
            {
                PlayerController player = recoveryProtectedPlayer;
                recoveryProtectedPlayer = null;
                return player;
            }

            internal void InheritCoopProtection(bool savedDamage) { recoverySavedPreventDamage = savedDamage; }
            internal bool ReleaseGodMode(PlayerController player)
            {
                if (!(player == recoveryProtectedPlayer)) return false;
                recoverySavedPreventDamage = false;
                return true;
            }

            internal void RequestPersistence() { clientRecoveryTimer = 0f; }
            internal void DeferPersistence() { clientRecoveryTimer = RecoveryPersistSeconds; }
            internal bool IsPersistenceDue(float dt)
            {
                clientRecoveryTimer -= dt;
                return !(clientRecoveryTimer > 0f);
            }

            internal void RequestHandshake() { recoveryHandshakeTimer = 0f; }
            internal bool TakeHandshakeRetry(float dt)
            {
                recoveryHandshakeTimer -= dt;
                if (recoveryHandshakeTimer <= 0f)
                {
                    recoveryHandshakeTimer = 0.3f;
                    return true;
                }
                return false;
            }

            internal void StageHandshake(byte[] packet) { pendingRecoveryHandshakePacket = (byte[])packet.Clone(); }
            internal void DiscardHandshake() { pendingRecoveryHandshakePacket = null; }
            internal void DispatchPendingHandshake(EtgMultiplayerPlugin owner)
            {
                byte[] packet = pendingRecoveryHandshakePacket;
                if (packet == null) return;
                pendingRecoveryHandshakePacket = null;
                owner.ProcessPendingRecoveryHandshake(packet);
            }
        }

        private readonly ClientRecoveryProgressCore clientRecoveryProgress = new ClientRecoveryProgressCore();
        private bool clientRecoveryApplied { get { return clientRecoveryProgress.Applied; } }
        private uint clientRecoveryCompletedEpoch { get { return clientRecoveryProgress.CompletedEpoch; } }
        private PlayerController recoveryProtectedPlayer { get { return clientRecoveryProgress.ProtectedPlayer; } }
        private bool recoverySavedPreventDamage { get { return clientRecoveryProgress.SavedPreventDamage; } }
    }
}
