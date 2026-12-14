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

        public static RunDifficultyRules CreateLegacyMigratedRules(int savedSeatCount)
        {
            RunDifficultyRules rules = RunDifficultyRules.CreateNormal();
            rules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, savedSeatCount));
            return rules;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private RunDifficultyRules lockedRunDifficultyRules;
        private RunDifficultyRules activeFloorDifficultyRules;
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
            lockedRunDifficultyRules = lobbyDifficulty;
            lockedRunDifficultyRules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, startingMemberCount));
            activeFloorDifficultyRules = lockedRunDifficultyRules;
            hasLockedFloorDifficulty = false;
            legacyContinuationDifficultyMigrated = false;
        }

        private RunDifficultyRules LockOrGetFloorDifficulty(uint epoch, uint generation)
        {
            if (hasLockedFloorDifficulty && lockedFloorDiffEpoch == epoch && lockedFloorDiffGen == generation)
                return activeFloorDifficultyRules;
            // The first destination after start/restore inherits its frozen count, even on a later saved floor.
            if (hasLockedFloorDifficulty)
                activeFloorDifficultyRules.ActiveFloorPlayerCount = (byte)CountAuthoritativeFloorParticipants();
            lockedFloorDiffEpoch = epoch;
            lockedFloorDiffGen = generation;
            hasLockedFloorDifficulty = true;
            return activeFloorDifficultyRules;
        }

        private void ApplyAuthoritativeFloorDifficulty(RunDifficultyRules rules)
        {
            if (!hasLockedFloorDifficulty) lockedRunDifficultyRules = rules;
            activeFloorDifficultyRules = rules;
            lockedFloorDiffEpoch = currentFloorDescriptor.epoch;
            lockedFloorDiffGen = (uint)currentFloorDescriptor.generation;
            hasLockedFloorDifficulty = true;
        }

        internal void ApplyContinuationRunDifficulty(RunDifficultyRules rules, bool migratedFromLegacy)
        {
            lockedRunDifficultyRules = activeFloorDifficultyRules = rules;
            legacyContinuationDifficultyMigrated = migratedFromLegacy;
            hasLockedFloorDifficulty = false;
            lobbyDifficulty = rules;
            lobbyDifficulty.ActiveFloorPlayerCount = 0;
            lobbyDifficultyKnown = true;
        }

        internal void ResetRunDifficultyState()
        {
            lockedRunDifficultyRules = activeFloorDifficultyRules = default(RunDifficultyRules);
            lockedFloorDiffEpoch = lockedFloorDiffGen = 0;
            hasLockedFloorDifficulty = legacyContinuationDifficultyMigrated = false;
        }
    }
}
