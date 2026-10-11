using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool lobbyRestartDescriptor, lobbyRestartInputHeld, lobbyRestartAckCleared;
    private int lobbyRestartBeginsReceived, lobbyRestartBeginsSent;

    private bool ReconnectLobbyBegin
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode") == "lobby-begin"; }
    }

    private void InstallLobbyBeginReconnectHooks(Harmony harmony)
    {
        if (!ReconnectLobbyBegin) return;
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("AcceptFloorDescriptor", Hidden),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveLobbyRestartDescriptor")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HoldLobbyLoadInput", Hidden),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveLobbyRestartInput")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("AcceptLobbyGameplayBegin", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropLobbyRestartBegin")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleFloorReady", Hidden),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveLobbyRestartReady")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveLobbyBeginSend")));
    }

    public static void ObserveLobbyRestartDescriptor(byte[] packet)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || !test.RejoiningTest || test.lobbyRestartDescriptor
            || packet[26] != 15 || test.Field<int>("myFloor") != 1
            || test.Field<byte>("lobbyLoadMembers") != 15 || test.Field<bool>("lobbyGameplayBegun")) return;
        test.lobbyRestartDescriptor = true;
        test.Log("LOBBY-RESTART descriptor members=15 reentered=1 epoch=" + test.Field<uint>("sessionEpoch"));
    }

    public static void ObserveLobbyRestartInput()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || !test.RejoiningTest || test.lobbyRestartInputHeld
            || !GameManager.HasInstance || GameManager.Instance.PrimaryPlayer == null
            || test.Field<PlayerController>("lobbyLoadLockedPlayer") != GameManager.Instance.PrimaryPlayer
            || !GameManager.Instance.PrimaryPlayer.IsInputOverridden) return;
        test.lobbyRestartInputHeld = true;
        test.Log("LOBBY-RESTART native input is held by the real load barrier");
    }

    public static bool DropLobbyRestartBegin(byte[] packet)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || !test.RejoiningTest
            || test.Field<int>("myFloor") != 1
            || BitConverter.ToUInt32(packet, 8) != test.Field<uint>("sessionEpoch")) return true;
        test.lobbyRestartBeginsReceived++;
        if (test.lobbyRestartBeginsReceived != 1) return true;
        test.Log("TEST DROP first rejoined GameplayBegin");
        return false;
    }

    public static void ObserveLobbyRestartReady(byte[] packet)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || test.role != "A" || test.lobbyRestartAckCleared
            || !File.Exists(Path.Combine(test.directory, "reconnect-offline-observed.ok"))
            || packet[5] != 2 || packet[6] != 0
            || BitConverter.ToUInt32(packet, 8) != test.Field<uint>("sessionEpoch")
            || (test.Field<byte>("lobbyLoadAcks") & 4) != 0) return;
        test.lobbyRestartAckCleared = true;
        test.Log("LOBBY-RESTART fresh unbegun report cleared slot 2 ACK");
    }

    public static void ObserveLobbyBeginSend(byte[] __0)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || __0 == null || __0.Length < 5) return;
        int offset = ReconnectInnerOffset(__0);
        if (offset < 0) offset = 0;
        if (__0[offset + 4] == 0xAA) test.lobbyRestartBeginsSent++;
    }

    private IEnumerator CheckLobbyBeginQuiet(string stage)
    {
        yield return WaitFor("host has fresh Begin acknowledgements " + stage, delegate
        {
            return Field<byte>("lobbyLoadAcks") == 15 && Field<bool>("lobbyGameplayBegun");
        }, 12f);
        if (failed) yield break;
        yield return YieldUnscaled(0.6f);
        int before = lobbyRestartBeginsSent;
        yield return YieldUnscaled(1.6f);
        Check(lobbyRestartBeginsSent == before,
            "all four acknowledgements stop Begin retransmission " + stage
                + " (acks=" + Field<byte>("lobbyLoadAcks") + " sent=" + before + "->" + lobbyRestartBeginsSent + ")");
    }

    private IEnumerator RunLobbyBeginReconnectScenario()
    {
        if (RejoiningTest)
        {
            yield return OpenRejoinedMenu();
            if (failed) yield break;
            yield return WaitFor("restarted client exits the real first-floor barrier after Begin loss", delegate
            {
                return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON)
                    && Field<bool>("lobbyGameplayBegun") && !Field<bool>("clientRecoveryRequired")
                    && Field<long>("clientRecoveryRestores") == 1;
            }, 75f);
            if (failed) yield break;
            Check(lobbyRestartDescriptor && lobbyRestartInputHeld,
                "the new process actually re-entered the member-mask barrier and held native input");
            Check(lobbyRestartBeginsReceived >= 2 && Field<bool>("lobbyGameplayBeginSeen"),
                "a later Begin recovers after the first rejoined Begin was discarded");
            Check(reconnectLostConfirmation, "recovery also survives loss of its first confirmation");
            string[] before = File.ReadAllLines(Path.Combine(directory, "lobby-restart-before.tsv"))[1].Split('\t');
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(Field<byte>("mySlot") == 2 && Field<uint>("sessionEpoch") == uint.Parse(before[0])
                && (int)player.characterIdentity == int.Parse(before[1])
                && !player.IsInputOverridden && Field<PlayerController>("lobbyLoadLockedPlayer") == null,
                "the original slot, character and run are playable without a lingering load lock");
            File.WriteAllText(Path.Combine(directory, "lobby-restart-received.tsv"),
                "descriptor\tinputHeld\tbegins\tplayable\n1\t1\t" + lobbyRestartBeginsReceived + "\t1\n");
            Mark("reconnect-client-restored");
        }
        else
        {
            yield return RunFoyerScenario();
            if (failed) yield break;
            GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
            if (role == "A") yield return CheckLobbyBeginQuiet("before interruption");
            yield return BossBarrier("lobby-restart-acked");
            if (failed) yield break;
            if (role == "C")
            {
                yield return WaitFor("durable first-floor recovery checkpoint", delegate
                {
                    object journal = Field<object>("availableClientJournal");
                    return journal != null && Value<int>(journal, "floor") == 1
                        && Field<long>("clientRecoveryWrites") > 0 && File.Exists(Field<string>("clientRecoveryPath"));
                }, 15f);
                if (failed) yield break;
                File.WriteAllText(Path.Combine(directory, "lobby-restart-before.tsv"),
                    "epoch\tcharacter\n" + Field<uint>("sessionEpoch") + "\t"
                    + (int)GameManager.Instance.PrimaryPlayer.characterIdentity + "\n");
                Mark("reconnect-kill-ready");
                while (true) yield return null;
            }
            if (role == "A")
            {
                yield return WaitFor("the original client endpoint expires", delegate
                {
                    return File.Exists(Path.Combine(root, "C/reconnect-kill-ready.ok"))
                        && !Map("remotePlayers").Contains(2);
                }, 35f);
                if (failed) yield break;
                Check(Map("participants").Count == 3 && Field<byte>("lobbyLoadAcks") == 15,
                    "the offline slot is reserved and retains its previous Begin acknowledgement");
                Mark("reconnect-offline-observed");
            }
            yield return WaitFor("restarted C confirms first-floor recovery",
                delegate { return File.Exists(Path.Combine(root, "C/reconnect-client-restored.ok")); }, 120f);
            if (failed) yield break;
        }
        yield return BossBarrier("lobby-restart-restored");
        if (failed) yield break;
        if (role == "A")
        {
            Check(lobbyRestartAckCleared, "the host invalidated slot 2's old acknowledgement from its new ready report");
            yield return CheckLobbyBeginQuiet("after rejoin");
            if (failed) yield break;
            object peer = InvokeEquipment("FindPeerBySlot", 2);
            object endpoint = Value<PeerHandle>(peer, "handle");
            byte[] report = new byte[24];
            Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, report, 0, 4);
            report[4] = 0x0C; report[5] = 2;
            Array.Copy(BitConverter.GetBytes(Field<uint>("sessionEpoch") - 1), 0, report, 8, 4);
            Array.Copy(BitConverter.GetBytes(1), 0, report, 12, 4);
            InvokeWith("HandleFloorReady", report, endpoint);
            Check(Field<byte>("lobbyLoadAcks") == 15, "old-epoch reports cannot reopen the Begin barrier");
            Array.Copy(BitConverter.GetBytes(Field<uint>("sessionEpoch")), 0, report, 8, 4);
            Array.Copy(BitConverter.GetBytes(2), 0, report, 12, 4);
            InvokeWith("HandleFloorReady", report, endpoint);
            Check(Field<byte>("lobbyLoadAcks") == 15, "other-floor reports cannot reopen the Begin barrier");
            Array.Copy(BitConverter.GetBytes(1), 0, report, 12, 4);
            report[6] = 2;
            InvokeWith("HandleFloorReady", report, endpoint);
            Check(Field<byte>("lobbyLoadAcks") == 15, "invalid ready flags cannot alter acknowledgements");
            report[6] = 0;
            InvokeWith("HandleFloorReady", report, endpoint);
            Check(Field<byte>("lobbyLoadAcks") == 11 && Field<bool>("lobbyGameplayBegun"),
                "a delayed valid unbegun report only reopens its own acknowledgement, not gameplay");
            yield return CheckLobbyBeginQuiet("after delayed report");
            File.WriteAllText(Path.Combine(directory, "lobby-restart-host.tsv"),
                "ackCleared\tacks\tbeginsSent\n" + (lobbyRestartAckCleared ? 1 : 0) + "\t"
                + Field<byte>("lobbyLoadAcks") + "\t" + lobbyRestartBeginsSent + "\n");
        }
        yield return BossBarrier("lobby-restart-quiet");
        if (failed) yield break;
        yield return WaitFor("four playable original-floor participants after restart", delegate
        {
            return ReadyPlayers(1) && Field<bool>("lobbyGameplayBegun")
                && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        WriteState("lobby-restart-complete");
        yield return Capture("lobby-restart-complete");
        yield return BossBarrier("lobby-restart-complete");
    }
}
