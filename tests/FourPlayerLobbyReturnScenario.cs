using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool returnFaultArmed, returnBusyProbe;
    private int returnPacketsDropped, returnIncomingBlocked, returnOutgoingBlocked;
    private int returnReloads, returnNotificationsSent, returnBusyRejections;
    private byte[] returnFirstPacket;
    private PeerHandle returnProbeHandle;

    private bool ReconnectLobbyReturn
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode") == "lobby-return"; }
    }

    private bool ReconnectLobbyExpiry
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode") == "lobby-expiry"; }
    }

    private bool ReturnBlackoutActive()
    {
        if (ReconnectLobbyExpiry)
            return returnFaultArmed && role == "C"
                && File.Exists(Path.Combine(root, "A/return-expiry-started.ok"));
        return returnFaultArmed && role == "B"
            && File.Exists(Path.Combine(root, "A/return-started.ok"))
            && !File.Exists(Path.Combine(root, "A/reconnect-offline-observed.ok"));
    }

    private void InstallLobbyReturnHooks(Harmony harmony)
    {
        if (!ReconnectLobbyReturn && !ReconnectLobbyExpiry) return;
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandlePacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("FaultLobbyReturnIncoming")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("FaultLobbyReturnOutgoing")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("EnterFoyerRestart", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveLobbyReturnReload")));
    }

    public static bool FaultLobbyReturnIncoming(byte[] data, PeerHandle from)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || data == null || data.Length < 8) return true;
        if (test.ReturnBlackoutActive())
        {
            test.returnIncomingBlocked++;
            return false;
        }
        if (!test.returnFaultArmed || data[4] != 0x83 || data[6] != 255
            || !test.Field<PeerHandle>("manualPeer").Equals(from)) return true;
        if (test.role == "C" || (test.role == "D"
            && !File.Exists(Path.Combine(test.root, "C/return-client-restored.ok"))))
        {
            test.returnPacketsDropped++;
            return false;
        }
        return true;
    }

    public static bool FaultLobbyReturnOutgoing(byte[] __0, PeerHandle __1)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || __0 == null || __0.Length < 8) return true;
        if (test.ReturnBlackoutActive())
        {
            test.returnOutgoingBlocked++;
            return false;
        }
        if (test.role == "A" && __0[4] == 0x83)
        {
            test.returnNotificationsSent++;
            if (__0[6] == 255 && test.returnFirstPacket == null)
                test.returnFirstPacket = (byte[])__0.Clone();
        }
        if (test.returnBusyProbe && __1.Equals(test.returnProbeHandle)
            && __0[4] == 0x08 && __0[6] == 3) test.returnBusyRejections++;
        return true;
    }

    public static void ObserveLobbyReturnReload()
    {
        if (activeScenario != null) activeScenario.returnReloads++;
    }

    private bool NativeReturnReady()
    {
        GameManager gm = GameManager.Instance;
        return gm != null && gm.IsFoyer && !gm.IsLoadingLevel && !Foyer.DoMainMenu
            && !Field<bool>("sessionStarted") && gm.PrimaryPlayer != null
            && !gm.PrimaryPlayer.IsInputOverridden
            && gm.PrimaryPlayer.CurrentInputState == PlayerInputState.FoyerInputOnly
            && Pixelator.Instance != null && Pixelator.Instance.fade >= 0.99f;
    }

    private IEnumerator CaptureReturnFoyer(string stage)
    {
        float deadline = Time.realtimeSinceStartup + 15f;
        int stable = 0;
        bool savedPending = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForEndOfFrame();
            Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
            if (frame == null) { stable = 0; yield return null; continue; }
            Color32[] pixels = frame.GetPixels32();
            HashSet<uint> colors = new HashSet<uint>();
            int bright = 0, samples = 0;
            int stride = Math.Max(1, pixels.Length / 4096);
            for (int i = 0; i < pixels.Length; i += stride)
            {
                Color32 pixel = pixels[i];
                colors.Add((uint)(pixel.r << 16 | pixel.g << 8 | pixel.b));
                if (pixel.r + pixel.g + pixel.b > 90) bright++;
                samples++;
            }
            bool visible = NativeReturnReady() && colors.Count > 64 && bright * 100 > samples;
            stable = visible ? stable + 1 : 0;
            if (!visible && !savedPending)
            {
                File.WriteAllBytes(Path.Combine(directory, stage + "-pending.png"), frame.EncodeToPNG());
                savedPending = true;
                Log("RETURN-RENDER waiting colors=" + colors.Count + " bright=" + bright
                    + " fade=" + (Pixelator.Instance == null ? -1f : Pixelator.Instance.fade)
                    + " " + DescribeWorld());
            }
            if (stable >= 3)
            {
                File.WriteAllBytes(Path.Combine(directory, stage + ".png"), frame.EncodeToPNG());
                UnityEngine.Object.Destroy(frame);
                Check(true, stage + " has three consecutive playable, nonblank rendered frames");
                yield break;
            }
            UnityEngine.Object.Destroy(frame);
            yield return YieldUnscaled(0.2f);
        }
        Check(false, stage + " remains unplayable or blank after the native return");
    }

    private void ProbeStrangerDuringReturn()
    {
        int peersBefore = Map("peers").Count, participantsBefore = Map("participants").Count;
        byte[] hello = new byte[ContentManifest.HelloSize];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, hello, 0, 4);
        hello[4] = 0x09;
        hello[6] = (byte)WireProtocol.Revision;
        Array.Copy(Guid.NewGuid().ToByteArray(), 0, hello, 8, 16);
        Array.Copy(Guid.NewGuid().ToByteArray(), 0, hello, 24, 16);
        Array.Copy(BitConverter.GetBytes(Field<uint>("contentFingerprint")), 0,
            hello, ContentManifest.HelloFingerprintOffset, 4);
        Array.Copy(Guid.NewGuid().ToByteArray(), 0, hello, ContentManifest.HelloAttemptOffset, 16);
        returnProbeHandle = new PeerHandle { id = 999997, endpoint = new IPEndPoint(IPAddress.Loopback, 18899) };
        returnBusyProbe = true;
        try { InvokeWith("HandlePacket", hello, returnProbeHandle); }
        finally { returnBusyProbe = false; }
        Check(returnBusyRejections == 1 && Map("peers").Count == peersBefore
            && Map("participants").Count == participantsBefore && Map("lobbyHolds").Contains(2),
            "an unknown identity is explicitly refused without consuming the returning member's seat");
    }

    private IEnumerator RunLobbyReturnExpiryScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        Guid heldIdentity = Guid.Empty;
        if (role == "A")
            heldIdentity = Value<Guid>(InvokeWith("FindPeerBySlot", 2), "participantId");
        returnFaultArmed = true;
        yield return BossBarrier("return-expiry-armed");
        if (failed) yield break;
        if (role == "A")
        {
            float blackoutStarted = Time.realtimeSinceStartup;
            Mark("return-expiry-started");
            InvokeWith("RestartToFoyer");
            yield return WaitFor("return creates a real held seat for the silent client", delegate
            {
                return Field<bool>("lobbyReturning") && Map("lobbyHolds").Contains(2)
                    && InvokeWith("FindPeerBySlot", 2) == null && Map("peers").Count == 2;
            }, 25f);
            if (failed) yield break;
            float observed = Time.unscaledTime;
            float expires = (float)Map("lobbyHolds")[2];
            float wallObserved = Time.realtimeSinceStartup;
            Check(expires - observed > 28f && expires - observed <= 30.01f
                && Map("participants").Contains(heldIdentity),
                "the product assigns its unchanged 30-second recovery window");
            if (failed) yield break;
            bool retained = true;
            while (Time.unscaledTime < expires)
            {
                if (!Map("lobbyHolds").Contains(2) || !Map("participants").Contains(heldIdentity)
                    || !Field<bool>("lobbyReturning") || Field<bool>("sessionStarted")
                    || (float)Map("lobbyHolds")[2] != expires)
                {
                    retained = false;
                    break;
                }
                yield return null;
            }
            Check(retained, "the identity and held seat remain intact until their actual deadline");
            if (failed) yield break;
            yield return WaitFor("the native deadline releases the absent member and completes return", delegate
            {
                return !Map("lobbyHolds").Contains(2) && !Map("participants").Contains(heldIdentity)
                    && !Map("remotePlayers").Contains(2) && !Map("ghosts").Contains(2)
                    && Field<byte>("lobbyMembers") == 11 && !Field<bool>("lobbyReturning");
            }, 12f);
            if (failed) yield break;
            float released = Time.unscaledTime;
            float wallWait = Time.realtimeSinceStartup - wallObserved;
            float blackout = Time.realtimeSinceStartup - blackoutStarted;
            Check(released >= expires && wallWait > 28f && blackout > 30f
                && Map("participants").Count == 2 && Map("peers").Count == 2,
                "the hold genuinely expires in real time with only the two surviving clients retained");
            File.WriteAllText(Path.Combine(directory, "lobby-expiry-host.tsv"),
                "observed\texpires\treleased\twallWait\tblackout\tmembers\tretainedBeforeDeadline\n"
                + observed.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + expires.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + released.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + wallWait.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + blackout.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + Field<byte>("lobbyMembers") + "\t1\n");
            Mark("return-expiry-released");
        }
        else
        {
            yield return WaitFor("the host observes actual hold expiry", delegate
            {
                return File.Exists(Path.Combine(root, "A/return-expiry-released.ok"));
            }, 65f);
            if (failed) yield break;
        }
        if (role == "C")
            Check(returnIncomingBlocked > 0 && returnOutgoingBlocked > 0,
                "the expired client really remained offline in both directions");
        else
        {
            yield return WaitFor("the surviving three-player foyer is playable", delegate
            {
                return NativeReturnReady() && Field<byte>("lobbyMembers") == 11
                    && (Field<byte>("lobbyFoyerMask") & 11) == 11
                    && Map("remotePlayers").Count == 2 && Map("ghosts").Count == 2;
            }, 25f);
            if (failed) yield break;
            yield return CaptureReturnFoyer("return-expiry-foyer");
        }
        yield return BossBarrier("return-expiry-ready-for-next-run");
        if (failed) yield break;
        if (role != "C")
        {
            yield return AssembleNativeFoyer(438273, 11);
            if (failed) yield break;
            yield return WaitFor("the three remaining players start the next shared run", delegate
            {
                return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON)
                    && Field<bool>("lobbyGameplayBegun") && !GameManager.Instance.PrimaryPlayer.IsInputOverridden
                    && Map("remotePlayers").Count == 2 && Map("ghosts").Count == 2;
            }, 90f);
            if (failed) yield break;
            WriteState("return-expiry-next-run");
            yield return Capture("return-expiry-next-run");
        }
        else
        {
            yield return WaitFor("all three surviving clients finish the next-run check", delegate
            {
                foreach (string survivor in new string[] { "A", "B", "D" })
                    if (!File.Exists(Path.Combine(root, survivor + "/return-expiry-next-run.tsv"))) return false;
                return true;
            }, 110f);
            if (failed) yield break;
            File.WriteAllText(Path.Combine(directory, "lobby-expiry-outage.tsv"),
                "blockedIncoming\tblockedOutgoing\n" + returnIncomingBlocked + "\t" + returnOutgoingBlocked + "\n");
        }
        yield return BossBarrier("return-expiry-complete");
    }

    private IEnumerator RunLobbyReturnScenario()
    {
        if (RejoiningTest)
        {
            yield return OpenRejoinedMenu();
            if (failed) yield break;
            yield return WaitFor("new process rejoins the ongoing return at its original seat", delegate
            {
                return NativeReturnReady() && Field<bool>("HasManualPeer") && Field<byte>("mySlot") == 2;
            }, 45f);
            if (failed) yield break;
            string[] before = File.ReadAllLines(Path.Combine(directory, "return-before.tsv"))[1].Split('\t');
            Check(Field<Guid>("participantId").ToString("N") == before[0]
                && (int)GameManager.Instance.PrimaryPlayer.characterIdentity == int.Parse(before[1]),
                "return-time restart preserves the participant and selected native character");
            Check(returnReloads == 0 && Field<long>("clientRecoveryRestores") == 0,
                "a new process enters the existing foyer without quick restart or restoring the retired run");
            Mark("return-client-restored");
        }
        else
        {
            yield return RunFoyerScenario();
            if (failed) yield break;
            GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
            string originalEndpoint = "", originalProcess = "", bProcess = "";
            if (role == "A")
            {
                object c = InvokeWith("FindPeerBySlot", 2), b = InvokeWith("FindPeerBySlot", 1);
                originalEndpoint = Value<PeerHandle>(c, "handle").ToString();
                originalProcess = Value<Guid>(c, "processIdentity").ToString("N");
                bProcess = Value<Guid>(b, "processIdentity").ToString("N");
                typeof(EtgMultiplayerPlugin).GetField("foyerRestartSequence", Hidden).SetValue(mod, (byte)254);
            }
            else typeof(EtgMultiplayerPlugin).GetField("appliedFoyerRestartSequence", Hidden).SetValue(mod, (byte)254);
            if (role == "C")
            {
                yield return WaitFor("return-time restart has a durable recovery journal", delegate
                {
                    return Field<object>("availableClientJournal") != null
                        && File.Exists(Field<string>("clientRecoveryPath"));
                }, 15f);
                if (failed) yield break;
                File.WriteAllText(Path.Combine(directory, "return-before.tsv"),
                    "participant\tcharacter\n" + Field<Guid>("participantId").ToString("N") + "\t"
                    + (int)GameManager.Instance.PrimaryPlayer.characterIdentity + "\n");
            }
            returnFaultArmed = true;
            yield return BossBarrier("return-faults-ready");
            if (failed) yield break;
            if (role == "A")
            {
                Mark("return-started");
                InvokeWith("RestartToFoyer");
            }
            if (role == "C")
            {
                yield return WaitFor("authority starts returning before C is terminated", delegate
                {
                    return File.Exists(Path.Combine(root, "A/return-started.ok")) && returnPacketsDropped > 0;
                }, 15f);
                if (failed) yield break;
                Mark("reconnect-kill-ready");
                while (true) yield return null;
            }
            if (role == "A")
            {
                yield return WaitFor("returning host retains both expired B and C connections", delegate
                {
                    return Field<bool>("lobbyReturning") && Map("lobbyHolds").Contains(1)
                        && Map("lobbyHolds").Contains(2) && Map("peers").Count == 1
                        && InvokeWith("FindPeerBySlot", 1) == null && InvokeWith("FindPeerBySlot", 2) == null;
                }, 22f);
                if (failed) yield break;
                float expires = (float)Map("lobbyHolds")[2];
                Check(Map("participants").Count == 3 && Field<int>("foyerRestartRemaining") == 0
                    && Field<byte[]>("foyerRestartPacket") != null,
                    "the return stays open and keeps retransmitting after the initial four retries");
                ProbeStrangerDuringReturn();
                File.WriteAllBytes(Path.Combine(directory, "return-first-packet.bin"), returnFirstPacket);
                Mark("reconnect-offline-observed");
                yield return WaitFor("original C is attached during return with a fresh endpoint", delegate
                {
                    object c = InvokeWith("FindPeerBySlot", 2);
                    return c != null && !Map("lobbyHolds").Contains(2);
                }, 27f);
                if (failed) yield break;
                object restored = InvokeWith("FindPeerBySlot", 2);
                float remaining = expires - Time.unscaledTime;
                Check(remaining > 0f && Map("participants").Count == 3
                    && Value<PeerHandle>(restored, "handle").ToString() != originalEndpoint
                    && Value<Guid>(restored, "processIdentity").ToString("N") != originalProcess,
                    "the restarted member changes process and endpoint before its real 30-second hold expires");
                yield return WaitFor("B recovers the same process after bidirectional blackout", delegate
                {
                    object b = InvokeWith("FindPeerBySlot", 1);
                    return b != null && !Map("lobbyHolds").Contains(1)
                        && Value<Guid>(b, "processIdentity").ToString("N") == bProcess;
                }, 15f);
                if (failed) yield break;
                File.WriteAllText(Path.Combine(directory, "return-host.tsv"),
                    "held\tendpointChanged\tprocessChanged\tremaining\tstrangerRejected\n1\t1\t1\t"
                    + remaining.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + returnBusyRejections + "\n");
            }
            yield return WaitFor("C completes its return-time native-menu rejoin", delegate
            {
                return File.Exists(Path.Combine(root, "C/return-client-restored.ok"));
            }, 90f);
            if (failed) yield break;
        }
        returnFaultArmed = false;
        yield return WaitFor("all four return to a playable native foyer", delegate
        {
            return NativeReturnReady() && ReadyPlayers(0)
                && (role != "A" || (!Field<bool>("lobbyReturning") && Map("lobbyHolds").Count == 0));
        }, 40f);
        if (failed) yield break;
        if (role == "B")
            Check(returnIncomingBlocked > 0 && returnOutgoingBlocked > 0,
                "the same-process interruption actually blocked traffic in both directions");
        if (role == "D")
            Check(returnPacketsDropped > 4, "D recovers after more than the original four return retries were lost");
        yield return BossBarrier("return-recovered");
        if (failed) yield break;
        yield return CaptureReturnFoyer("return-recovered-foyer");
        if (failed) yield break;
        yield return BossBarrier("return-recovered-captured");
        if (failed) yield break;
        yield return AssembleNativeFoyer(438272);
        yield return WaitFor("recovered party starts its next shared run", delegate
        {
            return ReadyPlayers(1) && RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON)
                && Field<bool>("lobbyGameplayBegun") && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 90f);
        if (failed) yield break;
        WriteState("return-next-run");
        yield return BossBarrier("return-next-run-ready");
        if (failed) yield break;
        int beforeReloads = returnReloads;
        if (role == "A") InvokeWith("RestartToFoyer");
        yield return WaitFor("restart sequence wraps from 255 to 1 and returns exactly once", delegate
        {
            return NativeReturnReady() && ReadyPlayers(0)
                && (role != "A" || !Field<bool>("lobbyReturning"))
                && Field<byte>(role == "A" ? "foyerRestartSequence" : "appliedFoyerRestartSequence") == 1;
        }, 50f);
        if (failed) yield break;
        Check(returnReloads == beforeReloads + 1, "the wrapped return performs exactly one native reload");
        if (role != "A")
        {
            byte[] old = File.ReadAllBytes(Path.Combine(root, "A/return-first-packet.bin"));
            InvokeWith("HandlePacket", old, Field<PeerHandle>("manualPeer"));
            old[6] = 1;
            InvokeWith("HandlePacket", old, Field<PeerHandle>("manualPeer"));
            old[6] = 0;
            InvokeWith("HandlePacket", old, Field<PeerHandle>("manualPeer"));
            yield return YieldUnscaled(0.75f);
            Check(returnReloads == beforeReloads + 1 && !Field<bool>("pendingFoyerRestart")
                && Field<byte>("appliedFoyerRestartSequence") == 1 && NativeReturnReady(),
                "old, duplicate and zero restart sequences cannot reload the wrapped foyer");
        }
        File.WriteAllText(Path.Combine(directory, "lobby-return.tsv"),
            "role\tslot\tsequence\treloads\tdropped\tblockedIncoming\tblockedOutgoing\n"
            + role + "\t" + Field<byte>("mySlot") + "\t"
            + Field<byte>(role == "A" ? "foyerRestartSequence" : "appliedFoyerRestartSequence") + "\t"
            + returnReloads + "\t" + returnPacketsDropped + "\t" + returnIncomingBlocked + "\t"
            + returnOutgoingBlocked + "\n");
        yield return CaptureReturnFoyer("return-wrapped-foyer");
        if (failed) yield break;
        yield return BossBarrier("return-evidence-written");
    }
}
