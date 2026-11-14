using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgCloverReport = 0x5C;
        private uint cloverReportSequence;
        private float cloverReportTimer;
        private bool generationRemoteClover;

        private void InstallCloverHooks(Harmony harmony)
        {
            foreach (string method in new string[] { "Pickup", "Drop", "OnDestroy" })
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SevenLeafCloverItem), method),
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
            bool held = PassiveItem.IsFlagSetForCharacter(GameManager.Instance.PrimaryPlayer,
                typeof(SevenLeafCloverItem));
            if (++cloverReportSequence == 0) cloverReportSequence++;
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgCloverReport;
            packet[5] = mySlot;
            packet[6] = held ? (byte)1 : (byte)0;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(cloverReportSequence), 0, packet, 8, 4);
            SendWorldPacket(packet, manualPeer);
            cloverReportTimer = 0.5f;
        }

        private void TickClover(float dt)
        {
            if (!IsClient || !sessionStarted) return;
            cloverReportTimer -= dt;
            if (cloverReportTimer <= 0f) PublishCloverReport();
        }

        private void HandleCloverReport(byte[] packet, Peer peer)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (peer.cloverSequence != 0 && unchecked((int)(sequence - peer.cloverSequence)) <= 0) return;
            peer.cloverSequence = sequence;
            peer.hasClover = packet[6] != 0;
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
