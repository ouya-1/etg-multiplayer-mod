namespace EtgMultiplayer
{
    internal sealed class GoopBaselineReceiptCore
    {
        // A value snapshot: the transport gets a fresh packet, never writable cached bytes.
        internal struct AppliedReceipt
        {
            internal readonly uint BaselineId, AggregateHash;
            internal readonly ushort Floor;
            private readonly int cells;
            private readonly byte revision;

            internal AppliedReceipt(uint id, ushort floor, int cells, uint hash, byte revision)
            {
                BaselineId = id;
                Floor = floor;
                this.cells = cells;
                AggregateHash = hash;
                this.revision = revision;
            }

            internal byte[] BuildPacket(byte[] packet)
            {
                return GoopWire.WriteBaselineApplied(packet, BaselineId, Floor, cells, AggregateHash, revision);
            }
        }

        private uint hostGoopBaselineId;
        private uint clientGoopBaselineNewestId;
        private AppliedReceipt? goopBaselineAppliedReceipt;

        internal uint HostCutId { get { return hostGoopBaselineId; } }
        internal uint NewestClientId { get { return clientGoopBaselineNewestId; } }
        internal AppliedReceipt? LastApplied { get { return goopBaselineAppliedReceipt; } }

        internal uint OpenHostCut() { return ++hostGoopBaselineId; }
        internal void AcceptBegin(uint id) { clientGoopBaselineNewestId = id; }
        internal void ClearClientFloor() { clientGoopBaselineNewestId = 0; }
        internal void ResetHostSession() { hostGoopBaselineId = 0; }
        internal void ForgetApplied() { goopBaselineAppliedReceipt = null; }

        internal AppliedReceipt RecordApplied(uint id, ushort floor, int cells, uint hash, byte revision)
        {
            var receipt = new AppliedReceipt(id, floor, cells, hash, revision);
            goopBaselineAppliedReceipt = receipt;
            return receipt;
        }
    }
}
