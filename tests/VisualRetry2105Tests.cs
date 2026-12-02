using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public sealed class CurrencyPickup { public readonly Transform transform = new Transform(); }
    public sealed class Transform { public Vector2 position; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if BASELINE
        private const string mode = "baseline";
#else
        private const string mode = "candidate";
#endif
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 10f;
        private bool hosting = true, IsClient, sessionStarted = true, TransportReady = true;
        private uint sessionEpoch = 1;
        private Guid wireSessionId = Guid.NewGuid();
        private int mySlot = 1, myFloor = 2, hostFloorCounter = 2;
        private PeerHandle manualPeer = new PeerHandle { id = 2 };
        private bool HasManualPeer { get { return manualPeer.IsValid; } }
        private sealed class Peer { public int assignedSlot; public float lastRx; public bool refused, ready = true; }
        private sealed class ResetFrame { public int phase; }
        private sealed class ResetPlan { public bool worldStarted; public readonly ResetFrame frame = new ResetFrame(); }
        private ResetPlan gunSoulReset;
        private object playerBurnBurstScope;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private sealed class TerminalIndex
        {
            internal readonly HashSet<uint> ids = new HashSet<uint>();
            public bool IsTerminal(uint id) { return ids.Contains(id); }
        }
        private readonly TerminalIndex coinTerminals = new TerminalIndex();
        private readonly List<uint> sentCoins = new List<uint>();
        private readonly HashSet<uint> visibleCoins = new HashSet<uint>();
        private uint droppedCoin;
        private byte[] lastCoinPacket;
        private readonly List<uint> healthyBurn = new List<uint>(), refusedBurn = new List<uint>();
        private int refusedAttempts;

        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private bool PeerSendable(PeerHandle target) { return peers[target].ready; }
        private void BroadcastWorldPacket(byte[] packet)
        {
            uint id = BitConverter.ToUInt32(packet, 6);
            sentCoins.Add(id);
            lastCoinPacket = packet;
            if (id == droppedCoin) { droppedCoin = 0; return; }
            visibleCoins.Add(id);
        }
        private SendResult TrySendTo(byte[] packet, PeerHandle target)
        {
            if (packet[WireProtocol.EnvelopeSize + 4] != PlayerBurnBurstWire.Message
                || BitConverter.ToUInt32(packet, WireProtocol.OffsetOriginBinding) != 31u)
                throw new InvalidOperationException("Not the actual burn packet or binding");
            uint id = BitConverter.ToUInt32(packet, WireProtocol.EnvelopeSize + PlayerBurnBurstWire.HeaderSize);
            if (target.id == 2)
            {
                refusedAttempts++;
                if (peers[target].refused) return SendResult.WouldBlock;
                refusedBurn.Add(id);
            }
            else healthyBurn.Add(id);
            return SendResult.Sent;
        }

        private static int checks, failures;
        private static void Check(bool value, string tag)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + tag); } }
        private WorldCoin AddCoin(uint id, bool live = true, bool meta = false)
        {
            WorldCoin coin = new WorldCoin { coinId = id, phase = CoinPhaseGrounded, amount = 1, revision = 1,
                spawnedAt = 10f, pickup = live ? new CurrencyPickup() : null, isMeta = meta };
            worldCoins.Add(id, coin);
            return coin;
        }
        private void CoinCoverage()
        {
            droppedCoin = 80;
            for (uint id = 1; id <= 80; id++) BroadcastWorldPacket(BuildCoinSpawn(AddCoin(id)));
            Check(sentCoins.Count == 80 && visibleCoins.Count == 79 && !visibleCoins.Contains(80), "drop only the tail's first real wire packet");
            sentCoins.Clear();
            ResendGroundedCoinSpawns(10.61f);
            Check(sentCoins.Count == 32 && !visibleCoins.Contains(80), "first retry obeys budget");
            ResendGroundedCoinSpawns(10.70f);
            Check(sentCoins.Count == 32, "no early resend");
            ResendGroundedCoinSpawns(11.22f); ResendGroundedCoinSpawns(11.83f);
            int unique = new HashSet<uint>(sentCoins).Count;
            bool tailRecovered = visibleCoins.Contains(80);
#if BASELINE
            Check(unique == 32 && !tailRecovered, "baseline reproduces head-only service and lost tail");
#else
            Check(unique == 80 && tailRecovered && sentCoins[79] == 80, "every tail coin recovered within three rounds");
#endif
            Check(sentCoins.Count == 96 && coinSpawnResends == 96, "no packet increase over three resend rounds");
            Console.WriteLine("COIN_2105 mode={0} first=80 retry=96 distinct={1} tailRecovered={2}", mode, unique, tailRecovered);

            var filtered = new EtgMultiplayerPlugin();
            filtered.AddCoin(1, false); filtered.AddCoin(2, false, true);
            filtered.AddCoin(3); filtered.coinTerminals.ids.Add(3);
            filtered.AddCoin(4).phase = 0;
            filtered.AddCoin(5).spawnedAt = -10f;
            filtered.ResendGroundedCoinSpawns(11f);
            Check(filtered.sentCoins.Count == 1 && filtered.sentCoins[0] == 2
                && BitConverter.ToUInt64(filtered.lastCoinPacket, CoinSpawnPacketSize) == filtered.coinNamespace,
                "resend filters terminal, expired, nongrounded and missing ordinary views; meta keeps namespace");
            filtered.ResendGroundedCoinSpawns(31f);
            Check(filtered.sentCoins.Count == 1, "lease expires without emitting");
#if !BASELINE
            var churn = new EtgMultiplayerPlugin();
            for (uint id = 1; id <= 70; id++) churn.AddCoin(id);
            churn.ResendGroundedCoinSpawns(10.61f);
            for (uint id = 1; id <= 32; id++) churn.worldCoins.Remove(id);
            churn.coinTerminals.ids.Add(33);
            churn.AddCoin(71);
            churn.ResendGroundedCoinSpawns(11.22f);
            Check(churn.sentCoins[32] == 34 && churn.sentCoins[63] == 65, "removed cursor and ineligible entries do not skip next live IDs");
            churn.ResendGroundedCoinSpawns(11.83f);
            Check(churn.sentCoins[64] == 66 && churn.sentCoins[69] == 71 && churn.sentCoins[70] == 34, "wraps without skipping new tail or restarting at stale head");
#endif
        }

        private void Burn(uint id)
        { EnqueuePlayerBurnBurst((byte)(IsClient ? mySlot : 0), 31, new PlayerBurnBurstWire.Record { eventId = id }); }
        private Peer AddPeer(int id, bool refused = false)
        {
            var peer = new Peer { assignedSlot = id, refused = refused };
            peers.Add(new PeerHandle { id = id }, peer);
            return peer;
        }
        private void BurnCoverage()
        {
            Time.unscaledTime = 0f;
            AddPeer(1); Peer blocked = AddPeer(2, true);
            for (uint id = 1; id <= 8; id++) Burn(id);
            for (int tick = 0; tick < 240; tick++) { Time.unscaledTime = tick * .01f; TickPlayerBurnBurst(); }
            int blockedCount = refusedAttempts;
            Check(healthyBurn.Count == 8 && refusedBurn.Count == 0 && healthyBurn[7] == 8,
                "healthy peer sends all eight including the tail while another is blocked");
#if BASELINE
            Check(blockedCount == 240 && playerBurnBurstQueue.Count == 8, "baseline retries every tick and retains stale tail");
#else
            Check(blockedCount <= 8 && blockedCount >= 6 && playerBurnBurstQueue.Count == 0
                && playerBurnBurstExpired == 8, "backoff limits work and TTL clears all eight visuals");
#endif
            blocked.refused = false;
            Burn(9); TickPlayerBurnBurst();
#if BASELINE
            Check(refusedBurn.Count == 9 && refusedBurn[0] == 1, "baseline replays stale visuals along with fresh event");
#else
            Check(refusedBurn.Count == 1 && refusedBurn[0] == 9 && healthyBurn.Count == 9, "new event sends immediately after expired visuals");
#endif
            Console.WriteLine("BURN_2105 mode={0} ticks=240 blockedAttempts={1} healthyWhileBlocked=8 recoveredPackets={2}",
                mode, blockedCount, refusedBurn.Count);

            var recovery = new EtgMultiplayerPlugin();
            Time.unscaledTime = 0f;
            recovery.AddPeer(1); blocked = recovery.AddPeer(2, true);
            recovery.Burn(21); recovery.TickPlayerBurnBurst();
            Time.unscaledTime = .01f;
            recovery.Burn(22); recovery.TickPlayerBurnBurst();
            Check(recovery.healthyBurn.Count == 2 && recovery.healthyBurn[1] == 22 && recovery.refusedBurn.Count == 0,
                "fresh healthy output bypasses blocked peer");
            blocked.refused = false;
            Time.unscaledTime = .06f; recovery.TickPlayerBurnBurst();
            Check(recovery.healthyBurn.Count == 2 && recovery.refusedBurn.Count == 2
                && recovery.refusedBurn[0] == 21 && recovery.refusedBurn[1] == 22,
                "temporary backpressure restores first then tail exactly once");

#if !BASELINE
            var barrier = new EtgMultiplayerPlugin();
            Time.unscaledTime = 0f;
            barrier.AddPeer(1);
            barrier.gunSoulReset = new ResetPlan { worldStarted = true };
            barrier.Burn(41); barrier.TickPlayerBurnBurst();
            Time.unscaledTime = 2.1f; barrier.TickPlayerBurnBurst();
            barrier.gunSoulReset.frame.phase = 3;
            barrier.Burn(42); barrier.TickPlayerBurnBurst();
            Check(barrier.healthyBurn.Count == 1 && barrier.healthyBurn[0] == 42 && barrier.playerBurnBurstExpired == 1,
                "reset barrier does not let expired visual escape after it lifts");
            var uplink = new EtgMultiplayerPlugin { IsClient = true };
            Time.unscaledTime = 0f;
            Peer host = uplink.AddPeer(2); host.ready = false;
            uplink.Burn(51); uplink.TickPlayerBurnBurst();
            host.ready = true; Time.unscaledTime = .01f; uplink.TickPlayerBurnBurst();
            Check(uplink.refusedAttempts == 0, "client readiness failures also respect backoff before wrapping");
            Time.unscaledTime = .06f; uplink.TickPlayerBurnBurst();
            Check(uplink.refusedAttempts == 1 && uplink.refusedBurn[0] == 51, "healthy client uplink resumes before deadline");
#endif
        }

        public static int Main()
        {
            new EtgMultiplayerPlugin().CoinCoverage();
            new EtgMultiplayerPlugin().BurnCoverage();
            Console.WriteLine("VISUAL_RETRY_2105 mode={0} checks={1} failures={2} nativeUnityExecution=false", mode, checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
