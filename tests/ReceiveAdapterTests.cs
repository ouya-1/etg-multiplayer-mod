using System;
using System.Collections.Generic;
namespace UnityEngine { }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static BoundaryScene ReceiveScene()
        {
            BoundaryScene scene = BoundarySceneSteam();
            var p = scene.Plugin;
            p.profileClock.Stop();
            p.steamSocketsTransport = scene.Transport;
            p.activeTransportKind = TransportKind.Steam;
            p.steamLobby = new SteamLobbySession();
            p.authorizedPeers.Add(scene.Peer);
            return scene;
        }
        private static void QueueOld(BoundaryScene scene, int count)
        {
            var p = scene.Plugin;
            for (int i = 0; i < count; i++)
            {
                byte[] bytes = BoundaryPacket(64, 0x22);
                p.deferredDatagrams.Enqueue(bytes); p.deferredSources.Enqueue(scene.Peer);
                p.deferredReceivedTicks.Enqueue(0); p.deferredQueueBytes += bytes.Length;
            }
        }
        private static void QueueNew(BoundaryScene scene, int count, byte opcode)
        {
            for (int i = 0; i < count; i++)
                scene.Fake.PushMessage(scene.Fake.LastPollGroup(), scene.Fake.LastConnection().Handle,
                    BoundaryPacket(64, opcode), 0, 1);
        }
        private static void RequireReceive(bool value) { if (!value) throw new Exception("assertion failed"); }
        internal static int RunReceiveAdapter()
        {
            int failures = 0, checks = 0;
            Action<string, Action> test = delegate(string name, Action body) {
                checks++;
                try { body(); Console.WriteLine("PASS " + name); }
                catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.GetType().Name + ": " + error.Message); }
            };
            foreach (byte opcode in new byte[] { 0x0E, 0x22, 0x0D })
            {
                byte type = opcode;
                test("actual-adapter-full-count-" + type.ToString("X2"), delegate {
                    BoundaryScene s = ReceiveScene(); var p = s.Plugin;
                    QueueOld(s, DeferredQueueCapacity); QueueNew(s, 100, type);
                    for (int i = 0; i < 10; i++) p.PumpReceive();
                    RequireReceive(p.handled.Count == DeferredQueueCapacity + 100 && p.deferredQueueBytes == 0
                        && p.pumpOverflow == 0 && p.untoleratedDrops == 0 && p.packetsIn == 100
                        && s.Transport.ReceiveMessagesReceived == 100 && s.Transport.MessagesDelivered == 100);
                    s.Transport.Dispose();
                });
            }
            test("actual-adapter-staged-reliable-not-lost-at-full-count", delegate {
                BoundaryScene s = ReceiveScene(); var p = s.Plugin; QueueNew(s, 32, 0x0E);
                ReceivedPacket first; RequireReceive(s.Transport.Receive(out first) == ReceiveResult.Packet);
                RequireReceive(s.Transport.StagedCount > 0);
                QueueOld(s, DeferredQueueCapacity);
                for (int i = 0; i < 10; i++) p.PumpReceive();
                RequireReceive(p.handled.Count == DeferredQueueCapacity + 31 && p.pumpOverflow == 0
                    && s.Transport.StagedCount == 0 && s.Transport.ReceiveMessagesReceived == 32);
                s.Transport.Dispose();
            });
            test("actual-adapter-full-byte-cap-reliable-not-lost", delegate {
                BoundaryScene s = ReceiveScene(); var p = s.Plugin;
                byte[] old = BoundaryPacket((int)DeferredQueueByteCapacity, 0x22);
                p.deferredDatagrams.Enqueue(old); p.deferredSources.Enqueue(s.Peer);
                p.deferredReceivedTicks.Enqueue(0); p.deferredQueueBytes = old.Length;
                QueueNew(s, 1, 0x0E); p.PumpReceive();
                RequireReceive(p.handled.Count == 2 && p.deferredQueueBytes == 0 && p.pumpOverflow == 0
                    && p.handled[0].Length == old.Length && p.handled[1].Length == 64);
                s.Transport.Dispose();
            });
            test("actual-adapter-shared-attempt-and-physical-budgets", delegate {
                BoundaryScene s = ReceiveScene(); var p = s.Plugin;
                QueueOld(s, DeferredQueueCapacity); QueueNew(s, 1000, 0x0E); p.PumpReceive();
                RequireReceive(p.deferredDrainedPackets + p.packetsIn == MaxDatagramsPerFrame
                    && p.deferredDrainedPackets == 100 && p.packetsIn == 100
                    && s.Transport.ReceiveMessagesReceived <= MaxDatagramsPerFrame && p.pumpOverflow == 0);
                s.Transport.Dispose();
            });
            test("actual-adapter-authorization-still-rechecked", delegate {
                BoundaryScene s = ReceiveScene(); var p = s.Plugin;
                QueueOld(s, DeferredQueueCapacity); QueueNew(s, 100, 0x0E); p.authorizedPeers.Clear();
                for (int i = 0; i < 10; i++) p.PumpReceive();
                RequireReceive(p.handled.Count == 0 && p.deferredQueueBytes == 0
                    && p.pumpOverflow == 0 && p.steamUnexpectedPeers == DeferredQueueCapacity + 100);
                s.Transport.Dispose();
            });
            test("actual-adapter-empty-still-drains-backlog", delegate {
                BoundaryScene s = ReceiveScene(); var p = s.Plugin; QueueOld(s, 250);
                for (int i = 0; i < 3; i++) p.PumpReceive();
                RequireReceive(p.handled.Count == 250 && p.deferredQueueBytes == 0
                    && p.packetsIn == 0 && s.Transport.ReceiveMessagesReceived == 0);
                s.Transport.Dispose();
            });
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class ReceiveAdapterEntry
    {
        private static int Main() { return EtgMultiplayerPlugin.RunReceiveAdapter(); }
    }
}
