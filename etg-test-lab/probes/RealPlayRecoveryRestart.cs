// A new native process reads the product's existing journal and clicks the native rejoin control.
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Net;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool RecoveryRestartMode { get { return Arg("-etgm-recovery-restart") == "true"; } }
    private bool RecoveryRestarted { get { return Arg("-etgm-recovery-restarted") == "true"; } }
    private int restartJournalRestores, restartInventoryRestores;
    private bool restartJournalLoaded, restartMenuClicked;

    [Serializable]
    private sealed class RecoveryRestartState
    {
        public string status, role, scope, participant, process, inventory, journalPath, endpoint;
        public int pid, slot, floor;
        public uint epoch;
    }

    [Serializable]
    private sealed class RecoveryRestartEvidence
    {
        public string status, role, scope, participant, oldProcess, newProcess, oldEndpoint, newEndpoint;
        public string connectionSource;
        public bool nativeUnityExecution, offlineObserved, journalLoaded, nativeMenuClicked;
        public bool inventoryPreserved, playable, receiptsRetired;
        public bool connectionContentVerified, connectionRecoveryRequired, connectionHostResumeRequired;
        public int oldPid, newPid, slot, floor, journalRestores, inventoryRestores;
        public int oldConnectionHandle, newConnectionHandle;
        public float connectionLastRx, connectionTimeout;
        public uint epoch;
    }

    private static object RecoveryRestartConnection(IDictionary connections, IDictionary retained,
        Guid participant, Guid process, int slot, int floor, string endpoint, float timeout)
    {
        if (connections == null || retained == null || participant == Guid.Empty || process == Guid.Empty
            || slot <= 0 || floor < 0 || string.IsNullOrEmpty(endpoint) || !(timeout > 0f)) return null;
        object connection = retained[participant];
        if (connection == null || Member<Guid>(connection, "participantId") != participant
            || Member<Guid>(connection, "processIdentity") != process
            || Member<int>(connection, "assignedSlot") != slot
            || !Member<bool>(connection, "contentVerified")
            || Member<bool>(connection, "recoveryRequired") || Member<bool>(connection, "hostResumeRequired"))
            return null;
        float age = Member<float>(connection, "lastRx");
        PeerHandle handle = Member<PeerHandle>(connection, "handle");
        // Presentation peers are separate objects and do not own admission or floor readiness.
        if (!(age >= 0f && age < timeout) || !handle.IsValid || !connections.Contains(handle)
            || !ReferenceEquals(connections[handle], connection)
            || !string.Equals(handle.ToString(), endpoint, StringComparison.Ordinal)
            || (floor > 0 && Member<int>(connection, "loadedFloor") != floor)) return null;
        return connection;
    }

    private static bool RecoveryRestartConnectionExpired(IDictionary connections, IDictionary retained,
        object original, Guid participant, Guid process, int slot, PeerHandle handle, float timeout)
    {
        if (connections == null || retained == null || original == null || !handle.IsValid
            || participant == Guid.Empty || process == Guid.Empty || slot <= 0 || !(timeout > 0f)
            || connections.Contains(handle) || !ReferenceEquals(retained[participant], original)
            || Member<Guid>(original, "participantId") != participant
            || Member<Guid>(original, "processIdentity") != process
            || Member<int>(original, "assignedSlot") != slot
            || !Member<PeerHandle>(original, "handle").Equals(handle)
            || !(Member<float>(original, "lastRx") >= timeout)) return false;
        foreach (DictionaryEntry entry in connections)
            if (entry.Value != null && (Member<Guid>(entry.Value, "participantId") == participant
                || Member<int>(entry.Value, "assignedSlot") == slot)) return false;
        return true;
    }

    private void InstallRecoveryRestartProbe(Harmony observation)
    {
        if (!RecoveryRestartMode) return;
        Type product = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        foreach (string name in new string[] { "connectionProcessId", "participantId", "clientRecoveryPath",
            "availableClientJournal", "clientRecoveryRequired", "clientRecoveryRestores",
            "clientJournalRestoreActive", "clientJournalRestores", "clientRecoveryCompletions",
            "networkMenu", "menuIpTab", "networkReconnectButton" })
            if (AccessTools.Field(product, name) == null && (AccessTools.Property(product, name) == null || AccessTools.Property(product, name).GetGetMethod(true) == null)) throw new MissingFieldException(product.FullName, name);
        observation.Patch(AccessTools.Method(product, "RestoreClientJournal"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryRestartJournal"));
        observation.Patch(AccessTools.Method(typeof(GunInventory), "DestroyAllGuns"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveRecoveryRestartInventory"));
    }

    public static void ObserveRecoveryRestartJournal()
    {
        RealPlayProbe p = instance;
        if (p != null && p.RecoveryRestarted && p.role == "B") p.restartJournalRestores++;
    }

    public static void ObserveRecoveryRestartInventory(GunInventory __instance)
    {
        RealPlayProbe p = instance;
        if (p != null && p.mod != null && p.RecoveryRestarted && p.role == "B"
            && p.Field<bool>("clientJournalRestoreActive") && GameManager.HasInstance
            && GameManager.Instance.PrimaryPlayer != null
            && ReferenceEquals(__instance, GameManager.Instance.PrimaryPlayer.inventory))
            p.restartInventoryRestores++;
    }

    private string RestartBeforePath { get { return Path.Combine(Path.Combine(root, "B"), "recovery-restart-before.json"); } }
    private string RestartClientReceipt { get { return Path.Combine(Path.Combine(root, "B-restarted"), "recovery-restart.json"); } }

    private IEnumerator OpenRecoveryRestartMenu()
    {
        Check(role == "B" && Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-connect") < 0,
            "RESTART new process has no command-line auto-connect");
        RecoveryRestartState before = JsonUtility.FromJson<RecoveryRestartState>(File.ReadAllText(RestartBeforePath));
        Check(before.pid != System.Diagnostics.Process.GetCurrentProcess().Id
            && before.process != Field<Guid>("connectionProcessId").ToString("N")
            && before.participant == Field<Guid>("participantId").ToString("N"),
            "RESTART new process preserves only the participant identity");
        object loaded = Field<object>("availableClientJournal");
        Check(loaded != null && Field<string>("clientRecoveryPath") == before.journalPath,
            "RESTART product loads the same persistent journal path");
        byte[] loadedBytes = (byte[])Call("EncodeClientJournal", loaded);
        byte[] interruptedBytes = (byte[])Call("ReadRecoveryFile",
            Path.Combine(root, "recovery-interruption-journal.bin"), (byte)2);
        Check(interruptedBytes != null && Convert.ToBase64String(loadedBytes) == Convert.ToBase64String(interruptedBytes),
            "RESTART startup decodes the exact product journal frozen after termination");
        restartJournalLoaded = true;
        yield return Wait("restarted native window", delegate { return Field<bool>("windowPlacedLogged"); }, 15f);
        File.WriteAllText(Path.Combine(root, "B-restarted-selected.ok"), "native-menu");
        MainMenuFoyerController main = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        main.XboxLiveButton.DoClick();
        yield return Wait("restarted menu reveal", delegate {
            return (bool)AccessTools.Method(typeof(MainMenuFoyerController), "IsDioramaRevealed")
                .Invoke(main, new object[] { false });
        }, 15f);
        yield return new WaitForSeconds(0.3f);
        if (Field<dfPanel>("networkMenu") == null || !Field<dfPanel>("networkMenu").IsVisible)
            main.XboxLiveButton.DoClick();
        yield return Wait("restarted native transport tab", delegate {
            dfButton tab = Field<dfButton>("menuIpTab");
            return tab != null && tab.IsVisible && tab.IsEnabled;
        }, 15f);
        Field<dfButton>("menuIpTab").DoClick();
        yield return Wait("native reconnect control", delegate {
            dfButton button = Field<dfButton>("networkReconnectButton");
            return button != null && button.IsVisible && button.IsEnabled;
        }, 15f);
        CaptureProbeScreenshot(Path.Combine(output, "recovery-restart-menu.png"));
        Field<dfButton>("networkReconnectButton").DoClick();
        restartMenuClicked = true;
        yield return Wait("new process native journal recovery", delegate {
            return Field<bool>("sessionStarted") && !Field<bool>("clientRecoveryRequired")
                && Field<long>("clientRecoveryRestores") == 1
                && Field<uint>("clientRecoveryCompletedEpoch") == Field<uint>("sessionEpoch")
                && GameManager.HasInstance && !GameManager.Instance.IsFoyer
                && !GameManager.Instance.IsLoadingLevel && GameManager.Instance.PrimaryPlayer != null;
        }, 90f);
    }

    private IEnumerator RecoveryRestartChecks()
    {
        if (role == "B" && !RecoveryRestarted)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.carriedConsumables.Currency = 37;
            player.carriedConsumables.KeyBullets = 3;
            string inventory = RecoveryProbeInventoryStamp(player);
            Call("PersistClientRecovery");
            yield return Wait("product durable restart journal", delegate {
                object journal = Field<object>("availableClientJournal");
                byte[] persisted = (byte[])Call("ReadRecoveryFile", Field<string>("clientRecoveryPath"), (byte)2);
                return journal != null && File.Exists(Field<string>("clientRecoveryPath"))
                    && persisted != null
                    && Member<int>(journal, "floor") == Field<int>("myFloor")
                    && Field<long>("clientRecoveryWrites") > 0
                    && Member<int>(Member<object>(journal, "inventory"), "currency") == 37
                    && Member<int>(Member<object>(journal, "inventory"), "keys") == 3
                    && Convert.ToBase64String(persisted)
                        == Convert.ToBase64String((byte[])Call("EncodeClientJournal", journal));
            }, 15f);
            Check(inventory == RecoveryProbeInventoryStamp(player), "RESTART durable capture preserves native inventory");
            var before = new RecoveryRestartState {
                status = "READY", role = role, scope = "native-client-process-restart-same-floor",
                participant = Field<Guid>("participantId").ToString("N"),
                process = Field<Guid>("connectionProcessId").ToString("N"),
                pid = System.Diagnostics.Process.GetCurrentProcess().Id, slot = Field<byte>("mySlot"),
                floor = Field<int>("myFloor"), epoch = Field<uint>("sessionEpoch"),
                inventory = inventory, journalPath = Field<string>("clientRecoveryPath"),
                endpoint = Arg("-etgm-listen")
            };
            File.WriteAllText(RestartBeforePath, JsonUtility.ToJson(before, true));
            CaptureProbeScreenshot(Path.Combine(output, "recovery-restart-before.png"));
            yield return new WaitForSeconds(0.5f);
            File.WriteAllText(Path.Combine(output, "recovery-restart-kill-ready.ok"), "durable");
            Log("RESTART waiting for deliberate owned-process termination; no shutdown or final save");
            while (true) yield return null;
        }
        if (role == "A")
        {
            yield return Wait("client durable interruption state", delegate { return File.Exists(RestartBeforePath); }, 60f);
            RecoveryRestartState before = JsonUtility.FromJson<RecoveryRestartState>(File.ReadAllText(RestartBeforePath));
            Guid participant = new Guid(before.participant), oldProcess = new Guid(before.process);
            float timeout = Field<float>("PeerTimeout");
            string oldEndpoint = new IPEndPoint(IPAddress.Loopback,
                int.Parse(before.endpoint, CultureInfo.InvariantCulture)).ToString();
            object peer = RecoveryRestartConnection(Field<IDictionary>("peers"), Field<IDictionary>("participants"),
                participant, oldProcess, before.slot, 0, oldEndpoint, timeout);
            Check(peer != null, "RESTART host initially admits the original client");
            PeerHandle oldHandle = Member<PeerHandle>(peer, "handle");
            yield return Wait("terminated client transport expiry", delegate {
                return RecoveryRestartConnectionExpired(Field<IDictionary>("peers"), Field<IDictionary>("participants"),
                    peer, participant, oldProcess, before.slot, oldHandle, timeout)
                    && !Field<IDictionary>("remotePlayers").Contains(before.slot);
            }, 40f);
            Check(ReferenceEquals(Field<IDictionary>("participants")[participant], peer),
                "RESTART host retains the absent participant");
            File.WriteAllText(Path.Combine(output, "recovery-restart-offline.ok"), "expired");
            yield return Wait("native menu recovery receipt", delegate { return File.Exists(RestartClientReceipt); }, 120f);
            RecoveryRestartEvidence client = JsonUtility.FromJson<RecoveryRestartEvidence>(File.ReadAllText(RestartClientReceipt));
            Guid newProcess = new Guid(client.newProcess);
            Check(client.status == "PASS" && client.role == "B" && client.participant == before.participant
                && client.oldProcess == before.process && newProcess != Guid.Empty && newProcess != oldProcess
                && client.oldPid == before.pid && client.newPid > 0 && client.newPid != before.pid
                && client.slot == before.slot && client.floor == before.floor && client.epoch == before.epoch
                && client.oldEndpoint == before.endpoint && client.newEndpoint == "18181",
                "RESTART client receipt identifies the new process and the retained session");
            string expectedEndpoint = new IPEndPoint(IPAddress.Loopback,
                int.Parse(client.newEndpoint, CultureInfo.InvariantCulture)).ToString();
            yield return Wait("restarted client is admitted and floor-ready", delegate {
                return RecoveryRestartConnection(Field<IDictionary>("peers"), Field<IDictionary>("participants"),
                    participant, newProcess, before.slot, before.floor, expectedEndpoint, timeout) != null;
            }, 30f);
            object newPeer = RecoveryRestartConnection(Field<IDictionary>("peers"), Field<IDictionary>("participants"),
                participant, newProcess, before.slot, before.floor, expectedEndpoint, timeout);
            Check(newPeer != null, "RESTART accepted physical connection remains current");
            PeerHandle newHandle = Member<PeerHandle>(newPeer, "handle");
            string newEndpoint = newHandle.ToString();
            Check((Guid)Call("ParticipantForSlot", before.slot) == participant
                && !oldHandle.Equals(newHandle) && !Field<IDictionary>("peers").Contains(oldHandle)
                && oldEndpoint != newEndpoint && Field<uint>("sessionEpoch") == before.epoch
                && Field<int>("hostFloorCounter") == before.floor,
                "RESTART host binds the old participant and slot to a new endpoint");
            var evidence = new RecoveryRestartEvidence {
                status = "PASS", role = role, scope = before.scope, nativeUnityExecution = true,
                offlineObserved = true, participant = Member<Guid>(newPeer, "participantId").ToString("N"),
                oldProcess = before.process, newProcess = Member<Guid>(newPeer, "processIdentity").ToString("N"),
                oldPid = before.pid, newPid = client.newPid, slot = Member<int>(newPeer, "assignedSlot"),
                floor = Member<int>(newPeer, "loadedFloor"), epoch = Field<uint>("sessionEpoch"),
                oldEndpoint = oldEndpoint, newEndpoint = newEndpoint, connectionSource = "peers",
                oldConnectionHandle = oldHandle.id, newConnectionHandle = newHandle.id,
                connectionContentVerified = Member<bool>(newPeer, "contentVerified"),
                connectionRecoveryRequired = Member<bool>(newPeer, "recoveryRequired"),
                connectionHostResumeRequired = Member<bool>(newPeer, "hostResumeRequired"),
                connectionLastRx = Member<float>(newPeer, "lastRx"), connectionTimeout = timeout
            };
            Log("RESTART physical connection " + evidence.newProcess + " handle=" + newHandle.id
                + " endpoint=" + newEndpoint + " loadedFloor=" + evidence.floor);
            File.WriteAllText(Path.Combine(output, "recovery-restart.json"), JsonUtility.ToJson(evidence, true));
        }
        else
        {
            RecoveryRestartState before = JsonUtility.FromJson<RecoveryRestartState>(File.ReadAllText(RestartBeforePath));
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(restartMenuClicked && restartJournalLoaded, "RESTART used the native menu and durable product journal");
            Check(Field<byte>("mySlot") == before.slot && Field<uint>("sessionEpoch") == before.epoch
                && Field<int>("myFloor") == before.floor, "RESTART retains slot, epoch and floor");
            Check(restartJournalRestores == 1 && restartInventoryRestores == 1
                && Field<long>("clientRecoveryRestores") == 1, "RESTART journal and native inventory restore exactly once");
            Check(RecoveryProbeInventoryStamp(player) == before.inventory,
                "RESTART native items, ammunition, currency and keys survive process termination");
            Check(!player.IsInputOverridden && Convert.ToBoolean(Call("NativePlayerInputReady", player)),
                "RESTART native player input is playable");
            Check(Field<IDictionary>("clientJournalRestores").Count == 0
                && Field<IDictionary>("clientRecoveryCompletions").Count == 0
                && Field<object>("pendingClientJournal") == null,
                "RESTART terminal success retires journal and completion receipts");
            var evidence = new RecoveryRestartEvidence {
                status = "PASS", role = role, scope = before.scope, nativeUnityExecution = true,
                journalLoaded = restartJournalLoaded, nativeMenuClicked = restartMenuClicked,
                inventoryPreserved = true, playable = true, receiptsRetired = true,
                participant = Field<Guid>("participantId").ToString("N"),
                oldProcess = before.process, newProcess = Field<Guid>("connectionProcessId").ToString("N"),
                oldPid = before.pid, newPid = System.Diagnostics.Process.GetCurrentProcess().Id,
                slot = before.slot, floor = before.floor, epoch = before.epoch,
                journalRestores = restartJournalRestores, inventoryRestores = restartInventoryRestores,
                oldEndpoint = before.endpoint, newEndpoint = Arg("-etgm-listen")
            };
            File.WriteAllText(RestartClientReceipt, JsonUtility.ToJson(evidence, true));
            CaptureProbeScreenshot(Path.Combine(output, "recovery-restarted.png"));
        }
        yield return Barrier("recovery-restart-verified");
    }
}
