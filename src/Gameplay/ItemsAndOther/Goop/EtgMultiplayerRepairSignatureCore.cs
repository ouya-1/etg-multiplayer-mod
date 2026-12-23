namespace EtgMultiplayer
{
    internal sealed partial class EtgMultiplayerGoopState
    {
        private sealed class RepairSignatureCore
        {
            private ulong goopRepairSigLowest, goopRepairSigExpected;
            private uint goopRepairSigCut;
            private int goopRepairSigCount;

            internal ulong Lowest { get { return goopRepairSigLowest; } }
            internal ulong Expected { get { return goopRepairSigExpected; } }
            internal uint Cut { get { return goopRepairSigCut; } }
            internal int Count { get { return goopRepairSigCount; } }

            internal bool Observe(ulong lowest, uint cut, ulong expected, int count)
            {
                if (lowest == goopRepairSigLowest && cut == goopRepairSigCut
                    && expected == goopRepairSigExpected && count == goopRepairSigCount) return false;

                goopRepairSigLowest = lowest;
                goopRepairSigCut = cut;
                goopRepairSigExpected = expected;
                goopRepairSigCount = count;
                return true;
            }

            internal void ResetForFloor()
            {
                goopRepairSigLowest = goopRepairSigExpected = 0UL;
                goopRepairSigCut = 0;
                goopRepairSigCount = 0;
            }
        }

        private readonly RepairSignatureCore repairSignature = new RepairSignatureCore();

        internal ulong goopRepairSigLowest { get { return repairSignature.Lowest; } }
        internal ulong goopRepairSigExpected { get { return repairSignature.Expected; } }
        internal uint goopRepairSigCut { get { return repairSignature.Cut; } }
        internal int goopRepairSigCount { get { return repairSignature.Count; } }

        internal bool ObserveRepairSignature(ulong lowest, uint cut)
        {
            return repairSignature.Observe(lowest, cut, goopNextExpectedOpId, goopUnresolvedOpIds.Count);
        }

        internal void ResetRepairSignature() { repairSignature.ResetForFloor(); }
    }
}
