using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
        public static implicit operator PeerHandle(int value) { return new PeerHandle { value = value }; }
        public static implicit operator int(PeerHandle value) { return value.value; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public uint originBinding, connectionGeneration;
            public Guid participantId;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private int npcHostJournalGeneration, npcTradeGeneration;

        private void AdmitRecoveryFixtureHost()
        {
            manualPeer = 19;
            peers[manualPeer] = new Peer { handle = manualPeer, assignedSlot = 0, connectionGeneration = 7 };
            remotePlayers[0] = new Peer { handle = manualPeer, assignedSlot = 0,
                connectionGeneration = 3, originBinding = 10, participantId = fixtureHost };
        }

        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        {
            Peer identity;
            return remotePlayers.TryGetValue(slot, out identity) && ReferenceEquals(identity, player)
                && identity.originBinding == binding && binding != 0 && identity.participantId == fixtureHost;
        }

#if RECOVERY_COMMIT
        private void RestoreNpcGunslingTasks(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling tasks are outside the recovery commit fixture.");
        }
        private void CleanupNpcGunslingRestore(ClientJournalRestore restore)
        {
            if (restore.snapshot.gunslingTasks.Count != 0)
                throw new NotSupportedException("Gunsling task cleanup is outside the recovery commit fixture.");
        }
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private void RestoreNpcShopRecovery(ClientJournalRestore restore)
        { if (restore.snapshot.shop != null) throw new NotSupportedException("No shop state in recovery commit fixture"); }
        private void CancelNpcShopRecovery(ClientJournalRestore restore) { }
        private void RestoreNpcOxItems(ClientJournalRestore restore) { }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { }
        private void RestoreNpcOxSources(ClientJournalRestore restore) { }
        // NPC codecs and identity admission are explicit boundaries of this fixture.
        private sealed class PreparedNpcTradeRestore { }
        private static List<NpcContribution> PrepareNpcContributionRecords(List<NpcContribution> records)
        {
            if (records.Count != 0) throw new NotSupportedException();
#if RECOVERY_POST_INVENTORY
            EquipmentNative.Step("npc-contributions");
#endif
            return new List<NpcContribution>();
        }
        private static PreparedNpcTradeRestore PrepareLocalNpcTrades(byte[] bytes)
        {
            if (bytes.Length != 0) throw new NotSupportedException();
#if RECOVERY_POST_INVENTORY
            EquipmentNative.Step("npc-trades");
#endif
            return new PreparedNpcTradeRestore();
        }
        private void InstallNpcContributionRecords(List<NpcContribution> records) { npcHostJournalGeneration++; }
        private void InstallLocalNpcTrades(PreparedNpcTradeRestore records) { npcTradeGeneration++; }
#endif
#if RECOVERY_COMMIT && !RECOVERY_EQUIPMENT
        // The journal-income base compile set carries neither the Floors source nor the equipment
        // fixture's floor-readiness stub, while the commit file's renewal path reads the same product
        // gate (src/EtgMultiplayerFloors.cs:356). This set never advances a floor, so the value is inert.
        private static bool NativeFloorReady(FloorDescriptor floor) { return true; }
#endif
    }
}
