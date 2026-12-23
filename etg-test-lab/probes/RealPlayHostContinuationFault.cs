// Uses a real durable checkpoint, with one explicit post-native fault. Not a process restart.
using System;
using System.Collections;
using System.IO;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool HostContinuationFault { get { return Arg("-etgm-host-continuation-fault") == "true"; } }
    private bool hostFaultActive, hostFaultInjected;
    private int hostFaultInventoryCalls, hostFaultContextCalls;
    private PlayerController hostFaultOwner;

    [Serializable]
    private sealed class HostContinuationFaultEvidence
    {
        public string status, role, scope, boundary, participant, process, checkpoint, checkpointSha256, recoveryError;
        public int pid, playerId, slot, floor, inventoryCallsAtFailure, inventoryCalls, contextCalls, duplicateChecks, restores;
        public uint epoch;
        public bool nativeUnityExecution, controlledSetup, samePlayer, secondFloorBeforeFault, checkpointFromDisk;
        public bool nativeBoundaryReached, nativeInventoryChanged, immediateInputProtected, immediateDamageProtected;
        public bool receiptFailed, checkpointRetained, pending, prepared, duplicateInert, durableUnchanged;
    }

    private void InstallHostContinuationFaultProbe(Harmony observation)
    {
        if (!HostContinuationFault) return;
        observation.Patch(AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin), "ApplyCheckpointNativeContext"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostFaultContext"));
        observation.Patch(AccessTools.Method(typeof(GunInventory), "DestroyAllGuns"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostFaultInventory"));
    }

    public static void ObserveHostFaultInventory(GunInventory __instance)
    {
        RealPlayProbe p = instance;
        if (p != null && p.hostFaultActive && p.role == "A" && p.hostFaultOwner != null
            && ReferenceEquals(__instance, p.hostFaultOwner.inventory))
            p.hostFaultInventoryCalls++;
    }

    public static void ObserveHostFaultContext()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.hostFaultActive || p.role != "A") return;
        p.hostFaultContextCalls++;
        if (p.hostFaultInjected) return;
        p.hostFaultInjected = true;
        throw new InvalidOperationException("ETGM_PROBE_EXPECTED_HOST_NATIVE_CONTEXT");
    }

    private void WriteHostFaultEvidence(HostContinuationFaultEvidence evidence, string status)
    {
        evidence.status = status;
        File.WriteAllText(Path.Combine(output, "host-continuation-fault.json"), JsonUtility.ToJson(evidence, true));
    }

    private IEnumerator HostContinuationFaultChecks(int floor)
    {
        Log("HOST-CONTINUATION-FAULT controlled same-process native checkpoint failure; NOT process restart");
        hostFaultOwner = GameManager.Instance.PrimaryPlayer;
        HostContinuationFaultEvidence e = new HostContinuationFaultEvidence {
            role = role, scope = "controlled-native-host-checkpoint-failure-after-floor-continuation",
            boundary = "ApplyCheckpointNativeContext-postfix", participant = Field<Guid>("participantId").ToString("N"),
            process = Field<Guid>("connectionProcessId").ToString("N"),
            pid = System.Diagnostics.Process.GetCurrentProcess().Id, playerId = hostFaultOwner.GetInstanceID(),
            slot = Field<byte>("mySlot"), floor = floor, epoch = Field<uint>("sessionEpoch"),
            nativeUnityExecution = true, controlledSetup = true, secondFloorBeforeFault = floor >= 2
        };
        yield return Barrier("host-continuation-fault-ready");
        if (role == "A")
        {
            yield return Wait("real durable host checkpoint for current floor", delegate {
                object checkpoint = Field<object>("availableHostCheckpoint");
                return checkpoint != null && Member<int>(Member<object>(checkpoint, "floor"), "generation") == floor
                    && Member<uint>(checkpoint, "epoch") == e.epoch && Member<uint>(checkpoint, "layout") != 0
                    && File.Exists(Field<string>("hostCheckpointPath"));
            }, 30f);
            string path = Field<string>("hostCheckpointPath");
            byte[] durable = File.ReadAllBytes(path);
            object checkpointFromDisk = Call("DecodeHostCheckpoint", (byte[])Call("ReadRecoveryFile", path, (byte)1));
            e.checkpoint = Member<Guid>(checkpointFromDisk, "id").ToString("N");
            e.checkpointFromDisk = Member<Guid>(checkpointFromDisk, "host") == Field<Guid>("participantId")
                && Member<uint>(checkpointFromDisk, "epoch") == e.epoch
                && Member<int>(Member<object>(checkpointFromDisk, "floor"), "generation") == floor;
            e.checkpointSha256 = RecoveryFaultHash(durable);
            File.WriteAllBytes(Path.Combine(output, "host-continuation-fault-checkpoint.bin"), durable);
            Check(e.checkpointFromDisk && !hostFaultOwner.IsInputOverridden,
                "HOST-CONTINUATION-FAULT starts playable with an actual durable native checkpoint");
            Gun oldGun = hostFaultOwner.CurrentGun;
            long restores = Field<long>("hostContinuationRestores");
            RecoveryProbeSetField("continuingHostCheckpoint", checkpointFromDisk);
            RecoveryProbeSetField("hostContinuationPending", true);
            RecoveryProbeSetField("hostContinuationPrepared", false);
            hostFaultActive = true;
            Call("TickHostContinuation");
            e.inventoryCallsAtFailure = hostFaultInventoryCalls;
            e.nativeBoundaryReached = hostFaultInjected && hostFaultContextCalls == 1;
            e.nativeInventoryChanged = !ReferenceEquals(oldGun, hostFaultOwner.CurrentGun)
                && hostFaultOwner.inventory.AllGuns.Count > 0;
            e.immediateInputProtected = hostFaultOwner.IsInputOverridden;
            e.immediateDamageProtected = hostFaultOwner.healthHaver.PreventAllDamage;
            e.recoveryError = Field<string>("hostCheckpointError");
            string inventory = RecoveryProbeInventoryStamp(hostFaultOwner);
            WriteHostFaultEvidence(e, "OBSERVED");
            for (int i = 0; i < 3; i++)
            {
                Call("TickHostContinuation");
                e.duplicateChecks++;
            }
            e.inventoryCalls = hostFaultInventoryCalls;
            e.contextCalls = hostFaultContextCalls;
            e.restores = (int)(Field<long>("hostContinuationRestores") - restores);
            e.samePlayer = ReferenceEquals(hostFaultOwner, GameManager.Instance.PrimaryPlayer);
            e.pending = Field<bool>("hostContinuationPending");
            e.prepared = Field<bool>("hostContinuationPrepared");
            e.checkpointRetained = ReferenceEquals(Field<object>("continuingHostCheckpoint"), checkpointFromDisk);
            System.Reflection.FieldInfo receiptsField = AccessTools.Field(mod.GetType(), "checkpointNativeRestores");
            IDictionary receipts = receiptsField == null ? null : (IDictionary)receiptsField.GetValue(mod);
            object receipt = receipts == null ? null : receipts[hostFaultOwner];
            e.receiptFailed = receipt != null && Member<bool>(receipt, "started")
                && Member<bool>(receipt, "failed") && !Member<bool>(receipt, "completed");
            e.duplicateInert = e.inventoryCalls == 1 && e.contextCalls == 1 && e.restores == 0
                && inventory == RecoveryProbeInventoryStamp(hostFaultOwner);
            e.durableUnchanged = RecoveryFaultBytesSame(durable, File.ReadAllBytes(path));
            WriteHostFaultEvidence(e, "OBSERVED");
            Check(e.nativeBoundaryReached && e.nativeInventoryChanged && e.inventoryCallsAtFailure == 1
                && e.recoveryError != null && e.recoveryError.Contains("ETGM_PROBE_EXPECTED_HOST_NATIVE_CONTEXT"),
                "HOST-CONTINUATION-FAULT executed real inventory and native context before the injected failure");
            Check(e.samePlayer && e.immediateInputProtected && e.immediateDamageProtected
                && e.receiptFailed && e.checkpointRetained && e.pending && !e.prepared
                && e.duplicateInert && e.durableUnchanged && e.duplicateChecks == 3,
                "HOST-CONTINUATION-FAULT failed native checkpoint attempt cannot replay or publish");
            CaptureProbeScreenshot(Path.Combine(output, "host-continuation-fault.png"));
            WriteHostFaultEvidence(e, "PASS");
        }
        yield return Barrier("host-continuation-fault-complete");
        if (role == "B")
        {
            e.samePlayer = ReferenceEquals(hostFaultOwner, GameManager.Instance.PrimaryPlayer);
            Check(e.samePlayer, "HOST-CONTINUATION-FAULT client observer keeps its native owner");
            WriteHostFaultEvidence(e, "PASS");
        }
        hostFaultActive = false;
    }
}
