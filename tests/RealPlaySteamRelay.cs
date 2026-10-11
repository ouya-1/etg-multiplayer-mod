// Opt-in real-game test guard: reject any UDP peer other than this role's relay.
using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private string relayRoot;
    private int relayPort;
    private long relaySent, relayReceived, relayViolations;
    private bool relayGateVerified;

    private void InstallSteamRelayGuard()
    {
        relayRoot = Arg("-etgm-real-relay-root");
        if (string.IsNullOrEmpty(relayRoot)) return;
        Check(roles.Length == 2 && File.Exists(Path.Combine(relayRoot, "relay-owned.json")), "relay ownership marker");
        relayPort = role == "A" ? 19177 : 19178;
        Type udp = typeof(EtgMultiplayerPlugin).GetNestedType("UdpTransport", BindingFlags.NonPublic);
        Check(udp != null, "product UDP adapter resolved for no-bypass guard");
        Harmony guard = new Harmony("com.local.etg.realplay.steam-relay");
        guard.Patch(AccessTools.Method(udp, "TrySend"), prefix: new HarmonyMethod(typeof(RealPlayProbe), "RelaySendGuard"));
        guard.Patch(AccessTools.Method(udp, "Receive"), postfix: new HarmonyMethod(typeof(RealPlayProbe), "RelayReceiveGuard"));
        Log("STEAM-RELAY-GUARD loopback=" + relayPort + " single reliable tunnel; native SNS not asserted");
    }
    private bool IsRelay(IPEndPoint endpoint)
    { return endpoint != null && endpoint.Address.Equals(IPAddress.Loopback) && endpoint.Port == relayPort; }
    public static bool RelaySendGuard(PeerHandle __0, ref SendResult __result)
    {
        RealPlayProbe p = instance;
        if (p == null || string.IsNullOrEmpty(p.relayRoot)) return true;
        if (!p.IsRelay(__0.endpoint))
        {
            p.relayViolations++; p.Log("STEAM-RELAY-BYPASS rejected send " + __0.endpoint);
            __result = SendResult.InvalidPacket; return false;
        }
        p.relaySent++;
        return true;
    }
    public static void RelayReceiveGuard(ReceivedPacket __0, ReceiveResult __result)
    {
        RealPlayProbe p = instance;
        if (p == null || string.IsNullOrEmpty(p.relayRoot) || __result != ReceiveResult.Packet) return;
        if (__0 == null || !p.IsRelay(__0.sender))
        { p.relayViolations++; p.Log("STEAM-RELAY-BYPASS unexpected receive"); }
        else p.relayReceived++;
    }
    private IEnumerator CheckSteamRelayGate()
    {
        if (string.IsNullOrEmpty(relayRoot)) yield break;
        yield return Barrier("relay-gate-ready");
        if (role == "A")
            foreach (string end in new[] { "A", "B" }) File.WriteAllText(Path.Combine(Path.Combine(relayRoot, end), "pause"), "test pause");
        yield return Wait("both Steam payload gates paused", delegate {
            return File.Exists(Path.Combine(relayRoot, "A/paused")) && File.Exists(Path.Combine(relayRoot, "B/paused"));
        }, 10f);
        // Drain already accepted Steam/IPC data, then observe actual game adapter counters.
        yield return new WaitForSecondsRealtime(0.5f);
        long beforeReceived = relayReceived, beforeSent = relaySent;
        yield return new WaitForSecondsRealtime(0.8f);
        Check(relayReceived == beforeReceived, "Steam gate stops actual game network receives");
        Check(relaySent > beforeSent, "game continues attempting network sends while Steam gate is shut");
        Check(relayViolations == 0, "no direct game UDP path bypassed relay");
        Log("STEAM-RELAY-GATE received=" + beforeReceived + "->" + relayReceived + " sends=" + beforeSent + "->" + relaySent);
        yield return Barrier("relay-gate-blocked");
        if (role == "A")
            foreach (string end in new[] { "A", "B" }) File.Delete(Path.Combine(Path.Combine(relayRoot, end), "pause"));
        yield return Wait("actual game receives resume through Steam", delegate { return relayReceived > beforeReceived; }, 15f);
        relayGateVerified = true;
        yield return Barrier("relay-gate-resumed");
    }
    private string RecordSteamRelayGuard(string result)
    {
        if (string.IsNullOrEmpty(relayRoot)) return result;
        bool pass = relayGateVerified && relayViolations == 0 && relaySent > 0 && relayReceived > 0;
        File.WriteAllText(Path.Combine(output, "relay-guard.json"), "{\"role\":\"" + role
            + "\",\"gateVerified\":" + (relayGateVerified ? "true" : "false")
            + ",\"violations\":" + relayViolations + ",\"sentAttempts\":" + relaySent
            + ",\"received\":" + relayReceived + ",\"relayPort\":" + relayPort + "}");
        return pass ? result : "FAIL relay bypass/gate evidence incomplete; " + result;
    }
}
