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

    public partial class EtgMultiplayerPlugin
    {
        private RunDifficultyRules lockedRunDifficultyRules;
        private RunDifficultyRules activeFloorDifficultyRules;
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
            lockedRunDifficultyRules = rules;
            lockedRunDifficultyRules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, startingMemberCount));
            activeFloorDifficultyRules = lockedRunDifficultyRules;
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
            if (!hasLockedFloorDifficulty) lockedRunDifficultyRules = rules;
            activeFloorDifficultyRules = rules;
            lockedFloorDiffEpoch = currentFloorDescriptor.epoch;
            lockedFloorDiffGen = (uint)currentFloorDescriptor.generation;
            hasLockedFloorDifficulty = true;
            ClearPendingFloorDifficulty();
        }

        internal void ApplyContinuationRunDifficulty(RunDifficultyRules rules, bool migratedFromLegacy)
        {
            ClearPendingFloorDifficulty();
            lockedRunDifficultyRules = activeFloorDifficultyRules = rules;
            legacyContinuationDifficultyMigrated = migratedFromLegacy;
            hasLockedFloorDifficulty = false;
            lobbyDifficulty = rules;
            lobbyDifficulty.ActiveFloorPlayerCount = 0;
            lobbyDifficultyKnown = true;
        }

        internal void ResetRunDifficultyState()
        {
            ClearPendingFloorDifficulty();
            lockedRunDifficultyRules = activeFloorDifficultyRules = default(RunDifficultyRules);
            lockedFloorDiffEpoch = lockedFloorDiffGen = 0;
            hasLockedFloorDifficulty = legacyContinuationDifficultyMigrated = false;
        }
    }
}
