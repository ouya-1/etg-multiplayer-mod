using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int economyChecks, economyFailures;
        private static uint nextEconomyBinding = 1000;

        private static void EconomyCheck(bool passed, string label)
        {
            economyChecks++;
            if (!passed) economyFailures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + label);
        }

        private Peer EconomyPeer(int slot, Guid incarnation)
        {
            Peer previous;
            uint binding = remotePlayers.TryGetValue(slot, out previous)
                && previous.incarnationId == incarnation ? previous.originBinding : ++nextEconomyBinding;
            Peer peer = new Peer {
                assignedSlot = slot, floor = 1, hasPos = true,
                lastPos = new Vector2(1, 2), poseUpdatedAt = Time.unscaledTime,
                handle = new PeerHandle { IsValid = true }, incarnationId = incarnation,
                originBinding = binding
            };
            remotePlayers[slot] = peer;
            return peer;
        }

        private void ReceiveEconomyClaim(byte[] inner, Peer peer, uint envelopeBinding)
        {
            Guid wireSession = new Guid("ec8fb26a-c48d-4a0c-9fa0-e20e25b00994");
            byte[] envelopeBytes = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, (ushort)peer.floor,
                1, wireSession, envelopeBinding);
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(envelopeBytes, envelopeBytes.Length, out envelope, out error))
                throw new InvalidOperationException("Claim envelope rejected: " + error);
            byte[] decoded = new byte[envelope.InnerLength];
            Array.Copy(envelopeBytes, envelope.InnerOffset, decoded, 0, decoded.Length);
            currentEnvelopeBinding = envelope.OriginBindingId;
            HandleCoinClaim(decoded, peer);
        }

        private byte[] EconomyAnswer()
        {
            for (int index = sent.Count - 1; index >= 0; index--)
                if (sent[index].Length >= CoinResultPacketSize && sent[index][4] == MsgCoinResult)
                    return sent[index];
            throw new InvalidOperationException("The production handler sent no claim answer.");
        }

        private static void EconomyRestart(int slot, byte previousOutcome)
        {
            string label = "restart slot=" + slot + " previous=" + CoinClaimOutcome.Name(previousOutcome);
            EtgMultiplayerPlugin host = New(false);
            Peer peer = host.EconomyPeer(slot, Guid.NewGuid());
            EtgMultiplayerPlugin firstClient = New(true);
            firstClient.mySlot = slot;
            WorldCoin firstHostCoin = host.Coin(101);
            WorldCoin firstLocalCoin = firstClient.Coin(101);
            host.nextCoinId = 104;
            if (previousOutcome == CoinClaimOutcome.Rejected) host.down = true;
            if (previousOutcome == CoinClaimOutcome.GoneExpired)
            {
                host.coinTerminals.MarkTerminal(101, CoinTerminalState.Expired, 0);
                host.worldCoins.Remove(101);
            }
            CoinClaimTransaction firstClaim = firstClient.Start(firstLocalCoin);
            byte[] firstPacket = firstClient.sent[firstClient.sent.Count - 1];
            host.ReceiveEconomyClaim(firstPacket, peer, peer.originBinding);
            byte[] firstAnswer = host.EconomyAnswer();
            EconomyCheck(firstAnswer[14] == previousOutcome, label + " reaches its original outcome");
            long before = host.incomeLedger.TotalCommitted;
            ulong sequenceBefore = host.incomeLedger.CommitSeq;
            host.ReceiveEconomyClaim(firstPacket, peer, peer.originBinding);
            EconomyCheck(host.EconomyAnswer()[14] == previousOutcome
                && host.incomeLedger.TotalCommitted == before,
                label + " duplicate replays the same receipt without income");

            peer.incarnationId = Guid.NewGuid();
            peer.originBinding = ++nextEconomyBinding;
            host.down = false;
            EtgMultiplayerPlugin restoredClient = New(true);
            restoredClient.mySlot = slot;
            host.Coin(102);
            CoinClaimTransaction restartedClaim = restoredClient.Start(restoredClient.Coin(102));
            EconomyCheck(restartedClaim.ClaimId == firstClaim.ClaimId,
                label + " fresh process really reuses the first wire claim ID");
            byte[] restartedPacket = restoredClient.sent[restoredClient.sent.Count - 1];
            host.ReceiveEconomyClaim(restartedPacket, peer, peer.originBinding);
            byte[] answer = host.EconomyAnswer();
            restoredClient.HandleCoinResult(answer);
            EconomyCheck(BitConverter.ToUInt32(answer, 10) == 102u && answer[14] == CoinClaimOutcome.Accepted,
                label + " first post-restart touch gets its own successful result");
            EconomyCheck(host.incomeLedger.CommitSeq == sequenceBefore + 1
                && host.incomeLedger.TotalCommitted == before + 5 && host.coinTerminals.IsTerminal(102)
                && !host.worldCoins.ContainsKey(102),
                label + " first post-restart touch actually commits and retires the new coin");
            EconomyCheck(restartedClaim.State == CoinClaimTransaction.Collected
                && restoredClient.clientClaims.Count == 0 && restoredClient.coinClaimMismatched == 0,
                label + " receiver finishes without a mismatched-answer retry");
            long beforeDuplicate = host.incomeLedger.TotalCommitted;
            host.ReceiveEconomyClaim(restartedPacket, peer, peer.originBinding);
            EconomyCheck(host.incomeLedger.TotalCommitted == beforeDuplicate
                && BitConverter.ToUInt32(host.EconomyAnswer(), 10) == 102u
                && host.EconomyAnswer()[14] == CoinClaimOutcome.Accepted,
                label + " new-incarnation duplicate does not pay twice");

            long beforeOldCoin = host.incomeLedger.TotalCommitted;
            byte[] terminalPacket = host.BuildCoinClaim(101, CoinClaimIdNamespace.Compose((byte)slot, 2),
                firstHostCoin.position);
            host.ReceiveEconomyClaim(terminalPacket, peer, peer.originBinding);
            byte expected = previousOutcome == CoinClaimOutcome.Accepted ? CoinClaimOutcome.GoneCollected
                : previousOutcome == CoinClaimOutcome.GoneExpired ? CoinClaimOutcome.GoneExpired
                : CoinClaimOutcome.Accepted;
            EconomyCheck(host.EconomyAnswer()[14] == expected
                && host.incomeLedger.TotalCommitted == beforeOldCoin + (previousOutcome == CoinClaimOutcome.Rejected ? 5 : 0),
                label + " old collected/expired coin stays terminal; formerly refused coin remains collectible");
        }

        private static void EconomyOtherSeatAndSameIncarnation()
        {
            EtgMultiplayerPlugin host = New(false);
            Peer first = host.EconomyPeer(1, Guid.NewGuid());
            Peer second = host.EconomyPeer(2, Guid.NewGuid());
            uint firstClaim = CoinClaimIdNamespace.Compose(1, 1);
            uint secondClaim = CoinClaimIdNamespace.Compose(2, 1);
            host.Coin(201);
            host.Coin(202);
            host.ReceiveEconomyClaim(host.BuildCoinClaim(201, firstClaim, first.lastPos), first, first.originBinding);
            host.ReceiveEconomyClaim(host.BuildCoinClaim(202, secondClaim, second.lastPos), second, second.originBinding);
            first = host.EconomyPeer(1, first.incarnationId);
            host.Coin(203);
            host.ReceiveEconomyClaim(host.BuildCoinClaim(203, firstClaim, first.lastPos), first, first.originBinding);
            EconomyCheck(BitConverter.ToUInt32(host.EconomyAnswer(), 10) == 201u
                && host.incomeLedger.TotalCommitted == 10 && host.worldCoins.ContainsKey(203),
                "replaced Peer object in the same incarnation retains the original receipt");
            first.incarnationId = Guid.NewGuid();
            first.originBinding = ++nextEconomyBinding;
            host.ReceiveEconomyClaim(host.BuildCoinClaim(203, firstClaim, first.lastPos), first, first.originBinding);
            EconomyCheck(BitConverter.ToUInt32(host.EconomyAnswer(), 10) == 203u
                && host.incomeLedger.TotalCommitted == 15,
                "only a changed incarnation admits the reused claim ID");
            host.Coin(204);
            long duplicatesBefore = host.coinClaimDuplicatesAnswered;
            long beforeOtherSeat = host.incomeLedger.TotalCommitted;
            host.ReceiveEconomyClaim(host.BuildCoinClaim(204, secondClaim, second.lastPos), second, second.originBinding);
            EconomyCheck(BitConverter.ToUInt32(host.EconomyAnswer(), 10) == 202u
                && host.incomeLedger.TotalCommitted == beforeOtherSeat && host.worldCoins.ContainsKey(204)
                && host.coinClaimDuplicatesAnswered == duplicatesBefore + 1,
                "retiring one seat preserves another seat's receipt even when a duplicate names a new coin");
            host.ReceiveEconomyClaim(host.BuildCoinClaim(204, CoinClaimIdNamespace.Compose(2, 2), second.lastPos),
                second, second.originBinding);
            EconomyCheck(host.incomeLedger.TotalCommitted == beforeOtherSeat + 5 && host.coinTerminals.IsTerminal(204),
                "the other seat continues to collect with its next claim ID");
        }

        private static void EconomyPendingRefusal()
        {
            EtgMultiplayerPlugin host = New(false);
            Peer peer = host.EconomyPeer(1, Guid.NewGuid());
            WorldCoin coin = host.Coin(301);
            host.down = true;
            uint claim = CoinClaimIdNamespace.Compose(1, 1);
            byte[] packet = host.BuildCoinClaim(301, claim, peer.lastPos);
            host.ReceiveEconomyClaim(packet, peer, peer.originBinding);
            host.down = false;
            host.ReceiveEconomyClaim(packet, peer, peer.originBinding);
            EconomyCheck(host.EconomyAnswer()[14] == CoinClaimOutcome.Rejected
                && host.incomeLedger.TotalCommitted == 0 && host.worldCoins.ContainsKey(301),
                "same-incarnation refusal stays first-wins after the player revives");
            host.ReceiveEconomyClaim(host.BuildCoinClaim(301, CoinClaimIdNamespace.Compose(1, 2), peer.lastPos),
                peer, peer.originBinding);
            EconomyCheck(host.EconomyAnswer()[14] == CoinClaimOutcome.Accepted
                && host.incomeLedger.TotalCommitted == coin.amount,
                "normal retry with the next claim ID still collects a previously refused coin");
        }

        private static void EconomyLateRetiredBinding()
        {
            EtgMultiplayerPlugin host = New(false);
            Guid oldIncarnation = Guid.NewGuid();
            Peer oldPeer = host.EconomyPeer(1, oldIncarnation);
            uint oldBinding = oldPeer.originBinding;
            oldPeer.lastPos = new Vector2(20, 20);
            WorldCoin coinX = host.Coin(501);
            byte[] oldC2 = host.BuildCoinClaim(501, CoinClaimIdNamespace.Compose(1, 2), coinX.position);
            host.ReceiveEconomyClaim(oldC2, oldPeer, oldBinding);
            CoinClaimResult oldReceipt;
            bool oldRejected = host.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 2), out oldReceipt)
                && oldReceipt.Outcome == CoinClaimOutcome.Rejected;
            EconomyCheck(oldRejected && host.worldCoins.ContainsKey(501)
                && host.incomeLedger.TotalCommitted == 0,
                "old A C2 is actually distance-rejected while X remains grounded");

            Peer newPeer = host.EconomyPeer(1, Guid.NewGuid());
            uint newBinding = newPeer.originBinding;
            WorldCoin coinY = host.Coin(502);
            byte[] newC1 = host.BuildCoinClaim(502, CoinClaimIdNamespace.Compose(1, 1), coinY.position);
            host.ReceiveEconomyClaim(newC1, newPeer, newBinding);
            EconomyCheck(host.EconomyAnswer()[14] == CoinClaimOutcome.Accepted
                && host.incomeLedger.TotalCommitted == 5,
                "new B C1 installs its incarnation and legitimately collects Y");

            int answersBeforeLateA = host.sent.Count;
            host.ReceiveEconomyClaim(oldC2, newPeer, oldBinding);
            EconomyCheck(host.sent.Count == answersBeforeLateA && host.worldCoins.ContainsKey(501)
                && !host.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 2), out oldReceipt)
                && host.incomeLedger.TotalCommitted == 5,
                "real old-binding envelope C2 is rejected before ledger retirement or adjudication");

            WorldCoin coinZ = host.Coin(503);
            byte[] newC2 = host.BuildCoinClaim(503, CoinClaimIdNamespace.Compose(1, 2), coinZ.position);
            host.ReceiveEconomyClaim(newC2, newPeer, newBinding);
            CoinClaimResult newReceipt;
            EconomyCheck(host.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 2), out newReceipt)
                && newReceipt.CoinId == 503u && newReceipt.Outcome == CoinClaimOutcome.Accepted
                && host.incomeLedger.TotalCommitted == 10 && host.coinTerminals.IsTerminal(503),
                "B's legitimate C2 settles Z instead of colliding with delayed A C2");
        }

        private static void EconomyCounterContinuesAndMeta()
        {
            EtgMultiplayerPlugin host = New(false);
            Peer peer = host.EconomyPeer(3, Guid.NewGuid());
            host.Coin(401);
            host.ReceiveEconomyClaim(host.BuildCoinClaim(401, CoinClaimIdNamespace.Compose(3, 15), peer.lastPos),
                peer, peer.originBinding);
            peer.incarnationId = Guid.NewGuid();
            peer.originBinding = ++nextEconomyBinding;
            host.Coin(402);
            host.ReceiveEconomyClaim(host.BuildCoinClaim(402, CoinClaimIdNamespace.Compose(3, 16), peer.lastPos),
                peer, peer.originBinding);
            EconomyCheck(host.EconomyAnswer()[14] == CoinClaimOutcome.Accepted
                && host.incomeLedger.TotalCommitted == 10,
                "same-process reconnect also works when the counter continues instead of restarting");

            WorldCoin meta = host.Coin(403);
            meta.isMeta = true;
            uint metaClaim = CoinClaimIdNamespace.Compose(3, 17);
            host.ReceiveEconomyClaim(host.BuildCoinClaim(403, metaClaim, peer.lastPos), peer, peer.originBinding);
            peer.incarnationId = Guid.NewGuid();
            host.ReceiveEconomyClaim(host.BuildCoinClaim(403, metaClaim, peer.lastPos), peer, peer.originBinding);
            EconomyCheck(host.EconomyAnswer()[14] == CoinClaimOutcome.Accepted
                && host.incomeLedger.TotalCommitted == 10 && host.worldCoins.ContainsKey(403)
                && !host.coinTerminals.IsTerminal(403) && host.removals == 0,
                "personal meta claim after reconnect neither pays team income nor removes others' copies");
        }

        public static int RunEconomyIncarnationCases()
        {
            for (int slot = 1; slot <= 3; slot++)
                foreach (byte outcome in new[] { CoinClaimOutcome.Accepted, CoinClaimOutcome.Rejected,
                    CoinClaimOutcome.GoneExpired })
                    EconomyRestart(slot, outcome);
            EconomyOtherSeatAndSameIncarnation();
            EconomyPendingRefusal();
            EconomyLateRetiredBinding();
            EconomyCounterContinuesAndMeta();
            Console.WriteLine("R9-ECONOMY checks=" + economyChecks + " failures=" + economyFailures);
            return economyFailures == 0 ? 0 : 1;
        }
    }

    public static class R9EconomyClaimEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.RunEconomyIncarnationCases(); }
    }
}
