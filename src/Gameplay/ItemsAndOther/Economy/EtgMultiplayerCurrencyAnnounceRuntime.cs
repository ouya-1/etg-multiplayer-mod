using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Host side: a coin this client observed locally.  The host mints it for
        // its own value of that pickup (never the client's number), attributed to
        // a host-allocated source, deduplicated by (participant, incarnation,
        // token) so one client's retry cannot mint twice.
        private void RetireCoinAnnounceWindow(Guid participantId, Guid incarnationId)
        {
            AnnounceWindow window;
            if (!currencyState.announceWindows.TryGetValue(participantId, out window)) return;
            if (incarnationId == Guid.Empty || window.Incarnation.Equals(incarnationId))
                currencyState.announceWindows.Remove(participantId);
        }

        private void PruneInactiveAnnounceWindows()
        {
            if (currencyState.announceWindows.Count < MaxPeers) return;
            currencyState.announceBucketPruneScratch.Clear();
            foreach (KeyValuePair<Guid, AnnounceWindow> pair in currencyState.announceWindows)
            {
                bool active = false;
                foreach (Peer p in peers.Values)
                {
                    if (p != null && p.participantId.Equals(pair.Key))
                    {
                        active = true;
                        break;
                    }
                }
                if (!active) currencyState.announceBucketPruneScratch.Add(pair.Key);
            }
            for (int i = 0; i < currencyState.announceBucketPruneScratch.Count; i++)
                currencyState.announceWindows.Remove(currencyState.announceBucketPruneScratch[i]);
        }

        private void CheckAnnounceWindowPressure(AnnounceWindow window, int slot)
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
                currencyState.coinAnnouncePressureWarnings++;
                LogBoth("COIN-ANNOUNCE-WINDOW-PRESSURE slot=" + slot + " active=" + count
                    + " cut=" + window.ConfirmedCut + " max=" + MaxActiveAnnounceWindow);
            }
        }

        private void HandleCoinAnnounce(byte[] packet, Peer connection)
        {
            if (!hosting || !AcceptCoinPacket(ref packet, connection)) return;
            if (!hosting || packet.Length != CoinAnnouncePacketSize || connection == null) return;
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
                currencyState.coinAnnounceInvalid++;
                return;
            }

            // Step 2: floor & incarnation switch (bucket keyed by Participant, capped at MaxPeers).
            AnnounceWindow window;
            if (!currencyState.announceWindows.TryGetValue(connection.participantId, out window))
            {
                PruneInactiveAnnounceWindows();
                window = new AnnounceWindow();
                window.ResetFor(connection.incarnationId, hostFloorCounter);
                currencyState.announceWindows[connection.participantId] = window;
            }
            else if (window.Floor != hostFloorCounter || !window.Incarnation.Equals(connection.incarnationId))
            {
                window.ResetFor(connection.incarnationId, hostFloorCounter);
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
                    currencyState.announcePruneScratch.Clear();
                    foreach (uint k in window.Active.Keys)
                        if (CoinAnnounceRingRules.IsCoinTokenBefore(k, window.ConfirmedCut)) currencyState.announcePruneScratch.Add(k);
                    for (int i = 0; i < currencyState.announcePruneScratch.Count; i++)
                        window.Active.Remove(currencyState.announcePruneScratch[i]);
                }
            }

            // Step 4: below-cut late/duplicate ghost packet interception — never re-mint, never reject.
            if (window.HasConfirmedCut && CoinAnnounceRingRules.IsCoinTokenBefore(token, window.ConfirmedCut))
            {
                currencyState.coinAnnounceBelowCut++;
                float now = Time.unscaledTime;
                if (now - currencyState.coinAnnounceBelowCutLogAt >= 1.0f || currencyState.coinAnnounceBelowCut <= 3)
                {
                    currencyState.coinAnnounceBelowCutLogAt = now;
                    LogBoth("COIN-ANNOUNCE-BELOW-CUT slot=" + connection.assignedSlot + " token=" + token
                        + " cut=" + window.ConfirmedCut + " steam=" + connection.handle + " count=" + currencyState.coinAnnounceBelowCut);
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
                    currencyState.coinAnnounceDuplicates++;
                    SendWorldPacket(BuildCoinAdopt(token, existing.CoinId, existing.Revision), connection.handle);
                }
                else
                {
                    currencyState.coinAnnounceConflicts++;
                    LogBoth("Coin announce conflict: slot " + connection.assignedSlot + " token=" + token);
                }
                return;
            }

            // Step 6: in-flight anti-OOM cap.
            if (window.Active.Count >= MaxActiveAnnounceWindow)
            {
                currencyState.coinAnnounceCapacityRejects++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 1u), connection.handle);
                if (currencyState.coinAnnounceCapacityRejects <= 3 || (currencyState.coinAnnounceCapacityRejects % 64) == 0)
                    LogBoth("Coin announce deferred: active announce window full ("
                        + window.Active.Count + " keys, count=" + currencyState.coinAnnounceCapacityRejects + ").");
                return;
            }

            // Step 7: normal admission.
            if (currencyState.worldCoins.Count >= 1024)
            {
                currencyState.coinRegistration.RecordSourceMiss();
                SendWorldPacket(BuildCoinAdopt(token, 0u, 1u), connection.handle);
                return;
            }
            if (currencyState.nextCoinId == 0u)
            {
                AnnounceReceipt rejected = new AnnounceReceipt {
                    CoinId = 0u, Revision = 0u, SourceEventId = clientSource, Ordinal = clientOrdinal,
                    PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 2
                };
                window.Active[token] = rejected;
                window.InsertOrder.Enqueue(token);
                CheckAnnounceWindowPressure(window, connection.assignedSlot);
                currencyState.coinRegistration.RecordSourceMiss();
                SendWorldPacket(BuildCoinAdopt(token, 0u, 0u), connection.handle);
                return;
            }
            CurrencyPickup template = CoinPickupFromWire(pickupObjectId);
            if (template == null)
            {
                AnnounceReceipt rejected = new AnnounceReceipt {
                    CoinId = 0u, Revision = 0u, SourceEventId = clientSource, Ordinal = clientOrdinal,
                    PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 2
                };
                window.Active[token] = rejected;
                window.InsertOrder.Enqueue(token);
                CheckAnnounceWindowPressure(window, connection.assignedSlot);
                currencyState.coinAnnounceAssetMisses++;
                SendWorldPacket(BuildCoinAdopt(token, 0u, 0u), connection.handle);
                LogBoth("Coin announce rejected: unknown pickupId=" + pickupObjectId
                    + " from slot " + connection.assignedSlot);
                return;
            }
            bool isPersonal = !template.IsMetaCurrency && PersonalCoinRules.IsPersonalOrdinal(clientOrdinal);
            int hostAmount = isPersonal && clientAmount > 0
                ? Mathf.Clamp(clientAmount, 1, 10000)
                : Mathf.Clamp(template.currencyValue, 0, 10000);
            if (!isPersonal && hostAmount != clientAmount) currencyState.coinAnnounceValueMismatches++;
            if (!template.IsMetaCurrency && !isPersonal)
            {
                uint foldedCoinId, foldedRevision;
                if (TryFoldClientTeamAnnounce(connection.assignedSlot, hostFloorCounter, pickupObjectId, hostAmount, position,
                    out foldedCoinId, out foldedRevision))
                {
                    AnnounceReceipt folded = new AnnounceReceipt {
                        CoinId = foldedCoinId, Revision = foldedRevision, SourceEventId = clientSource,
                        Ordinal = clientOrdinal, PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 1
                    };
                    window.Active[token] = folded;
                    window.InsertOrder.Enqueue(token);
                    CheckAnnounceWindowPressure(window, connection.assignedSlot);
                    currencyState.coinAnnounceTeamFolds++;
                    SendWorldPacket(BuildCoinAdopt(token, foldedCoinId, foldedRevision), connection.handle);
                    return;
                }
            }
            TryAdvanceHostCoinCut();
            WorldCoin world = new WorldCoin();
            world.coinId = currencyState.nextCoinId;
            world.pickupObjectId = pickupObjectId;
            world.amount = hostAmount;
            world.position = position;
            world.floor = hostFloorCounter;
            world.phase = CoinPhaseGrounded;
            world.isMeta = template.IsMetaCurrency;
            if (world.isMeta) currencyState.coinRegistration.RecordMetaRegistration();
            world.announced = true;
            world.announcedBy = connection.participantId;
            world.announceToken = token;
            world.spawnedAt = Time.unscaledTime;
            if (isPersonal)
            {
                world.personalOwnerSlot = connection.assignedSlot;
                world.ordinal = PersonalCoinRules.EncodePersonalOrdinal(connection.assignedSlot, token);
                world.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                world.personalElapsed = 0f;
                world.personalExpiresAt = world.spawnedAt + world.personalLifespan;
                currencyState.coinRegistration.RecordPersonalRegistration();
            }
            else
            {
                world.ordinal = token;
            }
            if (!currencyState.coinRegistration.TryRegisterGrounded(currencyState.coinTerminals, world.coinId))
            {
                currencyState.coinIncomeProgress.RecordCapacityHold();
                SendWorldPacket(BuildCoinAdopt(token, 0u, 1u), connection.handle);
                return;
            }
            world.sourceEventId = currencyState.incomeLedger.NextSourceEvent();
            world.revision = currencyState.coinTerminals.RevisionOf(world.coinId);
            world.phase = CoinPhaseGrounded;
            currencyState.worldCoins[world.coinId] = world;
            AnnounceReceipt accepted = new AnnounceReceipt {
                CoinId = world.coinId, Revision = world.revision, SourceEventId = clientSource,
                Ordinal = clientOrdinal, PickupObjectId = pickupObjectId, ClientAmount = clientAmount, State = 1
            };
            window.Active[token] = accepted;
            window.InsertOrder.Enqueue(token);
            CheckAnnounceWindowPressure(window, connection.assignedSlot);
            // The host holds no native pickup for an announced coin, and a ledger
            // record whose pickup is null is exactly what the expiry scan reads as
            // "the native world destroyed it" - without this the replica would
            // vanish from every client a few seconds later (run
            // 20260914-0155xx: "World coin 3 expired without income").
            CreateCoinReplica(world, template);
            if (world.personalOwnerSlot >= 0 && world.pickup != null)
            {
                PickupMover mover = world.pickup.GetComponent<PickupMover>();
                if (mover != null) mover.enabled = false;
            }
            BroadcastWorldPacket(BuildCoinSpawn(world));
            SendWorldPacket(BuildCoinAdopt(token, world.coinId, world.revision), connection.handle);
            LogBoth("Coin announce accepted: slot " + connection.assignedSlot + " token=" + token
                + " -> coin=" + world.coinId + " amount=" + world.amount + " (client said "
                + clientAmount + ")");
        }

        private void HandleCoinAdopt(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinAdoptPacketSize) return;
            uint token = BitConverter.ToUInt32(packet, 6);
            uint coinId = BitConverter.ToUInt32(packet, 10);
            uint revision = BitConverter.ToUInt32(packet, 14);
            AnnouncedCoin announced;
            if (!currencyState.announcedCoins.TryGetValue(token, out announced)) return;
            if (coinId == 0u)
            {
                if (revision == 1u && announced.adoptedCoinId == 0u)
                {
                    // Recoverable capacity/rate-limit deferral: keep coin alive and held,
                    // do not add to rejectedCoinObjects or destroy, and back off retries.
                    float retryAt = Time.unscaledTime + CoinAnnounceRetrySeconds * 2.5f;
                    if (announced.nextAttemptAt < retryAt) announced.nextAttemptAt = retryAt;
                    return;
                }
                if (revision != 0u || announced.adoptedCoinId != 0u) return;
                currencyState.announcedCoins.Remove(token);
                if (token == currencyState.coinIncomeProgress.MinUnadoptedCoinToken) RecomputeMinUnadoptedCoinToken();
                if (announced.pickup != null)
                {
                    int rejectedId = announced.pickup.GetInstanceID();
                    if (currencyState.rejectedCoinObjects.Add(rejectedId))
                        currencyState.rejectedCoinRefs.Add(new RejectedCoinRef { instanceId = rejectedId, pickup = announced.pickup });
                    if (announced.pickup.IsMetaCurrency)
                    {
                        announced.pickup.PreventPickup = false;
                        ResetCoinPickupLatch(announced.pickup);
                    }
                    else
                    {
                        announced.pickup.PreventPickup = true;
                        UnityEngine.Object.Destroy(announced.pickup.gameObject);
                    }
                    currencyState.coinAnnounceRejects++;
                    LogBoth("Coin announce rejected by the host: token=" + token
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
            if (wasUnadopted && token == currencyState.coinIncomeProgress.MinUnadoptedCoinToken)
                RecomputeMinUnadoptedCoinToken();
            TryWakeHeadOfLineAnnounce(token, Time.unscaledTime);
            if (!TryCompleteAdoptedCoin(token, announced))
                RequestIncomeBaseline("coin-adopt-pending");
        }

        private bool TryCompleteAdoptedCoin(uint token, AnnouncedCoin announced)
        {
            if (announced == null || announced.adoptedCoinId == 0u) return false;
            uint coinId = announced.adoptedCoinId;
            uint revision = announced.adoptedRevision;
            WorldCoin replica;
            currencyState.worldCoins.TryGetValue(coinId, out replica);
            uint registeredId, groundedRevision;
            byte state;
            bool terminal = currencyState.coinTerminals.IsTerminal(coinId)
                || currencyState.localCollectedMetaCoins.Contains(coinId)
                || (revision <= currencyState.coinTerminals.CutRevision && replica == null && currencyState.liveCoinsInstalled && currencyState.incomeBaselineInstalled);
            bool installed = replica != null && replica.floor == myFloor
                && replica.pickupObjectId == announced.pickupObjectId && replica.revision >= revision
                && replica.pickup != null && currencyState.coinIdByObject.TryGetValue(replica.pickup.GetInstanceID(), out registeredId)
                && registeredId == coinId && currencyState.coinTerminals.TryGet(coinId, out state, out groundedRevision)
                && state == CoinTerminalState.Grounded && groundedRevision >= revision;
            if (!terminal && !installed) return false;
            currencyState.announcedCoins.Remove(token);
            if (announced.pickup != null && (replica == null || !ReferenceEquals(replica.pickup, announced.pickup)))
                UnityEngine.Object.Destroy(announced.pickup.gameObject);
            else if (announced.pickup != null && installed && !terminal)
            {
                if (announced.personalOwnerSlot < 0 || announced.pickup.debris == null || announced.pickup.debris.Static)
                {
                    announced.pickup.PreventPickup = false;
                    ResetCoinPickupLatch(announced.pickup);
                }
            }
            return true;
        }

        private void TryCompleteAdoptedCoinsForId(uint coinId)
        {
            if (currencyState.announcedCoins.Count == 0) return;
            currencyState.coinAnnounceDeadKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in currencyState.announcedCoins)
            {
                if (pair.Value.adoptedCoinId == coinId)
                    currencyState.coinAnnounceDeadKeys.Add(pair.Key);
            }
            for (int i = 0; i < currencyState.coinAnnounceDeadKeys.Count; i++)
            {
                uint token = currencyState.coinAnnounceDeadKeys[i];
                AnnouncedCoin announced;
                if (currencyState.announcedCoins.TryGetValue(token, out announced))
                    TryCompleteAdoptedCoin(token, announced);
            }
            currencyState.coinAnnounceDeadKeys.Clear();
        }

        private void TryCompleteAllAdoptedCoins()
        {
            if (currencyState.announcedCoins.Count == 0) return;
            currencyState.coinAnnounceDeadKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in currencyState.announcedCoins)
            {
                if (pair.Value.adoptedCoinId != 0u)
                    currencyState.coinAnnounceDeadKeys.Add(pair.Key);
            }
            for (int i = 0; i < currencyState.coinAnnounceDeadKeys.Count; i++)
            {
                uint token = currencyState.coinAnnounceDeadKeys[i];
                AnnouncedCoin announced;
                if (currencyState.announcedCoins.TryGetValue(token, out announced))
                    TryCompleteAdoptedCoin(token, announced);
            }
            currencyState.coinAnnounceDeadKeys.Clear();
        }

        private void RecomputeMinUnadoptedCoinToken()
        {
            uint min = 0u;
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in currencyState.announcedCoins)
            {
                if (pair.Value.adoptedCoinId != 0u) continue;
                uint t = pair.Key;
                if (min == 0u || CoinAnnounceRingRules.IsCoinTokenBefore(t, min)) min = t;
            }
            currencyState.coinIncomeProgress.FinishUnadoptedScan(min);
        }

        private void TryWakeHeadOfLineAnnounce(uint adoptedToken, float now)
        {
            if (currencyState.coinIncomeProgress.MinUnadoptedCoinToken == 0u) return;
            if (!CoinAnnounceRingRules.IsCoinTokenBefore(currencyState.coinIncomeProgress.MinUnadoptedCoinToken, adoptedToken)) return;
            if (currencyState.coinAnnounceCursor.IsWakeThrottled(now, CoinAnnounceWakeThrottleSeconds)) return;
            AnnouncedCoin head;
            if (!currencyState.announcedCoins.TryGetValue(currencyState.coinIncomeProgress.MinUnadoptedCoinToken, out head) || head.adoptedCoinId != 0u)
            {
                RecomputeMinUnadoptedCoinToken();
                return;
            }
            if (head.nextAttemptAt > now)
            {
                head.nextAttemptAt = now;
                currencyState.coinAnnounceCursor.RecordHeadWake(now);
            }
        }

        private void PruneRejectedCoinObjects(float now)
        {
            if (currencyState.rejectedCoinRefs.Count == 0) return;
            if (now - currencyState.rejectedCoinPruneAt < RejectedCoinPruneSeconds) return;
            currencyState.rejectedCoinPruneAt = now;
            for (int i = currencyState.rejectedCoinRefs.Count - 1; i >= 0; i--)
            {
                RejectedCoinRef entry = currencyState.rejectedCoinRefs[i];
                if (entry.pickup == null)
                {
                    currencyState.rejectedCoinObjects.Remove(entry.instanceId);
                    currencyState.rejectedCoinRefs.RemoveAt(i);
                }
            }
        }

        private void TickClientAnnounces(float now)
        {
            PruneRejectedCoinObjects(now);
            if (!IsClient) return;
            if (currencyState.announcedCoins.Count == 0)
            {
                if (currencyState.pendingAnnounceSendQueue.Count > 0) currencyState.pendingAnnounceSendQueue.Clear();
                currencyState.coinIncomeProgress.ClearUnadopted();
                return;
            }

            // Phase 1: Cleanup dead/inactive entries and complete adopted entries (zero heap alloc).
            currencyState.coinAnnounceDeadKeys.Clear();
            currencyState.coinAnnounceScratchKeys.Clear();
            foreach (KeyValuePair<uint, AnnouncedCoin> pair in currencyState.announcedCoins)
                currencyState.coinAnnounceScratchKeys.Add(pair.Key);

            bool minAffected = false;
            for (int i = 0; i < currencyState.coinAnnounceScratchKeys.Count; i++)
            {
                uint token = currencyState.coinAnnounceScratchKeys[i];
                AnnouncedCoin announced;
                if (!currencyState.announcedCoins.TryGetValue(token, out announced)) continue;

                // Substate 2: already adopted -> stop resending MsgCoinAnnounce, try local handoff.
                if (announced.adoptedCoinId != 0u)
                {
                    if (TryCompleteAdoptedCoin(token, announced)) continue;
                    // Criterion 1 (true destruction, irreversible): pickup == null || gameObject == null
                    if (announced.pickup == null || announced.pickup.gameObject == null)
                    {
                        bool hasReplica = currencyState.worldCoins.ContainsKey(announced.adoptedCoinId);
                        bool terminal = currencyState.coinTerminals.IsTerminal(announced.adoptedCoinId);
                        if (!hasReplica && !terminal)
                        {
                            currencyState.coinAnnounceVanished++;
                            if (currencyState.coinAnnounceVanished <= 8 || (currencyState.coinAnnounceVanished % 64) == 0)
                                LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=" + announced.adoptedCoinId
                                    + " hasReplica=0 terminal=0 personal=" + announced.personalOwnerSlot
                                    + " inactive=0 count=" + currencyState.coinAnnounceVanished);
                            RequestIncomeBaseline("coin-adopt-vanished");
                        }
                        currencyState.coinAnnounceDeadKeys.Add(token);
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
                        currencyState.coinAnnouncePersonalExpired++;
                    }
                    else
                    {
                        currencyState.coinAnnounceVanished++;
                        if (currencyState.coinAnnounceVanished <= 8 || (currencyState.coinAnnounceVanished % 64) == 0)
                            LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=0 hasReplica=0 terminal=0 personal=-1"
                                + " inactive=0 count=" + currencyState.coinAnnounceVanished);
                    }
                    currencyState.coinAnnounceDeadKeys.Add(token);
                    if (token == currencyState.coinIncomeProgress.MinUnadoptedCoinToken) minAffected = true;
                    continue;
                }

                // Criterion 2 (possibly transient): 原生常规币走 Destroy 不走池复用，此分支为防御性覆盖
                if (!announced.pickup.gameObject.activeInHierarchy)
                {
                    if (announced.inactiveSince <= 0f)
                        announced.inactiveSince = now;
                    else if (now - announced.inactiveSince >= CoinAnnounceInactiveGraceSeconds)
                    {
                        if (announced.personalOwnerSlot >= 0)
                        {
                            currencyState.coinAnnouncePersonalExpired++;
                        }
                        else
                        {
                            currencyState.coinAnnounceVanished++;
                            if (currencyState.coinAnnounceVanished <= 8 || (currencyState.coinAnnounceVanished % 64) == 0)
                                LogBoth("COIN-ANNOUNCE-VANISHED token=" + token + " coinId=0 hasReplica=0 terminal=0 personal=-1"
                                    + " inactive=1 count=" + currencyState.coinAnnounceVanished);
                        }
                        currencyState.coinAnnounceDeadKeys.Add(token);
                        if (token == currencyState.coinIncomeProgress.MinUnadoptedCoinToken) minAffected = true;
                    }
                    continue;
                }
                else if (announced.inactiveSince > 0f)
                {
                    announced.inactiveSince = 0f;
                }
            }

            for (int i = 0; i < currencyState.coinAnnounceDeadKeys.Count; i++)
                currencyState.announcedCoins.Remove(currencyState.coinAnnounceDeadKeys[i]);
            currencyState.coinAnnounceDeadKeys.Clear();
            if (minAffected) RecomputeMinUnadoptedCoinToken();

            // Phase 2: Per-frame send budget.
            // Priority 1: Due retries (round-robin cursor, <= 16 per frame).
            int sentThisFrame = 0;
            int retriesSent = 0;
            int keyCount = currencyState.coinAnnounceScratchKeys.Count;
            if (keyCount > 0)
            {
                int start = currencyState.coinAnnounceCursor.RetryStart(keyCount);
                for (int offset = 0; offset < keyCount && retriesSent < CoinAnnounceRetryBudgetPerFrame && sentThisFrame < CoinAnnounceTotalBudgetPerFrame; offset++)
                {
                    uint token = currencyState.coinAnnounceScratchKeys[(start + offset) % keyCount];
                    AnnouncedCoin announced;
                    if (!currencyState.announcedCoins.TryGetValue(token, out announced)) continue;
                    if (announced.adoptedCoinId != 0u || announced.initialSendPending) continue;
                    if (announced.pickup == null || announced.pickup.gameObject == null || !announced.pickup.gameObject.activeInHierarchy) continue;
                    if (now < announced.nextAttemptAt) continue;
                    if (announced.attempts >= CoinClaimAttemptBudget && !announced.starved)
                    {
                        announced.starved = true;
                        currencyState.coinAnnounceStarved++;
                        LogBoth("Coin announce token " + announced.token
                            + " unanswered: the coin stays held (recovery required).");
                    }
                    announced.attempts++;
                    announced.nextAttemptAt = now + (announced.attempts > CoinClaimAttemptBudget
                        ? CoinClaimSlowRetrySeconds : CoinAnnounceRetrySeconds);
                    currencyState.coinAnnounceRetries++;
                    SendWorldPacket(BuildCoinAnnounce(announced, announced.pickup), manualPeer);
                    retriesSent++;
                    sentThisFrame++;
                }
                currencyState.coinAnnounceCursor.CompleteRetryPass(start, keyCount);
            }
            currencyState.coinAnnounceScratchKeys.Clear();

            // Priority 2: New coins from pendingAnnounceSendQueue (<= 24 per frame, within total budget).
            int newSent = 0;
            while (currencyState.pendingAnnounceSendQueue.Count > 0
                && newSent < CoinAnnounceNewBudgetPerFrame
                && sentThisFrame < CoinAnnounceTotalBudgetPerFrame)
            {
                uint token = currencyState.pendingAnnounceSendQueue.Dequeue();
                AnnouncedCoin announced;
                if (!currencyState.announcedCoins.TryGetValue(token, out announced)) continue;
                if (!announced.initialSendPending || announced.adoptedCoinId != 0u) continue;
                if (announced.pickup == null || announced.pickup.gameObject == null) continue;
                announced.initialSendPending = false;
                announced.nextAttemptAt = now + CoinAnnounceRetrySeconds;
                SendWorldPacket(BuildCoinAnnounce(announced, announced.pickup), manualPeer);
                newSent++;
                sentThisFrame++;
            }
        }

        private byte[] BuildCoinAnnounce(AnnouncedCoin announced, CurrencyPickup coin)
        {
            byte[] packet = new byte[CoinAnnouncePacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinAnnounce;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = announced.token }.Put32(packet, 6);
            new StatsBytes { U16 = announced.pickupObjectId }.Put16(packet, 10);
            new StatsBytes { U16 = (ushort)announced.amount }.Put16(packet, 12);
            Vector2 at = coin.transform.position;
            new StatsBytes { Single = at.x }.Put32(packet, 14);
            new StatsBytes { Single = at.y }.Put32(packet, 18);
            new StatsBytes { U64 = announced.sourceEventId }.Put64(packet, 22);
            new StatsBytes { U32 = announced.ordinal }.Put32(packet, 30);
            uint minUnadopted = currencyState.coinIncomeProgress.MinUnadoptedCoinToken;
            if (!CoinAnnounceRingRules.IsValidCoinToken(minUnadopted))
            {
                RecomputeMinUnadoptedCoinToken();
                minUnadopted = currencyState.coinIncomeProgress.MinUnadoptedCoinToken;
            }
            if (!CoinAnnounceRingRules.IsValidCoinToken(minUnadopted))
                minUnadopted = CoinAnnounceRingRules.IsValidCoinToken(currencyState.coinIncomeProgress.NextCoinAnnounceToken) ? currencyState.coinIncomeProgress.NextCoinAnnounceToken : announced.token;
            if (minUnadopted != announced.token && !CoinAnnounceRingRules.IsCoinTokenBefore(minUnadopted, announced.token))
                minUnadopted = announced.token;
            new StatsBytes { U32 = minUnadopted }.Put32(packet, 34);
            return StampCoinPacket(packet);
        }

        private void RecordHostRecentTeamMint(WorldCoin world)
        {
            HostRecentTeamMint entry = new HostRecentTeamMint();
            entry.coinId = world.coinId;
            entry.revision = world.revision;
            entry.floor = world.floor;
            entry.pickupObjectId = world.pickupObjectId;
            entry.amount = world.amount;
            entry.position = world.position;
            entry.time = Time.unscaledTime;
            entry.foldedSlotMask = 0u;
            currencyState.hostRecentTeamMints[currencyState.coinAnnounceCursor.TeamMintIndex] = entry;
            currencyState.coinAnnounceCursor.AdvanceTeamMint();
        }

        private bool TryFoldClientTeamAnnounce(int slot, int floor, ushort pickupObjectId, int amount, Vector2 position,
            out uint coinId, out uint revision)
        {
            coinId = 0u;
            revision = 0u;
            if (slot <= 0 || slot >= 32) return false;
            uint slotBit = 1u << slot;
            float now = Time.unscaledTime;
            for (int i = 0; i < HostRecentTeamMintCapacity; i++)
            {
                HostRecentTeamMint entry = currencyState.hostRecentTeamMints[i];
                if (entry.coinId == 0u) continue;
                if (now - entry.time > HostTeamFoldWindowSeconds) continue;
                if (entry.floor != floor || entry.pickupObjectId != pickupObjectId || entry.amount != amount) continue;
                if ((entry.foldedSlotMask & slotBit) != 0u) continue;
                if ((entry.position - position).sqrMagnitude > HostTeamFoldDistSq) continue;
                currencyState.hostRecentTeamMints[i].foldedSlotMask |= slotBit;
                coinId = entry.coinId;
                revision = entry.revision;
                return true;
            }
            return false;
        }
    }
}
