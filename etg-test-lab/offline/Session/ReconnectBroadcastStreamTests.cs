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
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = host };
            if (host) { plugin.mySlot = 0; plugin.ClearManualPeer(); }
            Require(plugin.IsClient == !host && plugin.HasManualPeer == !host
                && plugin.manualPeer.IsValid == !host && plugin.mySlot == (host ? 0 : 1),
                "Fixture role differs from the actual manual-peer role.");
            activeFixture = plugin;
            Peer peer = new Peer { handle = new PeerHandle(1), assignedSlot = host ? 1 : 0,
                originBinding = 47, connectionGeneration = 3 };
            plugin.peers.Add(peer.handle, peer);
            plugin.remotePlayers.Add(peer.assignedSlot, peer);
            plugin.pendingDrillRoomEvents.Add(new object());
            plugin.DeathStreamReceiver().SetBase(10);
            plugin.deathStreamState.nextDeathConsume = 10;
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
            if (route == "udp") Require(BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:27015", 7777)), "UDP reconnect rejected.");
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
                float gapStarted = plugin.deathStreamState.deathStreamGapSince;
                Require(plugin.deathStreamState.nextDeathConsume == 11 && plugin.DeathStreamReceiver().TerminalPrefix == 11
                    && plugin.deathStreamState.deathStreamHold.Count == 1, "Initial death gap was not established.");
                plugin.Reconnect(route);
                Require(plugin.deathStreamState.deathStreamHold.Count == 1 && ReferenceEquals(plugin.deathStreamState.deathStreamHold[12], held)
                    && plugin.deathStreamState.nextDeathConsume == 11 && plugin.deathStreamState.deathStreamGapSince == gapStarted,
                    "Reconnect discarded the held descriptor, cursor or gap clock.");
                if (thirteenFirst)
                {
                    plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(13, 1));
                    int previousAcks = plugin.sent.Count;
                    Time.unscaledTime += 0.2f;
                    plugin.SendDeathAckIfDue();
                    Require(plugin.sent.Count == previousAcks && plugin.deathStreamState.nextDeathConsume == 11 && plugin.deathsApplied.Count == 1
                        && plugin.deathStreamState.deathStreamHold.Count == 2, "Death 13 jumped missing 11 or ACK advanced over the gap.");
                }
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                if (thirteenFirst) ExpectDeaths(plugin, 10, 11, 12, 13);
                else ExpectDeaths(plugin, 10, 11, 12);
                uint completed = thirteenFirst ? 13u : 12u;
                Require(plugin.deathStreamState.deathStreamHold.Count == 0 && plugin.deathStreamState.nextDeathConsume == completed + 1UL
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
        private static void DeathDeliveryCases()
        {
            Case("death-late-head-keeps-successor-age", delegate {
                EtgMultiplayerPlugin plugin = Scene();
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                byte[] successor = DeathStreamWire.DeathPacketForTest(13, 1);
                plugin.OfferDeathPacketToStream(successor);
                plugin.TickDeathStreamGap(0);
                Time.unscaledTime = 12.5f;
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(10, 1));
                plugin.OfferDeathPacketToStream(successor);
                plugin.TickDeathStreamGap(0);
                Time.unscaledTime = 13f;
                plugin.TickDeathStreamGap(0);
                ExpectDeaths(plugin, 10, 11);
                Time.unscaledTime = 13.01f;
                plugin.TickDeathStreamGap(0);
                Require(plugin.deathStreamState.deathStreamAbandons == 1 && plugin.SendAndReadDeathAck() == 13,
                    "Filling 10 restarted the already witnessed gap at 12.");
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(12, 1));
                ExpectDeaths(plugin, 10, 11, 13);
            });
            Case("death-gaps-use-distinct-arrival-times", delegate {
                EtgMultiplayerPlugin plugin = Scene();
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                plugin.TickDeathStreamGap(0);
                Time.unscaledTime = 12f;
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(13, 1));
                Time.unscaledTime = 13.01f;
                plugin.TickDeathStreamGap(0);
                Require(plugin.SendAndReadDeathAck() == 11, "Newer gap was abandoned with the older one.");
                Time.unscaledTime = 15f;
                plugin.TickDeathStreamGap(0);
                ExpectDeaths(plugin, 11);
                Time.unscaledTime = 15.01f;
                plugin.TickDeathStreamGap(0);
                Require(plugin.deathStreamState.deathStreamAbandons == 2 && plugin.SendAndReadDeathAck() == 13,
                    "The second gap waited another grace period after becoming head.");
                ExpectDeaths(plugin, 11, 13);
            });
            Case("death-expired-gaps-drain-in-one-tick", delegate {
                EtgMultiplayerPlugin plugin = Scene();
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(13, 1));
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                plugin.TickDeathStreamGap(0);
                Time.unscaledTime = 13.01f;
                plugin.TickDeathStreamGap(0);
                ExpectDeaths(plugin, 11, 13);
                Require(plugin.deathStreamState.deathStreamAbandons == 2 && plugin.SendAndReadDeathAck() == 13,
                    "Expired holes each required a separate tick.");
            });
            Case("death-redelivery-reports-only-committed-prefix", delegate {
                EtgMultiplayerPlugin plugin = Scene();
                byte[] first = DeathStreamWire.DeathPacketForTest(10, 1);
                byte[] held = DeathStreamWire.DeathPacketForTest(13, 1);
                plugin.OfferDeathPacketToStream(first);
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                Require(plugin.SendAndReadDeathAck() == 11, "Initial prefix did not commit.");
                plugin.OfferDeathPacketToStream(first);
                plugin.SendDeathAckIfDue();
                Require(plugin.sent.Count == 1, "Repeated packets bypassed the ACK rate limit.");
                Require(plugin.SendAndReadDeathAck() == 11, "Retry failed to report the cumulative prefix.");
                plugin.OfferDeathPacketToStream(held);
                plugin.OfferDeathPacketToStream(held);
                Time.unscaledTime += 0.2f;
                plugin.SendDeathAckIfDue();
                Require(plugin.sent.Count == 2, "An uncommitted duplicate triggered a terminal ACK.");
                Time.unscaledTime += 5f;
                Require(plugin.SendAndReadDeathAck() == 11, "Idle keepalive crossed an unfilled gap.");
                ExpectDeaths(plugin, 10, 11);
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
                    && plugin.deathStreamState.deathStreamHold.Count == 0 && plugin.deathStreamState.nextDeathConsume == 1, "Actual floor cleanup retained old stream work.");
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
                Require(plugin.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.2:27015", 7777)), "New UDP target rejected.");
                Require(plugin.prepares == 1 && plugin.peerClears == 1 && !plugin.sessionStarted
                    && plugin.protectedCalls == 0 && plugin.blankStreams.Count == 0
                    && plugin.pendingBlankReplays.Count == 0 && plugin.blankPendingRequests.Count == 0
                    && plugin.blankRelays.Count == 0 && plugin.deathStreamState.deathStreamHold.Count == 0
                    && plugin.deathStreamState.nextDeathConsume == 1 && plugin.recentDeathDescriptors.Count == 0,
                    "New-session entry did not reach the projected real stream cleanup calls.");
            });
            foreach (bool zeroBinding in new[] { false, true })
            {
                bool unbound = zeroBinding;
                Case("host-request-retirement-" + (unbound ? "zero-binding" : "bound"), delegate {
                    EtgMultiplayerPlugin plugin = Scene(true); Peer peer = plugin.peers[new PeerHandle(1)];
                    Peer other = new Peer { handle = new PeerHandle(3), assignedSlot = 2,
                        originBinding = 82, connectionGeneration = 4 };
                    plugin.peers.Add(other.handle, other); plugin.remotePlayers.Add(other.assignedSlot, other);
                    byte[] request = plugin.BuildBlankDatagram(new Vector2(3, 4), 10, 1, false, true, true, 1, false);
                    request[5] = (byte)peer.assignedSlot;
                    plugin.HandleBlankUsed(request, peer.handle);
                    ReliableStreamRegistry.NamespaceKey requestKey = plugin.BlankNamespace(47, 2);
                    ReliableTransactionReceiver requestReceiver;
                    Require(plugin.blankStreams.TryGet(requestKey, out requestReceiver)
                        && requestReceiver.StateOfSequence(1) == TxnState.Accepted
                        && plugin.pendingBlankReplays.Count == 1 && plugin.requestAcks.Count == 1
                        && plugin.requestAcks[0].state == BlankAckAccepted, "Real host request was not admitted.");
                    PendingBlankReplay retiredPending = plugin.pendingBlankReplays[0];
                    byte[] otherRequest = plugin.BuildBlankDatagram(new Vector2(5, 6), 10, 1, false, true, true, 1, false);
                    otherRequest[5] = (byte)other.assignedSlot;
                    plugin.HandleBlankUsed(otherRequest, other.handle);
                    ReliableStreamRegistry.NamespaceKey otherKey = plugin.BlankNamespace(82, 2);
                    ReliableTransactionReceiver otherReceiver;
                    Require(plugin.blankStreams.TryGet(otherKey, out otherReceiver)
                        && !ReferenceEquals(requestReceiver, otherReceiver) && otherReceiver.StateOfSequence(1) == TxnState.Accepted
                        && plugin.pendingBlankReplays.Count == 2 && plugin.requestAcks.Count == 2
                        && plugin.requestAcks[1].transaction == 1 && plugin.requestAcks[1].state == BlankAckAccepted,
                        "Second binding did not independently admit transaction 1.");
                    PendingBlankReplay otherPending = plugin.pendingBlankReplays[1];
                    Require(otherPending.source.Equals(other.handle) && otherPending.originBinding == 82
                        && otherPending.connectionGeneration == 4 && otherPending.slot == 2,
                        "Second pending request has the wrong connection identity.");
                    ReliableTransactionReceiver broadcast = plugin.BlankRelayReceiver(0), death = plugin.DeathStreamReceiver();
                    plugin.deathStreamState.deathAckBySlot[1] = 10; plugin.deathStreamState.deathRedeliverNextAt[1] = 20;
                    plugin.deathStreamState.deathAckBySlot[2] = 9; plugin.deathStreamState.deathRedeliverNextAt[2] = 21;
                    if (unbound) peer.originBinding = 0;
                    plugin.DiscardConnectionWork(peer);
                    ReliableTransactionReceiver remaining;
                    Require(plugin.blankStreams.TryGet(requestKey, out remaining) == unbound
                        && (!unbound || (ReferenceEquals(remaining, requestReceiver) && remaining.StateOfSequence(1) == TxnState.Accepted))
                        && ReferenceEquals(broadcast, plugin.BlankRelayReceiver(0)) && ReferenceEquals(death, plugin.DeathStreamReceiver())
                        && !plugin.pendingBlankReplays.Contains(retiredPending) && !plugin.deathStreamState.deathAckBySlot.ContainsKey(1)
                        && !plugin.deathStreamState.deathRedeliverNextAt.ContainsKey(1) && plugin.hostExecutions == 0,
                        "Connection cleanup erased broadcasts or retained the bound request work.");
                    Require(plugin.pendingBlankReplays.Count == 1 && ReferenceEquals(otherPending, plugin.pendingBlankReplays[0])
                        && plugin.blankStreams.TryGet(otherKey, out remaining) && ReferenceEquals(otherReceiver, remaining)
                        && remaining.StateOfSequence(1) == TxnState.Accepted && remaining.TrackedCount == 1
                        && plugin.deathStreamState.deathAckBySlot.ContainsKey(2) && plugin.deathStreamState.deathAckBySlot[2] == 9
                        && plugin.deathStreamState.deathRedeliverNextAt.ContainsKey(2) && plugin.deathStreamState.deathRedeliverNextAt[2] == 21
                        && other.originBinding == 82 && other.connectionGeneration == 4
                        && other.blankLedger.clears == 0 && other.environmentLedger.clears == 0
                        && plugin.peers.ContainsKey(other.handle) && ReferenceEquals(plugin.peers[other.handle], other)
                        && plugin.remotePlayers.ContainsKey(2) && ReferenceEquals(plugin.remotePlayers[2], other),
                        "Connection cleanup changed another binding or generation's accepted work.");
                    plugin.HandleBlankUsed(otherRequest, other.handle);
                    Require(plugin.pendingBlankReplays.Count == 1 && ReferenceEquals(otherPending, plugin.pendingBlankReplays[0])
                        && plugin.blankRequestsDuplicate == 1 && plugin.requestAcks.Count == 3
                        && plugin.requestAcks[2].state == BlankAckAccepted && remaining.StateOfSequence(1) == TxnState.Accepted,
                        "Surviving request retry lost its accepted ledger state.");
                });
            }
        }
        public static int RunReconnectStreamCases()
        {
            foreach (string route in new[] { "udp", "sockets" })
            { BlankCases(route); DeathCase(route, true); DeathCase(route, false); }
            DeathDeliveryCases();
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
                Require(host.deathStreamState.deathAckBySlot[1] == 10 && !host.deathStreamState.deathAckBySlot.ContainsKey(3)
                    && host.deathStreamState.deathStreamAckRegressions == 1, "Host ACK accepted a lower cursor or forged slot.");
            });
            Case("sockets-reject-wrong-host-without-reset", delegate {
                EtgMultiplayerPlugin plugin = Scene(); plugin.activeTransportKind = TransportKind.Steam;
                plugin.HandleBlankRelay(plugin.Relay(7));
                Require(!plugin.RebindSteamClientForReconnect(new PeerHandle(2), 9002)
                    && plugin.protectedCalls == 0 && plugin.mySlot == 1 && plugin.pendingBlankReplays.Count == 1,
                    "Invalid Sockets host entered the reconnect tail.");
            });
            Case("sockets-reject-adapter-host-without-mutation", delegate {
                EtgMultiplayerPlugin plugin = Scene(); plugin.activeTransportKind = TransportKind.Steam;
                plugin.steamSocketsBoundPeer = plugin.manualPeer;
                plugin.steamSocketsTransport.host = 9002; plugin.steamSocketsTransport.connected = true;
                plugin.HandleBlankRelay(plugin.Relay(7)); plugin.TickDeferredBlanks();
                plugin.HandleBlankRelay(plugin.Relay(8));
                plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(10, 1));
                Require(plugin.SendAndReadDeathAck() == 10, "Adapter refusal setup did not ACK consumed Death 10.");
                byte[] held = DeathStreamWire.DeathPacketForTest(12, 1);
                plugin.OfferDeathPacketToStream(held); plugin.TickDeathStreamGap(0);
                ReliableTransactionReceiver blank = plugin.BlankRelayReceiver(0), death = plugin.DeathStreamReceiver();
                Require(plugin.pendingBlankReplays.Count == 1 && blank.StateOfSequence(7) == TxnState.Executed
                    && blank.StateOfSequence(8) == TxnState.Accepted && death.StateOfSequence(10) == TxnState.Executed
                    && death.StateOfSequence(12) == TxnState.Accepted && plugin.deathStreamState.nextDeathConsume == 11,
                    "Adapter refusal setup did not establish real pending and executed streams.");
                PendingBlankReplay pending = plugin.pendingBlankReplays[0];
                Peer originalPeer = plugin.peers[plugin.manualPeer];
                PeerHandle manual = plugin.manualPeer, bound = plugin.steamSocketsBoundPeer;
                Guid attempt = plugin.admissionAttemptId, wire = plugin.wireSessionId, branch = plugin.runBranchId;
                object handshake = plugin.clientRecoveryHandshake, drill = plugin.pendingDrillRoomEvents[0];
                float gap = plugin.deathStreamState.deathStreamGapSince, nextAck = plugin.deathStreamState.deathAckNextSendAt, lastAck = plugin.deathStreamState.deathAckLastSent;
                byte[] deferred = new byte[4];
                plugin.deferredDatagrams.Enqueue(new DeferredDatagram(new ReceivedPacket { buffer = deferred, peer = manual, count = 4 }, 12));
                plugin.deferredQueueBytes = 4;
                bool rebound = plugin.RebindSteamClientForReconnect(new PeerHandle(2), 9001);
                Require(plugin.steamSocketsTransport.identityReads == 1 && !rebound,
                    "Sockets accepted the adapter's wrong reported host.");
                Require(plugin.IsClient && plugin.HasManualPeer && !plugin.hosting && plugin.sessionStarted
                    && plugin.manualPeer.Equals(manual) && plugin.steamSocketsBoundPeer.Equals(bound)
                    && plugin.steamSocketsBoundHost == 9001 && plugin.admissionAttemptId == attempt && plugin.mySlot == 1
                    && plugin.wireSessionId == wire && plugin.runBranchId == branch && plugin.sessionEpoch == 7
                    && plugin.myFloor == 2 && plugin.hostFloorCounter == 2 && plugin.currentEnvelopeBinding == 47
                    && plugin.hasRosterRevision && ReferenceEquals(plugin.clientRecoveryHandshake, handshake)
                    && plugin.pendingDrillRoomEvents.Count == 1 && ReferenceEquals(plugin.pendingDrillRoomEvents[0], drill)
                    && plugin.peers.Count == 1 && plugin.peers.ContainsKey(manual) && ReferenceEquals(plugin.peers[manual], originalPeer)
                    && plugin.remotePlayers.Count == 1 && plugin.remotePlayers.ContainsKey(0)
                    && ReferenceEquals(plugin.remotePlayers[0], originalPeer) && plugin.link == LinkState.Connected
                    && plugin.protectedCalls == 0 && plugin.persisted == 0 && plugin.prepares == 0
                    && plugin.peerClears == 0 && plugin.reconnectServices.Count == 0,
                    "Adapter host refusal changed binding, admission or reconnect lifecycle state.");
                ReliableTransactionReceiver remaining;
                Require(plugin.blankStreams.Count == 2
                    && plugin.blankStreams.TryGet(plugin.BlankNamespace(0, 2), out remaining) && ReferenceEquals(blank, remaining)
                    && blank.TerminalPrefix == 8 && blank.StateOfSequence(7) == TxnState.Executed
                    && blank.StateOfSequence(8) == TxnState.Accepted && plugin.pendingBlankReplays.Count == 1
                    && ReferenceEquals(pending, plugin.pendingBlankReplays[0]) && plugin.effectCalls == 1
                    && plugin.blankStreams.TryGet(plugin.DeathStreamNamespace(2), out remaining) && ReferenceEquals(death, remaining)
                    && death.TerminalPrefix == 11 && death.StateOfSequence(10) == TxnState.Executed
                    && death.StateOfSequence(12) == TxnState.Accepted && plugin.deathStreamState.nextDeathConsume == 11
                    && plugin.deathStreamState.deathStreamHold.Count == 1 && plugin.deathStreamState.deathStreamHold.ContainsKey(12)
                    && ReferenceEquals(plugin.deathStreamState.deathStreamHold[12], held) && plugin.deathStreamState.deathStreamGapSince == gap
                    && !plugin.deathStreamState.deathAckDirty && plugin.deathStreamState.deathAckNextSendAt == nextAck && plugin.deathStreamState.deathAckLastSent == lastAck
                    && plugin.sent.Count == 1 && plugin.deathStreamState.deathStreamAcksSent == 1
                    && plugin.deferredDatagrams.Count == 1 && ReferenceEquals(plugin.deferredDatagrams.Peek().Packet.buffer, deferred)
                    && plugin.deferredDatagrams.Peek().Packet.peer.Equals(manual) && !plugin.deferredDatagrams.Peek().Packet.released
                    && plugin.deferredDatagrams.Peek().ReceivedTicks == 12
                    && plugin.deferredQueueBytes == 4,
                    "Adapter host refusal changed stream ledgers, pending work or ACK state.");
                ExpectDeaths(plugin, 10);
                plugin.TickDeferredBlanks(); plugin.OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(11, 1));
                ExpectDeaths(plugin, 10, 11, 12);
                Require(plugin.effectCalls == 2 && plugin.pendingBlankReplays.Count == 0 && blank.TerminalPrefix == 9
                    && plugin.deathStreamState.deathStreamHold.Count == 0 && death.TerminalPrefix == 13 && plugin.SendAndReadDeathAck() == 12,
                    "Rejected adapter identity prevented the retained streams from completing.");
            });
            Case("sockets-drops-only-old-deferred-transport", delegate {
                EtgMultiplayerPlugin plugin = Scene();
                foreach (int peer in new[] { 1, 3 })
                {
                    plugin.deferredDatagrams.Enqueue(new DeferredDatagram(new ReceivedPacket { buffer = new byte[4], peer = new PeerHandle(peer), count = 4 }, 12));
                    plugin.deferredQueueBytes += 4;
                }
                plugin.Reconnect("sockets");
                Require(plugin.deferredDatagrams.Count == 1 && plugin.deferredDatagrams.Peek().Packet.peer.Equals(new PeerHandle(3))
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
