namespace EtgMultiplayer
{
    public static class DifficultyContinuationWire
    {
        public const uint Dif1Magic = 0x31464944u;
        public const int Dif1BlockLength = 36;

        public static void WriteDif1Block(System.IO.BinaryWriter writer, RunDifficultyRules rules)
        {
            byte[] payload = new byte[DifficultyRulesWire.ByteLength];
            DifficultyRulesWire.Write(payload, 0, rules);
            writer.Write(Dif1Magic);
            writer.Write(payload);
        }

        public static bool TryReadDif1Block(System.IO.BinaryReader reader, out RunDifficultyRules rules, out string reason)
        {
            byte[] block = reader.ReadBytes(Dif1BlockLength);
            if (block.Length != Dif1BlockLength || block[0] != 'D' || block[1] != 'I'
                || block[2] != 'F' || block[3] != '1')
            {
                rules = default(RunDifficultyRules);
                reason = block.Length != Dif1BlockLength ? "DIF1 length" : "DIF1 magic";
                return false;
            }
            return DifficultyRulesWire.TryRead(block, 4, DifficultyRulesWire.ByteLength, true, out rules, out reason);
        }

        public static byte ResolveLobbyChallengeMode(byte requested, byte paid)
        {
            return requested == 0 && (paid == 1 || paid == 2) ? paid : requested;
        }

        public static RunDifficultyRules CreateLegacyMigratedRules(int savedSeatCount)
        {
            return CreateLegacyMigratedRules(savedSeatCount, false);
        }

        public static RunDifficultyRules CreateLegacyMigratedRules(int savedSeatCount, bool rainbowEnabled)
        {
            RunDifficultyRules rules = RunDifficultyRules.CreateNormal();
            rules.SetFlag(RunDifficultyRules.FlagRainbow, rainbowEnabled);
            rules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, savedSeatCount));
            return rules;
        }
    }

    internal sealed class RunFloorDifficultySelectionCore
    {
        private RunDifficultyRules lockedRunDifficultyRules;
        private RunDifficultyRules activeFloorDifficultyRules;

        internal RunDifficultyRules LockedRun { get { return lockedRunDifficultyRules; } }
        internal RunDifficultyRules ActiveFloor { get { return activeFloorDifficultyRules; } }

        internal void LockOnRunStart(int startingMemberCount, RunDifficultyRules rules)
        {
            lockedRunDifficultyRules = rules;
            lockedRunDifficultyRules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, startingMemberCount));
            activeFloorDifficultyRules = lockedRunDifficultyRules;
        }

        internal void ApplyAuthoritativeFloor(RunDifficultyRules rules, bool firstFloor)
        {
            if (firstFloor) lockedRunDifficultyRules = rules;
            activeFloorDifficultyRules = rules;
        }

        internal void RestoreRun(RunDifficultyRules rules)
        {
            lockedRunDifficultyRules = activeFloorDifficultyRules = rules;
        }

        internal void Reset()
        {
            RestoreRun(default(RunDifficultyRules));
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly RunFloorDifficultySelectionCore runFloorDifficulty = new RunFloorDifficultySelectionCore();
        private RunDifficultyRules lockedRunDifficultyRules { get { return runFloorDifficulty.LockedRun; } }
        private RunDifficultyRules activeFloorDifficultyRules { get { return runFloorDifficulty.ActiveFloor; } }
        private RunDifficultyRules pendingFloorDifficultyRules;
        private uint pendingFloorDiffEpoch, pendingFloorDiffGen;
        private bool hasPendingFloorDifficulty;
        private uint lockedFloorDiffEpoch, lockedFloorDiffGen;
        private bool hasLockedFloorDifficulty, legacyContinuationDifficultyMigrated;

        internal RunDifficultyRules GetLockedRunDifficultyRules() { return lockedRunDifficultyRules; }
        internal RunDifficultyRules GetActiveFloorDifficultyRules() { return activeFloorDifficultyRules; }
        internal int GetActiveFloorPlayerCount() { return System.Math.Max(1, (int)activeFloorDifficultyRules.ActiveFloorPlayerCount); }

        private int CountAuthoritativeFloorParticipants()
        {
            // The reservation mask includes the host and deduplicates assigned participant slots.
            return FoyerLobbyRules.Count(LobbySeatReservationMask());
        }

        private void LockRunDifficultyOnSessionStart(int startingMemberCount)
        {
            LockRunDifficultyOnSessionStart(startingMemberCount,
                gunslingerRelayStarting ? gunslingerRelayRules : lobbyDifficulty);
        }

        private void LockRunDifficultyOnSessionStart(int startingMemberCount, RunDifficultyRules rules)
        {
            ClearPendingFloorDifficulty();
            runFloorDifficulty.LockOnRunStart(startingMemberCount, rules);
            hasLockedFloorDifficulty = false;
            legacyContinuationDifficultyMigrated = false;
        }

        private RunDifficultyRules LockOrGetFloorDifficulty(uint epoch, uint generation)
        {
            if (hasLockedFloorDifficulty && lockedFloorDiffEpoch == epoch && lockedFloorDiffGen == generation)
                return activeFloorDifficultyRules;
            if (hasPendingFloorDifficulty && pendingFloorDiffEpoch == epoch && pendingFloorDiffGen == generation)
                return pendingFloorDifficultyRules;

            // Early sends and the checkpoint share one candidate. The current floor remains live.
            pendingFloorDifficultyRules = activeFloorDifficultyRules;
            // The first destination after start/restore inherits its frozen count, even on a later saved floor.
            if (hasLockedFloorDifficulty)
                pendingFloorDifficultyRules.ActiveFloorPlayerCount = (byte)CountAuthoritativeFloorParticipants();
            pendingFloorDiffEpoch = epoch;
            pendingFloorDiffGen = generation;
            hasPendingFloorDifficulty = true;
            return pendingFloorDifficultyRules;
        }

        private void ClearPendingFloorDifficulty()
        {
            hasPendingFloorDifficulty = false;
            pendingFloorDiffEpoch = pendingFloorDiffGen = 0;
            pendingFloorDifficultyRules = default(RunDifficultyRules);
        }

        private void ApplyAuthoritativeFloorDifficulty(RunDifficultyRules rules)
        {
            runFloorDifficulty.ApplyAuthoritativeFloor(rules, !hasLockedFloorDifficulty);
            lockedFloorDiffEpoch = currentFloorDescriptor.epoch;
            lockedFloorDiffGen = (uint)currentFloorDescriptor.generation;
            hasLockedFloorDifficulty = true;
            ClearPendingFloorDifficulty();
        }

        internal void ApplyContinuationRunDifficulty(RunDifficultyRules rules, bool migratedFromLegacy)
        {
            ClearPendingFloorDifficulty();
            runFloorDifficulty.RestoreRun(rules);
            legacyContinuationDifficultyMigrated = migratedFromLegacy;
            hasLockedFloorDifficulty = false;
            lobbyReadiness.ResumeRun(rules);
        }

        internal void ResetRunDifficultyState()
        {
            ClearPendingFloorDifficulty();
            runFloorDifficulty.Reset();
            lockedFloorDiffEpoch = lockedFloorDiffGen = 0;
            hasLockedFloorDifficulty = legacyContinuationDifficultyMigrated = false;
        }
    }
}
