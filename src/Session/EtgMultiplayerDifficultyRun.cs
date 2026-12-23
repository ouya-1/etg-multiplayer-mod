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

    internal static class RunFloorDifficultySelection
    {
        // A miss needs the reservation mask only when leaving an already locked floor.
        internal static bool TrySelectWithoutRoster(RunFloorDifficultySelectionCore state,
            uint epoch, uint generation, out RunDifficultyRules rules)
        {
            if (state.IsLockedFloor(epoch, generation))
                rules = state.ActiveFloor;
            else if (state.HasPendingFloor && state.PendingEpoch == epoch && state.PendingGeneration == generation)
                rules = state.PendingFloor;
            else
            {
                rules = state.BeginCandidate();
                if (state.HasLockedFloor) return false;
                // Even a late saved floor inherits its frozen count on the first destination.
                state.FreezeCandidate(epoch, generation, rules.ActiveFloorPlayerCount);
            }
            return true;
        }
    }

    internal sealed class RunFloorDifficultySelectionCore
    {
        private RunDifficultyRules lockedRunDifficultyRules, activeFloorDifficultyRules, pendingFloorDifficultyRules;
        private uint lockedFloorDiffEpoch, lockedFloorDiffGen;

        internal RunDifficultyRules LockedRun { get { return lockedRunDifficultyRules; } }
        internal RunDifficultyRules ActiveFloor { get { return activeFloorDifficultyRules; } }
        internal RunDifficultyRules PendingFloor { get { return pendingFloorDifficultyRules; } }
        internal bool HasLockedFloor { get; private set; }
        internal bool HasPendingFloor { get; private set; }
        internal uint PendingEpoch { get; private set; }
        internal uint PendingGeneration { get; private set; }
        internal bool LegacyContinuationMigrated { get; private set; }

        internal void LockOnRunStart(int startingMemberCount, RunDifficultyRules rules)
        {
            ClearPendingFloor();
            lockedRunDifficultyRules = rules;
            lockedRunDifficultyRules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, startingMemberCount));
            activeFloorDifficultyRules = lockedRunDifficultyRules;
            HasLockedFloor = false;
            LegacyContinuationMigrated = false;
        }

        internal bool IsLockedFloor(uint epoch, uint generation)
        {
            return HasLockedFloor && lockedFloorDiffEpoch == epoch && lockedFloorDiffGen == generation;
        }

        internal RunDifficultyRules BeginCandidate()
        {
            pendingFloorDifficultyRules = activeFloorDifficultyRules;
            return pendingFloorDifficultyRules;
        }

        internal RunDifficultyRules FreezeCandidate(uint epoch, uint generation, int playerCount)
        {
            pendingFloorDifficultyRules.ActiveFloorPlayerCount = (byte)playerCount;
            PendingEpoch = epoch;
            PendingGeneration = generation;
            HasPendingFloor = true;
            return pendingFloorDifficultyRules;
        }

        internal void ClearPendingFloor()
        {
            HasPendingFloor = false;
            PendingEpoch = PendingGeneration = 0;
            pendingFloorDifficultyRules = default(RunDifficultyRules);
        }

        internal void ApplyAuthoritativeFloor(RunDifficultyRules rules, bool firstFloor)
        {
            if (firstFloor) lockedRunDifficultyRules = rules;
            activeFloorDifficultyRules = rules;
        }

        internal void LockFloorKey(uint epoch, uint generation)
        {
            lockedFloorDiffEpoch = epoch;
            lockedFloorDiffGen = generation;
            HasLockedFloor = true;
            ClearPendingFloor();
        }

        internal void RestoreRun(RunDifficultyRules rules)
        {
            lockedRunDifficultyRules = activeFloorDifficultyRules = rules;
        }

        internal void RestoreContinuation(RunDifficultyRules rules, bool migratedFromLegacy)
        {
            ClearPendingFloor();
            RestoreRun(rules);
            LegacyContinuationMigrated = migratedFromLegacy;
            HasLockedFloor = false;
        }

        internal void Reset()
        {
            ClearPendingFloor();
            RestoreRun(default(RunDifficultyRules));
            lockedFloorDiffEpoch = lockedFloorDiffGen = 0;
            HasLockedFloor = LegacyContinuationMigrated = false;
        }
    }
}
