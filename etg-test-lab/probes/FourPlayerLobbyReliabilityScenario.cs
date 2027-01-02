using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private int reliabilitySnapshotsDropped, reliabilityKicksSeen, reliabilityKicksDropped;
    private int reliabilityRejectsSeen, reliabilityAcksSent, reliabilityHellosSent;
    private int reliabilityRequests, reliabilityReplies, reliabilityWrongReplies, reliabilityBroadcasts;
    private int reliabilityStaleIgnored;
    private bool reliabilitySynthetic, reliabilityInjecting, reliabilityFlooding, reliabilityTimerChanged;
    private PeerHandle reliabilityReplyTarget;
    private byte[] reliabilityLastRemoval;
    private readonly int[] reliabilitySlotReplies = new int[4];
    private readonly float[] reliabilityLastReplyAt = new float[] { -1f, -1f, -1f, -1f };
    private float reliabilityMinReplyInterval = float.MaxValue, reliabilityFloodSeconds;

    private bool LobbyReliabilityTest
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "lobby-reliability"; }
    }

    private void InstallLobbyReliabilityHooks()
    {
        if (!LobbyReliabilityTest && !NativeFoyerMenuTest) return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.lobby-reliability");
        if (LobbyReliabilityTest)
            harmony.Patch(HandlePacketMethod(),
                prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("FaultLobbyReliabilityPacket")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveLobbyReliabilitySend")));
    }

    public static bool FaultLobbyReliabilityPacket(byte[] data, int offset, int count, PeerHandle from)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || test.reliabilitySynthetic || !HasPacketBytes(data, offset, count, 8)
            || !test.Field<PeerHandle>("manualPeer").Equals(from)) return true;
        byte type = data[offset + 4];
        if (test.role == "C" && type == 0xA6)
        {
            test.reliabilitySnapshotsDropped++;
            return false;
        }
        if (type == 0xAB && data[offset + 6] == 0)
        {
            test.reliabilityKicksSeen++;
            test.reliabilityLastRemoval = Subarray(data, offset, count);
            if (test.role == "D")
            {
                test.reliabilityKicksDropped++;
                test.Log("TEST DROP every Kick for D");
                return false;
            }
        }
        if (type == 0x08 && data[offset + 6] == 5)
        {
            test.reliabilityRejectsSeen++;
            test.reliabilityLastRemoval = Subarray(data, offset, count);
            if (test.role == "D" && test.reliabilityRejectsSeen == 1)
            {
                test.Log("TEST DROP first explicit removed rejection for D");
                return false;
            }
        }
        return true;
    }

    public static void ObserveLobbyReliabilitySend(byte[] __0, PeerHandle __1)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || __0 == null || __0.Length < 8) return;
        if (__0[4] == 0x09) test.reliabilityHellosSent++;
        if (__0[4] == 0xAB && __0[6] == 1) test.reliabilityAcksSent++;
        if (test.role != "A" || __0[4] != 0xA6) return;
        if (!test.reliabilityInjecting)
        {
            if (test.reliabilityFlooding) test.reliabilityBroadcasts++;
            return;
        }
        test.reliabilityReplies++;
        if (!__1.Equals(test.reliabilityReplyTarget)) test.reliabilityWrongReplies++;
        object peer = test.Map("peers")[__1];
        if (peer == null) return;
        int slot = Value<int>(peer, "assignedSlot");
        test.reliabilitySlotReplies[slot]++;
        float previous = test.reliabilityLastReplyAt[slot];
        if (previous >= 0f)
            test.reliabilityMinReplyInterval = Mathf.Min(test.reliabilityMinReplyInterval,
                Time.unscaledTime - previous);
        test.reliabilityLastReplyAt[slot] = Time.unscaledTime;
    }

    private byte[] ReliabilityRemoval(Guid attempt, bool rejection)
    {
        byte[] packet = new byte[40];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), packet, 4);
        packet[4] = rejection ? (byte)0x08 : (byte)0xAB;
        packet[6] = rejection ? (byte)5 : (byte)0;
        packet[7] = (byte)WireProtocol.Revision;
        Array.Copy(BitConverter.GetBytes(Field<uint>("lobbyEpoch")), 0, packet, 8, 4);
        packet[12] = Field<byte>("mySlot");
        Array.Copy(attempt.ToByteArray(), 0, packet, 24, 16);
        return packet;
    }

    private void InjectReliabilityPacket(byte[] packet, PeerHandle from)
    {
        reliabilitySynthetic = true;
        try { InvokeHandlePacket(packet, from); }
        finally { reliabilitySynthetic = false; }
    }

    private void CheckStaleLobbyRemoval()
    {
        if (role == "A") return;
        byte slot = Field<byte>("mySlot");
        PeerHandle host = Field<PeerHandle>("manualPeer");
        Guid attempt = Field<Guid>("admissionAttemptId");
        Check(attempt != Guid.Empty, "admission attempt exists before removal probes");
        PeerHandle wrong = new PeerHandle { id = host.id == int.MaxValue ? -1 : host.id + 1 };
        InjectReliabilityPacket(ReliabilityRemoval(attempt, false), wrong);
        Check(Field<bool>("HasManualPeer") && Field<byte>("mySlot") == slot,
            "a different transport source cannot remove the client");
        reliabilityStaleIgnored++;
        InjectReliabilityPacket(ReliabilityRemoval(Guid.NewGuid(), true), host);
        Check(Field<bool>("HasManualPeer") && Field<byte>("mySlot") == slot,
            "an old admission attempt cannot terminate the current client");
        reliabilityStaleIgnored++;
        if (role != "B") return;
        byte[] oldKick = ReliabilityRemoval(attempt, false);
        byte[] oldReject = ReliabilityRemoval(attempt, true);
        // Exercise the real admission boundary on the same endpoint. No
        // production clocks, packet handlers or attempt fields are replaced.
        InvokeWith("ClearManualPeer");
        InvokeWith("SetManualPeer", host);
        Check(Field<Guid>("admissionAttemptId") != attempt
            && Field<Guid>("admissionAttemptId") != Guid.Empty,
            "clearing and reconnecting to the same host creates a fresh admission attempt");
        InjectReliabilityPacket(oldKick, host);
        InjectReliabilityPacket(oldReject, host);
        Check(Field<bool>("HasManualPeer") && Field<byte>("mySlot") == slot,
            "the previous attempt's Kick and rejection cannot remove the new admission");
        reliabilityStaleIgnored += 2;
    }

    private byte[] ReliabilityReady(int slot, uint request)
    {
        byte[] packet = new byte[24];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), packet, 4);
        packet[4] = 0xA5;
        packet[5] = (byte)slot;
        packet[7] = (byte)WireProtocol.Revision;
        Array.Copy(BitConverter.GetBytes(Field<uint>("lobbyEpoch")), 0, packet, 8, 4);
        Array.Copy(BitConverter.GetBytes(request), 0, packet, 12, 4);
        return packet;
    }

    private void InjectDuplicateReady(byte[] packet, PeerHandle from)
    {
        float before = Field<float>("lobbyBroadcastAt");
        reliabilityReplyTarget = from;
        reliabilityInjecting = true;
        try { InvokeHandlePacket(packet, from); }
        finally { reliabilityInjecting = false; }
        if (Field<float>("lobbyBroadcastAt") != before) reliabilityTimerChanged = true;
        reliabilityRequests++;
    }

    private IEnumerator CheckLobbyRequestRate()
    {
        yield return WaitFor("both real requesters have loaded the foyer", delegate
        {
            return (Field<byte>("lobbyFoyerMask") & 11) == 11;
        }, 20f);
        if (failed) yield break;
        object b = InvokeWith("FindPeerBySlot", 1), d = InvokeWith("FindPeerBySlot", 3);
        Check(b != null && d != null, "flood sources are actual admitted peers");
        if (failed) yield break;
        PeerHandle bHandle = Value<PeerHandle>(b, "handle"), dHandle = Value<PeerHandle>(d, "handle");
        byte[] bPacket = ReliabilityReady(1, 42), dPacket = ReliabilityReady(3, 42);
        InvokeHandlePacket(bPacket, bHandle);
        InvokeHandlePacket(dPacket, dHandle);
        Check(Field<uint[]>("lobbyAcknowledgedRequests")[1] == 42
            && Field<uint[]>("lobbyAcknowledgedRequests")[3] == 42,
            "each requester establishes an acknowledged sequence");
        if (failed) yield break;
        yield return YieldUnscaled(0.15f);
        float started = Time.unscaledTime;
        reliabilityFlooding = true;
        while (Time.unscaledTime - started < 1.5f)
        {
            for (int i = 0; i < 32; i++)
            {
                InjectDuplicateReady(bPacket, bHandle);
                InjectDuplicateReady(dPacket, dHandle);
            }
            yield return null;
        }
        reliabilityFlooding = false;
        reliabilityFloodSeconds = Time.unscaledTime - started;
        int limitPerSlot = Mathf.CeilToInt(reliabilityFloodSeconds / 0.1f) + 1;
        Check(reliabilityRequests >= 64 && reliabilityReplies > 0,
            "duplicate flood exercised the live dispatcher: requests=" + reliabilityRequests
                + " replies=" + reliabilityReplies);
        Check(reliabilitySlotReplies[1] > 1 && reliabilitySlotReplies[3] > 1
            && reliabilitySlotReplies[1] <= limitPerSlot && reliabilitySlotReplies[3] <= limitPerSlot
            && reliabilityMinReplyInterval >= 0.099f,
            "both slots independently obey the 0.1-second reply limit");
        Check(reliabilityWrongReplies == 0 && reliabilitySlotReplies[2] == 0,
            "duplicate replies go only to their requester, never the third client");
        Check(!reliabilityTimerChanged && reliabilityBroadcasts >= 3,
            "duplicate replies do not postpone scheduled broadcasts to the party");
        int replies = reliabilityReplies;
        yield return YieldUnscaled(0.15f);
        InjectDuplicateReady(ReliabilityReady(1, 41), bHandle);
        InjectDuplicateReady(ReliabilityReady(3, 41), dHandle);
        Check(reliabilityReplies == replies && Field<uint[]>("lobbyAcknowledgedRequests")[1] == 42
            && Field<uint[]>("lobbyAcknowledgedRequests")[3] == 42,
            "out-of-order requests neither acknowledge old sequences nor emit snapshots");
        Check(!Field<bool>("sessionStarted"), "network ready requests cannot replace physical assembly");
    }

    private IEnumerator RunLobbyReliabilityScenario()
    {
        CheckStaleLobbyRemoval();
        yield return BossBarrier("reliability-stale-probed");
        if (failed) yield break;
        if (role == "A") yield return CheckLobbyRequestRate();
        yield return BossBarrier("reliability-rate-probed");
        if (failed) yield break;
        byte slotBefore = Field<byte>("mySlot");
        uint epochBefore = Field<uint>("lobbyEpoch");
        PeerHandle hostBefore = Field<PeerHandle>("manualPeer");
        if (role == "C")
            Check(epochBefore == 0 && reliabilitySnapshotsDropped > 0,
                "C has never accepted a lobby snapshot before being removed");
        yield return BossBarrier("reliability-before-remove");
        if (failed) yield break;
        if (role == "A")
        {
            for (int slot = 2; slot <= 3; slot++)
            {
                object peer = InvokeWith("FindPeerBySlot", slot);
                Check(peer != null, "removal targets an admitted participant in slot " + slot);
                if (failed) yield break;
                InvokeWith("RemoveLobbyMember", slot, Value<Guid>(peer, "participantId"));
            }
            yield return WaitFor("both removal acknowledgements reclaim pending connections", delegate
            {
                return Map("pendingLobbyRemovals").Count == 0 && Map("peers").Count == 1
                    && Map("participants").Count == 1;
            }, 12f);
            Check(Map("lobbyHolds").Count == 0 && Field<byte>("lobbyMembers") == 3,
                "removed participants leave no reserved seats and the unaffected peer stays admitted");
        }
        else if (role == "C" || role == "D")
        {
            yield return WaitFor("removal terminates automatic connection retries", delegate
            {
                return !Field<bool>("HasManualPeer") && Field<Guid>("admissionAttemptId") == Guid.Empty;
            }, 12f);
            if (failed) yield break;
            Check(reliabilityAcksSent >= 1 && reliabilityLastRemoval != null,
                "terminal removal sends an acknowledgement before teardown");
            if (role == "D")
                Check(reliabilityKicksDropped == reliabilityKicksSeen && reliabilityKicksDropped > 0
                    && reliabilityRejectsSeen >= 2,
                    "all Kicks and the first removed rejection were lost; a later rejection terminates retries");
            else
                Check(epochBefore == 0 && reliabilityKicksSeen > 0,
                    "a client with no lobby epoch still accepts its own removal");
            int before = reliabilityHellosSent;
            InjectReliabilityPacket(reliabilityLastRemoval, hostBefore);
            yield return YieldUnscaled(2f);
            Check(!Field<bool>("HasManualPeer") && reliabilityHellosSent == before,
                "duplicate removal packets cannot restart Hello retries after teardown");
            yield return WaitFor("removed client returns to the multiplayer menu", delegate
            {
                dfPanel panel = Field<dfPanel>("networkMenu");
                MainMenuFoyerController main = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
                return Foyer.DoMainMenu && !GameManager.Instance.IsLoadingLevel
                    && main != null && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(main)
                    && panel != null && panel.IsVisible && panel.GUIManager.enabled
                    && panel.GUIManager.RenderCamera != null && panel.GUIManager.RenderCamera.enabled
                    && (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                        .Invoke(main, new object[] { false })
                    && !Field<bool>("reopenNetworkMenuAfterLeave");
            }, 25f);
            if (failed) yield break;
            string reason = Field<string>("linkError") ?? "";
            Check(reason.Contains("Removed") || reason.Contains("\u79fb\u51fa"),
                "the terminal reason remains 'removed by host', not 'party busy'");
            dfLabel notice = Field<dfLabel>("menuSubtitle");
            Check(notice != null && notice.IsVisible && notice.Text == reason && MenuControlOnScreen(notice),
                "the terminal reason is displayed in the visible menu, not only stored in connection state");
            yield return CaptureLobbyPage("lobby-removal-terminal");
            yield return CaptureRemovalNotice(notice);
        }
        Mark("reliability-removal-checked");
        yield return WaitFor("all four finish the reliability checks", delegate
        {
            return AllMarked("reliability-removal-checked");
        }, 45f);
        if (failed) yield break;
        if (role == "B")
            Check(Field<bool>("HasManualPeer") && Field<byte>("mySlot") == slotBefore
                && Field<uint>("lobbyEpoch") == epochBefore && GameManager.Instance.IsFoyer,
                "the unaffected client keeps its original seat and playable foyer");
        File.WriteAllText(Path.Combine(directory, "lobby-reliability.tsv"),
            "role\tslotBefore\tepochBefore\tsnapshotsDropped\tkicksSeen\tkicksDropped\trejectsSeen\tacksSent"
            + "\tstaleIgnored\trequests\treplies\twrongReplies\tbroadcasts\tfloodSeconds\tminReplyInterval"
            + "\tpending\tpeers\tconnected\n"
            + role + "\t" + slotBefore + "\t" + epochBefore + "\t" + reliabilitySnapshotsDropped
            + "\t" + reliabilityKicksSeen + "\t" + reliabilityKicksDropped + "\t" + reliabilityRejectsSeen
            + "\t" + reliabilityAcksSent + "\t" + reliabilityStaleIgnored + "\t" + reliabilityRequests
            + "\t" + reliabilityReplies + "\t" + reliabilityWrongReplies + "\t" + reliabilityBroadcasts
            + "\t" + reliabilityFloodSeconds.ToString("R", CultureInfo.InvariantCulture)
            + "\t" + reliabilityMinReplyInterval.ToString("R", CultureInfo.InvariantCulture)
            + "\t" + Map("pendingLobbyRemovals").Count + "\t" + Map("peers").Count
            + "\t" + (Field<bool>("HasManualPeer") ? 1 : 0) + "\n");
        yield return BossBarrier("reliability-evidence-written");
        if (failed) yield break;
        if (role == "C" || role == "D")
            yield return CheckRemovalAfterNewRoom(hostBefore);
        yield return BossBarrier("reliability-new-room-checked");
    }

    private IEnumerator CheckRemovalAfterNewRoom(PeerHandle previousHost)
    {
        Check(Field<dfButton>("networkJoinButton").IsVisible, "removed member returns to lobby home");
        if (role == "C")
        {
            Field<dfButton>("networkHostButton").DoClick();
            Check(Field<bool>("hosting") && !Field<bool>("HasManualPeer"),
                "removed C creates a new room through the native IP host button");
            File.WriteAllText(Path.Combine(directory, "new-room-address.txt"),
                "127.0.0.1:" + Field<int>("boundPort"));
        }
        else
        {
            yield return WaitFor("C creates the replacement room", delegate
            {
                return File.Exists(Path.Combine(root, "C/new-room-address.txt"));
            }, 15f);
            if (failed) yield break;
            Field<dfButton>("networkJoinButton").DoClick();
            Field<dfTextbox>("networkAddressInput").Text =
                File.ReadAllText(Path.Combine(root, "C/new-room-address.txt"));
            Field<dfButton>("networkConnectButton").DoClick();
        }
        yield return WaitFor("C and D are admitted to the new room", delegate
        {
            return role == "C" ? Field<bool>("hosting") && Map("peers").Count == 1
                : Field<bool>("HasManualPeer") && Field<byte>("mySlot") == 1
                    && Field<object>("link").ToString() == "Connected";
        }, 20f);
        if (failed) yield break;
        byte newSlot = Field<byte>("mySlot");
        Guid newAttempt = Field<Guid>("admissionAttemptId");
        PeerHandle newHost = Field<PeerHandle>("manualPeer");
        InjectReliabilityPacket(reliabilityLastRemoval, previousHost);
        if (role == "D")
        {
            Check(!previousHost.Equals(newHost)
                && newAttempt != new Guid(Subarray(reliabilityLastRemoval, 24, 16)),
                "the new room has a different authority and a fresh admission attempt");
            // Even a replay routed through the current authority must carry
            // this admission's nonce before it can end the new connection.
            InjectReliabilityPacket(reliabilityLastRemoval, newHost);
        }
        yield return YieldUnscaled(0.75f);
        Check(role == "C" ? Field<bool>("hosting") && Map("peers").Count == 1
            : Field<bool>("HasManualPeer") && Field<byte>("mySlot") == newSlot
                && Field<PeerHandle>("manualPeer").Equals(newHost)
                && Field<Guid>("admissionAttemptId") == newAttempt,
            "late removal from the old room cannot terminate the real replacement room");
        File.WriteAllText(Path.Combine(directory, "lobby-new-room.tsv"),
            "role\tslot\toldRemovalIgnored\n" + role + "\t" + newSlot + "\t1\n");
        yield return CaptureLobbyPage("lobby-replacement-room");
    }

    private IEnumerator CaptureRemovalNotice(dfLabel notice)
    {
        Texture2D frame = null;
        string waitError = null;
        // #241: sample the presented frame inside the waiter; see CaptureLobbyPage/helper comment.
        // The fail callback only records the message; the single Check below reports it once.
        yield return FourPlayerFrameWaitBound.PresentedFrame(this, "lobby-removal-notice", 2f, Log,
            delegate(string message) { waitError = message; },
            delegate { frame = ScreenCapture.CaptureScreenshotAsTexture(1); });
        if (waitError != null || frame == null)
        {
            Check(false, waitError != null ? waitError : "removal notice frame missing after presented-frame wait");
            yield break;
        }
        Color32[] pixels = frame.GetPixels32();
        Rect rect = ControlScreenRect(notice);
        int glyphs = 0;
        for (int y = Mathf.Max(0, (int)rect.yMin); y < Mathf.Min(frame.height, (int)rect.yMax); y++)
            for (int x = Mathf.Max(0, (int)rect.xMin); x < Mathf.Min(frame.width, (int)rect.xMax); x++)
            {
                Color32 pixel = pixels[y * frame.width + x];
                if (pixel.r > 150 && pixel.r > pixel.g + 20 && pixel.r > pixel.b + 20) glyphs++;
            }
        Check(glyphs > 12 && glyphs < rect.width * rect.height / 2,
            "the removal reason has rendered coral glyph pixels, count=" + glyphs);
        UnityEngine.Object.Destroy(frame);
    }
}
