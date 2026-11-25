using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static void ReplayQueueControls()
        {
            uint[][] requests = { new uint[] { 21, 20 }, new uint[] { 20, 21 },
                new uint[] { 21, 20, 21 }, new uint[] { 20, 21, 20 }, new uint[] { 21, 21 } };
            foreach (uint[] cuts in requests)
            {
                EtgMultiplayerPlugin host = Client(true);
                host.hosting = true;
                host.IsClient = false;
                Peer connection = new Peer { assignedSlot = 1, incarnationId = Guid.NewGuid() };
                host.peers[new PeerHandle { id = 1 }] = connection;
                foreach (uint cut in cuts)
                    host.HandleGoopRequest(GoopWire.BuildRequest(1, cut,
                        GoopWire.RequestWantReplay, ProtocolRevision), connection);
                uint expected = cuts.Length == 2 && cuts[0] == 21 && cuts[1] == 21 ? 21U : 20U;
                Check(host.goopHostRequests[1].cut == expected
                    && host.goopHostRequests[1].arrivals == cuts.Length,
                    "pending replay retains oldest requested suffix in either arrival order");
            }

            EtgMultiplayerPlugin mixed = Client(true);
            mixed.hosting = true;
            mixed.IsClient = false;
            Peer first = new Peer { assignedSlot = 1, incarnationId = Guid.NewGuid() };
            Peer second = new Peer { assignedSlot = 2, incarnationId = Guid.NewGuid() };
            mixed.peers[new PeerHandle { id = 1 }] = first;
            mixed.peers[new PeerHandle { id = 2 }] = second;
            mixed.HandleGoopRequest(GoopWire.BuildRequest(1, 21,
                GoopWire.RequestWantBaseline, ProtocolRevision), first);
            mixed.HandleGoopRequest(GoopWire.BuildRequest(1, 22,
                GoopWire.RequestWantBaseline, ProtocolRevision), first);
            Check(mixed.goopHostRequests[1].cut == 22 && mixed.goopHostRequests[1].hasBaseline
                && !mixed.goopHostRequests[1].hasReplay, "baseline-only retains existing maximum cut");
            mixed.HandleGoopRequest(GoopWire.BuildRequest(1, 20,
                GoopWire.RequestWantReplay, ProtocolRevision), first);
            mixed.HandleGoopRequest(GoopWire.BuildRequest(1, 23,
                GoopWire.RequestWantBaseline, ProtocolRevision), first);
            Check(mixed.goopHostRequests[1].cut == 20 && mixed.goopHostRequests[1].hasBaseline
                && mixed.goopHostRequests[1].hasReplay, "baseline requests cannot raise pending replay cut");
            mixed.HandleGoopRequest(GoopWire.BuildRequest(1, 7,
                GoopWire.RequestWantReplay, ProtocolRevision), second);
            Check(mixed.goopHostRequests[1].cut == 20 && mixed.goopHostRequests[2].cut == 7,
                "another peer has independent pending replay cut");
            Peer replacement = new Peer { assignedSlot = 1, incarnationId = Guid.NewGuid() };
            mixed.peers[new PeerHandle { id = 1 }] = replacement;
            mixed.HandleGoopRequest(GoopWire.BuildRequest(1, 25,
                GoopWire.RequestWantReplay, ProtocolRevision), replacement);
            Check(mixed.goopHostRequests[1].peer == replacement && mixed.goopHostRequests[1].cut == 25
                && mixed.goopHostRequests[1].arrivals == 1,
                "replacement peer does not inherit old request minimum");
            Console.WriteLine("PASS request-order, baseline-only, mixed, independent-peer and replacement controls");
        }
    }

    internal static class GoopReplayQueueMain
    {
        private static int Main()
        {
            Console.WriteLine("BOUNDARY actual request/host queue/replay slices; native cells, clock, catalog and transport are models");
            Console.WriteLine("NOTRUN #860 removal repair, Unity/Steam, whole Session and native capture hooks");
            int failures = 0;
            try { EtgMultiplayerPlugin.LiveTailChain(true); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL replay21-then-replay20 " + error); }
            try { EtgMultiplayerPlugin.LiveTailChain(true, true); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL baseline21-then-replay20 " + error); }
            try { EtgMultiplayerPlugin.LiveTailChain(true, true, true); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL replay20-then-baseline21 " + error); }
            try { EtgMultiplayerPlugin.ReplayQueueControls(); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL coalesce-controls " + error); }
            Console.WriteLine("GOOP_REPLAY_QUEUE failures={0}; full Session/native NOTRUN", failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
