using System;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct CloverNative32
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void CopyTo(byte[] target, int offset)
            {
                target[offset] = b0;
                target[offset + 1] = b1;
                target[offset + 2] = b2;
                target[offset + 3] = b3;
            }
        }

        private const byte MsgCloverReport = CloverWire.Message;
        private const byte CloverHoldingFlag = CloverWire.CloverHoldingFlag;
        private const byte ChestFriendshipHoldingFlag = CloverWire.ChestFriendshipHoldingFlag;
        private const byte BankBagHoldingFlag = CloverWire.BankBagHoldingFlag;
        private const byte RewardPassiveHoldingMask = CloverWire.HoldingMask;
        private readonly CloverGenerationReportCore cloverGenerationReport = new CloverGenerationReportCore();
        private bool generationRemoteClover { get { return cloverGenerationReport.RemoteForGeneration; } }

        private void InstallCloverHooks(Harmony harmony)
        {
            foreach (Type item in new Type[] { typeof(SevenLeafCloverItem), typeof(AmazingChestAheadItem), typeof(BankBagItem) })
                foreach (string method in new string[] { "Pickup", "Drop", "OnDestroy" })
                    harmony.Patch(AccessTools.DeclaredMethod(item, method),
                        postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CloverHoldingChanged"));
        }

        public static void CloverHoldingChanged()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.PublishCloverReport();
        }

        private void PublishCloverReport()
        {
            if (!IsClient || !LocalVitalsReady()) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            byte held = 0;
            if (PassiveItem.IsFlagSetForCharacter(player, typeof(SevenLeafCloverItem))) held |= CloverHoldingFlag;
            if (PassiveItem.IsFlagSetForCharacter(player, typeof(AmazingChestAheadItem))) held |= ChestFriendshipHoldingFlag;
            if (PassiveItem.IsFlagSetForCharacter(player, typeof(BankBagItem)))
                held |= BankBagHoldingFlag;
            else if (player.passiveItems != null)
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    PassiveItem item = player.passiveItems[i];
                    if (item != null && item is BankBagItem && item.Owner == player)
                    {
                        held |= BankBagHoldingFlag;
                        break;
                    }
                }
            uint sequence = cloverGenerationReport.BeginReport();
            byte[] packet = new byte[12];
            new CloverNative32 { Value = Magic }.CopyTo(packet, 0);
            packet[4] = MsgCloverReport;
            packet[5] = mySlot;
            packet[6] = held;
            packet[7] = ProtocolRevision;
            new CloverNative32 { Value = sequence }.CopyTo(packet, 8);
            SendWorldPacket(packet, manualPeer);
            cloverGenerationReport.ReportSent();
        }

        private void TickClover(float dt)
        {
            if (!IsClient || !sessionStarted) return;
            if (cloverGenerationReport.AdvanceReportTimer(dt)) PublishCloverReport();
        }

        private void HandleCloverReport(byte[] packet, Peer peer)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (peer.cloverSequence != 0 && unchecked((int)(sequence - peer.cloverSequence)) <= 0) return;
            peer.cloverSequence = sequence;
            peer.hasClover = (packet[6] & CloverHoldingFlag) != 0;
            peer.hasChestFriendship = (packet[6] & ChestFriendshipHoldingFlag) != 0;
            peer.hasBankBag = (packet[6] & BankBagHoldingFlag) != 0;
        }

        private bool RemoteTeamHasClover()
        {
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && !peer.recoveryRequired
                    && !peer.transportRecoveryPending && peer.hasClover) return true;
            return false;
        }
    }
}
