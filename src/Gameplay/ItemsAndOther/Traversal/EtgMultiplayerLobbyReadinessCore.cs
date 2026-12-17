namespace EtgMultiplayer
{
    internal sealed class LobbyReadinessCore
    {
        private byte lobbyReady, lobbyAcks, lobbyStage, lobbySeconds, lobbyFoyerMask;
        private bool lobbyReadyPending, lobbyDifficultyKnown;
        private RunDifficultyRules lobbyDifficulty = RunDifficultyRules.CreateNormal();

        internal byte Ready { get { return lobbyReady; } }
        internal byte Acks { get { return lobbyAcks; } }
        internal byte Stage { get { return lobbyStage; } }
        internal byte Seconds { get { return lobbySeconds; } }
        internal byte FoyerMask { get { return lobbyFoyerMask; } }
        internal bool ReadyPending { get { return lobbyReadyPending; } }
        internal bool DifficultyKnown { get { return lobbyDifficultyKnown; } }
        internal RunDifficultyRules Difficulty { get { return lobbyDifficulty; } }

        // Only entering a session clears the client's last countdown sample.
        internal void EnterSession()
        {
            lobbyStage = 0;
            lobbyAcks = 0;
            lobbyReady = 0;
            lobbySeconds = 0;
            lobbyReadyPending = false;
        }

        internal void InvalidateReadiness()
        {
            lobbyReady = lobbyAcks = lobbyStage = 0;
            lobbyReadyPending = false;
        }

        internal void ClearFoyerSeats() { lobbyReady = lobbyAcks = lobbyStage = lobbyFoyerMask = 0; }
        internal void OpenHostFoyer() { lobbyFoyerMask = 1; }
        internal void EnterFoyer(byte bit) { lobbyFoyerMask |= bit; }
        internal void LeaveFoyer(int slot) { lobbyFoyerMask &= (byte)~(1 << slot); }
        internal void RetainMembers(byte members) { lobbyFoyerMask &= members; }

        internal void LeaveForRuleEdit()
        {
            lobbyReadyPending = false;
            lobbyFoyerMask = 0;
        }

        internal void RequestReadyChange() { lobbyReadyPending = true; }
        internal void RetireReadyRequest() { lobbyReadyPending = false; }

        internal void ApplyReadyVote(byte bit, bool desired)
        {
            if (desired) lobbyReady |= bit;
            else lobbyReady &= (byte)~bit;
        }

        internal bool RevokeConflicts(byte conflicts)
        {
            if ((conflicts & lobbyReady) == 0) return false;
            lobbyReady &= (byte)~conflicts;
            return true;
        }

        internal bool ReconcileAssembly(byte assembled)
        {
            if (lobbyReady == assembled) return false;
            lobbyReady = assembled;
            return true;
        }

        internal void BeginPreparation()
        {
            lobbyStage = 1;
            lobbyAcks = 1;
        }

        internal void AcknowledgePreparation(int slot) { lobbyAcks |= (byte)(1 << slot); }
        internal void BeginCountdown() { lobbyStage = 2; }
        internal void CancelDeparture() { lobbyStage = lobbyAcks = 0; }

        internal void AcceptHostSnapshot(byte ready, byte stage, byte seconds, byte foyer)
        {
            lobbyReady = ready;
            lobbyStage = stage;
            lobbySeconds = seconds;
            lobbyFoyerMask = foyer;
        }

        internal void ForgetDifficulty()
        {
            lobbyDifficulty = RunDifficultyRules.CreateNormal();
            lobbyDifficultyKnown = false;
        }

        // Host edits preserve the known flag. Retirement confirms only after revision restore.
        internal void ApplyHostEdit(RunDifficultyRules rules) { lobbyDifficulty = rules; }
        internal void ConfirmRestoredRules() { lobbyDifficultyKnown = true; }

        internal void AcceptDifficulty(RunDifficultyRules rules)
        {
            lobbyDifficulty = rules;
            lobbyDifficultyKnown = true;
        }

        internal void ResumeRun(RunDifficultyRules rules)
        {
            lobbyDifficulty = rules;
            lobbyDifficulty.ActiveFloorPlayerCount = 0;
            lobbyDifficultyKnown = true;
        }
    }
}
