public sealed partial class LocalLifecycle2419
{
    const byte ProtocolRevision = 255;
    const int PacketSize = 24;
    internal class TeamSettlementRenderer {
        internal interface IPage {}
        internal void DrawTeamSettlement(IPage page) { throw new NotSupportedException(); }
    }
    static string MenuText(string english, string chinese) { return english; }
    static void WriteSettlementValue(byte[] packet, int offset, uint value) { SettlementScoreboard.WriteSettlementValue(packet, offset, value); }
    static void WriteSettlementValue(byte[] packet, int offset, long value) { SettlementScoreboard.WriteSettlementValue(packet, offset, value); }
    static Guid RowOwner(int slot) { return new Guid(slot + 1, 0, 0, new byte[8]); }
    void WriteSettlementRow(byte[] packet, int offset, int slot) {
        packet[offset] = (byte)slot;
        WriteSettlementValue(packet, offset + 16, settlementRevision);
        Array.Copy(RowOwner(slot).ToByteArray(), 0, packet, offset + SettlementIdentityOffset, 16);
    }
    uint equipmentRevision;
    bool ApplySettlementEquipment(Guid settlement, uint revision, int slot, PlayerRunStats stats) {
        return settlement == owner && revision == equipmentRevision && stats.participantId == RowOwner(slot);
    }
    static byte[] BuildPacket(byte type, byte slot, Vector3 position) {
        byte[] packet = new byte[PacketSize];
        WriteSettlementValue(packet, 0, Magic);
        packet[4] = type;
        packet[5] = slot;
        return packet;
    }
    object manualPeer = new object();
    readonly List<uint> acks = new List<uint>();
    void SendRunPacket(byte[] packet, object peer) {
        Check(peer == manualPeer && packet[4] == MsgSettlementAck && packet[5] == mySlot && packet[7] == ProtocolRevision
            && ReadParticipantId(packet, SettlementAckIdOffset) == owner && BitConverter.ToUInt32(packet, 12) == settlementChecksum, "ACK envelope");
        acks.Add(BitConverter.ToUInt32(packet, 8));
    }
    class Scene { internal string scene; }
    Scene currentFloorDescriptor;
    class BossNativePresentationDriver {
        internal enum Exit { Running, Completed }
        internal Exit Result;
    }
    class Ending {
        internal bool Finished, NativeVictoryReached;
        internal BossNativePresentationDriver Driver = new BossNativePresentationDriver();
        internal int released;
        internal void ReleaseCurrent() { released++; }
    }
    Ending guideEndingLease, convictEndingLease;
    Ending guideEndingReplay { get { return guideEndingLease; } }
    Ending convictEndingReplay { get { return convictEndingLease; } }
    int guideEndingCompleted, convictEndingCompleted, applications, cleanups;
    void ClearPastScene() {} void ClearBossDeathView() {}
    void ClearTimedOutTerminalReplay() { throw new Exception("unexpected replay timeout"); }
    void OnCustomVictorySettlementCleanup() { cleanups++; }
    void RecordLocalSettlementDeath() { applications++; }

    static void TerminalOrders() {
        GameManager.Instance = new GameManager();
        var host = new LocalLifecycle2419 { settlementId = owner, settlementRevision = 1, settlementReason = 2, settlementConnectedMask = 7 };
        host.settlementDisplay.BeginDisplay();
        byte[] pending = host.BuildCoopLifePacket();
        host.settlementDisplay.CommitFinalRows();
        byte[] final = host.BuildCoopLifePacket();
        byte[] first = host.BuildSettlementPacket();
        host.settlementRevision = 2;
        byte[] correction = host.BuildSettlementPacket();
        foreach (string order in new[] { "POF", "OPF", "PFO", "FPO", "OFP", "FOP" }) {
            var client = new LocalLifecycle2419 { IsClient=true, hosting=false, mySlot=1, participantId=owner, equipmentRevision=1 };
            foreach (char step in order) {
                if (step == 'P') client.HandleCoopLife(pending);
                if (step == 'O') client.ReceiveHostVictoryOutcome();
                if (step == 'F') client.HandleSettlement(first);
                if (client.acks.Count == 0) Check(client.applications == 0 && !client.settlementFinalized, order + " waiting for rows");
                if (step == 'P' && order[0] == 'P') Check(client.settlementPending && !client.TerminalVictoryRequested
                    && client.settlementDisplay.CanDrawResult, order + " placeholder");
            }
            client.HandleCoopLife(final);
            client.HandleSettlement(first);
            client.ReceiveHostVictoryOutcome();
            for (int tick = 0; tick < 20; tick++) client.TickTerminalCoordination();
            Check(client.terminalSettlementPhase == 2 && client.settlementDisplay.HasPacket && string.Join(",", client.acks) == "1,1", order + " cached + duplicate ACK");
            Check(client.settlementFinalized && !client.settlementPending && client.applications == 1
                && client.settlementDisplay.CanDrawResult && client.cleanups == 1 && client.deathSummaryOpening.victories == 1, order + " victory consumed once");
            client.HandleSettlement(correction);
            Check(client.settlementRevision == 1 && client.acks.Count == 2, order + " equipment not ready");
            client.equipmentRevision = 2;
            client.HandleSettlement(correction);
            client.HandleSettlement(correction);
            client.HandleSettlement(first);
            Check(client.settlementStats[2].kills == 2 && string.Join(",", client.acks) == "1,1,2,2"
                && client.scoreboardState.settlementCorrectionsApplied == 1 && client.applications == 1
                && client.deathSummaryOpening.victories == 1, order + " correction without reopening");
        }
        foreach (string scene in new[] { "fs_guide", "fs_convict" }) {
            var client = new LocalLifecycle2419 { IsClient=true, hosting=false, mySlot=1, participantId=owner, equipmentRevision=1 };
            client.currentFloorDescriptor = new Scene { scene=scene };
            var replay = new Ending();
            if (scene == "fs_guide") client.guideEndingLease = replay;
            else client.convictEndingLease = replay;
            client.HandleCoopLife(pending);
            client.HandleSettlement(first);
            client.HandleCoopLife(final);
            Time.unscaledTime += 6f;
            replay.Finished = replay.NativeVictoryReached = true;
            client.TickTerminalCoordination();
            Check(!client.TerminalVictoryRequested && client.applications == 0 && replay.released == 0 && client.acks.Count == 1, scene + " wait for driver");
            replay.Driver.Result = BossNativePresentationDriver.Exit.Completed;
            client.TickTerminalCoordination();
            client.TickTerminalCoordination();
            Check(client.applications == 1 && replay.released == 1 && client.settlementFinalized, scene + " replay consumed once");
        }
        foreach (byte reason in new byte[] { 1, 3 }) {
            var client = new LocalLifecycle2419 { IsClient=true, hosting=false, mySlot=1, participantId=owner, equipmentRevision=2 };
            host.settlementReason = reason;
            byte[] packet = host.BuildSettlementPacket();
            client.HandleCoopLife(pending);
            client.HandleSettlement(packet);
            client.HandleSettlement(packet);
            client.TickTerminalCoordination();
            Check(client.settlementFinalized && client.applications == 1 && client.gameOverRequested == (reason == 1)
                && client.deathSummaryOpening.duels == (reason == 3 ? 1 : 0) && client.deathSummaryOpening.victories == 0, "non-victory " + reason);
        }
    }
}
