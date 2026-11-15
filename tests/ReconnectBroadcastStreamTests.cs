using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures, errors;
        private sealed class AssertionFailure : Exception
        { public AssertionFailure(string message) : base(message) { } }
        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }
        private static void Case(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure failure) { failures++; Console.WriteLine("FAIL " + name + " " + failure.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private static EtgMultiplayerPlugin Scene(bool host = false)
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = !host, hosting = host };
            activeFixture = plugin;
            Peer peer = new Peer { handle = new PeerHandle(1), assignedSlot = host ? 1 : 0,
                originBinding = 47, connectionGeneration = 3 };
            plugin.peers.Add(peer.handle, peer);
            plugin.remotePlayers.Add(0, peer);
            plugin.pendingDrillRoomEvents.Add(new object());
            return plugin;
        }
        private byte[] Relay(uint sequence)
        {
            byte[] packet = BuildBlankDatagram(new Vector2(3, 4), 10f, 1f, false, true, true, sequence, true);
            packet[5] = 2;
            return packet;
        }
        private void Reconnect(string route)
        {
            Guid wire = wireSessionId, branch = runBranchId, attempt = admissionAttemptId;
            uint epoch = sessionEpoch;
            int floor = myFloor;
            int previousProtects = protectedCalls, previousPersists = persisted;
            if (route == "udp") Require(BeginClientConnection("127.0.0.1:27015"), "UDP reconnect rejected.");
            else
            {
                activeTransportKind = TransportKind.Steam;
                Require(RebindSteamClientForReconnect(new PeerHandle(2), 9001), "Sockets rebind rejected.");
                Require(manualPeer.Equals(new PeerHandle(2)) && steamSocketsBoundPeer.Equals(manualPeer), "Sockets did not replace the peer.");
            }
            Require(protectedCalls == previousProtects + 1 && persisted == previousPersists + 1
                && mySlot == 0 && peers.Count == 0 && remotePlayers.Count == 0 && !hasRosterRevision
                && clientRecoveryHandshake == null && pendingDrillRoomEvents.Count == 0 && admissionAttemptId != attempt
                && link == LinkState.Connecting && sinceLastRx == PeerTimeout && prepares == 0 && peerClears == 0,
                "Actual common reconnect tail or same-session entry was bypassed.");
            Require(wireSessionId == wire && runBranchId == branch && sessionEpoch == epoch && myFloor == floor,
                "Reconnect changed the broadcast namespace identity.");
            mySlot = 1;
            currentEnvelopeBinding = 91;
        }
        private uint SendAndReadDeathAck()
        {
            int previous = sent.Count;
            Time.unscaledTime += 0.2f;
            SendDeathAckIfDue();
            Require(sent.Count == previous + 1, "Death ACK was not sent.");
            byte slot;
            uint terminal;
            Require(DeathStreamWire.ReadAck(sent[sent.Count - 1].packet, ProtocolRevision, out slot, out terminal)
                && slot == mySlot && sent[sent.Count - 1].target.Equals(manualPeer), "Death ACK used the wrong slot or connection.");
            return terminal;
        }
        private static void ExpectDeaths(EtgMultiplayerPlugin plugin, params uint[] expected)
        {
            Require(plugin.deathsApplied.Count == expected.Length, "Death consumption skipped or repeated a descriptor.");
            for (int index = 0; index < expected.Length; index++)
                Require(plugin.deathsApplied[index] == expected[index], "Death descriptors crossed a missing predecessor.");
        }
        private static void BlankCases(string route)
        {
            Case("blank-executed-retry-" + route, delegate {
                EtgMultiplayerPlugin plugin = Scene();
                byte[] packet = plugin.Relay(7);
                plugin.HandleBlankRelay(packet); plugin.TickDeferredBlanks();
                Require(plugin.effectCalls == 1 && plugin.BlankRelayReceiver(0).TerminalPrefix == 8, "Initial blank was not executed and committed.");
                plugin.Reconnect(route);
                plugin.HandleBlankRelay(packet); plugin.TickDeferredBlanks();
                Require(plugin.effectCalls == 1 && plugin.pendingBlankReplays.Count == 0,
                    "Executed Blank 7 replayed after reconnect.");
                plugin.HandleBlankRelay(plugin.Relay(8)); plugin.TickDeferredBlanks();
                Require(plugin.effectCalls == 2 && plugin.blankReplays == 2 && plugin.BlankRelayReceiver(0).TerminalPrefix == 9,
                    "The next blank did not continue the retained stream.");
            });
            Case("blank-pending-retry-" + route, delegate {
                EtgMultiplayerPlugin plugin = Scene();
                byte[] packet = plugin.Relay(7);
                plugin.HandleBlankRelay(packet);
                PendingBlankReplay pending = plugin.pendingBlankReplays[0];
                plugin.Reconnect(route);
                plugin.HandleBlankRelay(packet);
                Require(plugin.pendingBlankReplays.Count == 1 && ReferenceEquals(pending, plugin.pendingBlankReplays[0]),
                    "Pending Blank 7 was lost or admitted a second time.");
                plugin.TickDeferredBlanks(); plugin.HandleBlankRelay(packet); plugin.TickDeferredBlanks();
                Require(plugin.effectCalls == 1 && plugin.pendingBlankReplays.Count == 0
                    && plugin.BlankRelayReceiver(0).StateOfSequence(7) == TxnState.Executed, "Pending blank did not finish once.");
            });
            Case("blank-pending-without-retry-" + route, delegate {
                EtgMultiplayerPlugin plugin = Scene(); plugin.HandleBlankRelay(plugin.Relay(7));
                plugin.Reconnect(route); plugin.TickDeferredBlanks();
                Require(plugin.effectCalls == 1 && plugin.pendingBlankReplays.Count == 0,
                    "Reconnect orphaned a pending blank from its receiver.");
            });
        }
        private static void DeathCase(string route, bool thirteenFirst)
        {
            Case("death-gap-" + (thirteenFirst ? "13-first-" : "11-first-") + route, delegate {
                EtgMultiplayerPlugin plugin = Scene();
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(10, 1));
                Require(plugin.SendAndReadDeathAck() == 10, "Initial death ACK differs from consumed 10.");
                byte[] held = DeathStreamWire.DeathPacketForTest(12, 1);
                plugin.OfferDeathPacketToStream(held);
                plugin.TickDeathStreamGap(0);
                float gapStarted = plugin.deathStreamGapSince;
                Require(plugin.nextDeathConsume == 11 && plugin.DeathStreamReceiver().TerminalPrefix == 11
                    && plugin.deathStreamHold.Count == 1, "Initial death gap was not established.");
                plugin.Reconnect(route);
                Require(plugin.deathStreamHold.Count == 1 && ReferenceEquals(plugin.deathStreamHold[12], held)
                    && plugin.nextDeathConsume == 11 && plugin.deathStreamGapSince == gapStarted,
                    "Reconnect discarded the held descriptor, cursor or gap clock.");
                if (thirteenFirst)
                {
                    plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(13, 1));
                    int previousAcks = plugin.sent.Count;
                    Time.unscaledTime += 0.2f;
                    plugin.SendDeathAckIfDue();
                    Require(plugin.sent.Count == previousAcks && plugin.nextDeathConsume == 11 && plugin.deathsApplied.Count == 1
                        && plugin.deathStreamHold.Count == 2, "Death 13 jumped missing 11 or ACK advanced over the gap.");
                }
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                if (thirteenFirst) ExpectDeaths(plugin, 10, 11, 12, 13);
                else ExpectDeaths(plugin, 10, 11, 12);
                uint completed = thirteenFirst ? 13u : 12u;
                Require(plugin.deathStreamHold.Count == 0 && plugin.nextDeathConsume == completed + 1UL
                    && plugin.DeathStreamReceiver().TerminalPrefix == completed + 1UL
                    && plugin.DeathStreamReceiver().StateOfSequence(12) == TxnState.Executed
                    && plugin.SendAndReadDeathAck() == completed,
                    "Held Death 12 lost its receiver commit or terminal ACK.");
                plugin.OfferDeathPacketToStream(held);
                Require(plugin.deathsApplied.Count == (thirteenFirst ? 4 : 3), "Consumed death replayed after completion.");
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(completed + 1, 1));
                Require(plugin.deathsApplied[plugin.deathsApplied.Count - 1] == completed + 1
                    && plugin.SendAndReadDeathAck() == completed + 1, "Subsequent death could not progress.");
            });
        }
        private static void CleanupCases()
        {
            Case("floor-reset-services", delegate {
                EtgMultiplayerPlugin plugin = Scene(); plugin.HandleBlankRelay(plugin.Relay(7));
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(10, 1));
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(12, 1));
                plugin.BeginBlankFloorNamespace(2, 3); plugin.ClearDeathDescriptorResends(); plugin.myFloor = 3;
                Require(plugin.blankStreams.Count == 0 && plugin.pendingBlankReplays.Count == 0
                    && plugin.deathStreamHold.Count == 0 && plugin.nextDeathConsume == 1, "Actual floor cleanup retained old stream work.");
                plugin.HandleBlankRelay(plugin.Relay(1)); plugin.TickDeferredBlanks();
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(1, 1));
                Require(plugin.effectCalls == 1 && plugin.SendAndReadDeathAck() == 1, "Fresh floor could not start at one.");
            });
            Case("new-connection-stream-cleanup-projection", delegate {
                EtgMultiplayerPlugin plugin = Scene(); plugin.HandleBlankRelay(plugin.Relay(7));
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(10, 1));
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(12, 1));
                plugin.blankPendingRequests.Add(1, new PendingBlankRequest());
                plugin.blankRelays.Add(new BlankRelay()); plugin.recentDeathDescriptors.Add(new object());
                plugin.udpTransport.result = new PeerHandle(3);
                Require(plugin.BeginClientConnection("127.0.0.2:27015"), "New UDP target rejected.");
                Require(plugin.prepares == 1 && plugin.peerClears == 1 && !plugin.sessionStarted
                    && plugin.protectedCalls == 0 && plugin.blankStreams.Count == 0
                    && plugin.pendingBlankReplays.Count == 0 && plugin.blankPendingRequests.Count == 0
                    && plugin.blankRelays.Count == 0 && plugin.deathStreamHold.Count == 0
                    && plugin.nextDeathConsume == 1 && plugin.recentDeathDescriptors.Count == 0,
                    "New-session entry did not reach the projected real stream cleanup calls.");
            });
            foreach (bool zeroBinding in new[] { false, true })
            {
                bool unbound = zeroBinding;
                Case("host-request-retirement-" + (unbound ? "zero-binding" : "bound"), delegate {
                    EtgMultiplayerPlugin plugin = Scene(true); Peer peer = plugin.peers[new PeerHandle(1)];
                    byte[] request = plugin.BuildBlankDatagram(new Vector2(3, 4), 10, 1, false, true, true, 1, false);
                    plugin.HandleBlankUsed(request, peer.handle);
                    ReliableStreamRegistry.NamespaceKey requestKey = plugin.BlankNamespace(47, 2);
                    ReliableTransactionReceiver broadcast = plugin.BlankRelayReceiver(0), death = plugin.DeathStreamReceiver();
                    plugin.deathAckBySlot[1] = 10; plugin.deathRedeliverNextAt[1] = 20;
                    Require(plugin.pendingBlankReplays.Count == 1 && plugin.requestAcks[0].state == BlankAckAccepted,
                        "Real host request was not admitted.");
                    if (unbound) peer.originBinding = 0;
                    plugin.DiscardConnectionWork(peer);
                    ReliableTransactionReceiver remaining;
                    Require(plugin.blankStreams.TryGet(requestKey, out remaining) == unbound
                        && ReferenceEquals(broadcast, plugin.BlankRelayReceiver(0)) && ReferenceEquals(death, plugin.DeathStreamReceiver())
                        && plugin.pendingBlankReplays.Count == 0 && !plugin.deathAckBySlot.ContainsKey(1)
                        && !plugin.deathRedeliverNextAt.ContainsKey(1) && plugin.hostExecutions == 0,
                        "Connection cleanup erased broadcasts or retained the bound request work.");
                });
            }
        }
        public static int RunReconnectStreamCases()
        {
            foreach (string route in new[] { "udp", "sockets" })
            { BlankCases(route); DeathCase(route, true); DeathCase(route, false); }
            CleanupCases();
            Case("host-broadcast-retransmits-survive-client-reconnect", delegate {
                EtgMultiplayerPlugin host = Scene(true);
                host.blankTransactionCounter = 6;
                host.BroadcastBlankRelay(new Vector2(3, 4), 10, 1, false, true, true, 2);
                Require(host.sent.Count == 1 && host.blankRelays.Count == 1, "Host did not create its real broadcast and retry entry.");
                byte[] packet = host.sent[0].packet;
                EtgMultiplayerPlugin client = Scene();
                client.HandleBlankRelay(packet); client.TickDeferredBlanks(); client.Reconnect("udp");
                for (int retry = 0; retry < 6; retry++)
                {
                    int sentBefore = host.sent.Count;
                    Time.unscaledTime += 0.51f; host.TickBlankRelay();
                    Require(host.sent.Count == sentBefore + 1, "Host retry window did not produce a packet.");
                    client.HandleBlankRelay(host.sent[host.sent.Count - 1].packet); client.TickDeferredBlanks();
                }
                Require(client.effectCalls == 1 && host.blankTransactionCounter == 7 && host.blankRelays.Count == 0,
                    "Host retry repeated the client effect or changed broadcast numbering.");
                host.BroadcastBlankRelay(new Vector2(3, 4), 10, 1, false, true, true, 2);
                Require(BitConverter.ToUInt32(host.sent[host.sent.Count - 1].packet, 24) == 8,
                    "Host broadcast did not continue its original sequence.");
            });
            Case("death-ack-host-rejects-regression-and-claimed-slot", delegate {
                EtgMultiplayerPlugin client = Scene();
                client.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(10, 1));
                Require(client.SendAndReadDeathAck() == 10, "Client failed to produce a real ACK.");
                EtgMultiplayerPlugin host = Scene(true); Peer peer = host.peers[new PeerHandle(1)];
                byte[] packet = client.sent[0].packet; packet[5] = 3;
                host.HandleDeathAckPacket(packet, peer);
                host.HandleDeathAckPacket(DeathStreamWire.BuildAck(3, 9), peer);
                Require(host.deathAckBySlot[1] == 10 && !host.deathAckBySlot.ContainsKey(3)
                    && host.deathStreamAckRegressions == 1, "Host ACK accepted a lower cursor or forged slot.");
            });
            Case("sockets-reject-wrong-host-without-reset", delegate {
                EtgMultiplayerPlugin plugin = Scene(); plugin.activeTransportKind = TransportKind.Steam;
                plugin.HandleBlankRelay(plugin.Relay(7));
                Require(!plugin.RebindSteamClientForReconnect(new PeerHandle(2), 9002)
                    && plugin.protectedCalls == 0 && plugin.mySlot == 1 && plugin.pendingBlankReplays.Count == 1,
                    "Invalid Sockets host entered the reconnect tail.");
            });
            Case("sockets-drops-only-old-deferred-transport", delegate {
                EtgMultiplayerPlugin plugin = Scene();
                foreach (int peer in new[] { 1, 3 })
                {
                    plugin.deferredDatagrams.Enqueue(new byte[4]); plugin.deferredSources.Enqueue(new PeerHandle(peer));
                    plugin.deferredReceivedTicks.Enqueue(12); plugin.deferredQueueBytes += 4;
                }
                plugin.Reconnect("sockets");
                Require(plugin.deferredDatagrams.Count == 1 && plugin.deferredSources.Peek().Equals(new PeerHandle(3))
                    && plugin.deferredQueueBytes == 4, "Sockets changed the wrong deferred transport queue.");
            });
            Console.WriteLine("RECONNECT-STREAMS checks=" + checks + " failures=" + failures + " errors=" + errors + " native=0");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class ReconnectBroadcastStreamMain
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunReconnectStreamCases(); }
}
