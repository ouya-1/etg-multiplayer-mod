using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;

public static class SaveManager
{
    public enum SaveSlot { A, B, C, D }
    public static SaveSlot CurrentSaveSlot = SaveSlot.A;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RecoveryInventory { public int currency; }
        private sealed class NpcContribution { }
        private sealed class NpcJailRecovery { }
        private sealed class NpcGunslingTask { }
        private static List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        { return new List<NpcGunslingTask>(); }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks)
        {
            if (tasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the Clone recovery fixture.");
            writer.Write(0x47534b31); writer.Write(0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcGunslingTask>();
            if (reader.ReadInt32() != 0x47534b31) throw new InvalidDataException("Unexpected Gunsling section.");
            if (reader.ReadInt32() != 0) throw new NotSupportedException("Gunsling tasks are outside the Clone recovery fixture.");
            return new List<NpcGunslingTask>();
        }
        private sealed class NpcOxProgress { }
        private static class NpcOxSourceWire
        {
            public static bool Valid(NpcOxProgress progress)
            { throw new NotSupportedException("Ox progress is outside the Clone recovery fixture."); }
        }
        private NpcOxProgress CaptureNpcOxProgress() { return null; }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        {
            if (progress != null) throw new NotSupportedException("Ox progress is outside the Clone recovery fixture.");
        }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader)
        {
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new NotSupportedException("Ox progress is outside the Clone recovery fixture.");
            return null;
        }
        private sealed class PreparedNpcTradeRestore { }
        private sealed class RecoveryEscrowSnapshot { }
        private sealed class PendingDrop { public byte[] packet; public bool rejected; }
        private sealed class PickupState { public byte kind, flags; }
        private sealed class WalletApplication
        {
            public Guid Participant, BranchId = Guid.NewGuid(), PendingBaselineId;
            public ulong InMemoryAppliedCommit, DurableAppliedCommit;
            public long InMemoryAppliedEarned, DurableAppliedEarned, DeltaSincePersist;
            public uint WalletRevision;
            public bool Persist;
        }
        private readonly WalletApplication wallet = new WalletApplication();
        private WalletApplication LocalWallet() { return wallet; }
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private int npcHostJournalGeneration, npcTradeGeneration;
        private bool incomeBaselineInstalled = true, incomeWalletRestored = true;
        private Guid incomeBaselineId, incomeBranchAuthority;
        private sealed class PendingTeleporterPosition { public ClientRecoveryJournal snapshot; }
        private PendingTeleporterPosition pendingTeleporterJournalPosition;
        private void TickTeleporterJournalPosition() { }
        private string ConnectionText(PeerHandle peer) { return "127.0.0.1:7777"; }
        private static bool ParseConnectTarget(string text, int port, out IPEndPoint endpoint)
        { endpoint = new IPEndPoint(IPAddress.Loopback, port); return text == "127.0.0.1:7777"; }
        private static class SteamJoinTargets
        { public static bool IsSteamPeerAddress(string text) { return false; } }
        private static RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        { return new RecoveryInventory { currency = player.carriedConsumables.Currency }; }
        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory)
        { return BitConverter.GetBytes(inventory.currency); }
        private static RecoveryInventory DecodeRecoveryInventory(byte[] bytes)
        { return bytes.Length == 4 ? new RecoveryInventory { currency = BitConverter.ToInt32(bytes, 0) } : null; }
        private NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory)
        { return new List<NpcContribution>(); }
        private byte[] CaptureLocalNpcTrades() { return new byte[0]; }
        private static void ValidateNpcContributionJournal(ClientRecoveryJournal journal)
        { RequireRecovery(journal.npcContributions.Count == 0, "Fixture expects no NPC contribution."); }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> values)
        { RequireRecovery(values.Count == 0, "Fixture expects no NPC contribution."); writer.Write(0); }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader)
        { RequireRecovery(reader.ReadInt32() == 0, "Fixture NPC boundary."); return new List<NpcContribution>(); }
        private static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery jail)
        { RequireRecovery(jail == null, "Fixture expects no jail."); writer.Write((byte)0); }
        private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader)
        { RequireRecovery(reader.ReadByte() == 0, "Fixture jail boundary."); return null; }
        private static class NpcTradeCodec
        {
            public static void ValidateOwner(byte[] bytes, Guid owner, uint epoch, int floor)
            { RequireRecovery(bytes.Length == 0, "Fixture expects no NPC trades."); }
            public static void WriteJournal(BinaryWriter writer, byte[] bytes)
            { RequireRecovery(bytes.Length == 0, "Fixture expects no NPC trades."); writer.Write(0); }
            public static byte[] ReadJournal(BinaryReader reader)
            { RequireRecovery(reader.ReadInt32() == 0, "Fixture trade boundary."); return new byte[0]; }
        }
        private static bool IsCompletePacket(byte[] packet) { throw new NotSupportedException("Escrow boundary"); }
        private static PickupState ReadPickupMessage(byte[] packet, out int id, out Vector2 position)
        { throw new NotSupportedException("Escrow boundary"); }
        private static RecoveryEscrowSnapshot CaptureRecoveryEscrow(PendingDrop drop)
        { throw new NotSupportedException("Escrow boundary"); }
        private static bool RecoveryEscrowSame(PendingDrop drop, RecoveryEscrowSnapshot saved)
        { throw new NotSupportedException("Escrow boundary"); }
        private bool pendingStartSeen;
        private float followLoadTimer = -1f, vitalsBroadcastTimer;
        private void TickPlayerStats(float dt) { }
        private byte CollectLocalMeterBits() { return 0; }
        private static string SelfEquipText() { return "fixture"; }
        private byte[] worldSent;
        private void SendWorldPacket(byte[] packet, PeerHandle target) { worldSent = (byte[])packet.Clone(); }
        private void BroadcastPlayerVitals() { }
        private byte teamCloneSlot;
        private int cloneStarts, cloneFloor;
        private byte cloneSelected;
        private sealed class CloneEndpoint : IEnumerator
        {
            public int floor;
            public byte selected;
            public object Current { get { return null; } }
            public bool MoveNext() { throw new NotSupportedException("Native Clone coroutine is not executed."); }
            public void Reset() { throw new NotSupportedException(); }
        }
        private IEnumerator PrepareLocalClone(int floor, byte selected)
        { return new CloneEndpoint { floor = floor, selected = selected }; }
        private void StartCoroutine(IEnumerator routine)
        {
            CloneEndpoint endpoint = (CloneEndpoint)routine;
            cloneStarts++; cloneFloor = endpoint.floor; cloneSelected = endpoint.selected;
        }
        private sealed class PlayerRunStats { public double damageTaken; public string cardItemsText; public int deaths; public uint revision; }
        private readonly PlayerRunStats runStats = new PlayerRunStats();
        private PlayerRunStats GetRunStats(int slot) { return runStats; }
        private void ApplyCardItemsText(PlayerRunStats stats, string text) { stats.cardItemsText = text; }
        private void NotePlayerCurse(int slot, byte curse) { }
        private void NotePlayerMeters(int slot, byte bits) { }
        private int heroSacrificeSlot = -1;
        private uint statsRevision, vitalsRevision;
        private float statsTimer, coopLifeSendTimer;
        private bool TryCoopPosition(int slot, out Vector2 position) { position = Vector2.zero; return true; }
        private static class Exploder { public static void DoRadialKnockback(Vector2 position, float force, float radius) { throw new NotSupportedException("Hero boundary"); } }
        private void CommitCoopRevival(int slot, int deaths, int rescuer, int floor, CoopRevivalKind kind)
        { throw new NotSupportedException("Hero boundary"); }
        private void ApplyHeroSacrificePause() { throw new NotSupportedException("Hero boundary"); }
        private void BroadcastCoopLife() { throw new NotSupportedException("Hero boundary"); }
        private bool LifeIsDown(byte phase) { return phase == LifePhaseDowned; }
        private void SetLifePhase(CoopLife life, byte phase, byte reason) { life.phase = phase; life.reason = reason; }
    }
}
