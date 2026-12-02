using System;
using System.Collections.Generic;
using System.Diagnostics;
using EtgMultiplayer;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal void Audio2097Tick() { TickAuthoredAudioTransport(); }
        internal void Audio2097Receive(byte[] packet, int from)
        {
            bool ack = packet[4] == AuthoredAudioDeliveryWire.AckMessage;
            if (IsClient)
            {
                if (ack) HandleAuthoredAudioUplinkAck(packet);
                else HandleAuthoredAudioDelivery(packet);
            }
            else
            {
                Peer peer = peers[new PeerHandle { id = from }];
                if (ack) HandleAuthoredAudioDeliveryAck(packet, peer);
                else HandleAuthoredAudioUplink(packet, peer);
            }
        }
        internal int Audio2097Pending
        {
            get
            {
                if (IsClient) return authoredAudioUplinkSender.Count;
                int count = 0;
                foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values) count += peer.sender.Count;
                return count;
            }
        }
        internal void Audio2097QueueCleanup(GameObject emitter)
        {
            if (IsClient)
                authoredAudioPlaybackCleanup.Add(new AuthoredAudioPlaybackEmitter { gameObject = emitter,
                    registered = true, registrationAttempted = true, postAttempted = true });
            else
                authoredAudioUplinks[new PeerHandle { id = 1 }].lane.cleanup.Add(new AuthoredAudioUplinkEmitter {
                    gameObject = emitter, registered = true, registrationAttempted = true, postAttempted = true });
        }
        internal void Audio2097DrainCleanup()
        {
            if (IsClient) DrainAuthoredAudioPlaybackCleanup();
            else DrainAuthoredAudioUplinkLaneCleanup(authoredAudioUplinks[new PeerHandle { id = 1 }].lane);
        }
        internal Action Audio2097BindCleanupDrain()
        {
            if (IsClient) return DrainAuthoredAudioPlaybackCleanup;
            AuthoredAudioUplinkLane lane = authoredAudioUplinks[new PeerHandle { id = 1 }].lane;
            return () => DrainAuthoredAudioUplinkLaneCleanup(lane);
        }
    }
}

public static partial class AudioCaptureTests
{
    private sealed class Audio2097Match
    {
        private struct Datagram { internal byte[] packet; internal int from, to; }
        private readonly Queue<Datagram> network = new Queue<Datagram>(128);
        internal readonly EtgMultiplayerPlugin[] players = new EtgMultiplayerPlugin[3];
        private readonly ResidualGunFixture[] guns = new ResidualGunFixture[3];
        private readonly AIActor enemy;
        internal readonly int[,] delivery = new int[3, 3], ack = new int[3, 3];
        internal int copies = 1, dropDeliveryTo = -1, dropAckFrom = -1, blockAckFrom = -1, blockDeliveryFrom = -1;
        internal bool immediate, reenterClientSend;

        internal Audio2097Match()
        {
            AkSoundEngine.ResetPlaybackFixture();
            players[0] = New(); enemy = AudioOwner(players[0]);
            for (int slot = 1; slot <= 2; slot++)
            {
                players[0].FixturePeer(slot, false);
                players[slot] = Client(); Set(players[slot], "mySlot", (byte)slot);
                guns[slot] = ResidualLocalGun(slot == 1 ? 15 : 149);
            }
            for (int slot = 0; slot <= 2; slot++)
            {
                int from = slot;
                players[slot].fixtureAudioSend = (packet, target) => Send(packet, from, from == 0 ? target.id : 0);
            }
        }
        private void Select(int slot)
        {
            EtgMultiplayerPlugin.Instance = players[slot];
            GameManager.Instance = slot == 0 ? null : guns[slot].manager;
        }
        internal void Tick(int slot) { Select(slot); players[slot].Audio2097Tick(); }
        internal void Advance(float seconds)
        { Time.frameCount++; Time.realtimeSinceStartup += seconds; }
        internal void Open()
        {
            Advance(1f);
            for (int slot = 0; slot <= 2; slot++) Tick(slot);
            Drain();
        }
        internal void Capture(int slot)
        {
            Select(slot);
            if (slot == 0) EtgMultiplayerPlugin.PostAuthoredAudio("tag_audio", enemy.emitter, enemy, 3);
            else AkSoundEngine.PostEvent(slot == 1 ? "Play_WPN_ak47_01" : "Play_WPN_loop", guns[slot].gun.gameObject);
        }
        private SendResult Send(byte[] packet, int from, int to)
        {
            bool isAck = packet[4] == AuthoredAudioDeliveryWire.AckMessage;
            if (isAck)
            {
                ack[from, to]++;
                if (from == blockAckFrom) { blockAckFrom = -1; return SendResult.WouldBlock; }
                if (from == dropAckFrom) { dropAckFrom = -1; return SendResult.Sent; }
            }
            else
            {
                delivery[from, to]++;
                if (from == 1 && reenterClientSend) { reenterClientSend = false; Tick(from); }
                if (to == dropDeliveryTo) { dropDeliveryTo = -1; return SendResult.Sent; }
            }
            Datagram datagram = new Datagram { packet = packet, from = from, to = to };
            for (int copy = 0; copy < (isAck ? 1 : copies); copy++)
            {
                if (immediate) Receive(datagram);
                else network.Enqueue(datagram);
            }
            if (!isAck && from == blockDeliveryFrom) { blockDeliveryFrom = -1; return SendResult.WouldBlock; }
            return SendResult.Sent;
        }
        private void Receive(Datagram datagram)
        {
            EtgMultiplayerPlugin previous = EtgMultiplayerPlugin.Instance;
            GameManager previousManager = GameManager.Instance;
            Select(datagram.to);
            try { players[datagram.to].Audio2097Receive(datagram.packet, datagram.from); }
            finally { EtgMultiplayerPlugin.Instance = previous; GameManager.Instance = previousManager; }
        }
        internal void Drain() { while (network.Count != 0) Receive(network.Dequeue()); }
        internal void CombatFrame()
        {
            Advance(1f / 159);
            for (int slot = 1; slot <= 2; slot++) { Capture(slot); Tick(slot); }
            Drain();
            Tick(0);
            Capture(0); Tick(0); Drain();
            Tick(1); Tick(2);
        }
        internal void ResetCounts() { Array.Clear(delivery, 0, delivery.Length); Array.Clear(ack, 0, ack.Length); }
        internal int Pending { get { return players[0].Audio2097Pending + players[1].Audio2097Pending + players[2].Audio2097Pending; } }
    }

    internal static int RunAudioHotPath2097(bool baseline)
    {
        try
        {
            Require(ResidualRevision == 255, "unchanged-wire");
            RequireResidualPreflight(false);
            var rig = new Audio2097Match { copies = 4 };
            rig.Open();
            Require(rig.delivery[0, 1] == 1 && rig.delivery[0, 2] == 1 && rig.delivery[1, 0] == 1 && rig.delivery[2, 0] == 1);
            for (int index = 0; index < 128; index++) rig.CombatFrame();
            int posts = 0;
            const int frames = 1024;
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            var clock = new Stopwatch();
            var samples = new double[5];
            long bytes = 0;
            for (int sample = 0; sample < samples.Length; sample++)
            {
                rig.ResetCounts(); posts = AkSoundEngine.calls;
                long start = allocated();
                clock.Restart();
                for (int index = 0; index < frames; index++) rig.CombatFrame();
                clock.Stop();
                if (sample == 0) bytes = allocated() - start;
                samples[sample] = clock.Elapsed.TotalMilliseconds;
            }
            Array.Sort(samples);
            int bfDown = rig.delivery[0, 1] + rig.delivery[0, 2], bfUp = rig.delivery[1, 0] + rig.delivery[2, 0];
            int ackDown = rig.ack[0, 1] + rig.ack[0, 2], ackUp = rig.ack[1, 0] + rig.ack[2, 0];
            Console.WriteLine("AUDIO_2097 mode={0} frames={1} bfDown={2} bfUp={3} ackDown={4} ackUp={5} bytes={6} medianMs={7:F3} posts={8} pending={9}",
                baseline ? "baseline" : "candidate", frames, bfDown, bfUp, ackDown, ackUp, bytes, samples[samples.Length / 2],
                AkSoundEngine.calls - posts, rig.Pending);
            Require(bfDown == 4 * frames && bfUp == 2 * frames && rig.Pending == 0, "bf-and-relay-order");
            Require(rig.delivery[0, 1] == rig.delivery[0, 2] && rig.delivery[1, 0] == rig.delivery[2, 0], "both-peers");
            Require(AkSoundEngine.calls - posts == 9 * frames, "six-remote-and-three-local-posts-per-frame");
            Require(ackDown == (baseline ? 4 : 1) * bfUp && ackUp == (baseline ? 4 : 1) * bfDown, "one-ack-per-peer-stream-sequence-frame");

            AkSoundEngine.unregistered.Capacity = 16384;
            AkSoundEngine.unregisterResult = AKRESULT.AK_Fail;
            var drains = new Action[rig.players.Length];
            for (int slot = 0; slot < drains.Length; slot++)
            {
                rig.players[slot].Audio2097QueueCleanup(new GameObject());
                drains[slot] = rig.players[slot].Audio2097BindCleanupDrain();
                drains[slot]();
            }
            clock.Restart(); long before = allocated();
            for (int round = 0; round < frames; round++)
                foreach (Action drain in drains) drain();
            bytes = allocated() - before; clock.Stop();
            Console.WriteLine("AUDIO_2097_CLEANUP mode={0} drains={1} bytes={2} ms={3:F3}",
                baseline ? "baseline" : "candidate", frames * 3, bytes, clock.Elapsed.TotalMilliseconds);
            Require(baseline ? bytes > 0 : bytes == 0, "warmed-three-lane-cleanup");
            AkSoundEngine.unregisterResult = AKRESULT.AK_Success;
            foreach (Action drain in drains) drain();

            rig = new Audio2097Match(); rig.Open(); rig.ResetCounts();
            rig.Advance(.05f); rig.immediate = true; rig.reenterClientSend = true;
            rig.Capture(1); rig.Tick(1);
            Require(rig.delivery[1, 0] == (baseline ? 2 : 1) && rig.ack[0, 1] == (baseline ? 2 : 1) && rig.Pending == 0,
                "reentry-sends-one-bf-and-ack");
            Console.WriteLine("AUDIO_2097_REENTRY mode={0} bfUp={1} ackDown={2}",
                baseline ? "baseline" : "candidate", rig.delivery[1, 0], rig.ack[0, 1]);
            if (!baseline) Audio2097Recovery();
            Console.WriteLine("AUDIO_2097_SUMMARY failures=0 nativeUnityExecution=false nativeTransportExecution=false");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL audio-2097 " + error); return 1; }
        finally { AkSoundEngine.ResetPlaybackFixture(); }
    }

    private static void Audio2097Recovery()
    {
        var rig = new Audio2097Match();
        rig.Open(); rig.ResetCounts();
        rig.Advance(.05f); rig.dropDeliveryTo = 2; rig.dropAckFrom = 1;
        rig.Capture(0); rig.Tick(0); rig.Drain();
        Require(rig.Pending == 2 && rig.ack[1, 0] == 1 && rig.ack[2, 0] == 0, "one-lost-bf-one-lost-ack");
        rig.Advance(.1f); rig.Tick(0); rig.Drain();
        Require(rig.delivery[0, 1] == 1 && rig.delivery[0, 2] == 1, "retry-not-before-250ms");
        rig.Advance(.2f); rig.Tick(0); rig.Drain();
        Require(rig.delivery[0, 1] == 2 && rig.delivery[0, 2] == 2 && rig.ack[1, 0] == 2 && rig.ack[2, 0] == 1 && rig.Pending == 0,
            "lost-bf-c0-retry-per-peer");

        rig.ResetCounts(); rig.Advance(.05f); rig.immediate = true; rig.reenterClientSend = true;
        rig.copies = 3; rig.blockAckFrom = 0;
        rig.Capture(1); rig.Tick(1);
        Require(rig.delivery[1, 0] == 1 && rig.ack[0, 1] == 2 && rig.Pending == 0, "reentrant-bf-and-c0-backpressure");
        rig.blockDeliveryFrom = 2;
        rig.Capture(2); rig.Tick(2);
        Require(rig.delivery[2, 0] == 1 && rig.ack[0, 2] == 1 && rig.Pending == 1, "inline-ack-not-committed-on-unsent-bf");
        rig.Advance(.3f); rig.Tick(2);
        Require(rig.delivery[2, 0] == 2 && rig.ack[0, 2] == 2 && rig.Pending == 0, "inline-ack-of-retry");

        rig.ResetCounts(); rig.Advance(.05f); rig.copies = 1;
        byte[] incoming = null;
        var clientSend = rig.players[1].fixtureAudioSend;
        var hostSend = rig.players[0].fixtureAudioSend;
        rig.players[1].fixtureAudioSend = (packet, target) => { incoming = packet; return clientSend(packet, target); };
        rig.players[0].fixtureAudioSend = (packet, target) => {
            rig.players[0].fixtureAudioSend = hostSend;
            rig.players[0].Audio2097Receive(incoming, 1);
            return hostSend(packet, target);
        };
        rig.Capture(1); rig.Tick(1);
        rig.players[1].fixtureAudioSend = clientSend;
        Require(rig.delivery[1, 0] == 1 && rig.ack[0, 1] == 1 && rig.Pending == 0, "inline-duplicate-during-ack-send");

        rig.Open(); rig.ResetCounts();
        rig.copies = 3;
        Set(rig.players[0], "hostFloorCounter", 3);
        Set(rig.players[1], "myFloor", 3); Set(rig.players[2], "myFloor", 3);
        rig.Tick(0); rig.Tick(1); rig.Tick(2);
        Require(rig.delivery[0, 1] == 1 && rig.delivery[0, 2] == 1 && rig.delivery[1, 0] == 1 && rig.delivery[2, 0] == 1,
            "same-frame-new-floor-streams-open-immediately");
        Require(rig.ack[1, 0] == 1 && rig.ack[2, 0] == 1 && rig.ack[0, 1] == 1 && rig.ack[0, 2] == 1);

        foreach (var player in new[] { rig.players[0], rig.players[1] })
        {
            var first = new GameObject(); var added = new GameObject();
            player.Audio2097QueueCleanup(first);
            AkSoundEngine.onUnregister = delegate {
                AkSoundEngine.onUnregister = null;
                player.Audio2097QueueCleanup(added);
                player.Audio2097DrainCleanup();
            };
            player.Audio2097DrainCleanup();
            Require(first == null && added != null, "reentrant-cleanup-only-drains-original-items");
            player.Audio2097DrainCleanup();
            Require(added == null, "reentrant-cleanup-keeps-added-item-for-next-drain");
        }
        Console.WriteLine("AUDIO_2097_RECOVERY firstSend=true droppedBF=true droppedACK=true backpressure=true reentry=true sameFrameFloor=true cleanup=true");
    }
}
