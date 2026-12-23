using System;

namespace EtgMultiplayer
{
    internal sealed class CoinNamespaceInstallCore
    {
        private ulong coinNamespace = 1;
        private ulong installingCoinNamespace;
        private bool replacingCoinNamespace;

        public ulong Active { get { return coinNamespace; } }
        public bool IsReplacing { get { return replacingCoinNamespace; } }

        public void CommitPreparedHostRollover()
        {
            coinNamespace++;
        }

        public void BeginClientInstall(ulong generation)
        {
            installingCoinNamespace = generation;
        }

        public bool NeedsReplacement(bool force)
        {
            return force || installingCoinNamespace > coinNamespace;
        }

        public bool ApplyPreparedClientNamespace(bool force)
        {
            replacingCoinNamespace = NeedsReplacement(force);
            if (replacingCoinNamespace)
                coinNamespace = installingCoinNamespace > 0 ? installingCoinNamespace : 1;
            return replacingCoinNamespace;
        }

        public void EndCoinStateInstall()
        {
            replacingCoinNamespace = false;
        }

        public void EndClientInstall()
        {
            installingCoinNamespace = 0;
        }

        public void ResetIncome()
        {
            coinNamespace = 1;
            installingCoinNamespace = 0;
            replacingCoinNamespace = false;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CoinNamespaceBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ulong bits;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;
            [System.Runtime.InteropServices.FieldOffset(4)] public byte b4;
            [System.Runtime.InteropServices.FieldOffset(5)] public byte b5;
            [System.Runtime.InteropServices.FieldOffset(6)] public byte b6;
            [System.Runtime.InteropServices.FieldOffset(7)] public byte b7;
        }

        private static void CoinNamespaceWrite64(byte[] packet, int offset, ulong value)
        {
            CoinNamespaceBytes bytes = default(CoinNamespaceBytes);
            bytes.bits = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
            packet[offset + 2] = bytes.b2;
            packet[offset + 3] = bytes.b3;
            packet[offset + 4] = bytes.b4;
            packet[offset + 5] = bytes.b5;
            packet[offset + 6] = bytes.b6;
            packet[offset + 7] = bytes.b7;
        }

        internal byte[] StampCoinPacket(byte[] payload, ulong generation = 0)
        {
            byte[] packet = new byte[payload.Length + 8];
            Buffer.BlockCopy(payload, 0, packet, 0, payload.Length);
            CoinNamespaceWrite64(packet, payload.Length, generation == 0 ? Active : generation);
            return packet;
        }

        internal static bool UnpackCoinPacket(ref byte[] packet, out ulong generation)
        {
            generation = 0;
            if (packet == null || packet.Length < 14 || packet[5] != WireProtocol.Revision) return false;
            generation = BitConverter.ToUInt64(packet, packet.Length - 8);
            if (generation == 0) return false;
            byte[] payload = new byte[packet.Length - 8];
            Buffer.BlockCopy(packet, 0, payload, 0, payload.Length);
            packet = payload;
            return true;
        }

        internal static bool IsCompleteCoinPacket(byte[] packet, int size)
        {
            return packet != null && packet.Length == size + 8 && packet[5] == WireProtocol.Revision
                && BitConverter.ToUInt64(packet, size) != 0;
        }

        internal interface IPort
        {
            bool Hosting { get; }
            byte GrantTag { get; }
            int GrantSize { get; }
            void RequestBaseline();
            WalletApplication LocalWallet();
            void Ack(ulong seq);
            void Hold();
            bool RolloverReady { get; }
            bool WithinLimits { get; }
            bool Prepare(CoinTerminalLedger replacement, out uint revision);
            byte[] Build(CoinTerminalLedger replacement, ulong generation);
            ulong PreparedSequence { get; }
            int Floor { get; }
            void Install(CoinTerminalLedger replacement);
            void CommitSequence();
            void Reconcile();
            void ClearDeliveries();
            void Register(int slot, CoinBaselineWire.Snapshot snapshot);
        }

        internal bool AcceptCoinPacket<T>(ref byte[] packet, T port, bool acknowledgement) where T : struct, IPort
        {
            ulong generation;
            if (!UnpackCoinPacket(ref packet, out generation)) return false;
            // Income acknowledgements remain branch/participant/incarnation scoped.
            // A receiver on an older coin namespace must still be able to request repair.
            if (acknowledgement || generation == Active) return true;
            if (port.Hosting)
            {
                port.RequestBaseline();
                return false;
            }
            if (generation < Active)
            {
                if (packet[4] != port.GrantTag || packet.Length != port.GrantSize) return false;
                WalletApplication wallet = port.LocalWallet();
                IncomeCommit commit = new IncomeCommit {
                    BranchId = EnvelopeCodec.ReadGuid(packet, 6),
                    CommitSeq = BitConverter.ToUInt64(packet, 22),
                    CumulativeEarned = BitConverter.ToInt64(packet, 30),
                    CoinId = BitConverter.ToUInt32(packet, 38),
                    ContentHash = BitConverter.ToUInt32(packet, 42),
                    CollectorSlot = packet[48],
                    SourceEventId = BitConverter.ToUInt64(packet, 49),
                    Ordinal = BitConverter.ToUInt32(packet, 57),
                    TerminalRevision = BitConverter.ToUInt32(packet, 61)
                };
                if (!commit.IsValid || commit.BranchId != wallet.BranchId) return false;
                if (commit.CommitSeq <= wallet.InMemoryAppliedCommit
                    && commit.CumulativeEarned <= wallet.InMemoryAppliedEarned)
                {
                    port.Ack(commit.CommitSeq);
                    return false;
                }
            }
            port.Hold();
            return false;
        }

        internal bool TryRollover<T>(T port) where T : struct, IPort
        {
            if (!port.RolloverReady || Active == ulong.MaxValue || !port.WithinLimits) return false;
            CoinTerminalLedger replacement = CoinTerminalLedger.CreateNamespace();
            uint revision;
            if (!port.Prepare(replacement, out revision)) return false;
            byte[] payload = port.Build(replacement, Active + 1);
            if (!CoinBaselineWire.ValidPayload(payload)) return false;
            CoinBaselineWire.Snapshot snapshot = new CoinBaselineWire.Snapshot(payload,
                port.PreparedSequence, port.Floor, revision - 1);
            port.Install(replacement);
            CommitPreparedHostRollover();
            port.CommitSequence();
            port.Reconcile();
            port.ClearDeliveries();
            for (int slot = 1; slot <= 3; slot++) port.Register(slot, snapshot);
            return true;
        }
    }
}
