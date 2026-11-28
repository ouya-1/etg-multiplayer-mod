using System;
using System.Collections.Generic;
using System.IO;
using File = ColdSlotMemoryFiles;

// File.Exists and ReadRecoveryFile share this synthetic store. No path reaches System.IO.File.
internal static class ColdSlotMemoryFiles
{
    internal static readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
    public static bool Exists(string key) { return Files.ContainsKey(key); }
}

public partial class CompatColdSlotTests
{
    private static class SaveManager
    {
        internal enum SaveSlot { A, B, C }
        internal static SaveSlot CurrentSaveSlot;
    }
    private sealed class ClientRecoveryJournal
    {
        internal Guid identity;
        internal SaveManager.SaveSlot nativeSaveSlot;
        internal bool ended;
    }
    private readonly Guid participantId = Guid.NewGuid();
    private readonly string recoveryDirectory = "synthetic";
    private string clientRecoveryPath, recoveryError = "", hostCheckpointError;
    private SaveManager.SaveSlot? recoverySaveSlot;
    private ClientRecoveryJournal availableClientJournal, pendingClientJournal;
    private byte[] lastClientJournalBytes, bufferedClientJournal;
    private bool clientRecoveryRequired, clientRecoveryApplied, recoverySelectingCharacter, clientJournalRestoreActive,
        clientRecoveryCompletionActive, hostContinuationPending, hostContinuationPrepared, hostSelectingCharacter;
    private object pickupWireMap, availableHostCheckpoint, pendingHostCheckpoint, continuingHostCheckpoint,
        hostCheckpointBarrier, activeCheckpointNativeRestore, hostCheckpointNativeRestore, clientCheckpointNativeRestore;
    private readonly List<object> checkpointNativeRestores = new List<object>(), clientJournalRestores = new List<object>(),
        clientRecoveryCompletions = new List<object>();
    private Guid lastClientCheckpoint;
    private uint clientRecoveryCompletedEpoch;
    private float hostCheckpointRetry, hostCheckpointNoticeUntil;
    private readonly bool recoveryRuntimeEnabled = false, HasManualPeer = true;
    private readonly int manualPeer = 1;
    private int reads, decodes, prepares, hostLoads, errorReports;
    private static int checks, failures;

    // This fixture covers the client slot. The host body and its admission are tested separately.
    private void TryLoadBufferedHostCheckpoint() { }
    private void TickNpcHostJournal(float dt) { }
    private void ResetClientHostContinuation() { }
    private void ReleaseRecoveryProtection() { }
    private void ReleaseClientCheckpoint() { }
    private void ClearClientInventoryPreparation() { }
    private void LogBoth(string text) { errorReports++; }
    private void InitializeHostCheckpoint() { hostLoads++; availableHostCheckpoint = new object(); }
    private void PrepareClientRecovery(int peer) { prepares++; pendingClientJournal = availableClientJournal; }
    private byte[] ReadRecoveryFile(string path, int kind)
    {
        reads++;
        byte[] payload;
        return kind == 2 && File.Files.TryGetValue(path, out payload) ? payload : null;
    }
    // Model a journal containing a ground escrow: without its map it cannot be decoded.
    private ClientRecoveryJournal DecodeClientJournal(byte[] payload)
    {
        decodes++;
        if (pickupWireMap == null || payload.Length != 1 || payload[0] != (byte)SaveManager.SaveSlot.B) return null;
        return new ClientRecoveryJournal { nativeSaveSlot = SaveManager.SaveSlot.B, identity = participantId };
    }

    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) failures++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
    }
    private static CompatColdSlotTests OpenColdB()
    {
        File.Files.Clear();
        var p = new CompatColdSlotTests();
        SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.B;
        File.Files.Add(p.RecoverySlotPath("client", SaveManager.SaveSlot.B), new byte[] { (byte)SaveManager.SaveSlot.B });
        p.RefreshRecoverySaveSlot();
        return p;
    }
    public static int Run()
    {
        var p = OpenColdB();
        var hostB = p.availableHostCheckpoint;
        p.TickClientRecovery(0f);
        Check(p.reads == 1 && p.decodes == 0 && p.errorReports == 0 && p.recoveryError == "" && p.availableClientJournal == null,
            "cold B is neither decoded nor reported as damaged");
        p.pickupWireMap = new object();
        p.TickClientRecovery(0f);
        var journalB = p.availableClientJournal;
        Check(journalB != null && journalB.nativeSaveSlot == SaveManager.SaveSlot.B && journalB.identity == p.participantId
            && ReferenceEquals(p.pendingClientJournal, journalB) && p.recoveryError == "", "ready menu tick admits and prepares saved B");
        p.TickClientRecovery(0f);
        p.RefreshRecoverySaveSlot();
        Check(journalB != null && ReferenceEquals(journalB, p.availableClientJournal) && p.reads == 1 && p.decodes == 1 && p.prepares == 1,
            "repeat tick and same-slot refresh consume B exactly once");
        Check(hostB != null && ReferenceEquals(hostB, p.availableHostCheckpoint) && p.hostLoads == 1,
            "admitting client journal does not reinitialize the host checkpoint");

        // Independent interleaving: switch before B's bytes can be decoded.
        p = OpenColdB();
        SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.C;
        p.RefreshRecoverySaveSlot();
        var hostC = p.availableHostCheckpoint;
        int decodesOnSwitch = p.decodes;
        p.pickupWireMap = new object();
        p.TickClientRecovery(0f);
        p.TickClientRecovery(0f);
        Check(p.reads == 2 && p.decodes == decodesOnSwitch && p.availableClientJournal == null && p.pendingClientJournal == null
            && p.recoveryError == "", "empty C never decodes or admits the previously buffered B");
        Check(hostC != null && ReferenceEquals(hostC, p.availableHostCheckpoint) && p.hostLoads == 2,
            "C host checkpoint initializes only on the real slot switch");
        Console.WriteLine("COLD_SLOT checks=" + checks + " failures=" + failures);
        return failures;
    }
}
