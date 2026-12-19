#requires -Version 7
param([string]$OutputDirectory)
. (Join-Path $PSScriptRoot '../Gameplay/test_plan_2311_w1_g1_ghost_shots.ps1')

Invoke-Plan2311GhostRegression @'
        private void SeedGhostWatermark(uint sequence) {
            typeof(GhostShotReceiveSequenceCore).GetField("receivedGhostShotSequence", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(ghostShotReceiveSequence, sequence);
        }
        private static byte[] State(uint sequence, uint id, int slot, int episode)
        {
            return GhostShotWire.BuildState(ProtocolRevision, sequence, new List<GhostShotFrame> {
                new GhostShotFrame { Id = id, Slot = slot, Episode = episode, RequestSequence = id }
            });
        }

        private static void TestSlotReuse()
        {
            var client = Peer(true, Guid.NewGuid(), 1);
            client.coopLives[2] = new CoopLife { identity = Guid.NewGuid() };
            client.ClearGhostShots(1);
            Check(client.ghostShotState.clientSlotClearedSeq.Count == 0, "no barrier before first sample");
            client.HandleGhostShotState(State(10, 4, 2, 1));
            client.ClearGhostShots(1);
            Guid replacement = Guid.NewGuid();
            client.coopLives[1] = new CoopLife { identity = replacement };
            // ID 3 was in a delayed shard: an ended-ID check alone cannot catch it.
            client.HandleGhostShotState(State(10, 3, 1, 1));
            client.HandleGhostShotState(State(9, 2, 1, 1));
            Check(client.visualCreates == 1 && client.ghostShotState.ghostShots.Count == 1
                && client.ghostShotState.clientSlotClearedSeq[1] == 10, "empty seat clear blocks unseen old IDs before end");
            client.HandleGhostShotState(State(10, 1, 2, 1));
            Check(client.ghostShotState.ghostShots.ContainsKey(1) && client.ghostShotState.ghostShots.ContainsKey(4),
                "other seat still accepts reverse-order shards");
            client.HandleGhostShotState(State(11, 5, 1, 1));
            Check(client.ghostShotState.ghostShots[5].identity == replacement && !client.ghostShotState.clientSlotClearedSeq.ContainsKey(1),
                "newer snapshot binds replacement");
            client.ClearGhostShots(1);
            client.HandleGhostShotState(State(11, 6, 1, 1));
            Check(!client.ghostShotState.ghostShots.ContainsKey(5) && !client.ghostShotState.ghostShots.ContainsKey(6),
                "clearing live seat blocks unseen sibling");
            client.coopLives[1] = new CoopLife { identity = replacement };
            client.HandleGhostShotState(State(12, 7, 1, 1));
            Check(client.ghostShotState.ghostShots[7].identity == replacement, "same identity reconnect accepts newer sample");
            // Wraparound MaxValue -> 0: 0 is a valid received sequence and must still arm the seat barrier.
            var wrapClient = Peer(true, Guid.NewGuid(), 1);
            wrapClient.coopLives[2] = new CoopLife { identity = Guid.NewGuid() };
            wrapClient.SeedGhostWatermark(uint.MaxValue);
            wrapClient.ghostShotState.receivedGhostShotSequenceKnown = true;
            wrapClient.HandleGhostShotState(State(0u, 80, 2, 1));
            wrapClient.ClearGhostShots(1);
            Guid wrapReplacement = Guid.NewGuid();
            wrapClient.coopLives[1] = new CoopLife { identity = wrapReplacement };
            wrapClient.HandleGhostShotState(State(0u, 81, 1, 1));
            Check(!wrapClient.ghostShotState.ghostShots.ContainsKey(81) && wrapClient.ghostShotState.clientSlotClearedSeq[1] == 0u,
                "wraparound seq 0 clear blocks delayed unseen ID on seq 0");
            wrapClient.HandleGhostShotState(State(1u, 82, 1, 1));
            Check(wrapClient.ghostShotState.ghostShots.ContainsKey(82) && wrapClient.ghostShotState.ghostShots[82].identity == wrapReplacement
                && !wrapClient.ghostShotState.clientSlotClearedSeq.ContainsKey(1), "wraparound seq 1 clears barrier and binds replacement");
            // First packet is End(seq=0) -> clear seat -> reject State(0, otherId) -> accept State(1).
            var endZeroClient = Peer(true, Guid.NewGuid(), 1);
            endZeroClient.HandleGhostShotEnd(GhostShotWire.BuildEnd(ProtocolRevision, new GhostShotTerminal {
                SampleSequence = 0u, Id = 90, Slot = 1, Outcome = GhostShotWire.Cleared
            }));
            endZeroClient.ClearGhostShots(1);
            Guid endZeroReplacement = Guid.NewGuid();
            endZeroClient.coopLives[1] = new CoopLife { identity = endZeroReplacement };
            endZeroClient.HandleGhostShotState(State(0u, 91, 1, 1));
            Check(!endZeroClient.ghostShotState.ghostShots.ContainsKey(91) && endZeroClient.ghostShotState.clientSlotClearedSeq[1] == 0u,
                "first-packet End(0) arms seat barrier against delayed State(0, otherId)");
            endZeroClient.HandleGhostShotState(State(1u, 92, 1, 1));
            Check(endZeroClient.ghostShotState.ghostShots.ContainsKey(92) && endZeroClient.ghostShotState.ghostShots[92].identity == endZeroReplacement
                && !endZeroClient.ghostShotState.clientSlotClearedSeq.ContainsKey(1), "State(1) after End(0) barrier binds replacement");
            client.ClearGhostShots(1);
            client.coopLives[1].deaths = 2;
            client.HandleGhostShotState(State(13, 8, 1, 1));
            client.HandleGhostShotState(State(13, 9, 1, 2));
            Check(!client.ghostShotState.ghostShots.ContainsKey(8) && client.ghostShotState.ghostShots.ContainsKey(9), "episode must match");
            client.HandleGhostShotEnd(GhostShotWire.BuildEnd(ProtocolRevision, new GhostShotTerminal {
                SampleSequence = 14, Id = 10, Slot = 1, Outcome = GhostShotWire.Cleared
            }));
            client.HandleGhostShotState(State(14, 10, 1, 2));
            client.HandleGhostShotState(State(14, 11, 1, 2));
            Check(!client.ghostShotState.ghostShots.ContainsKey(10) && client.ghostShotState.ghostShots.ContainsKey(11), "end-first blocks only its ID");
            client.ClearGhostShots(1);
            client.ClearGhostShots();
            client.myFloor++;
            client.HandleGhostShotState(State(14, 12, 1, 2));
            Check(client.ghostShotState.clientSlotClearedSeq.Count == 0 && client.ghostShotState.ghostShots[12].floor == client.myFloor,
                "floor clear drops seat barriers");
            client.SeedGhostWatermark(uint.MaxValue);
            client.ClearGhostShots(1);
            client.HandleGhostShotState(State(0, 13, 1, 2));
            Check(client.ghostShotState.ghostShots.ContainsKey(13) && !client.ghostShotState.clientSlotClearedSeq.ContainsKey(1),
                "sequence wrap counts as newer");
        }

        private static void TestLocal(float elapsed)
        {
            var host = Peer(false, Guid.NewGuid(), 0);
            host.testInput = new BraveInput();
            Time.frameCount++; host.TickGhostShots(elapsed);
            Check(host.sentPackets.Count == 1 && host.sentPackets[0][4] == GhostShotWire.MsgGhostShotState
                && host.ghostShotState.ghostShotSampleSequence == 1 && host.ghostShotState.ghostShotSendTimer == .05f,
                "one immediate local state even when timer due, delta=" + elapsed);
            host.testInput = null;
            Time.frameCount++; host.TickGhostShots(.025f);
            Check(host.sentPackets.Count == 1, "no early rebroadcast");
            Time.frameCount++; host.TickGhostShots(.025f);
            Check(host.sentPackets.Count == 2 && host.ghostShotState.ghostShotSampleSequence == 2, "rebroadcast after 50 ms");
            Time.frameCount++; host.TickGhostShots(.05f);
            Check(host.sentPackets.Count == 3 && host.ghostShotState.ghostShotSampleSequence == 3, "periodic cadence continues");
        }

        private static void TestRemote()
        {
            var host = Peer(false, Guid.NewGuid(), 1);
            host.SeedGhostWatermark(3);
            host.ClearGhostShots(1);
            Check(host.ghostShotState.clientSlotClearedSeq.Count == 0, "host never records a client seat barrier");
            Time.frameCount++; host.TickGhostShots(0f);
            Check(host.sentPackets.Count == 0 && host.ghostShotState.ghostShotSendTimer == 0f, "empty state does not arm timer");
            var intent = new GhostShotIntent { Episode = 1, RequestSequence = 1 };
            host.AcceptGhostShotIntent(1, intent, 11u); Time.frameCount++; host.TickGhostShots(0f);
            Check(host.sentPackets.Count == 1 && GhostShotWire.ReadStateFrame(host.sentPackets[0], 0).Slot == 1
                && host.ghostShotState.ghostShotSendTimer == .05f, "remote intent broadcasts in the same tick");
            Time.frameCount++; host.TickGhostShots(.025f);
            host.AcceptGhostShotIntent(1, intent, 11u); Time.frameCount++; host.TickGhostShots(0f);
            Check(host.sentPackets.Count == 1 && host.ghostShotState.ghostShotSendTimer == .025f, "duplicate intent cannot reset timer");
            Time.frameCount++; host.TickGhostShots(.025f);
            Check(host.sentPackets.Count == 2, "remote periodic rebroadcast");
            for (uint id = 2; id <= GhostShotWire.MaxStateRecords; id++)
                host.AcceptGhostShotIntent(1, new GhostShotIntent { Episode = 1, RequestSequence = id }, 11u);
            host.sentPackets.Clear();
            host.ghostShotState.ghostShotSendTimer = 0f;
            host.BroadcastGhostShotState();
            Check(host.sentPackets.Count == 1 && host.ghostShotState.ghostShotSendTimer == .05f, "exactly full shard rearms timer");
            host.sentPackets.Clear();
            host.ghostShotState.ghostShotSendTimer = 0f;
            host.AcceptGhostShotIntent(1, new GhostShotIntent { Episode = 1, RequestSequence = 33 }, 11u); Time.frameCount++; host.TickGhostShots(0f);
            Check(host.sentPackets.Count == 2 && host.ghostShotState.ghostShotSendTimer == .05f
                && BitConverter.ToUInt32(host.sentPackets[0], 8) == BitConverter.ToUInt32(host.sentPackets[1], 8),
                "split snapshot shares one sequence and one interval");
        }

        public static int RunRegression()
        {
            if (Main() != 0 || checks != 48) throw new Exception("Delivery baseline failed");
            TestSlotReuse();
            TestLocal(.016f);
            TestLocal(.1f);
            TestRemote();
            if (failures != 0) throw new Exception("Ghost seat or broadcast checks failed: " + failures);
            Console.WriteLine("PASS 2311 W2 G1 ghost seat and broadcast checks=" + checks);
            return 0;
        }
'@
