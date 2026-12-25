using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using EtgMultiplayer.SteamSocketsTests;
using UnityEngine;

namespace UnityEngine
{
    static class Time
    {
        public static float unscaledTime = 100f;
        public static float realtimeSinceStartup { get { return unscaledTime; } }
    }
}

namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        readonly EnemyReplicaAdmissionRuntimeCore enemyReplicaAdmission = new EnemyReplicaAdmissionRuntimeCore();
        readonly FakeBridge bridge = new FakeBridge();
        readonly FakeBridge.Conn[] connections = new FakeBridge.Conn[3];
        readonly PeerHandle[] handles = new PeerHandle[3];
        ITransport activeTransport;
        bool hosting = true;
        int activeCount;
        int failures;

        void Check(bool ok, string message)
        {
            if (ok) return;
            failures++;
            Console.WriteLine("FAIL " + message);
        }

        void Connect(SteamSocketsTransport sockets)
        {
            string error;
            if (!sockets.BeginListen(17, 1L, out error)) throw new Exception(error);
            for (int index = 0; index < handles.Length; index++)
            {
                connections[index] = bridge.OfferIncoming(bridge.LastListener(), 76561198000000001UL + (ulong)index);
                sockets.PumpEvents();
                SteamPeerEvent notice;
                if (!sockets.TryDequeueEvent(out notice) || notice.Kind != SteamPeerEventKind.IncomingConnection)
                    throw new Exception("Missing incoming connection");
                handles[index] = notice.Peer;
                if (!sockets.TryAcceptIncoming(notice.Peer, out error)) throw new Exception(error);
                bridge.MakeConnected(connections[index]);
                sockets.PumpEvents();
                if (!sockets.TryDequeueEvent(out notice) || notice.Kind != SteamPeerEventKind.Connected)
                    throw new Exception("Missing connected event");
                peers.Add(notice.Peer, new Peer { handle = notice.Peer, assignedSlot = index + 2 });
            }
        }

        void BroadcastEnemySnap() { enemyLifecycleState.lastActiveEnemySnapCount = activeCount; }
        void DrainDeathDescriptorResends() { }
        void DrainEnemyRemovalResends() { }
        void BroadcastEnemySubParts() { }
        void TickEnemyHealth(float dt) { }
        void TickEnemyChildAnim() { }
        void TickEnemyChildAnimation() { }
        void TickEnemyChildAnimator() { }
        void FlushDeathDropBatch() { }
        void LogEnemyDeathDrop() { }
        void TickEnemyForm() { }
        void LogEnemyForm() { }
        void FlushEnemyVfx() { }
        void LogEnemyVfxSummary() { }

        void Rate(ITransport backend, int count, int denominator, string label)
        {
            activeTransport = backend;
            activeCount = count;
            TickEnemySync(0.04f);
            float interval = enemyLifecycleState.enemySnapTimer;
            string detail = label + " count=" + count + " interval=" + interval + " expected=1/" + denominator;
            Console.WriteLine(detail);
            Check(interval == 1f / denominator, detail);
        }

        void TestRate(SteamSocketsTransport sockets)
        {
            using (var udp = new UdpTransport())
            using (var mixed = new CompositeHostTransport(udp, sockets))
            {
                int port;
                SocketError error;
                string log;
                if (!udp.TryBind(0, 1, out port, out error, out log)) throw new Exception(log);
                var lan = udp.HandleFor(new IPEndPoint(IPAddress.Loopback, 32001));
                connections[2].LaneQueueTimeUsec[2] = 150000;
                Time.unscaledTime += 1.1f;
                sockets.PumpEvents();
                Check(mixed.HasSteam && mixed.HasUdp && mixed.IsPeerCongested(handles[2])
                    && !mixed.IsPeerCongested(handles[1]) && !mixed.IsPeerCongested(lan), "one slow Steam lane");
                Rate(sockets, 4, 30, "direct P4 slow");
                peers.Remove(handles[0]);
                peers.Add(lan, new Peer { handle = lan, assignedSlot = 2 });
                foreach (int count in new[] { 4, 6, 7, 14, 15 }) Rate(mixed, count, 30, "mixed P4 slow");
                peers[handles[2]].lastRx = PeerTimeout;
                Rate(mixed, 4, 120, "timeout");
                peers[handles[2]].lastRx = 0f;
                peers[handles[2]].assignedSlot = 0;
                Rate(mixed, 4, 120, "unassigned");
                peers[handles[2]].assignedSlot = 4;
                connections[2].LaneQueueTimeUsec[2] = 20000;
                Time.unscaledTime += 1.1f;
                sockets.PumpEvents();
                Check(!mixed.IsPeerCongested(handles[2]), "drained Steam lane");
                Rate(mixed, 4, 120, "released");
                Rate(mixed, 6, 120, "released");
                Rate(mixed, 7, 60, "released");
                Rate(mixed, 14, 60, "released");
                Rate(mixed, 15, 30, "released");
                peers.Remove(handles[1]);
                peers.Remove(handles[2]);
                Rate(udp, 4, 120, "UDP");
                peers[lan].hasDatagramBaseline = true;
                peers[lan].peerDatagramsSent = 1;
                Rate(udp, 4, 30, "UDP upstream loss");
                Time.unscaledTime += 1.5f;
                Rate(udp, 4, 120, "UDP hold expired");
            }
        }

        static int Main(string[] args)
        {
            var test = new EtgMultiplayerPlugin();
            using (var sockets = new SteamSocketsTransport(test.bridge.Exports, FakeBridge.Token, delegate { return Time.unscaledTime; }))
            {
                test.Connect(sockets);
                test.TestRate(sockets);
            }
            Console.WriteLine("Enemy snapshot " + args[0] + " failures=" + test.failures);
            return test.failures == 0 ? 0 : 1;
        }
    }
}
