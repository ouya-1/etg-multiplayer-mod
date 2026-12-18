using System;
using System.Collections.Generic;
using UnityEngine;
using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;
using AnnouncedCoin = EtgMultiplayer.EtgMultiplayerPlugin.AnnouncedCoin;
using RejectedCoinRef = EtgMultiplayer.EtgMultiplayerPlugin.RejectedCoinRef;
using AnnounceReceipt = EtgMultiplayer.EtgMultiplayerPlugin.AnnounceReceipt;
using AnnounceWindow = EtgMultiplayer.EtgMultiplayerPlugin.AnnounceWindow;
using HostRecentTeamMint = EtgMultiplayer.EtgMultiplayerPlugin.HostRecentTeamMint;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.CurrencyAnnouncePort;

namespace EtgMultiplayer
{
    internal static class CurrencyAnnounceCoordinator
    {
        // Host side: a coin this client observed locally.  The host mints it for
        // its own value of that pickup (never the client's number), attributed to
        // a host-allocated source, deduplicated by (participant, incarnation,
        // token) so one client's retry cannot mint twice.
        internal static void RetireCoinAnnounceWindow(Port port, Guid participantId, Guid incarnationId)
        {
            AnnounceWindow window;
            if (!port.currencyState.announceWindows.TryGetValue(participantId, out window)) return;
            if (incarnationId == Guid.Empty || window.Incarnation.Equals(incarnationId))
                port.currencyState.announceWindows.Remove(participantId);
        }

        internal static void PruneInactiveAnnounceWindows(Port port)
        {
            if (port.currencyState.announceWindows.Count < Port.MaxPeers) return;
            port.currencyState.announceBucketPruneScratch.Clear();
            foreach (KeyValuePair<Guid, AnnounceWindow> pair in port.currencyState.announceWindows)
            {
                if (!port.HasParticipant(pair.Key)) port.currencyState.announceBucketPruneScratch.Add(pair.Key);
            }
            for (int i = 0; i < port.currencyState.announceBucketPruneScratch.Count; i++)
                port.currencyState.announceWindows.Remove(port.currencyState.announceBucketPruneScratch[i]);
        }

        internal static void CheckAnnounceWindowPressure(Port port, AnnounceWindow window, int slot)
        {
            int count = window.Active.Count;
            int threshold = 0;
            if (count >= 16384) threshold = 16384;
            else if (count >= 8192) threshold = 8192;
            else if (count >= 4096) threshold = 4096;
            else if (count >= 1024) threshold = 1024;
            if (threshold > window.LastPressureThreshold)
            {
                window.LastPressureThreshold = threshold;
                port.currencyState.coinAnnouncePressureWarnings++;
                port.LogBoth("COIN-ANNOUNCE-WINDOW-PRESSURE slot=" + slot + " active=" + count
                    + " cut=" + window.ConfirmedCut + " max=" + Port.MaxActiveAnnounceWindow);
            }
        }

        internal static void HandleCoinAnnounce(Port port, byte[] packet, Peer connection)
        {
            if (!port.hosting || !port.AcceptCoinPacket(ref packet, connection)) return;
            if (!port.hosting || packet.Length != Port.CoinAnnouncePacketSize || connection == null) return;
            uint token = BitConverter.ToUInt32(packet, 6);
            ushort pickupObjectId = BitConverter.ToUInt16(packet, 10);
            ushort clientAmount = (ushort)Mathf.Clamp(BitConverter.ToUInt16(packet, 12), 0, 10000);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            ulong clientSource = BitConverter.ToUInt64(packet, 22);
            uint clientOrdinal = BitConverter.ToUInt32(packet, 30);
            uint minUnadoptedToken = BitConverter.ToUInt32(packet, 34);
            if (connection.assignedSlot <= 0) return;

            // Step 1: validity gate — never let an invalid packet corrupt ConfirmedCut.
            if (!CoinAnnounceRingRules.IsValidCoinToken(token) || !CoinAnnounceRingRules.IsValidCoinToken(minUnadoptedToken)
                || !(minUnadoptedToken == token || CoinAnnounceRingRules.IsCoinTokenBefore(minUnadoptedToken, token)))
            {
                port.currencyState.coinAnnounceInvalid++;
                return;
            }

            // Step 2: floor & incarnation switch (bucket keyed by Participant, capped at Port.MaxPeers).
            AnnounceWindow window;
            if (!port.currencyState.announceWindows.TryGetValue(connection.participantId, out window))
            {
                PruneInactiveAnnounceWindows(port);
                window = new AnnounceWindow();
                window.ResetFor(connection.incarnationId, port.hostFloorCounter);
                port.currencyState.announceWindows[connection.participantId] = window;
            }
            else if (window.Floor != port.hostFloorCounter || !window.Incarnation.Equals(connection.incarnationId))
            {
                window.ResetFor(connection.incarnationId, port.hostFloorCounter);
            }

            // Step 3: advance sliding ConfirmedCut + amortized O(1) prune + out-of-order scratch fallback.
            if (!window.HasConfirmedCut || CoinAnnounceRingRules.IsCoinTokenBefore(window.ConfirmedCut, minUnadoptedToken))
            {
                window.ConfirmedCut = minUnadoptedToken;
                window.HasConfirmedCut = true;
                while (window.InsertOrder.Count > 0 && CoinAnnounceRingRules.IsCoinTokenBefore(window.InsertOrder.Peek(), window.ConfirmedCut))
                    window.Active.Remove(window.InsertOrder.Dequeue());
                if (window.Active.Count > 256)
                {
                    port.currencyState.announcePruneScratch.Clear();
                    foreach (uint k in window.Active.Keys)
                        if (CoinAnnounceRingRules.IsCoinTokenBefore(k, window.ConfirmedCut)) port.currencyState.announcePruneScratch.Add(k);
                    for (int i = 0; i < port.currencyState.announcePruneScratch.Count; i++)
                        window.Active.Remove(port.currencyState.announcePruneScratch[i]);
                }
            }

            // Step 4: below-cut late/duplicate ghost packet interception — never re-mint, never reject.
            if (window.HasConfirmedCut && CoinAnnounceRingRules.IsCoinTokenBefore(token, window.ConfirmedCut))
            {
                port.currencyState.coinAnnounceBelowCut++;
                float now = port.Now;
                if (now - port.currencyState.coinAnnounceBelowCutLogAt >= 1.0f || port.currencyState.coinAnnounceBelowCut <= 3)
                {
                    port.currencyState.coinAnnounceBelowCutLogAt = now;
                    port.LogBoth("COIN-ANNOUNCE-BELOW-CUT slot=" + connection.assignedSlot + " token=" + token
                        + " cut=" + window.ConfirmedCut + " steam=" + connection.handle + " count=" + port.currencyState.coinAnnounceBelowCut);
                }
                return;
            }

            // Step 5: active window dedup & conflict check.
            AnnounceReceipt existing;
            if (window.Active.TryGetValue(token, out existing))
            {
                if (existing.PickupObjectId == pickupObjectId && existing.ClientAmount == clientAmount
                    && existing.SourceEventId == clientSource && existing.Ordinal == clientOrdinal)
                {
                    port.currencyState.coinAnnounceDuplicates++;
                    port.SendWorldPacket(port.BuildCoinAdopt(token, existing.CoinId, existing.Revision), connection.handle);
                }
                else
                {
                    port.currencyState.coinAnnounceConflicts++;
                    port.LogBoth("Coin announce conflict: slot " + connection.assignedSlot + " token=" + token);
                }
                return;
            }

            // Step 6: in-flight anti-OOM cap.
            if (window.Active.Count >= Port.MaxActiveAnnounceWindow)
            {
                port.currencyState.coinAnnounceCapacityRejects++;
                port.SendWorldPacket(port.BuildCoinAdopt(token, 0u, 1u), connection.handle);
                if (port.currencyState.coinAnnounceCapacityRejects <= 3 || (port.currencyState.coinAnnounceCapacityRejects % 64) == 0)
                    port.LogBoth("Coin announce deferred: active announce window full ("
                        + window.Active.Count + " keys, count=" + port.currencyState.coinAnnounceCapacityRejects + ").");
                return;
            }

            // Step 7: normal admission.
            if (port.currencyState.worldCoins.Count >= 1024)
            {
                port.currencyState.coinRegistration.RecordSourceMiss();
                port.SendWorldPacket(port.BuildCoinAdopt(token, 0u, 1u), connection.handle);
                return;
            }
            if (port.currencyState.nextCoinId == 0u)
            {
                AnnounceReceipt rejected = new AnnounceReceipt {
                    CoinId = 0u, Revision = 0u, SourceEventId = clientSource, Ordinal = clientOrdinal,
                    PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 2
                };
                window.Active[token] = rejected;
                window.InsertOrder.Enqueue(token);
                CheckAnnounceWindowPressure(port, window, connection.assignedSlot);
                port.currencyState.coinRegistration.RecordSourceMiss();
                port.SendWorldPacket(port.BuildCoinAdopt(token, 0u, 0u), connection.handle);
                return;
            }
            CurrencyPickup template = port.CoinPickupFromWire(pickupObjectId);
            if (template == null)
            {
                AnnounceReceipt rejected = new AnnounceReceipt {
                    CoinId = 0u, Revision = 0u, SourceEventId = clientSource, Ordinal = clientOrdinal,
                    PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 2
                };
                window.Active[token] = rejected;
                window.InsertOrder.Enqueue(token);
                CheckAnnounceWindowPressure(port, window, connection.assignedSlot);
                port.currencyState.coinAnnounceAssetMisses++;
                port.SendWorldPacket(port.BuildCoinAdopt(token, 0u, 0u), connection.handle);
                port.LogBoth("Coin announce rejected: unknown pickupId=" + pickupObjectId
                    + " from slot " + connection.assignedSlot);
                return;
            }
            bool isPersonal = !template.IsMetaCurrency && PersonalCoinRules.IsPersonalOrdinal(clientOrdinal);
            int hostAmount = isPersonal && clientAmount > 0
                ? Mathf.Clamp(clientAmount, 1, 10000)
                : Mathf.Clamp(template.currencyValue, 0, 10000);
            if (!isPersonal && hostAmount != clientAmount) port.currencyState.coinAnnounceValueMismatches++;
            if (!template.IsMetaCurrency && !isPersonal)
            {
                uint foldedCoinId, foldedRevision;
                if (TryFoldClientTeamAnnounce(port, connection.assignedSlot, port.hostFloorCounter, pickupObjectId, hostAmount, position,
                    out foldedCoinId, out foldedRevision))
                {
                    AnnounceReceipt folded = new AnnounceReceipt {
                        CoinId = foldedCoinId, Revision = foldedRevision, SourceEventId = clientSource,
                        Ordinal = clientOrdinal, PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 1
                    };
                    window.Active[token] = folded;
                    window.InsertOrder.Enqueue(token);
                    CheckAnnounceWindowPressure(port, window, connection.assignedSlot);
                    port.currencyState.coinAnnounceTeamFolds++;
                    port.SendWorldPacket(port.BuildCoinAdopt(token, foldedCoinId, foldedRevision), connection.handle);
                    return;
                }
            }
            port.TryAdvanceHostCoinCut();
            WorldCoin world = new WorldCoin();
            world.coinId = port.currencyState.nextCoinId;
            world.pickupObjectId = pickupObjectId;
            world.amount = hostAmount;
            world.position = position;
            world.floor = port.hostFloorCounter;
            world.phase = Port.CoinPhaseGrounded;
            world.isMeta = template.IsMetaCurrency;
            if (world.isMeta) port.currencyState.coinRegistration.RecordMetaRegistration();
            world.announced = true;
            world.announcedBy = connection.participantId;
            world.announceToken = token;
            world.spawnedAt = port.Now;
            if (isPersonal)
            {
                world.personalOwnerSlot = connection.assignedSlot;
                world.ordinal = PersonalCoinRules.EncodePersonalOrdinal(connection.assignedSlot, token);
                world.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(port.PersonalLifespan);
                world.personalElapsed = 0f;
                world.personalExpiresAt = world.spawnedAt + world.personalLifespan;
                port.currencyState.coinRegistration.RecordPersonalRegistration();
            }
            else
            {
                world.ordinal = token;
            }
            if (!port.currencyState.coinRegistration.TryRegisterGrounded(port.currencyState.coinTerminals, world.coinId))
            {
                port.currencyState.coinIncomeProgress.RecordCapacityHold();
                port.SendWorldPacket(port.BuildCoinAdopt(token, 0u, 1u), connection.handle);
                return;
            }
            world.sourceEventId = port.currencyState.incomeLedger.NextSourceEvent();
            world.revision = port.currencyState.coinTerminals.RevisionOf(world.coinId);
            world.phase = Port.CoinPhaseGrounded;
            port.currencyState.worldCoins[world.coinId] = world;
            AnnounceReceipt accepted = new AnnounceReceipt {
                CoinId = world.coinId, Revision = world.revision, SourceEventId = clientSource,
                Ordinal = clientOrdinal, PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 1
            };
            window.Active[token] = accepted;
            window.InsertOrder.Enqueue(token);
            CheckAnnounceWindowPressure(port, window, connection.assignedSlot);
            // The host holds no native pickup for an announced coin, and a ledger
            // record whose pickup is null is exactly what the expiry scan reads as
            // "the native world destroyed it" - without this the replica would
            // vanish from every client a few seconds later (run
            // 20260914-0155xx: "World coin 3 expired without income").
            port.CreateCoinReplica(world, template);
            if (world.personalOwnerSlot >= 0 && world.pickup != null)
            {
                PickupMover mover = world.pickup.GetComponent<PickupMover>();
                if (mover != null) mover.enabled = false;
            }
            port.BroadcastWorldPacket(port.BuildCoinSpawn(world));
            port.SendWorldPacket(port.BuildCoinAdopt(token, world.coinId, world.revision), connection.handle);
            port.LogBoth("Coin announce accepted: slot " + connection.assignedSlot + " token=" + token
                + " -> coin=" + world.coinId + " amount=" + world.amount + " (client said "
                + clientAmount + ")");
        }

        internal static void HandleCoinAdopt(Port port, byte[] packet)
        {
            if (!port.IsClient || !port.AcceptCoinPacket(ref packet)) return;
            if (!port.IsClient || packet.Length != Port.CoinAdoptPacketSize) return;
            uint token = BitConverter.ToUInt32(packet, 6);
            uint coinId = BitConverter.ToUInt32(packet, 10);
            uint revision = BitConverter.ToUInt32(packet, 14);
            AnnouncedCoin announced;
            if (!port.currencyState.announcedCoins.TryGetValue(token, out announced)) return;
            if (coinId == 0u)
            {
                if (revision == 1u && announced.adoptedCoinId == 0u)
                {
                    // Recoverable capacity/rate-limit deferral: keep coin alive and held,
                    // do not add to rejectedCoinObjects or destroy, and back off retries.
                    float retryAt = port.Now + Port.CoinAnnounceRetrySeconds * 2.5f;
                    if (announced.nextAttemptAt < retryAt) announced.nextAttemptAt = retryAt;
                    return;
                }
                if (revision != 0u || announced.adoptedCoinId != 0u) return;
                port.currencyState.announcedCoins.Remove(token);
                if (token == port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken) RecomputeMinUnadoptedCoinToken(port);
                if (announced.pickup != null)
                {
                    int rejectedId = announced.pickup.GetInstanceID();
                    if (port.currencyState.rejectedCoinObjects.Add(rejectedId))
                        port.currencyState.rejectedCoinRefs.Add(new RejectedCoinRef { instanceId = rejectedId, pickup = announced.pickup });
                    if (announced.pickup.IsMetaCurrency)
                    {
                        announced.pickup.PreventPickup = false;
                        port.ResetCoinPickupLatch(announced.pickup);
                    }
                    else
                    {
                        announced.pickup.PreventPickup = true;
                        UnityEngine.Object.Destroy(announced.pickup.gameObject);
                    }
                    port.currencyState.coinAnnounceRejects++;
                    port.LogBoth("Coin announce rejected by the host: token=" + token
                        + " pickupId=" + announced.pickupObjectId);
                }
                return;
            }
            if (revision == 0u || (announced.adoptedCoinId != 0u
                && (announced.adoptedCoinId != coinId || announced.adoptedRevision != revision))) return;
            bool wasUnadopted = announced.adoptedCoinId == 0u;
            announced.adoptedCoinId = coinId;
            announced.adoptedRevision = revision;
            announced.initialSendPending = false;
            if (wasUnadopted && token == port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken)
                RecomputeMinUnadoptedCoinToken(port);
            TryWakeHeadOfLineAnnounce(port, token, port.Now);
            if (!TryCompleteAdoptedCoin(port, token, announced))
                port.RequestIncomeBaseline("coin-adopt-pending");
        }

        internal static bool TryCompleteAdoptedCoin(Port port, uint token, AnnouncedCoin announced)
        {
            if (announced == null || announced.adoptedCoinId == 0u) return false;
            uint coinId = announced.adoptedCoinId;
            uint revision = announced.adoptedRevision;
            WorldCoin replica;
            port.currencyState.worldCoins.TryGetValue(coinId, out replica);
            uint registeredId, groundedRevision;
            byte state;
            bool terminal = port.currencyState.coinTerminals.IsTerminal(coinId)
                || port.currencyState.localCollectedMetaCoins.Contains(coinId)
                || (revision <= port.currencyState.coinTerminals.CutRevision && replica == null && port.currencyState.liveCoinsInstalled && port.currencyState.incomeBaselineInstalled);
            bool installed = replica != null && replica.floor == port.myFloor
                && replica.pickupObjectId == announced.pickupObjectId && replica.revision >= revision
                && replica.pickup != null && port.currencyState.coinIdByObject.TryGetValue(replica.pickup.GetInstanceID(), out registeredId)
                && registeredId == coinId && port.currencyState.coinTerminals.TryGet(coinId, out state, out groundedRevision)
                && state == CoinTerminalState.Grounded && groundedRevision >= revision;
            if (!terminal && !installed) return false;
            port.currencyState.announcedCoins.Remove(token);
            if (announced.pickup != null && (replica == null || !ReferenceEquals(replica.pickup, announced.pickup)))
                UnityEngine.Object.Destroy(announced.pickup.gameObject);
            else if (announced.pickup != null && installed && !terminal)
            {
                if (announced.personalOwnerSlot < 0 || announced.pickup.debris == null || announced.pickup.debris.Static)
                {
                    announced.pickup.PreventPickup = false;
                    port.ResetCoinPickupLatch(announced.pickup);
                }
            }
            return true;
        }

        internal static void TryCompleteAdoptedCoinsForId(Port port, uint coinId)
        {
            if (port.currencyState.announcedCoins.Count == 0) return;
            port.currencyState.coinAnnounceDeadKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in port.currencyState.announcedCoins)
            {
                if (pair.Value.adoptedCoinId == coinId)
                    port.currencyState.coinAnnounceDeadKeys.Add(pair.Key);
            }
            for (int i = 0; i < port.currencyState.coinAnnounceDeadKeys.Count; i++)
            {
                uint token = port.currencyState.coinAnnounceDeadKeys[i];
                AnnouncedCoin announced;
                if (port.currencyState.announcedCoins.TryGetValue(token, out announced))
                    TryCompleteAdoptedCoin(port, token, announced);
            }
            port.currencyState.coinAnnounceDeadKeys.Clear();
        }

        internal static void TryCompleteAllAdoptedCoins(Port port)
        {
            if (port.currencyState.announcedCoins.Count == 0) return;
            port.currencyState.coinAnnounceDeadKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in port.currencyState.announcedCoins)
            {
                if (pair.Value.adoptedCoinId != 0u)
                    port.currencyState.coinAnnounceDeadKeys.Add(pair.Key);
            }
            for (int i = 0; i < port.currencyState.coinAnnounceDeadKeys.Count; i++)
            {
                uint token = port.currencyState.coinAnnounceDeadKeys[i];
                AnnouncedCoin announced;
                if (port.currencyState.announcedCoins.TryGetValue(token, out announced))
                    TryCompleteAdoptedCoin(port, token, announced);
            }
            port.currencyState.coinAnnounceDeadKeys.Clear();
        }

        internal static void RecomputeMinUnadoptedCoinToken(Port port)
        {
            uint min = 0u;
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in port.currencyState.announcedCoins)
            {
                if (pair.Value.adoptedCoinId != 0u) continue;
                uint t = pair.Key;
                if (min == 0u || CoinAnnounceRingRules.IsCoinTokenBefore(t, min)) min = t;
            }
            port.currencyState.coinIncomeProgress.FinishUnadoptedScan(min);
        }

        internal static void TryWakeHeadOfLineAnnounce(Port port, uint adoptedToken, float now)
        {
            if (port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken == 0u) return;
            if (!CoinAnnounceRingRules.IsCoinTokenBefore(port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken, adoptedToken)) return;
            if (port.currencyState.coinAnnounceCursor.IsWakeThrottled(now, Port.CoinAnnounceWakeThrottleSeconds)) return;
            AnnouncedCoin head;
            if (!port.currencyState.announcedCoins.TryGetValue(port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken, out head) || head.adoptedCoinId != 0u)
            {
                RecomputeMinUnadoptedCoinToken(port);
                return;
            }
            if (head.nextAttemptAt > now)
            {
                head.nextAttemptAt = now;
                port.currencyState.coinAnnounceCursor.RecordHeadWake(now);
            }
        }

        internal static void PruneRejectedCoinObjects(Port port, float now)
        {
            if (port.currencyState.rejectedCoinRefs.Count == 0) return;
            if (now - port.currencyState.rejectedCoinPruneAt < Port.RejectedCoinPruneSeconds) return;
            port.currencyState.rejectedCoinPruneAt = now;
            for (int i = port.currencyState.rejectedCoinRefs.Count - 1; i >= 0; i--)
            {
                RejectedCoinRef entry = port.currencyState.rejectedCoinRefs[i];
                if (entry.pickup == null)
                {
                    port.currencyState.rejectedCoinObjects.Remove(entry.instanceId);
                    port.currencyState.rejectedCoinRefs.RemoveAt(i);
                }
            }
        }

        internal static void TickClientAnnounces(Port port, float now)
        {
            PruneRejectedCoinObjects(port, now);
            if (!port.IsClient) return;
            if (port.currencyState.announcedCoins.Count == 0)
            {
                if (port.currencyState.pendingAnnounceSendQueue.Count > 0) port.currencyState.pendingAnnounceSendQueue.Clear();
                port.currencyState.coinIncomeProgress.ClearUnadopted();
                return;
            }

            // Phase 1: Cleanup dead/inactive entries and complete adopted entries (zero heap alloc).
            port.currencyState.coinAnnounceDeadKeys.Clear();
            port.currencyState.coinAnnounceScratchKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in port.currencyState.announcedCoins)
                port.currencyState.coinAnnounceScratchKeys.Add(pair.Key);

            bool minAffected = false;
            for (int i = 0; i < port.currencyState.coinAnnounceScratchKeys.Count; i++)
            {
                uint token = port.currencyState.coinAnnounceScratchKeys[i];
                AnnouncedCoin announced;
                if (!port.currencyState.announcedCoins.TryGetValue(token, out announced)) continue;

                // Substate 2: already adopted -> stop resending Port.MsgCoinAnnounce, try local handoff.
                if (announced.adoptedCoinId != 0u)
                {
                    if (TryCompleteAdoptedCoin(port, token, announced)) continue;
                    // Criterion 1 (true destruction, irreversible): pickup == null || gameObject == null
                    if (announced.pickup == null || announced.pickup.gameObject == null)
                    {
                        bool hasReplica = port.currencyState.worldCoins.ContainsKey(announced.adoptedCoinId);
                        bool terminal = port.currencyState.coinTerminals.IsTerminal(announced.adoptedCoinId);
                        if (!hasReplica && !terminal)
                        {
                            port.currencyState.coinAnnounceVanished++;
                            if (port.currencyState.coinAnnounceVanished <= 8 || (port.currencyState.coinAnnounceVanished % 64) == 0)
                                port.LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=" + announced.adoptedCoinId
                                    + " hasReplica=0 terminal=0 personal=" + announced.personalOwnerSlot
                                    + " inactive=0 count=" + port.currencyState.coinAnnounceVanished);
                            port.RequestIncomeBaseline("coin-adopt-vanished");
                        }
                        port.currencyState.coinAnnounceDeadKeys.Add(token);
                    }
                    // Criterion 2 does NOT apply to adoptedCoinId != 0u && pickup != null: stays in table.
                    continue;
                }

                // Unadopted entry (adoptedCoinId == 0u):
                // Criterion 1 (true destruction, irreversible):
                if (announced.pickup == null || announced.pickup.gameObject == null)
                {
                    if (announced.personalOwnerSlot >= 0)
                    {
                        port.currencyState.coinAnnouncePersonalExpired++;
                    }
                    else
                    {
                        port.currencyState.coinAnnounceVanished++;
                        if (port.currencyState.coinAnnounceVanished <= 8 || (port.currencyState.coinAnnounceVanished % 64) == 0)
                            port.LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=0 hasReplica=0 terminal=0 personal=-1"
                                + " inactive=0 count=" + port.currencyState.coinAnnounceVanished);
                    }
                    port.currencyState.coinAnnounceDeadKeys.Add(token);
                    if (token == port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken) minAffected = true;
                    continue;
                }

                // Criterion 2 (possibly transient): 原生常规币走 Destroy 不走池复用，此分支为防御性覆盖
                if (!announced.pickup.gameObject.activeInHierarchy)
                {
                    if (announced.inactiveSince <= 0f)
                        announced.inactiveSince = now;
                    else if (now - announced.inactiveSince >= Port.CoinAnnounceInactiveGraceSeconds)
                    {
                        if (announced.personalOwnerSlot >= 0)
                        {
                            port.currencyState.coinAnnouncePersonalExpired++;
                        }
                        else
                        {
                            port.currencyState.coinAnnounceVanished++;
                            if (port.currencyState.coinAnnounceVanished <= 8 || (port.currencyState.coinAnnounceVanished % 64) == 0)
                                port.LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=0 hasReplica=0 terminal=0 personal=-1"
                                    + " inactive=1 count=" + port.currencyState.coinAnnounceVanished);
                        }
                        port.currencyState.coinAnnounceDeadKeys.Add(token);
                        if (token == port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken) minAffected = true;
                    }
                    continue;
                }
                else if (announced.inactiveSince > 0f)
                {
                    announced.inactiveSince = 0f;
                }
            }

            for (int i = 0; i < port.currencyState.coinAnnounceDeadKeys.Count; i++)
                port.currencyState.announcedCoins.Remove(port.currencyState.coinAnnounceDeadKeys[i]);
            port.currencyState.coinAnnounceDeadKeys.Clear();
            if (minAffected) RecomputeMinUnadoptedCoinToken(port);

            // Phase 2: Per-frame send budget.
            // Priority 1: Due retries (round-robin cursor, <= 16 per frame).
            int sentThisFrame = 0;
            int retriesSent = 0;
            int keyCount = port.currencyState.coinAnnounceScratchKeys.Count;
            if (keyCount > 0)
            {
                int start = port.currencyState.coinAnnounceCursor.RetryStart(keyCount);
                for (int offset = 0; offset < keyCount && retriesSent < Port.CoinAnnounceRetryBudgetPerFrame && sentThisFrame < Port.CoinAnnounceTotalBudgetPerFrame; offset++)
                {
                    uint token = port.currencyState.coinAnnounceScratchKeys[(start + offset) % keyCount];
                    AnnouncedCoin announced;
                    if (!port.currencyState.announcedCoins.TryGetValue(token, out announced)) continue;
                    if (announced.adoptedCoinId != 0u || announced.initialSendPending) continue;
                    if (announced.pickup == null || announced.pickup.gameObject == null || !announced.pickup.gameObject.activeInHierarchy) continue;
                    if (now < announced.nextAttemptAt) continue;
                    if (announced.attempts >= Port.CoinClaimAttemptBudget && !announced.starved)
                    {
                        announced.starved = true;
                        port.currencyState.coinAnnounceStarved++;
                        port.LogBoth("Coin announce token " + announced.token
                            + " unanswered: the coin stays held (recovery required).");
                    }
                    announced.attempts++;
                    announced.nextAttemptAt = now + (announced.attempts > Port.CoinClaimAttemptBudget
                        ? Port.CoinClaimSlowRetrySeconds : Port.CoinAnnounceRetrySeconds);
                    port.currencyState.coinAnnounceRetries++;
                    port.SendWorldPacket(BuildCoinAnnounce(port, announced, announced.pickup), port.manualPeer);
                    retriesSent++;
                    sentThisFrame++;
                }
                port.currencyState.coinAnnounceCursor.CompleteRetryPass(start, keyCount);
            }
            port.currencyState.coinAnnounceScratchKeys.Clear();

            // Priority 2: New coins from pendingAnnounceSendQueue (<= 24 per frame, within total budget).
            int newSent = 0;
            while (port.currencyState.pendingAnnounceSendQueue.Count > 0
                && newSent < Port.CoinAnnounceNewBudgetPerFrame
                && sentThisFrame < Port.CoinAnnounceTotalBudgetPerFrame)
            {
                uint token = port.currencyState.pendingAnnounceSendQueue.Dequeue();
                AnnouncedCoin announced;
                if (!port.currencyState.announcedCoins.TryGetValue(token, out announced)) continue;
                if (!announced.initialSendPending || announced.adoptedCoinId != 0u) continue;
                if (announced.pickup == null || announced.pickup.gameObject == null) continue;
                announced.initialSendPending = false;
                announced.nextAttemptAt = now + Port.CoinAnnounceRetrySeconds;
                port.SendWorldPacket(BuildCoinAnnounce(port, announced, announced.pickup), port.manualPeer);
                newSent++;
                sentThisFrame++;
            }
        }

        internal static byte[] BuildCoinAnnounce(Port port, AnnouncedCoin announced, CurrencyPickup coin)
        {
            byte[] packet = new byte[Port.CoinAnnouncePacketSize];
            Port.PutU32(packet, 0, Port.Magic);
            packet[4] = Port.MsgCoinAnnounce;
            packet[5] = Port.ProtocolRevision;
            Port.PutU32(packet, 6, announced.token);
            Port.PutU16(packet, 10, announced.pickupObjectId);
            Port.PutU16(packet, 12, (ushort)announced.amount);
            Vector2 at = coin.transform.position;
            Port.PutSingle(packet, 14, at.x);
            Port.PutSingle(packet, 18, at.y);
            Port.PutU64(packet, 22, announced.sourceEventId);
            Port.PutU32(packet, 30, announced.ordinal);
            uint minUnadopted = port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken;
            if (!CoinAnnounceRingRules.IsValidCoinToken(minUnadopted))
            {
                RecomputeMinUnadoptedCoinToken(port);
                minUnadopted = port.currencyState.coinIncomeProgress.MinUnadoptedCoinToken;
            }
            if (!CoinAnnounceRingRules.IsValidCoinToken(minUnadopted))
                minUnadopted = CoinAnnounceRingRules.IsValidCoinToken(port.currencyState.coinIncomeProgress.NextCoinAnnounceToken) ? port.currencyState.coinIncomeProgress.NextCoinAnnounceToken : announced.token;
            if (minUnadopted != announced.token && !CoinAnnounceRingRules.IsCoinTokenBefore(minUnadopted, announced.token))
                minUnadopted = announced.token;
            Port.PutU32(packet, 34, minUnadopted);
            return port.StampCoinPacket(packet);
        }

        internal static void RecordHostRecentTeamMint(Port port, WorldCoin world)
        {
            HostRecentTeamMint entry = new HostRecentTeamMint();
            entry.coinId = world.coinId;
            entry.revision = world.revision;
            entry.floor = world.floor;
            entry.pickupObjectId = world.pickupObjectId;
            entry.amount = world.amount;
            entry.position = world.position;
            entry.time = port.Now;
            entry.foldedSlotMask = 0u;
            port.currencyState.hostRecentTeamMints[port.currencyState.coinAnnounceCursor.TeamMintIndex] = entry;
            port.currencyState.coinAnnounceCursor.AdvanceTeamMint();
        }

        internal static bool TryFoldClientTeamAnnounce(Port port, int slot, int floor, ushort pickupObjectId, int amount, Vector2 position,
            out uint coinId, out uint revision)
        {
            coinId = 0u;
            revision = 0u;
            if (slot <= 0 || slot >= 32) return false;
            uint slotBit = 1u << slot;
            float now = port.Now;
            for (int i = 0; i < Port.HostRecentTeamMintCapacity; i++)
            {
                HostRecentTeamMint entry = port.currencyState.hostRecentTeamMints[i];
                if (entry.coinId == 0u) continue;
                if (now - entry.time > Port.HostTeamFoldWindowSeconds) continue;
                if (entry.floor != floor || entry.pickupObjectId != pickupObjectId || entry.amount != amount) continue;
                if ((entry.foldedSlotMask & slotBit) != 0u) continue;
                if ((entry.position - position).sqrMagnitude > Port.HostTeamFoldDistSq) continue;
                port.currencyState.hostRecentTeamMints[i].foldedSlotMask |= slotBit;
                coinId = entry.coinId;
                revision = entry.revision;
                return true;
            }
            return false;
        }
    }
}
