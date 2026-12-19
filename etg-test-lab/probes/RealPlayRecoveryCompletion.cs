// Controlled recovery entry on an existing native player, not a process restart.
// Journal capture/codec/restore, transport, health callbacks and completion are product/native.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool recoveryProbeActive, recoveryProbeDropped, recoveryProbeNested, recoveryProbeOldReplay;
    private bool recoveryProbeCallbackStable = true, recoveryProbeOldRejected = true;
    private int recoveryProbeCycle, recoveryProbeRestores, recoveryProbeInventory, recoveryProbeCallbacks;
    private int recoveryProbeReentries, recoveryProbeReplies, recoveryProbeOldChecks;
    private string recoveryProbeHookError;
    private byte[] recoveryProbeAck, recoveryProbePreviousAck;
    private object recoveryProbeAckSource, recoveryProbeJournal;
    private readonly List<Guid> recoveryProbeNonces = new List<Guid>();
    private readonly HashSet<Guid> recoveryProbeHostNonces = new HashSet<Guid>();
    private static readonly string[] RecoveryProbeManagedFields = new string[] {
        "clientRecoveryRequired", "clientRecoveryApplied", "clientRecoveryCompletedEpoch",
        "nextHitSequence", "nextDropId", "localRescueSequence", "nextPlayerShotId",
        "nextPlayerMeshId", "localDowned" };

    [Serializable]
    private sealed class RecoveryCompletionEvidence
    {
        public string status, role, scope, error, inventoryObservation;
        public bool nativeUnityExecution, controlledSetup, samePlayer;
        public int cycles, inventoryRestores, journalRestores, healthCallbacks, reentries, oldAckChecks;
        public string[] nonces;
    }

    private void InstallRecoveryCompletionProbe(Harmony observation)
    {
        if (Arg("-etgm-recovery-completion") != "true") return;
        Type product = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        foreach (string name in RecoveryProbeManagedFields)
            if (AccessTools.Field(product, name) == null && (AccessTools.Property(product, name) == null || AccessTools.Property(product, name).GetGetMethod(true) == null)) throw new MissingFieldException(product.FullName, name);
        Log("RECOVERY startup handshake-observer");
        observation.Patch(AccessTools.Method(product, "HandleRecoveryHandshake"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryCompletionHandshake"));
        Log("RECOVERY startup journal-observer");
        observation.Patch(AccessTools.Method(product, "RestoreClientJournal"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryCompletionJournal"));
        Log("RECOVERY startup inventory-observer");
        observation.Patch(AccessTools.Method(typeof(GunInventory), "DestroyAllGuns"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryCompletionInventory"));
        Log("RECOVERY startup observers-installed");
    }

    public static void ObserveRecoveryCompletionJournal()
    {
        RealPlayProbe p = instance;
        if (p != null && p.recoveryProbeActive && p.role == "B") p.recoveryProbeRestores++;
    }

    public static void ObserveRecoveryCompletionInventory(GunInventory __instance)
    {
        RealPlayProbe p = instance;
        if (p != null && p.mod != null && p.recoveryProbeActive && p.role == "B"
            && p.Field<bool>("clientJournalRestoreActive") && GameManager.HasInstance
            && GameManager.Instance.PrimaryPlayer != null
            && ReferenceEquals(__instance, GameManager.Instance.PrimaryPlayer.inventory))
            p.recoveryProbeInventory++;
    }

    private static void RecoveryProbeSet(object owner, string name, object value)
    {
        FieldInfo field = AccessTools.Field(owner.GetType(), name);
        if (field == null) throw new MissingFieldException(owner.GetType().FullName, name);
        field.SetValue(owner, value);
    }

    private void RecoveryProbeSetField(string name, object value)
    {
        if (name == "pendingClientJournal" || name == "clientRecoveryRequired")
        {
            object gate = AccessTools.Field(mod.GetType(), "clientRecoveryGate").GetValue(mod);
            bool journal = name == "pendingClientJournal";
            string method = journal ? "StageJournal" : ((bool)value ? "RequireJournalRecovery" : "ClearRequirement");
            AccessTools.Method(gate.GetType(), method).Invoke(gate, journal ? new object[] { value } : null);
            return;
        }
        RecoveryProbeSet(mod, name, value);
    }

    public static bool ObserveRecoveryCompletionHandshake(object[] __args)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.recoveryProbeActive || p.recoveryProbeNested || p.recoveryProbeOldReplay) return true;
        try
        {
            byte[] packet = (byte[])__args[0];
            Type product = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
            int offset = (int)AccessTools.Field(product, "RecoveryHandshakeNonceOffset").GetValue(null);
            if (packet == null || packet.Length != offset + 16) return true;
            byte[] nonceBytes = new byte[16];
            Array.Copy(packet, offset, nonceBytes, 0, 16);
            Guid nonce = new Guid(nonceBytes);
            if (p.role == "A" && packet[6] == 1 && p.recoveryProbeHostNonces.Add(nonce))
            {
                // Controlled authoritative health forces the real terminal health callback path.
                IDictionary records = p.Field<IDictionary>("playerVitals");
                object vitals = records[(int)packet[5]];
                if (vitals == null) throw new InvalidOperationException("Host has no client vitals record.");
                uint sequence = Member<uint>(vitals, "sequence") + 1;
                if (sequence == 0) sequence = 1;
                RecoveryProbeSet(vitals, "sequence", sequence);
                RecoveryProbeSet(vitals, "health", Mathf.Min(2f, Member<float>(vitals, "maximum")));
                RecoveryProbeSet(vitals, "armor", 0f);
                RecoveryProbeSet(vitals, "flags", (byte)0);
                p.Log("RECOVERY controlled host health cycle=" + p.recoveryProbeCycle + " nonce=" + nonce
                    + " sequence=" + sequence);
            }
            if (p.role != "B" || packet[6] != 2) return true;
            if (p.recoveryProbeNonces.Count < p.recoveryProbeCycle) p.recoveryProbeNonces.Add(nonce);
            else if (p.recoveryProbeNonces[p.recoveryProbeCycle - 1] != nonce)
                throw new InvalidOperationException("Retry changed its recovery attempt nonce.");
            if (p.recoveryProbePreviousAck != null && p.recoveryProbeOldChecks == 0)
            {
                string before = p.RecoveryProbeManagedStamp();
                int callbacks = p.recoveryProbeCallbacks;
                p.recoveryProbeOldReplay = true;
                try { p.Call("HandleRecoveryHandshake", (byte[])p.recoveryProbePreviousAck.Clone(), __args[1]); }
                finally { p.recoveryProbeOldReplay = false; }
                p.recoveryProbeOldChecks++;
                p.recoveryProbeOldRejected &= before == p.RecoveryProbeManagedStamp()
                    && callbacks == p.recoveryProbeCallbacks && p.Field<bool>("clientRecoveryRequired");
            }
            p.recoveryProbeAck = (byte[])packet.Clone();
            p.recoveryProbeAckSource = __args[1];
            if (!p.recoveryProbeDropped)
            {
                p.recoveryProbeDropped = true;
                p.Log("RECOVERY drop first real acknowledgement cycle=" + p.recoveryProbeCycle + " nonce=" + nonce);
                return false;
            }
            p.recoveryProbeReplies++;
        }
        catch (Exception error) { p.recoveryProbeHookError = error.ToString(); }
        return true;
    }

    private string RecoveryProbeManagedStamp()
    {
        List<string> values = new List<string>();
        foreach (string name in RecoveryProbeManagedFields)
            values.Add(name + "=" + Field<object>(name));
        object vitals = Field<object>("localVitals");
        foreach (FieldInfo field in vitals.GetType().GetFields(Hidden))
            values.Add("vitals." + field.Name + "=" + Convert.ToString(field.GetValue(vitals), CultureInfo.InvariantCulture));
        values.Sort(StringComparer.Ordinal);
        return String.Join("|", values.ToArray());
    }

    private void ObserveRecoveryNativeHealth(float value, float maximum)
    {
        if (!recoveryProbeActive || !Field<bool>("clientRecoveryCompletionActive") || recoveryProbeNested) return;
        recoveryProbeCallbacks++;
        recoveryProbeCallbackStable &= Field<bool>("clientRecoveryRequired") && Field<bool>("clientRecoveryApplied")
            && ReferenceEquals(Field<object>("pendingClientJournal"), recoveryProbeJournal)
            && Field<uint>("clientRecoveryCompletedEpoch") == 0
            && Field<IDictionary>("clientJournalRestores").Count == 1
            && Field<IDictionary>("clientRecoveryCompletions").Count == 1;
        string before = RecoveryProbeManagedStamp();
        recoveryProbeNested = true;
        try
        {
            Call("HandleRecoveryHandshake", (byte[])recoveryProbeAck.Clone(), recoveryProbeAckSource);
            Call("TickClientRecovery", 0.01f);
            recoveryProbeReentries++;
            recoveryProbeCallbackStable &= before == RecoveryProbeManagedStamp();
        }
        catch (Exception error) { recoveryProbeHookError = error.ToString(); }
        finally { recoveryProbeNested = false; }
    }

    private static string RecoveryProbeInventoryStamp(PlayerController player)
    {
        List<string> values = new List<string>();
        foreach (Gun gun in player.inventory.AllGuns)
            values.Add("gun:" + gun.PickupObjectId + ":" + gun.CurrentAmmo);
        foreach (PassiveItem item in player.passiveItems) values.Add("passive:" + item.PickupObjectId);
        foreach (PlayerItem item in player.activeItems) values.Add("active:" + item.PickupObjectId);
        values.Sort(StringComparer.Ordinal);
        return player.carriedConsumables.Currency + ":" + player.carriedConsumables.KeyBullets + ":"
            + player.Blanks + "|" + String.Join("|", values.ToArray());
    }

    private IEnumerator RecoveryCompletionChecks()
    {
        Log("RECOVERY controlled same-player journal entry; NOT disconnect/process-restart acceptance");
        PlayerController owner = GameManager.Instance.PrimaryPlayer;
        long restoredBefore = Field<long>("clientRecoveryRestores");
        for (int cycle = 1; cycle <= 2; cycle++)
        {
            recoveryProbeCycle = cycle;
            recoveryProbeActive = true;
            recoveryProbeDropped = false;
            int inventoryBefore = recoveryProbeInventory, journalBefore = recoveryProbeRestores;
            int callbacksBefore = recoveryProbeCallbacks, repliesBefore = recoveryProbeReplies;
            yield return Barrier("recovery-cycle" + cycle + "-ready");
            if (role == "B")
            {
                string inventory = RecoveryProbeInventoryStamp(owner);
                object captured = Call("CaptureClientJournal");
                byte[] bytes = (byte[])Call("EncodeClientJournal", captured);
                recoveryProbeJournal = Call("DecodeClientJournal", bytes);
                File.WriteAllBytes(Path.Combine(output, "recovery-cycle" + cycle + "-journal.bin"), bytes);
                Call("PrepareClientRecovery", Field<object>("manualPeer"));
                RecoveryProbeSetField("pendingClientJournal", recoveryProbeJournal);
                RecoveryProbeSetField("clientRecoveryRequired", true);
                RecoveryProbeSetField("clientRecoveryApplied", false);
                RecoveryProbeSetField("recoveryHandshakeTimer", 0f);
                Call("ProtectForRecovery");
                owner.healthHaver.OnHealthChanged += ObserveRecoveryNativeHealth;
                try
                {
                    Call("TickClientRecovery", 0.01f);
                    yield return Wait("native recovery completion cycle " + cycle, delegate {
                        return !Field<bool>("clientRecoveryRequired") && Field<object>("pendingClientJournal") == null
                            && Field<uint>("clientRecoveryCompletedEpoch") == Field<uint>("sessionEpoch");
                    }, 30f);
                    Check(recoveryProbeHookError == null, "RECOVERY observation hooks: " + recoveryProbeHookError);
                    Check(ReferenceEquals(owner, GameManager.Instance.PrimaryPlayer), "RECOVERY keeps the exact native player");
                    Check(Field<long>("clientRecoveryRestores") == restoredBefore + cycle
                        && recoveryProbeRestores == journalBefore + 1 && recoveryProbeInventory == inventoryBefore + 1,
                        "RECOVERY journal and native inventory execute exactly once per attempt");
                    Check(recoveryProbeDropped && recoveryProbeReplies > repliesBefore,
                        "RECOVERY lost real acknowledgement retries successfully");
                    Check(recoveryProbeCallbacks > callbacksBefore && recoveryProbeCallbackStable
                        && recoveryProbeReentries == recoveryProbeCallbacks,
                        "RECOVERY real health callbacks keep managed state staged and reject nested completion");
                    Check(Field<IDictionary>("clientJournalRestores").Count == 0
                        && Field<IDictionary>("clientRecoveryCompletions").Count == 0
                        && !Field<bool>("clientRecoveryInventoryPrepared")
                        && Field<object>("clientInventoryPreparation") == null,
                        "RECOVERY success retires its journal and terminal receipts");
                    Check(!owner.IsInputOverridden && !Field<bool>("localDowned"),
                        "RECOVERY native player is playable after acknowledgement");
                    Check(inventory == RecoveryProbeInventoryStamp(owner),
                        "RECOVERY actual item, ammunition and wallet contents are preserved");
                    string completed = RecoveryProbeManagedStamp();
                    Call("HandleRecoveryHandshake", (byte[])recoveryProbeAck.Clone(), recoveryProbeAckSource);
                    Check(completed == RecoveryProbeManagedStamp(), "RECOVERY duplicate completed acknowledgement is inert");
                    recoveryProbePreviousAck = (byte[])recoveryProbeAck.Clone();
                    Call("PersistClientRecovery");
                    Check(File.Exists(Field<string>("clientRecoveryPath")),
                        "RECOVERY product writes its subsequent durable journal");
                    CaptureProbeScreenshot(Path.Combine(output, "recovery-cycle" + cycle + ".png"));
                }
                finally { owner.healthHaver.OnHealthChanged -= ObserveRecoveryNativeHealth; }
            }
            yield return Barrier("recovery-cycle" + cycle + "-complete");
            recoveryProbeActive = false;
        }
        Check(recoveryProbeHookError == null, "RECOVERY final hook observations: " + recoveryProbeHookError);
        if (role == "B")
            Check(recoveryProbeNonces.Count == 2 && recoveryProbeNonces[0] != recoveryProbeNonces[1]
                && recoveryProbeOldChecks == 1 && recoveryProbeOldRejected,
                "RECOVERY second same-player journal has a new nonce and rejects the old acknowledgement");
        else Check(recoveryProbeHostNonces.Count == 2, "RECOVERY host observes two distinct real recovery attempts");
        List<string> nonces = new List<string>();
        foreach (Guid nonce in role == "B" ? (IEnumerable<Guid>)recoveryProbeNonces : recoveryProbeHostNonces)
            nonces.Add(nonce.ToString("N"));
        var evidence = new RecoveryCompletionEvidence {
            status = "PASS", role = role, scope = "controlled-same-player-journal-not-process-restart",
            nativeUnityExecution = true, controlledSetup = true, samePlayer = ReferenceEquals(owner, GameManager.Instance.PrimaryPlayer),
            cycles = 2, inventoryRestores = recoveryProbeInventory, journalRestores = recoveryProbeRestores,
            healthCallbacks = recoveryProbeCallbacks, reentries = recoveryProbeReentries, oldAckChecks = recoveryProbeOldChecks,
            nonces = nonces.ToArray(), error = recoveryProbeHookError,
            inventoryObservation = "GunInventory.DestroyAllGuns-inside-client-journal-restore"
        };
        File.WriteAllText(Path.Combine(output, "recovery-completion.json"), JsonUtility.ToJson(evidence, true));
        yield return Barrier("recovery-all-complete");
    }
}
