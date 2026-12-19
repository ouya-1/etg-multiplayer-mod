// Controlled native failure boundaries, not disconnect or host-continuation acceptance.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private string RecoveryFaultMode { get { return Arg("-etgm-recovery-fault"); } }
    private bool recoveryFaultActive, recoveryFaultObserved, recoveryFaultInjected;
    private bool recoveryFaultBoundary, recoveryFaultMutation;
    private int recoveryFaultInventoryCalls, recoveryFaultCompletionCalls, recoveryFaultCallbacks;
    private string recoveryFaultHookError, recoveryFaultManagedBefore;
    private PlayerController recoveryFaultOwner;
    private object recoveryFaultJournal, recoveryFaultAckSource;
    private byte[] recoveryFaultAck, recoveryFaultDurableBefore, recoveryFaultCacheBefore;
    private float recoveryFaultHealthBefore;
    private long recoveryFaultWritesBefore, recoveryFaultRestoresBefore;
    private RecoveryFaultEvidence recoveryFaultEvidence;
    private readonly HashSet<Guid> recoveryFaultHostNonces = new HashSet<Guid>();

    [Serializable]
    private sealed class RecoveryFaultEvidence
    {
        public string status, role, scope, fault, outcome, boundary, error, recoveryError;
        public string participant, process, nonce, durableBeforeSha256, durableAfterSha256;
        public bool nativeUnityExecution, controlledSetup, samePlayer, secondFloorBeforeFault;
        public bool boundaryReached, nativeMutationObserved, managedStable, immediateInputProtected;
        public bool immediateDamageProtected, receiptFailed, journalRetained, inventoryQuarantined;
        public bool recoveryRequired, recoveryApplied, duplicateInert, saveErrorObserved;
        public bool durableUnchangedOnFailure, cacheUnchangedOnFailure, retryPersisted, playable;
        public int pid, playerId, slot, floor, faultsInjected, inventoryCalls, completionCalls, healthCallbacks;
        public int journalCommits, hostNonces, duplicateChecks, writesDuringFailure, writesAfterRetry;
        public uint epoch;
    }

    private void InstallRecoveryFaultProbe(Harmony observation)
    {
        if (String.IsNullOrEmpty(RecoveryFaultMode)) return;
        Type product = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        observation.Patch(AccessTools.Method(product, "HandleRecoveryHandshake"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryFaultHandshake"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryFaultHandshakeReturn"));
        observation.Patch(AccessTools.Method(product, "ApplyClientRecoveryCompletion"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryFaultCompletionNative"));
        observation.Patch(AccessTools.Method(typeof(GunInventory), "DestroyAllGuns"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryFaultInventoryReturn"));
        observation.Patch(AccessTools.Method(typeof(PlayerController), "ClearInputOverride", new Type[] { typeof(string) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryFaultInputReturn"));
        Log("RECOVERY-FAULT native observers installed mode=" + RecoveryFaultMode);
    }

    public static void ObserveRecoveryFaultCompletionNative()
    {
        RealPlayProbe p = instance;
        if (p != null && p.recoveryFaultActive && p.role == "B") p.recoveryFaultCompletionCalls++;
    }

    public static void ObserveRecoveryFaultInventoryReturn(GunInventory __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.recoveryFaultActive || p.role != "B" || p.recoveryFaultOwner == null
            || !ReferenceEquals(__instance, p.recoveryFaultOwner.inventory)
            || !p.Field<bool>("clientJournalRestoreActive")) return;
        p.recoveryFaultInventoryCalls++;
        if (p.RecoveryFaultMode != "InventoryAfterDestroy" || p.recoveryFaultInjected) return;
        p.recoveryFaultBoundary = true;
        p.recoveryFaultMutation = __instance.AllGuns.Count == 0;
        p.recoveryFaultInjected = true;
        throw new InvalidOperationException("ETGM_PROBE_EXPECTED_INVENTORY_AFTER_DESTROY");
    }

    public static void ObserveRecoveryFaultInputReturn(PlayerController __instance, string __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.recoveryFaultActive || p.role != "B" || p.RecoveryFaultMode != "InputRelease"
            || p.recoveryFaultInjected || !ReferenceEquals(__instance, p.recoveryFaultOwner)
            || __0 != "etgm-reconnect" || !p.Field<bool>("clientRecoveryCompletionActive")) return;
        p.recoveryFaultBoundary = true;
        p.recoveryFaultMutation = !__instance.IsInputOverridden;
        p.recoveryFaultInjected = true;
        throw new InvalidOperationException("ETGM_PROBE_EXPECTED_INPUT_RELEASE");
    }

    private void ObserveRecoveryFaultHealth(float value, float maximum)
    {
        if (!recoveryFaultActive || RecoveryFaultMode != "HealthCallback"
            || !Field<bool>("clientRecoveryCompletionActive")) return;
        recoveryFaultCallbacks++;
        if (recoveryFaultInjected) return;
        recoveryFaultBoundary = true;
        recoveryFaultMutation = !recoveryFaultOwner.healthHaver.GetCurrentHealth().Equals(recoveryFaultHealthBefore);
        recoveryFaultInjected = true;
        throw new InvalidOperationException("ETGM_PROBE_EXPECTED_HEALTH_CALLBACK");
    }

    public static void ObserveRecoveryFaultHandshake(object[] __args)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.recoveryFaultActive) return;
        try
        {
            byte[] packet = (byte[])__args[0];
            int offset = (int)AccessTools.Field(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                "RecoveryHandshakeNonceOffset").GetValue(null);
            if (packet == null || packet.Length != offset + 16) return;
            byte[] bytes = new byte[16];
            Array.Copy(packet, offset, bytes, 0, bytes.Length);
            Guid nonce = new Guid(bytes);
            if (p.role == "A" && packet[6] == 1 && p.recoveryFaultHostNonces.Add(nonce))
            {
                object vitals = p.Field<IDictionary>("playerVitals")[(int)packet[5]];
                if (vitals == null) throw new InvalidOperationException("Missing authoritative client vitals.");
                uint sequence = Member<uint>(vitals, "sequence") + 1;
                if (sequence == 0) sequence = 1;
                float before = Member<float>(vitals, "health");
                float health = before > 1f ? 1f : Mathf.Min(2f, Member<float>(vitals, "maximum"));
                if (health <= 0f || health.Equals(before))
                    throw new InvalidOperationException("Controlled health must change the native value.");
                RecoveryProbeSet(vitals, "sequence", sequence);
                RecoveryProbeSet(vitals, "health", health);
                RecoveryProbeSet(vitals, "armor", 0f);
                RecoveryProbeSet(vitals, "flags", (byte)0);
            }
            if (p.role != "B" || packet[6] != 2 || p.recoveryFaultAck != null) return;
            p.recoveryFaultAck = (byte[])packet.Clone();
            p.recoveryFaultAckSource = __args[1];
            p.recoveryFaultManagedBefore = p.RecoveryProbeManagedStamp();
            p.recoveryFaultEvidence.nonce = nonce.ToString("N");
        }
        catch (Exception error) { p.recoveryFaultHookError = error.ToString(); }
    }

    public static void ObserveRecoveryFaultHandshakeReturn()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.recoveryFaultActive || p.role != "B" || p.recoveryFaultObserved
            || p.recoveryFaultAck == null) return;
        try { p.ObserveRecoveryFaultState(); }
        catch (Exception error) { p.recoveryFaultHookError = error.ToString(); }
    }

    private static bool RecoveryFaultBytesSame(byte[] left, byte[] right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left == null || right == null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
        return true;
    }

    private static string RecoveryFaultHash(byte[] bytes)
    {
        using (SHA256 hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
    }

    private void ObserveRecoveryFaultState()
    {
        RecoveryFaultEvidence e = recoveryFaultEvidence;
        PlayerController owner = recoveryFaultOwner;
        e.samePlayer = ReferenceEquals(owner, GameManager.Instance.PrimaryPlayer);
        e.boundaryReached = recoveryFaultBoundary;
        e.nativeMutationObserved = recoveryFaultMutation;
        e.managedStable = recoveryFaultManagedBefore == RecoveryProbeManagedStamp();
        e.immediateInputProtected = owner.IsInputOverridden;
        e.immediateDamageProtected = owner.healthHaver.PreventAllDamage;
        e.recoveryRequired = Field<bool>("clientRecoveryRequired");
        e.recoveryApplied = Field<bool>("clientRecoveryApplied");
        e.recoveryError = Field<string>("recoveryError");
        e.journalRetained = ReferenceEquals(Field<object>("pendingClientJournal"), recoveryFaultJournal);
        e.inventoryQuarantined = Field<IList>("recoveryInventoryQuarantine").Contains(owner);
        IDictionary receipts = Field<IDictionary>(RecoveryFaultMode == "InventoryAfterDestroy"
            ? "clientJournalRestores" : "clientRecoveryCompletions");
        object receipt = receipts[owner];
        e.receiptFailed = receipt != null && Member<bool>(receipt, "started")
            && Member<bool>(receipt, "failed") && !Member<bool>(receipt, "completed");
        e.playable = !owner.IsInputOverridden && !Field<bool>("localDowned") && !e.recoveryRequired;
        e.journalCommits = (int)(Field<long>("clientRecoveryRestores") - recoveryFaultRestoresBefore);
        if (RecoveryFaultMode == "Persistence")
        {
            e.boundaryReached = e.saveErrorObserved = e.recoveryError != null
                && e.recoveryError.StartsWith("Cannot save client state: ", StringComparison.Ordinal);
            e.durableUnchangedOnFailure = RecoveryFaultBytesSame(recoveryFaultDurableBefore,
                File.ReadAllBytes(Field<string>("clientRecoveryPath")));
            e.cacheUnchangedOnFailure = RecoveryFaultBytesSame(recoveryFaultCacheBefore,
                Field<byte[]>("lastClientJournalBytes"));
            e.writesDuringFailure = (int)(Field<long>("clientRecoveryWrites") - recoveryFaultWritesBefore);
            recoveryFaultInjected = e.saveErrorObserved;
        }
        e.faultsInjected = recoveryFaultInjected ? 1 : 0;
        e.inventoryCalls = recoveryFaultInventoryCalls;
        e.completionCalls = recoveryFaultCompletionCalls;
        e.healthCallbacks = recoveryFaultCallbacks;
        recoveryFaultObserved = true;
        WriteRecoveryFaultEvidence("OBSERVED");
    }

    private void WriteRecoveryFaultEvidence(string status)
    {
        recoveryFaultEvidence.status = status;
        recoveryFaultEvidence.error = recoveryFaultHookError;
        File.WriteAllText(Path.Combine(output, "recovery-fault.json"), JsonUtility.ToJson(recoveryFaultEvidence, true));
    }

    private IEnumerator RecoveryFaultChecks(int floor)
    {
        Log("RECOVERY-FAULT controlled native failure after ordinary floor checks; NOT restart acceptance");
        recoveryFaultActive = true;
        recoveryFaultOwner = GameManager.Instance.PrimaryPlayer;
        recoveryFaultEvidence = new RecoveryFaultEvidence {
            role = role, scope = "controlled-native-failure-after-floor-continuation", fault = RecoveryFaultMode,
            nativeUnityExecution = true, controlledSetup = true, samePlayer = true,
            secondFloorBeforeFault = floor >= 2, floor = floor, epoch = Field<uint>("sessionEpoch"),
            slot = Field<byte>("mySlot"), participant = Field<Guid>("participantId").ToString("N"),
            process = Field<Guid>("connectionProcessId").ToString("N"),
            pid = System.Diagnostics.Process.GetCurrentProcess().Id, playerId = recoveryFaultOwner.GetInstanceID()
        };
        yield return Barrier("recovery-fault-ready");
        if (role == "B")
        {
            PlayerController owner = recoveryFaultOwner;
            Check(!owner.IsInputOverridden && owner.inventory.AllGuns.Count > 0,
                "RECOVERY-FAULT starts from playable native inventory");
            string originalInventory = RecoveryProbeInventoryStamp(owner);
            recoveryFaultRestoresBefore = Field<long>("clientRecoveryRestores");
            Check((bool)Call("PersistClientRecovery"), "RECOVERY-FAULT initial durable journal");
            string path = Field<string>("clientRecoveryPath");
            recoveryFaultDurableBefore = File.ReadAllBytes(path);
            File.WriteAllBytes(Path.Combine(output, "recovery-fault-durable-before.bin"), recoveryFaultDurableBefore);
            recoveryFaultEvidence.durableBeforeSha256 = RecoveryFaultHash(recoveryFaultDurableBefore);
            recoveryFaultJournal = Call("DecodeClientJournal", (byte[])Call("EncodeClientJournal", Call("CaptureClientJournal")));
            Call("PrepareClientRecovery", Field<object>("manualPeer"));
            RecoveryProbeSetField("pendingClientJournal", recoveryFaultJournal);
            RecoveryProbeSetField("clientRecoveryRequired", true);
            RecoveryProbeSetField("clientRecoveryApplied", false);
            RecoveryProbeSetField("recoveryHandshakeTimer", 0f);
            Call("ProtectForRecovery");
            byte[] cache = Field<byte[]>("lastClientJournalBytes");
            recoveryFaultCacheBefore = cache == null ? null : (byte[])cache.Clone();
            recoveryFaultManagedBefore = RecoveryProbeManagedStamp();
            recoveryFaultHealthBefore = owner.healthHaver.GetCurrentHealth();
            recoveryFaultWritesBefore = Field<long>("clientRecoveryWrites");
            FileStream locked = null;
            owner.healthHaver.OnHealthChanged += ObserveRecoveryFaultHealth;
            try
            {
                if (RecoveryFaultMode == "Persistence")
                    locked = new FileStream(path + ".tmp", FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                Call("TickClientRecovery", 0.01f);
                if (RecoveryFaultMode == "InventoryAfterDestroy") ObserveRecoveryFaultState();
                else yield return Wait("native recovery fault return", delegate { return recoveryFaultObserved; }, 30f);
                Check(recoveryFaultHookError == null, "RECOVERY-FAULT hooks: " + recoveryFaultHookError);
                RecoveryFaultEvidence e = recoveryFaultEvidence;
                Check(e.samePlayer && e.boundaryReached && e.faultsInjected == 1 && e.inventoryCalls == 1,
                    "RECOVERY-FAULT exact native boundary executed once");
                if (RecoveryFaultMode == "Persistence")
                {
                    e.boundary = "WriteRecoveryFile-exclusive-native-file-lock";
                    e.outcome = "playable-save-error-retry";
                    Check(e.saveErrorObserved && e.durableUnchangedOnFailure && e.cacheUnchangedOnFailure
                        && e.writesDuringFailure == 0 && e.journalCommits == 1 && e.completionCalls == 1
                        && e.playable && !e.journalRetained && !e.receiptFailed,
                        "RECOVERY-FAULT failed write preserves durable bytes and reports the error");
                    locked.Dispose(); locked = null;
                    bool persisted = (bool)Call("PersistClientRecovery");
                    byte[] after = File.ReadAllBytes(path);
                    byte[] payload = (byte[])Call("ReadRecoveryFile", path, (byte)2);
                    object reloaded = payload == null ? null : Call("DecodeClientJournal", payload);
                    e.retryPersisted = persisted && String.IsNullOrEmpty(Field<string>("recoveryError"))
                        && reloaded != null && Member<Guid>(reloaded, "identity") == Field<Guid>("participantId")
                        && Member<uint>(reloaded, "epoch") == Field<uint>("sessionEpoch")
                        && !RecoveryFaultBytesSame(recoveryFaultDurableBefore, after)
                        && RecoveryFaultBytesSame(payload, Field<byte[]>("lastClientJournalBytes"));
                    e.writesAfterRetry = (int)(Field<long>("clientRecoveryWrites") - recoveryFaultWritesBefore);
                    e.durableAfterSha256 = RecoveryFaultHash(after);
                    File.WriteAllBytes(Path.Combine(output, "recovery-fault-durable-after.bin"), after);
                    Check(e.retryPersisted && e.writesAfterRetry == 1
                        && originalInventory == RecoveryProbeInventoryStamp(owner),
                        "RECOVERY-FAULT unlocked retry persists exactly once without another inventory restore");
                }
                else
                {
                    e.boundary = RecoveryFaultMode == "InputRelease" ? "PlayerController.ClearInputOverride-postfix"
                        : RecoveryFaultMode == "HealthCallback" ? "HealthHaver.OnHealthChanged-after-native-health-write"
                        : "GunInventory.DestroyAllGuns-postfix";
                    e.outcome = "blocked-native-partial-failure";
                    WriteRecoveryFaultEvidence("OBSERVED");
                    Check(e.nativeMutationObserved && e.managedStable && e.receiptFailed && e.journalRetained
                        && e.recoveryRequired && e.immediateInputProtected && e.immediateDamageProtected
                        && !e.playable && !Field<bool>("applyingRecovery"),
                        "RECOVERY-FAULT native partial failure retains immediate protection and staged managed state");
                    Check(RecoveryFaultMode == "InventoryAfterDestroy"
                        ? !e.recoveryApplied && e.inventoryQuarantined && e.journalCommits == 0 && e.completionCalls == 0
                        : e.recoveryApplied && !e.inventoryQuarantined && e.journalCommits == 1 && e.completionCalls == 1,
                        "RECOVERY-FAULT journal and terminal quarantine boundaries remain distinct");
                }
                string managed = RecoveryProbeManagedStamp(), inventory = RecoveryProbeInventoryStamp(owner);
                float health = owner.healthHaver.GetCurrentHealth();
                int nativeCalls = recoveryFaultCompletionCalls, inventoryCalls = recoveryFaultInventoryCalls;
                for (int i = 0; i < 3; i++)
                {
                    if (recoveryFaultAck != null)
                        Call("HandleRecoveryHandshake", (byte[])recoveryFaultAck.Clone(), recoveryFaultAckSource);
                    Call("TickClientRecovery", 0.01f);
                    e.duplicateChecks++;
                }
                e.duplicateInert = managed == RecoveryProbeManagedStamp()
                    && inventory == RecoveryProbeInventoryStamp(owner) && health.Equals(owner.healthHaver.GetCurrentHealth())
                    && nativeCalls == recoveryFaultCompletionCalls && inventoryCalls == recoveryFaultInventoryCalls;
                Check(e.duplicateInert && e.duplicateChecks == 3,
                    "RECOVERY-FAULT retry does not replay the partial native mutation");
                CaptureProbeScreenshot(Path.Combine(output, "recovery-fault.png"));
                WriteRecoveryFaultEvidence("PASS");
            }
            finally
            {
                owner.healthHaver.OnHealthChanged -= ObserveRecoveryFaultHealth;
                if (locked != null) locked.Dispose();
            }
        }
        yield return Barrier("recovery-fault-complete");
        if (role == "A")
        {
            recoveryFaultEvidence.hostNonces = recoveryFaultHostNonces.Count;
            foreach (Guid nonce in recoveryFaultHostNonces) recoveryFaultEvidence.nonce = nonce.ToString("N");
            recoveryFaultEvidence.samePlayer = ReferenceEquals(recoveryFaultOwner, GameManager.Instance.PrimaryPlayer);
            Check(recoveryFaultHookError == null && recoveryFaultEvidence.samePlayer
                && recoveryFaultHostNonces.Count == (RecoveryFaultMode == "InventoryAfterDestroy" ? 0 : 1),
                "RECOVERY-FAULT host observes the corresponding physical handshake");
            WriteRecoveryFaultEvidence("PASS");
        }
        recoveryFaultActive = false;
    }
}
