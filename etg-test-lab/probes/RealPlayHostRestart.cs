// The launcher replaces only the host process. The surviving client uses normal reconnect traffic.
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool HostRestartMode { get { return Arg("-etgm-host-restart") == "true"; } }
    private bool HostRestarted { get { return Arg("-etgm-host-restarted") == "true"; } }
    private bool hostRestartArmed, hostRestartOffline, hostRestartMenuClicked, hostRestartCheckpointLoaded;
    private bool hostRestartResuming;
    private int hostRestartInventoryCalls, hostRestartPlayerCalls;
    private Guid hostRestartAppliedCheckpoint;
    private uint hostRestartAppliedEpoch;
    private PlayerController hostRestartClientOwner;
    private object hostRestartOldConnection;
    private HostRestartEvidence hostRestartEvidence;

    [Serializable]
    private sealed class HostRestartState
    {
        public string status, role, scope, participant, process, wire, inventory, checkpoint, checkpointPath;
        public int pid, playerId, slot, floor, connectionHandle;
        public uint epoch, layout;
    }

    [Serializable]
    private sealed class HostRestartOfflineEvidence
    {
        public string status, role, participant, process, wire, connectionSource, endpoint;
        public bool oldConnectionAbsent, sameNativePlayer, inputProtected, damageProtected;
        public int pid, playerId, oldConnectionHandle, slot;
        public uint epoch;
        public float sinceLastRx, connectionTimeout;
    }

    [Serializable]
    private sealed class HostRestartEvidence
    {
        public string status, role, scope, participant, process, oldHostProcess, newHostProcess;
        public string oldWire, newWire, checkpoint, checkpointSha256, inventory, connectionSource, endpoint;
        public bool nativeUnityExecution, controlledFloorTransitions, offlineObserved, checkpointLoaded, nativeMenuClicked;
        public bool sameNativeClient, inventoryPreserved, playable, freshPhysicalConnection, peerConfirmed;
        public bool continuationComplete, nativeFloorReady;
        public int pid, playerId, oldHostPid, newHostPid, slot, restoredFloor, continuedFloor;
        public int inventoryRestores, playerRestores, continuationRestores, connectionHandle;
        public uint oldEpoch, newEpoch, layout;
        public float connectionLastRx, connectionTimeout;
    }

    private string HostRestartBeforePath(string participant)
    {
        return Path.Combine(Path.Combine(root, participant), "host-restart-before.json");
    }

    private HostRestartState ReadHostRestartBefore(string participant)
    {
        return JsonUtility.FromJson<HostRestartState>(File.ReadAllText(HostRestartBeforePath(participant)));
    }

    private static string HostRestartHash(string path)
    {
        using (SHA256 hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    private string HostRestartEvidenceRole(int floor)
    {
        return HostRestartMode && floor == 2 && (HostRestarted || hostRestartResuming) ? role + "-resumed" : role;
    }

    private void InstallHostRestartProbe(Harmony observation)
    {
        if (!HostRestartMode) return;
        Type product = typeof(EtgMultiplayerPlugin);
        foreach (string name in new string[] { "hostCheckpointPath", "availableHostCheckpoint", "hostContinuationPending",
            "hostContinuationRestores", "clientHostResumeRestores", "activeCheckpointNativeRestore",
            "networkContinueHostButton", "connectionProcessId", "wireSessionId", "participants", "peers" })
            if (AccessTools.Field(product, name) == null) throw new MissingFieldException(product.FullName, name);
        observation.Patch(AccessTools.Method(product, "RestoreCheckpointPlayer"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostRestartPlayer"));
        observation.Patch(AccessTools.Method(typeof(GunInventory), "DestroyAllGuns"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostRestartInventory"));
    }

    public static void ObserveHostRestartPlayer()
    {
        RealPlayProbe p = instance;
        if (p == null || p.mod == null || !p.HostRestartMode || !(p.HostRestarted || p.hostRestartArmed)) return;
        p.hostRestartPlayerCalls++;
        object checkpoint = p.Field<object>(p.role == "A" ? "continuingHostCheckpoint" : "clientHostCheckpoint");
        if (checkpoint != null)
        {
            p.hostRestartAppliedCheckpoint = Member<Guid>(checkpoint, "id");
            p.hostRestartAppliedEpoch = Member<uint>(checkpoint, "epoch");
        }
    }

    public static void ObserveHostRestartInventory(GunInventory __instance)
    {
        RealPlayProbe p = instance;
        if (p != null && p.mod != null && p.HostRestartMode && (p.HostRestarted || p.hostRestartArmed)
            && p.Field<object>("activeCheckpointNativeRestore") != null && GameManager.HasInstance
            && GameManager.Instance.PrimaryPlayer != null
            && ReferenceEquals(__instance, GameManager.Instance.PrimaryPlayer.inventory))
            p.hostRestartInventoryCalls++;
    }

    private HostRestartState CaptureHostRestartBefore()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        return new HostRestartState {
            status = "READY", role = role, scope = "native-host-process-restart-preserved-client",
            participant = Field<Guid>("participantId").ToString("N"),
            process = Field<Guid>("connectionProcessId").ToString("N"), wire = Field<Guid>("wireSessionId").ToString("N"),
            pid = System.Diagnostics.Process.GetCurrentProcess().Id, playerId = player.GetInstanceID(),
            slot = Field<byte>("mySlot"), floor = HostRestartFloor(), epoch = Field<uint>("sessionEpoch"),
            layout = Convert.ToUInt32(Call("LocalLayoutHash")), inventory = RecoveryProbeInventoryStamp(player),
            connectionHandle = role == "B" ? Field<PeerHandle>("manualPeer").id : 0
        };
    }

    private int HostRestartFloor()
    {
        return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
    }

    private static bool HostRestartCheckpointMatches(object checkpoint, uint epoch, uint layout,
        Guid host, Guid client, int slot)
    {
        if (checkpoint == null || epoch == 0 || layout == 0 || host == Guid.Empty || client == Guid.Empty
            || host == client || slot <= 0 || slot > 3 || Member<bool>(checkpoint, "ended")
            || Member<Guid>(checkpoint, "id") == Guid.Empty || Member<Guid>(checkpoint, "host") != host
            || Member<uint>(checkpoint, "epoch") != epoch || Member<uint>(checkpoint, "layout") != layout)
            return false;
        object floor = Member<object>(checkpoint, "floor");
        if (floor == null || Member<int>(floor, "generation") != 2 || Member<uint>(floor, "epoch") != epoch)
            return false;
        IDictionary players = Member<IDictionary>(checkpoint, "players");
        return players != null && players.Contains(0) && players.Contains(slot)
            && players[0] != null && players[slot] != null
            && Member<Guid>(players[0], "identity") == host && Member<byte>(players[0], "slot") == 0
            && Member<Guid>(players[slot], "identity") == client && Member<byte>(players[slot], "slot") == slot;
    }

    private IEnumerator HostRestartChecks()
    {
        yield return PrepareHostRestartWorld();
        HostRestartState before = CaptureHostRestartBefore();
        if (role == "A")
        {
            yield return Wait("surviving client restart baseline", delegate {
                return File.Exists(HostRestartBeforePath("B"));
            }, 20f);
            HostRestartState client = ReadHostRestartBefore("B");
            object checkpoint = null;
            yield return Wait("durable two-player host checkpoint on floor two", delegate {
                string path = Field<string>("hostCheckpointPath");
                if (!File.Exists(path)) return false;
                byte[] bytes = (byte[])Call("ReadRecoveryFile", path, (byte)1);
                checkpoint = bytes == null ? null : Call("DecodeHostCheckpoint", bytes);
                return HostRestartCheckpointMatches(checkpoint, before.epoch, before.layout,
                    new Guid(before.participant), new Guid(client.participant), client.slot);
            }, 30f);
            Check(RecoveryRestartConnection(Field<IDictionary>("peers"), Field<IDictionary>("participants"),
                new Guid(client.participant), new Guid(client.process), client.slot, 2, "127.0.0.1:18178", 8f) != null,
                "HOST-RESTART original host binds the surviving physical client");
            before.checkpoint = Member<Guid>(checkpoint, "id").ToString("N");
            before.checkpointPath = Field<string>("hostCheckpointPath");
            File.WriteAllText(HostRestartBeforePath("A"), JsonUtility.ToJson(before, true));
            CaptureProbeScreenshot(Path.Combine(output, "host-restart-before.png"));
            File.WriteAllText(Path.Combine(output, "host-restart-kill-ready.ok"), "owned-host-only");
            Log("HOST-RESTART awaiting launcher-owned host termination");
            while (true) yield return null;
        }
        hostRestartArmed = true;
        hostRestartClientOwner = GameManager.Instance.PrimaryPlayer;
        PeerHandle oldHandle = Field<PeerHandle>("manualPeer");
        hostRestartOldConnection = Field<IDictionary>("peers")[oldHandle];
        Check(oldHandle.IsValid && hostRestartOldConnection != null, "HOST-RESTART client has the old physical host");
        File.WriteAllText(HostRestartBeforePath("B"), JsonUtility.ToJson(before, true));
        yield return Wait("owned host termination and physical expiry", delegate {
            return File.Exists(Path.Combine(root, "host-interruption.json"))
                && !Field<IDictionary>("peers").Contains(oldHandle)
                && Field<float>("sinceLastRx") >= 8f && Field<byte>("mySlot") == 0
                && ReferenceEquals(hostRestartClientOwner, GameManager.Instance.PrimaryPlayer)
                && hostRestartClientOwner.IsInputOverridden && hostRestartClientOwner.healthHaver.PreventAllDamage;
        }, 30f);
        hostRestartOffline = true;
        var offline = new HostRestartOfflineEvidence {
            status = "OFFLINE", role = "B", participant = before.participant, process = before.process,
            pid = before.pid, playerId = before.playerId, wire = Field<Guid>("wireSessionId").ToString("N"),
            epoch = Field<uint>("sessionEpoch"), oldConnectionHandle = oldHandle.id, slot = Field<byte>("mySlot"),
            connectionSource = "peers", endpoint = oldHandle.ToString(), connectionTimeout = 8f,
            sinceLastRx = Field<float>("sinceLastRx"), oldConnectionAbsent = true, sameNativePlayer = true,
            inputProtected = hostRestartClientOwner.IsInputOverridden,
            damageProtected = hostRestartClientOwner.healthHaver.PreventAllDamage
        };
        File.WriteAllText(Path.Combine(output, "host-restart-offline.json"), JsonUtility.ToJson(offline, true));
        File.WriteAllText(Path.Combine(output, "host-restart-offline.ok"), "physical-host-absent");
        hostRestartResuming = true;
        yield return HostRestartResumeChecks();
    }

    private IEnumerator OpenHostRestartMenu()
    {
        Check(role == "A" && Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-autohost") < 0
            && Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-connect") < 0,
            "HOST-RESTART replacement has no command-line host or connect shortcut");
        HostRestartState before = ReadHostRestartBefore("A");
        Check(before.pid != System.Diagnostics.Process.GetCurrentProcess().Id
            && before.process != Field<Guid>("connectionProcessId").ToString("N")
            && before.participant == Field<Guid>("participantId").ToString("N"),
            "HOST-RESTART new host process preserves participant identity");
        object loaded = Field<object>("availableHostCheckpoint");
        Check(loaded != null && Field<string>("hostCheckpointPath") == before.checkpointPath,
            "HOST-RESTART startup loads the original durable checkpoint path");
        byte[] actual = (byte[])Call("EncodeHostCheckpoint", loaded);
        byte[] frozen = (byte[])Call("ReadRecoveryFile", Path.Combine(root, "host-interruption-checkpoint.bin"), (byte)1);
        HostRestartState clientBefore = ReadHostRestartBefore("B");
        Check(frozen != null && Convert.ToBase64String(actual) == Convert.ToBase64String(frozen)
            && Member<Guid>(loaded, "id").ToString("N") == before.checkpoint
            && HostRestartCheckpointMatches(loaded, before.epoch, before.layout,
                new Guid(before.participant), new Guid(clientBefore.participant), clientBefore.slot),
            "HOST-RESTART exact post-termination checkpoint is decoded before native menu entry");
        hostRestartCheckpointLoaded = true;
        yield return Wait("replacement host native window", delegate { return Field<bool>("windowPlacedLogged"); }, 15f);
        File.WriteAllText(Path.Combine(root, "A-restarted-selected.ok"), "native-menu");
        MainMenuFoyerController main = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        main.XboxLiveButton.DoClick();
        yield return Wait("replacement host menu reveal", delegate {
            return (bool)AccessTools.Method(typeof(MainMenuFoyerController), "IsDioramaRevealed")
                .Invoke(main, new object[] { false });
        }, 15f);
        yield return new WaitForSeconds(0.3f);
        if (Field<dfPanel>("networkMenu") == null || !Field<dfPanel>("networkMenu").IsVisible)
            main.XboxLiveButton.DoClick();
        yield return Wait("replacement host native transport tab", delegate {
            dfButton tab = Field<dfButton>("menuIpTab");
            return tab != null && tab.IsVisible && tab.IsEnabled;
        }, 15f);
        Field<dfButton>("menuIpTab").DoClick();
        yield return Wait("native continue-host control", delegate {
            dfButton button = Field<dfButton>("networkContinueHostButton");
            return button != null && button.IsVisible && button.IsEnabled;
        }, 15f);
        CaptureProbeScreenshot(Path.Combine(output, "host-restart-menu.png"));
        Field<dfButton>("networkContinueHostButton").DoClick();
        hostRestartMenuClicked = true;
        hostRestartResuming = true;
        yield return HostRestartResumeChecks();
        GameManager.Instance.LoadNextLevel();
    }

    private IEnumerator HostRestartResumeChecks()
    {
        HostRestartState hostBefore = ReadHostRestartBefore("A"), clientBefore = ReadHostRestartBefore("B");
        yield return Wait("native host checkpoint continuation on floor two", delegate {
            GameManager gm = GameManager.Instance;
            return Field<bool>("sessionStarted") && HostRestartFloor() == 2
                && Field<uint>("sessionEpoch") != hostBefore.epoch
                && Field<Guid>("wireSessionId").ToString("N") != hostBefore.wire
                && !Field<bool>("hostContinuationPending") && !Field<bool>("clientHostResumeRequired")
                && !Field<bool>("clientRecoveryRequired") && gm != null && !gm.IsLoadingLevel && !gm.IsFoyer
                && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom != null
                && !gm.PrimaryPlayer.IsInputOverridden && !gm.PrimaryPlayer.IsFalling
                && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                && (role == "A" ? Field<int>("hostGenAuthorityFloor") == 2 : Field<int>("lastFollowedFloor") == 2);
        }, 120f);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        HostRestartState localBefore = role == "A" ? hostBefore : clientBefore;
        Check(hostRestartPlayerCalls == 1 && hostRestartInventoryCalls == 1
            && hostRestartAppliedCheckpoint.ToString("N") == hostBefore.checkpoint
            && hostRestartAppliedEpoch == Field<uint>("sessionEpoch"),
            "HOST-RESTART native checkpoint player and inventory restore exactly once");
        Check(Field<long>(role == "A" ? "hostContinuationRestores" : "clientHostResumeRestores") == 1,
            "HOST-RESTART product publishes one continuation");
        Check(RecoveryProbeInventoryStamp(player) == localBefore.inventory,
            "HOST-RESTART actual inventory and wallet agree with pre-interruption state");
        if (role == "B")
            Check(ReferenceEquals(player, hostRestartClientOwner) && player.GetInstanceID() == clientBefore.playerId,
                "HOST-RESTART surviving client retains its native player");
        uint layout = Convert.ToUInt32(Call("LocalLayoutHash"));
        Check(layout == hostBefore.layout && layout == clientBefore.layout,
            "HOST-RESTART resumed native layout equals the durable floor");
        yield return CheckHostRestartWorldRestored();
        string state = layout.ToString("X8") + "\t" + GameManager.Instance.Dungeon.data.rooms.Count
            + "\t" + GameManager.Instance.GetLastLoadedLevelDefinition().dungeonSceneName + "\t" + TopologyHash();
        File.WriteAllText(Path.Combine(root, role + "-host-resumed-floor2.tsv"), state);
        WriteStaticObjects(2, "ready-objects");
        yield return Barrier("host-resumed-floor2");
        yield return new WaitForSeconds(2f);
        WriteStaticObjects(2);
        yield return Barrier("host-resumed-objects2");
        Check(File.ReadAllText(Path.Combine(root, "A-host-resumed-floor2.tsv"))
            == File.ReadAllText(Path.Combine(root, "B-host-resumed-floor2.tsv")),
            "HOST-RESTART fresh resumed layout and topology agree");
        Check(File.ReadAllText(Path.Combine(root, "A-resumed-objects2.tsv"))
            == File.ReadAllText(Path.Combine(root, "B-resumed-objects2.tsv")),
            "HOST-RESTART current native static objects agree after checkpoint recovery");
        object connection = null;
        PeerHandle handle = new PeerHandle();
        if (role == "A")
        {
            yield return Wait("replacement host admits the exact surviving physical client", delegate {
                connection = RecoveryRestartConnection(Field<IDictionary>("peers"), Field<IDictionary>("participants"),
                    new Guid(clientBefore.participant), new Guid(clientBefore.process), clientBefore.slot, 2,
                    "127.0.0.1:18178", 8f);
                return connection != null;
            }, 30f);
            handle = Member<PeerHandle>(connection, "handle");
        }
        else
        {
            handle = Field<PeerHandle>("manualPeer");
            connection = Field<IDictionary>("peers")[handle];
            Check(handle.IsValid && connection != null && !ReferenceEquals(connection, hostRestartOldConnection)
                && handle.ToString() == "127.0.0.1:18177",
                "HOST-RESTART replacement physical host is a new connection object at the original endpoint");
        }
        float age = Member<float>(connection, "lastRx");
        Check(age >= 0f && age < 8f, "HOST-RESTART current physical connection is fresh");
        hostRestartEvidence = new HostRestartEvidence {
            status = "RESTORED", role = role, scope = "native-host-process-restart-preserved-client",
            participant = Field<Guid>("participantId").ToString("N"),
            process = Field<Guid>("connectionProcessId").ToString("N"),
            pid = System.Diagnostics.Process.GetCurrentProcess().Id, playerId = player.GetInstanceID(),
            slot = Field<byte>("mySlot"), oldHostProcess = hostBefore.process, oldHostPid = hostBefore.pid,
            newHostProcess = role == "A" ? Field<Guid>("connectionProcessId").ToString("N") : "",
            newHostPid = role == "A" ? System.Diagnostics.Process.GetCurrentProcess().Id : 0,
            oldWire = hostBefore.wire, newWire = Field<Guid>("wireSessionId").ToString("N"),
            oldEpoch = hostBefore.epoch, newEpoch = Field<uint>("sessionEpoch"),
            checkpoint = hostBefore.checkpoint, checkpointSha256 = HostRestartHash(Path.Combine(root, "host-interruption-checkpoint.bin")),
            nativeUnityExecution = true, controlledFloorTransitions = true,
            offlineObserved = role == "B" ? hostRestartOffline : File.Exists(Path.Combine(root, "B/host-restart-offline.ok")),
            checkpointLoaded = hostRestartCheckpointLoaded, nativeMenuClicked = hostRestartMenuClicked,
            sameNativeClient = role == "B" && ReferenceEquals(player, hostRestartClientOwner),
            inventoryPreserved = true, playable = !player.IsInputOverridden, freshPhysicalConnection = true,
            peerConfirmed = role == "A", continuationComplete = true, nativeFloorReady = true,
            restoredFloor = 2, continuedFloor = 0, layout = layout, inventory = RecoveryProbeInventoryStamp(player),
            inventoryRestores = hostRestartInventoryCalls, playerRestores = hostRestartPlayerCalls,
            continuationRestores = (int)Field<long>(role == "A" ? "hostContinuationRestores" : "clientHostResumeRestores"),
            connectionSource = "peers", endpoint = handle.ToString(), connectionHandle = handle.id,
            connectionLastRx = age, connectionTimeout = 8f
        };
        File.WriteAllText(Path.Combine(output, "host-restart-restored.json"), JsonUtility.ToJson(hostRestartEvidence, true));
        CaptureProbeScreenshot(Path.Combine(output, "host-restart-restored.png"));
        yield return Barrier("host-restart-restored");
        if (role == "B")
        {
            HostRestartEvidence host = JsonUtility.FromJson<HostRestartEvidence>(
                File.ReadAllText(Path.Combine(root, "A-restarted/host-restart-restored.json")));
            Check(host.status == "RESTORED" && host.newWire == hostRestartEvidence.newWire
                && host.newEpoch == hostRestartEvidence.newEpoch && host.peerConfirmed,
                "HOST-RESTART client binds the new process using the separately owned host receipt");
            hostRestartEvidence.newHostPid = host.newHostPid;
            hostRestartEvidence.newHostProcess = host.newHostProcess;
        }
        yield return Barrier("host-restart-resume-confirmed");
    }

    private IEnumerator FinishHostRestartChecks()
    {
        Check(hostRestartEvidence != null && hostRestartPlayerCalls == 1 && hostRestartInventoryCalls == 1,
            "HOST-RESTART following floor cannot replay checkpoint native restoration");
        Check(HostRestartFloor() == 3 && Field<uint>("sessionEpoch") == hostRestartEvidence.newEpoch
            && Field<Guid>("wireSessionId").ToString("N") == hostRestartEvidence.newWire
            && !GameManager.Instance.PrimaryPlayer.IsInputOverridden,
            "HOST-RESTART ordinary third-floor checks retain the resumed namespace and input");
        hostRestartEvidence.status = "PASS";
        hostRestartEvidence.continuedFloor = 3;
        File.WriteAllText(Path.Combine(output, "host-restart.json"), JsonUtility.ToJson(hostRestartEvidence, true));
        yield return Barrier("host-restart-complete");
    }
}
