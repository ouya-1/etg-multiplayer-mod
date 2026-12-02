using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public enum SendResult { Sent, BufferConsumed, WouldBlock }
    // #361/#362: the ping production/consumption methods are sliced verbatim from the product
    // (see test_ping_display.ps1); only Unity time/math, the transport send and the peer record
    // are stubbed here. Nothing in this file reimplements RTT, the table or the display rule.
    public static class Time
    {
        public static float unscaledTime;
        public static float realtimeSinceStartup { get { return unscaledTime; } }
    }
    public static class Mathf
    {
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value, MidpointRounding.ToEven); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
    }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object obj) { return obj is PeerHandle && Equals((PeerHandle)obj); }
        public override int GetHashCode() { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot;
            public float rttMs = -1f;
            public float nextPingAt, lastRttSampleAt;
            public byte[] heartbeatPacket;
            public uint lastPeerStamp, lastSentStamp, datagramsSentTo;
            public int rttEchoMisses;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private bool fixtureClient;
        private bool IsClient { get { return fixtureClient; } }
        private byte mySlot;
        private int myFloor, hostFloorCounter;
        private readonly List<KeyValuePair<PeerHandle, byte[]>> sent = new List<KeyValuePair<PeerHandle, byte[]>>();
        private bool throwOnSend;
        private bool verboseLogs;
        private readonly List<string> logged = new List<string>();
        private void LogBoth(string msg) { logged.Add(msg); }
        private SendResult SendTo(byte[] packet, PeerHandle to)
        {
            if (throwOnSend) throw new InvalidOperationException("injected send failure");
            sent.Add(new KeyValuePair<PeerHandle, byte[]>(to, (byte[])packet.Clone()));
            return SendResult.Sent;
        }
        private static void WritePacketHeader(byte[] pkt, byte type, byte slot, Vector3 pos, byte flags, byte anim, ushort floor)
        {
            pkt[4] = type; pkt[5] = slot;
        }

        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
        }
        private static int TableOffset { get { return PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize; } }

        private static EtgMultiplayerPlugin Host(params float[] rtts)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.mySlot = 0;
            for (int i = 0; i < rtts.Length; i++)
            {
                PeerHandle handle = new PeerHandle { id = i + 1 };
                host.peers[handle] = new Peer { assignedSlot = i + 1, rttMs = rtts[i], lastRttSampleAt = Time.unscaledTime };
                host.sendTargets.Add(handle);
            }
            return host;
        }
        private static EtgMultiplayerPlugin Client(byte slot, float ownRtt)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.fixtureClient = true;
            client.mySlot = slot;
            client.peers[new PeerHandle { id = 99 }] = new Peer { assignedSlot = 0, rttMs = ownRtt };
            return client;
        }
        private float[] Shown() { return new float[] { DisplayedPingMs(0), DisplayedPingMs(1), DisplayedPingMs(2), DisplayedPingMs(3) }; }
        private static bool Same(float[] a, float[] b)
        {
            for (int i = 0; i < 4; i++) if (Math.Abs(a[i] - b[i]) > 0.001f) return false;
            return true;
        }
        private static string Text(float[] v) { return v[0] + "/" + v[1] + "/" + v[2] + "/" + v[3]; }

        public static int RunPingDisplayCases()
        {
            // ---- host publishes one frozen four-slot snapshot per window, to every target ----
            Time.unscaledTime = 100f;
            EtgMultiplayerPlugin host = Host(23.4f, 57.6f, 141.2f);
            host.verboseLogs = true;
            host.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            Check(host.sent.Count == 3, "batch-reaches-every-target");
            bool allFlagged = true, identical = true;
            byte[] first = host.sent[0].Value;
            foreach (KeyValuePair<PeerHandle, byte[]> packet in host.sent)
            {
                allFlagged &= (packet.Value[TableOffset] & PingTableFlag) != 0;
                for (int b = 0; b < HeartbeatPingTableSize; b++) identical &= packet.Value[TableOffset + b] == first[TableOffset + b];
            }
            Check(allFlagged && identical, "every-target-gets-the-same-flagged-table");
            float[] expected = { -1f, 23f, 58f, 141f };
            Check(Same(host.Shown(), expected), "host-displays-its-published-snapshot " + Text(host.Shown()));
            Check(!host.pingTableBroadcastDue, "batch-clears-the-broadcast-flag");

            EtgMultiplayerPlugin[] clients = { Client(1, 999f), Client(2, 5f), Client(3, 400f) };
            for (int i = 0; i < clients.Length; i++)
            {
                clients[i].verboseLogs = true;
                clients[i].NotePingReport(host.sent[i].Value, TableOffset);
            }
            bool clientsAgree = true;
            foreach (EtgMultiplayerPlugin client in clients) clientsAgree &= Same(client.Shown(), expected);
            Check(clientsAgree, "all-clients-display-the-host-snapshot-slot-by-slot");
            Check(Math.Abs(clients[0].DisplayedPingMs(1) - 23f) < 0.001f, "client-own-row-reads-the-snapshot-not-its-local-rtt");
            Check(host.logged.Count == 1 && host.logged[0] == "PING-PUBLISH table=--/23/58/141"
                && clients[2].logged.Count == 1 && clients[2].logged[0] == "PING-RECV table=--/23/58/141",
                "publish-and-receive-evidence-lines-carry-the-same-four-values");
            Check(clients[0].DisplayedPingMs(0) < 0f && host.DisplayedPingMs(0) < 0f, "host-row-is-unknown-everywhere");

            EtgMultiplayerPlugin quietHost = Host(23.4f, 57.6f, 141.2f);
            EtgMultiplayerPlugin quietClient = Client(2, 5f);
            quietHost.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            byte[] quietPacket = quietHost.sent[1].Value;
            quietClient.NotePingReport(quietPacket, TableOffset);
            bool sameTable = true;
            for (int index = 0; index < HeartbeatPingTableSize; index++)
                sameTable &= quietPacket[TableOffset + index] == first[TableOffset + index];
            Check(quietHost.logged.Count == 0, "quiet-host-omits-publish-log");
            Check(quietClient.logged.Count == 0, "quiet-client-omits-receive-log");
            Check(sameTable && Same(quietHost.Shown(), expected) && Same(quietClient.Shown(), expected),
                "quiet-mode-keeps-the-wire-table-and-display-values");

            // ---- raw RTT moves but no new window: nobody changes, the host included ----
            host.peers[new PeerHandle { id = 1 }].rttMs = 300f;
            Time.unscaledTime = 102f;
            host.sent.Clear();
            host.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            Check(Math.Abs(host.DisplayedPingMs(1) - 23f) < 0.001f, "host-does-not-read-live-rtt-between-windows");
            Check(host.sent.Count == 3 && (host.sent[0].Value[TableOffset] & PingTableFlag) == 0, "mid-window-heartbeats-carry-no-table");
            clients[0].NotePingReport(host.sent[0].Value, TableOffset);
            Check(Math.Abs(clients[0].DisplayedPingMs(1) - 23f) < 0.001f, "unflagged-heartbeat-leaves-the-snapshot-alone");

            // ---- next window publishes the new value to host and clients alike ----
            Time.unscaledTime = 105.01f;
            host.sent.Clear();
            host.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            clients[1].NotePingReport(host.sent[1].Value, TableOffset);
            Check(Math.Abs(host.DisplayedPingMs(1) - 300f) < 0.001f && Math.Abs(clients[1].DisplayedPingMs(1) - 300f) < 0.001f,
                "next-window-publishes-the-same-new-value-to-both-sides");

            // ---- staleness: age > 15 s is unknown; an unflagged heartbeat never refreshes it ----
            EtgMultiplayerPlugin stale = Client(2, 8f);
            Time.unscaledTime = 200f;
            stale.NotePingReport(host.sent[1].Value, TableOffset);
            Time.unscaledTime = 214.99f; bool fresh = stale.DisplayedPingMs(2) >= 0f;
            Time.unscaledTime = 215.0f; bool edge = stale.DisplayedPingMs(2) >= 0f;
            Time.unscaledTime = 215.01f; bool expired = stale.DisplayedPingMs(2) < 0f;
            Check(fresh && edge && expired, "fifteen-second-boundary-is-exact");
            Check(stale.DisplayedPingMs(2) < 0f && stale.peers[new PeerHandle { id = 99 }].rttMs > 0f,
                "expired-table-shows-unknown-even-with-a-live-local-rtt");
            byte[] plain = (byte[])host.sent[1].Value.Clone();
            plain[TableOffset] = 0;
            stale.NotePingReport(plain, TableOffset);
            Check(stale.DisplayedPingMs(2) < 0f, "ordinary-heartbeat-does-not-renew-an-expired-table");

            Check(Client(1, 30f).DisplayedPingMs(1) < 0f, "no-table-yet-is-unknown-not-local-rtt");

            byte[] unknown = (byte[])host.sent[0].Value.Clone();
            Array.Copy(BitConverter.GetBytes(PingUnknown), 0, unknown, TableOffset + 1 + 3 * 2, 2);
            EtgMultiplayerPlugin partial = Client(3, 12f);
            Time.unscaledTime = 300f;
            partial.NotePingReport(unknown, TableOffset);
            Check(partial.DisplayedPingMs(3) < 0f && partial.DisplayedPingMs(1) >= 0f, "explicit-unknown-slot-shows-unknown");

            // ---- host never accepts a table written by someone else ----
            EtgMultiplayerPlugin guarded = Host(10f);
            Time.unscaledTime = 400f;
            guarded.NotePingReport(host.sent[0].Value, TableOffset);
            Check(guarded.DisplayedPingMs(1) < 0f, "host-ignores-a-flagged-table-from-a-peer");

            // ---- lifecycle: reset and seat release ----
            Time.unscaledTime = 500f;
            EtgMultiplayerPlugin life = Host(40f, 60f);
            life.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            life.InvalidatePingSlot(2);
            Check(life.DisplayedPingMs(2) < 0f && life.DisplayedPingMs(1) >= 0f, "released-seat-value-is-invalidated-at-once");
            Time.unscaledTime = 500.5f;
            life.peers.Remove(new PeerHandle { id = 2 });
            life.sendTargets.RemoveAt(1);
            life.sent.Clear();
            life.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            Check(life.sent.Count == 1 && (life.sent[0].Value[TableOffset] & PingTableFlag) != 0,
                "seat-release-republishes-on-the-next-batch-not-after-the-window");
            life.ClearPingSnapshot();
            Check(life.DisplayedPingMs(1) < 0f, "session-reset-clears-the-snapshot");
            life.sent.Clear();
            life.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128);
            Check((life.sent[0].Value[TableOffset] & PingTableFlag) != 0 && life.DisplayedPingMs(1) >= 0f,
                "first-batch-after-reset-publishes-again");

            // ---- the broadcast flag never leaks out of its batch ----
            EtgMultiplayerPlugin leaky = Host(20f);
            Time.unscaledTime = 600f;
            leaky.throwOnSend = true;
            bool threw = false;
            try { leaky.SendHeartbeatBatch(Vector3.zero, 0, 0, 0, 128); } catch (InvalidOperationException) { threw = true; }
            leaky.throwOnSend = false;
            Check(threw && !leaky.pingTableBroadcastDue, "failed-batch-still-clears-the-flag");
            leaky.SendHeartbeatTo(new PeerHandle { id = 1 }, 0, Vector3.zero, 0, 0, 0, 0, 0);
            Check((leaky.sent[leaky.sent.Count - 1].Value[TableOffset] & PingTableFlag) == 0, "prompt-reply-after-a-batch-carries-no-table");

            Console.WriteLine("PING-DISPLAY " + (failures == 0 ? "PASS" : "FAIL") + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class PingDisplayProgram
    {
        public static int Main() { return EtgMultiplayerPlugin.RunPingDisplayCases(); }
    }
}
