using System;
using System.Collections.Generic;

// Actual scheduler and packet builder are extracted by the runner.
// Only transport, clock, config and connection records are test doubles.
public partial class Product
{
    private class Config { public bool Value = true; }
    private static class Time { public static float unscaledTime; }
    private struct PeerHandle { public int id; }
    private class SteamSocketsTransport
    {
        public int blocked;
        public bool IsPeerCongested(PeerHandle peer) { return peer.id == blocked; }
    }
    private enum SendResult { Sent, BufferConsumed, WouldBlock, Dropped, NotConnected, InvalidPacket }
    private class Peer
    {
        public int assignedSlot, layoutFloor;
        public uint layoutHash;
        public float lastRx;
        public Guid incarnationId = Guid.NewGuid();
        public GenAuthoritySendState genAuthoritySend;
    }
    private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
    private readonly List<Tuple<int, int>> sent = new List<Tuple<int, int>>();
    private Config cfgBoundedGenAuthority = new Config();
    private bool IsClient, hosting = true, sessionStarted = true;
    private int hostGenAuthorityFloor = 1, hostFloorCounter = 1, hostGenAuthorityCursor;
    private uint hostGenAuthorityEpoch = 9, sessionEpoch = 9;
    private byte[] hostGenAuthorityBytes = new byte[35168], hostGenAuthorityDigest = new byte[32];
    private float hostGenAuthorityNextSend;
    private object activeTransport;
    private const int MaxPeers = 3, GenAuthorityChunkBytes = 1100, GenAuthorityHeaderSize = 56;
    private const float PeerTimeout = 15f;
    private const uint Magic = 0x4D475445;
    private const byte MsgGenAuthority = 0xAE, ProtocolRevision = 78;
    private SendResult nextResult = SendResult.Sent;
    private SendResult TrySendWorldPacketToPeer(byte[] bytes, PeerHandle target)
    {
        if (nextResult == SendResult.Sent || nextResult == SendResult.BufferConsumed)
            sent.Add(Tuple.Create(target.id, BitConverter.ToInt32(bytes, 20)));
        return nextResult;
    }
    private bool BroadcastWorldPacket(byte[] bytes)
    {
        foreach (PeerHandle key in peers.Keys) TrySendWorldPacketToPeer(bytes, key);
        return true;
    }
    private Peer Add(int id)
    {
        Peer peer = new Peer { assignedSlot = id };
        peers.Add(new PeerHandle { id = id }, peer);
        return peer;
    }
    private void Tick(float seconds) { Time.unscaledTime = seconds; TickGenAuthorityBroadcast(); }
    private static int checks, failures;
    private static void Check(bool ok, string label)
    {
        checks++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        if (!ok) failures++;
    }
    public static int Main()
    {
        Product p = new Product();
        Peer a = p.Add(1);
        p.Tick(0);
        Check(p.sent.Count == 24 && a.genAuthoritySend.cursor == 26400, "first tick bounded");
        p.Tick(.05f);
        Check(p.sent.Count == 24, "tick interval");
        p.Tick(.11f);
        Check(p.sent.Count == 32 && a.genAuthoritySend.cursor == 0, "tail completes without wrap burst");
        p.Tick(.5f);
        Check(p.sent.Count == 32, "repair cooldown");
        p.Tick(1.12f);
        Check(p.sent.Count == 56, "repair restarts for loss recovery");
        a.layoutFloor = 1; a.layoutHash = 123;
        p.Tick(1.3f);
        Check(p.sent.Count == 56, "layout receipt stops producer");
        a.layoutHash = 0; a.lastRx = PeerTimeout;
        p.Tick(1.5f);
        Check(p.sent.Count == 56, "expired peer skipped");

        foreach (SendResult result in new[] { SendResult.WouldBlock, SendResult.Dropped,
                    SendResult.NotConnected, SendResult.InvalidPacket })
        {
            p = new Product(); a = p.Add(1); p.nextResult = result; p.Tick(0);
            Check(a.genAuthoritySend.cursor == 0 && p.sent.Count == 0, result + " keeps cursor");
            p.nextResult = SendResult.BufferConsumed; p.Tick(.11f);
            Check(a.genAuthoritySend.cursor == 26400, result + " resumes exact cursor");
        }
        p = new Product(); a = p.Add(1); Peer b = p.Add(2); Peer c = p.Add(3);
        p.Tick(0);
        Check(p.sent.Count == 24 && a.genAuthoritySend.cursor == 8800
            && b.genAuthoritySend.cursor == 8800 && c.genAuthoritySend.cursor == 8800, "three-peer budget fairness");
        p.activeTransport = new SteamSocketsTransport { blocked = 1 };
        p.Tick(.11f);
        Check(a.genAuthoritySend.cursor == 8800 && b.genAuthoritySend.cursor == 17600, "congested peer isolated");
        a.incarnationId = Guid.NewGuid(); p.activeTransport = null; p.Tick(.22f);
        Check(a.genAuthoritySend.cursor == 8800, "rebound incarnation starts at zero");
        p.hostGenAuthorityBytes = new byte[1101]; p.Tick(.33f);
        Check(a.genAuthoritySend.cursor == 0 && a.genAuthoritySend.snapshot.Length == 1101, "new capture resets all cursors");
        int before = p.sent.Count;
        p.hostGenAuthorityEpoch++; p.Tick(.44f);
        Check(p.sent.Count == before, "epoch mismatch cannot emit");
        p.hostGenAuthorityEpoch = p.sessionEpoch; p.hostGenAuthorityFloor = 2; p.Tick(.55f);
        Check(p.sent.Count == before, "floor mismatch cannot emit");
        p.hostFloorCounter = 2; p.hostGenAuthorityBytes = new byte[2201]; p.Tick(.66f);
        Check(p.sent.Count == before + 9, "new floor snapshot ignores prior cooldown");

        // Simulate losing a different chunk in the first cycle. Later cycles
        // must still offer every offset without changing any ready flag.
        p = new Product(); a = p.Add(1); p.hostGenAuthorityBytes = new byte[2500];
        p.Tick(0); p.Tick(1.01f);
        Check(p.sent.Count == 6 && p.sent[0].Item2 == 0 && p.sent[3].Item2 == 0
            && p.sent[5].Item2 == 2200 && a.layoutHash == 0, "full repair cycle preserves readiness authority");
        p = new Product(); p.Add(1); p.cfgBoundedGenAuthority.Value = false;
        p.Tick(0); p.Tick(.11f);
        Check(p.sent.Count == 48, "explicit legacy rollback preserves old burst");
        p = new Product(); p.Add(1); p.IsClient = true; p.Tick(0);
        Check(p.sent.Count == 0, "client cannot broadcast");
        p.IsClient = false; p.sessionStarted = false; p.Tick(.11f);
        Check(p.sent.Count == 0, "inactive session cannot broadcast");
        p.sessionStarted = true; p.hosting = false; p.Tick(.22f);
        Check(p.sent.Count == 0, "non-host cannot broadcast");
        Console.WriteLine("SCHEDULER checks=" + checks + " failures=" + failures + " runtime=offline-extracted");
        return failures == 0 ? 0 : 1;
    }
}
