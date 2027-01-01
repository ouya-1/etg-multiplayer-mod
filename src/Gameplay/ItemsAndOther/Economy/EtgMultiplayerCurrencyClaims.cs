using System;
using System.Collections.Generic;
using Dungeonator;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    using Port = global::EtgMultiplayer.EtgMultiplayerPlugin.CurrencyClaimPort;
    using CoinWords = global::EtgMultiplayer.EtgMultiplayerPlugin.CoinNativeWords;
    using Peer = global::EtgMultiplayer.EtgMultiplayerPlugin.Peer;
    using WorldCoin = global::EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;
    using PendingPersonalCoinCredit = global::EtgMultiplayer.EtgMultiplayerPlugin.PendingPersonalCoinCredit;
    using PendingIncomeCommit = global::EtgMultiplayer.EtgMultiplayerPlugin.PendingIncomeCommit;

    // This instance owns only pickup sharing state. The host port supplies the
    // existing session, claim, wallet and delivery stores for every operation.
    internal sealed class CurrencyClaimCoordinator
    {
        internal const byte MsgPickupShare = PickupWire.Share;
        internal const byte MsgPickupShareResult = PickupWire.ShareResult;
        internal readonly HashSet<int> PublishedPickupIds = new HashSet<int>();
        internal readonly PickupShareInputLatchCore InputLatch = new PickupShareInputLatchCore();
        internal long PickupSharesCommitted { get; private set; }

        internal sealed class PickupShareInputLatchCore
        {
            private bool shareKeyConsumed;
            internal bool IsConsumed { get { return shareKeyConsumed; } }
            internal void ConsumePress() { shareKeyConsumed = true; }
            internal void ReleasePress() { shareKeyConsumed = false; }
        }

        // NetPickup is private to the plugin. Keep its native references and indexes
        // there, without copying a pickup or boxing an adapter on the input path.
        internal interface PickupPort<T> : PickupSharingService.Port<T> where T : class
        {
            Port Host { get; }
            Dictionary<int, T>.ValueCollection Entries { get; }
            bool Manual { get; }
            bool Selected(out T entry);
            byte Pedestal(T entry);
            PickupObject Pickup(T entry);
            DebrisObject Debris(T entry);
            List<Renderer> Hidden(T entry);
            void ClearHidden(T entry);
            void SetPosition(T entry, Vector2 position);
            void MakePublic(T entry);
            void EnsureView(T entry);
            void Align(T entry);
            void MarkSent(T entry, float time);
            byte[] Definition(T entry);
        }

        internal static bool ReadShareKey(bool pressedThisFrame)
        {
            KeyCode key = Port.ShareKey;
            return pressedThisFrame ? Input.GetKeyDown(key) : Input.GetKey(key);
        }

        internal static bool CanUsePickupSharing(Port host)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            return host.Started && player != null && host.LocalVitalsReady() && !gm.IsPaused && !GameManager.IsBossIntro
                && !host.CheckpointBlocked
                && !host.BossIntro && !host.PanelOpen && !host.LocalDowned && !host.Settling && !host.Settled
                && player.CurrentInputState == PlayerInputState.AllInput
                && !player.IsInputOverridden
                && host.FindLocalRescueTarget(player) < 0;
        }

        private static T NearestPrivatePickup<T, P>(P p) where T : class where P : struct, PickupPort<T>
        {
            if (!p.CanUse()) return null;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Vector2 position = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            return PickupSharingService.Nearest<T, P>(p, p.Entries, player, position);
        }

        internal T PrivatePickupToShare<T, P>(P p) where T : class where P : struct, PickupPort<T>
        {
            // 手动选择、描边和 F 共享指向同一个物件；自动模式仍取最近私有物。
            if (!p.CanUse()) return null;
            if (p.Manual)
            {
                T entry;
                if (p.Selected(out entry) && entry != null && p.Owner(entry) == p.LocalOwner && p.Owner(entry) != Guid.Empty
                    && !p.Claimed(entry) && !p.PendingClaim(entry) && p.Active(entry)
                    && PickupSharingService.PickupShareRoomMatch(GameManager.Instance.PrimaryPlayer.CurrentRoom, p.Room(p.Position(entry))))
                    return entry;
                return null;
            }
            return NearestPrivatePickup<T, P>(p);
        }

        internal void TickPickupSharingInput<T, P>(P p) where T : class where P : struct, PickupPort<T>
        {
            if (!ReadShareKey(false)) InputLatch.ReleasePress();
            if (!ReadShareKey(true) || !p.CanUse()) return;
            T entry = PrivatePickupToShare<T, P>(p);
            if (entry == null) return;
            InputLatch.ConsumePress();
            PickupSharingService.Request<T, P>(p, p.Id(entry));
        }

        internal static bool PickupShareInReach<T, P>(P p, int slot, T entry) where T : class where P : struct, PickupPort<T>
        {
            Vector2 position;
            if ((p.Pedestal(entry) == 0 && (p.Pickup(entry) == null || p.Pickup(entry).IsBeingSold))
                || p.Host.IsCoopDown(slot) || !p.Host.TryCoopPosition(slot, out position)) return false;
            GameManager gm = GameManager.Instance;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            IntVector2 ground = p.Position(entry).ToIntVector2(VectorConversions.Floor);
            DungeonData data = gm.Dungeon.data;
            if (!PickupSharingService.WithinRadius((position - p.Position(entry)).sqrMagnitude)) return false;
            if (!data.CheckInBoundsAndValid(cell) || !data.CheckInBoundsAndValid(ground)) return false;
            return PickupSharingService.PickupShareRoomMatch(data.GetAbsoluteRoomFromPosition(cell), data.GetAbsoluteRoomFromPosition(ground));
        }

        internal void SendPickupShare<T, P>(P p, T entry) where T : class where P : struct, PickupPort<T>
        {
            p.MarkSent(entry, Time.unscaledTime);
            p.Host.SendWorldPacket(Port.BuildPickupControl(MsgPickupShare, p.Id(entry)), p.Host.ManualPeer);
        }

        internal void PublishPickupDefinition<T, P>(P p, T entry) where T : class where P : struct, PickupPort<T>
        {
            byte[] packet = null;
            foreach (Peer peer in p.Host.Peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < Port.PeerTimeout
                    && (p.Owner(entry) == Guid.Empty || peer.participantId == p.Owner(entry)))
                {
                    if (packet == null)
                    {
                        packet = p.Definition(entry);
                        if (packet == null) return;
                        packet[23] = p.Pedestal(entry);
                    }
                    p.Host.SendWorldPacket(packet, peer.handle);
                }
        }

        internal void ShowPublishedPickup<T, P>(P p, T entry) where T : class where P : struct, PickupPort<T>
        {
            p.MakePublic(entry);
            PublishedPickupIds.Add(p.Id(entry));
            if (p.Pedestal(entry) != 0) { p.EnsureView(entry); return; }
            if (p.Pickup(entry) == null) return;
            if (p.Hidden(entry) != null)
            {
                p.Pickup(entry).enabled = true;
                Gun droppedGun = p.Pickup(entry) as Gun;
                if (droppedGun != null) droppedGun.RegisterMinimapIcon();
                foreach (Renderer renderer in p.Hidden(entry))
                    if (renderer != null) renderer.enabled = true;
                p.ClearHidden(entry);
                p.SetPosition(entry, p.Pickup(entry).transform.position);
            }
            GameObject root = p.Debris(entry) != null ? p.Debris(entry).gameObject : p.Pickup(entry).gameObject;
            root.SetActive(true);
            p.Align(entry);
            IPlayerInteractable interactable = p.Pickup(entry) as IPlayerInteractable;
            if (interactable != null)
            {
                if (RoomHandler.unassignedInteractableObjects != null
                    && !RoomHandler.unassignedInteractableObjects.Contains(interactable))
                    RoomHandler.unassignedInteractableObjects.Add(interactable);
                RoomHandler room = p.Room(p.Position(entry));
                if (room != null && !room.IsRegistered(interactable)) room.RegisterInteractable(interactable);
                if (room != null && room.connectedRooms != null)
                {
                    for (int i = 0; i < room.connectedRooms.Count; i++)
                    {
                        RoomHandler adj = room.connectedRooms[i];
                        if ((PickupSharingService.IsOpenedSecretRoom(adj) || PickupSharingService.IsOpenedSecretRoom(room)) && !adj.IsRegistered(interactable))
                            adj.RegisterInteractable(interactable);
                    }
                }
            }
        }

        internal void CountAndLog(Port host, int id, int pickupObjectId)
        {
            PickupSharesCommitted++;
            host.LogBoth("Pickup shared explicitly: netId=" + id + " id=" + pickupObjectId);
        }

        internal void HandlePickupShare<T, P>(P p, byte[] packet, PeerHandle source) where T : class where P : struct, PickupPort<T>
        {
            Peer peer;
            if (!p.Host.Hosting || p.Host.IsClient || !p.Host.Peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            int id = BitConverter.ToInt32(packet, 8);
            bool accepted = PickupSharingService.Authorize<T, P>(p, id, peer.participantId, peer.assignedSlot);
            byte[] result = Port.BuildPickupControl(MsgPickupShareResult, id);
            result[12] = accepted ? (byte)1 : (byte)0;
            p.Host.SendWorldPacket(result, source);
        }

        // ---- claim transaction (plan 6.4 rules 1-3) ----

        // The touch opens a transaction with its own id.  Until an answer
        // arrives the coin stays un-pickable (no local mint, no second claim
        // path) and the transaction is retried; exhausting the fast budget is a
        // visible pending-recovery state, not a silent local credit.
        internal void BeginLocalCoinClaim(Port port, WorldCoin coin, PlayerController player)
        {
            if (port.State.coinTerminals.IsTerminal(coin.coinId) || coin.phase != Port.CoinPhaseGrounded) return;
            foreach (CoinClaimTransaction pending in port.State.clientClaims.Values)
                if (pending.CoinId == coin.coinId) return;
            if (Time.unscaledTime < coin.claimRetryAt)
            {
                if (coin.pickup != null) port.ResetCoinPickupLatch(coin.pickup);
                return;
            }
            // #239 R2: the 40-attempt budget only ever bounded ONE open transaction
            // (the retry tick of `clientClaims`).  A refusal is an answer, so the
            // refused transaction leaves `clientClaims` at once and the next touch
            // opens a fresh one whose `Attempts` is 1 again - that is why the budget
            // never fired for a coin the host kept refusing (clean9/clean7b: coin=27,
            // a new claim id every logged retry, for minutes).  Count per coin here and
            // fall back to the slow cadence past the budget.  The coin keeps retrying
            // slowly instead of locking out, so a real touch still lands.
            coin.claimAttempts++;
            if (coin.claimAttempts > Port.CoinClaimAttemptBudget)
            {
                coin.claimRetryAt = Time.unscaledTime + Port.CoinClaimSlowRetrySeconds;
                if (!coin.claimStarved)
                {
                    coin.claimStarved = true;
                    port.State.coinIncomeProgress.RecordClaimStarved();
                    port.LogBoth("Coin " + coin.coinId + " claim attempts reached the "
                        + Port.CoinClaimAttemptBudget + "-attempt budget: fast re-claims stop,"
                        + " slow retry every " + Port.CoinClaimSlowRetrySeconds + "s (attempts="
                        + coin.claimAttempts + " refusals=" + coin.claimRejects + ")");
                }
            }
            CoinClaimTransaction txn = new CoinClaimTransaction();
            txn.ClaimId = port.NextCoinClaimId();
            txn.CoinId = coin.coinId;
            txn.State = CoinClaimTransaction.Open;
            txn.Latched = true;
            txn.FirstSentAt = Time.unscaledTime;
            txn.OriginalReceivedAt = Time.unscaledTime;
            txn.Attempts = 1;
            txn.NextRetryAt = Time.unscaledTime + Port.CoinClaimRetrySeconds;
            port.State.clientClaims[txn.ClaimId] = txn;
            // Hold the coin: the native pickup path must not run while the
            // claim is unresolved.
            if (coin.pickup != null)
            {
                coin.pickup.PreventPickup = true;
                port.ResetCoinPickupLatch(coin.pickup);
            }
            port.SendWorldPacket(port.BuildCoinClaim(coin.coinId, txn.ClaimId, player.CenterPosition),
                port.ManualPeer);
        }

        private bool ShouldLogCoinClaim(Port port)
        {
            float now = Time.unscaledTime;
            if (port.State.coinClaimLogBurst >= 8 && now < port.State.coinClaimLogNextAt) return false;
            if (port.State.coinClaimLogBurst < 8) port.State.coinClaimLogBurst++;
            port.State.coinClaimLogNextAt = now + 5f;
            return true;
        }

        private void ReleaseRejectedCoinClaim(Port port, CoinClaimTransaction txn)
        {
            WorldCoin coin;
            // A final refusal retires this display. A retained authority record
            // keeps its real terminal state; a missing record needs the baseline.
            if (txn.State == CoinClaimTransaction.Gone)
            {
                bool retained = txn.TerminalState != 0 && port.State.coinTerminals.InstallTerminal(txn.CoinId,
                    txn.TerminalState, txn.ResultRevision);
                port.DestroyCoinReplica(txn.CoinId);
                if (!retained)
                {
                    port.State.InvalidatePair();
                    if (port.Recovery.GameplayAllowed) port.Recovery.CancelInstall("coin-gone-incomplete");
                    port.RequestIncomeBaseline("coin-gone-ledger");
                }
                port.State.coinClaimGoneRejects++;
                port.LogBoth("Coin claim " + txn.ClaimId + " answered gone: coin=" + txn.CoinId
                    + " terminal=" + txn.TerminalState + " revision=" + txn.ResultRevision
                    + " attempts=" + txn.Attempts + " (no further claims)");
                return;
            }
            if (!port.State.worldCoins.TryGetValue(txn.CoinId, out coin) || coin.pickup == null
                || port.State.coinTerminals.IsTerminal(txn.CoinId) || coin.phase != Port.CoinPhaseGrounded) return;
            foreach (CoinClaimTransaction pending in port.State.clientClaims.Values)
                if (pending.CoinId == txn.CoinId) return;
            float retryAt = Time.unscaledTime + Port.CoinRejectedTouchRetrySeconds;
            // Rejected does not promise a correction. Pause only for the touch
            // cooldown, and never snap to a cached pose on the result alone.
            if (txn.State == CoinClaimTransaction.Rejected && !coin.isMeta && coin.personalOwnerSlot < 0)
            {
                coin.attractSlot = -1;
                coin.poseRepairUntil = retryAt;
            }
            // #239 R2: the refusal that ends a starved coin's transaction must not
            // shorten its slow cadence back to the ordinary touch cooldown.
            if (retryAt > coin.claimRetryAt) coin.claimRetryAt = retryAt;
            port.ResetCoinPickupLatch(coin.pickup);
            coin.pickup.PreventPickup = false;
        }

        internal void HandleCoinClaim(Port port, byte[] packet, Peer connection)
        {
            if (!port.Hosting || !port.AcceptCoinPacket(ref packet, connection)) return;
            if (!port.Hosting || packet.Length != Port.CoinClaimPacketSize || connection == null) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            uint claimId = BitConverter.ToUInt32(packet, 10);
            Vector2 at = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            if (claimId == 0u || connection.assignedSlot < 1 || connection.assignedSlot > 3
                || CoinClaimIdNamespace.SlotOf(claimId) != connection.assignedSlot
                || CoinClaimIdNamespace.CounterOf(claimId) == 0u || !Port.IsFinite(at.x) || !Port.IsFinite(at.y)) return;

            if (port.EnvelopeBinding != connection.originBinding) return;
            port.State.coinClaims.BindIncarnation((byte)connection.assignedSlot, connection.incarnationId);

            // A repeat of a claim id we already answered is answered from the
            // record: the coin is not granted twice and the claimant's latch
            // does get cleared (the frozen path returned nothing).
            CoinClaimResult previous;
            if (port.State.coinClaims.TryGet(claimId, out previous))
            {
                port.SendWorldPacket(BuildCoinResult(port, previous), connection.handle);
                // Accepted meta claims have no income commit: only a removal can
                // settle their retry. The receipt predates FinishCoin's revision.
                if (previous.Outcome == CoinClaimOutcome.Accepted && previous.CommitSeq == 0UL
                    && port.State.coinTerminals.IsTerminal(previous.CoinId)) port.HostAnnounceCoinRemoval(previous.CoinId);
                port.State.coinClaimDuplicatesAnswered++;
                // Worth a line: a claimant whose id collides with another
                // participant's gets an answer for a different coin, and its
                // transaction then retries forever (weak80 T05-02 path).
                if (ShouldLogCoinClaim(port)) port.LogBoth("Coin claim " + claimId + " duplicate answered: stored coin=" + previous.CoinId
                    + " outcome=" + CoinClaimOutcome.Name(previous.Outcome)
                    + " requested coin=" + coinId + " slot=" + connection.assignedSlot);
                return;
            }
            port.State.coinClaimsReceived++;

            WorldCoin coin;
            int slot = connection.assignedSlot;
            bool found = port.State.worldCoins.TryGetValue(coinId, out coin);
            byte terminalState;
            uint terminalRevision;
            bool terminal = port.State.coinTerminals.TryGet(coinId, out terminalState, out terminalRevision)
                && terminalState != CoinTerminalState.Grounded;
            // #239 R2: "this coin is not here (any more)" has to be answered
            // differently from "you are too far away".  `Rejected` re-arms the claim,
            // so answering a missing coin that way is what made one client re-claim a
            // coin the host had already retired for as long as it stayed in the world.
            // Coin ids are allocated monotonically and never reused, so an id below
            // `nextCoinId` was minted here and cannot come back: final.  An id this
            // host never minted is only an unknown/stale claim and stays retryable.
            bool gone = terminal || (!found && coinId != 0u && coinId < port.State.nextCoinId);
            bool valid = found && !terminal && slot > 0 && slot <= 3;
            // #239 R1: `coin.position` is the entry pose, written once when the coin
            // entered the world (`RegisterHostWorldCoin`).  `LootEngine` throws the
            // pickup and `PickupMover` drags it afterwards
            // (decompiled/LootEngine.cs:85-96/:127), so the live transform is the only
            // pose that says where the coin is now; the registered pose is only the
            // fallback for a process whose display copy is gone.  Widening
            // `CoinClaimMaxDistanceSq` would accept claims from across the room instead
            // of fixing the pose.
            Vector2 registeredPos = found ? coin.position : at;
            Vector2 livePos = registeredPos;
            if (found && coin.pickup != null)
            {
                Vector2 live = coin.pickup.transform.position;
                if (Port.IsFinite(live.x) && Port.IsFinite(live.y)) livePos = live;
            }
            Vector2 claimerPos = at;
            int claimerFloor = coin != null ? coin.floor : port.LocalFloor;
            float poseAge = -1f;
            Peer player;
            if (valid && port.RemotePlayers.TryGetValue(slot, out player) && player.hasPos)
            {
                // Validate against the authoritative pose, never against the
                // claim packet's own position - unless that sample is stale.  The
                // pose stream is unreliable, so under packet loss the host's
                // position for a running player can be a second behind; the coin's
                // identity, value and terminal state stay host-authoritative
                // either way, so an old sample must not turn a real pickup into a
                // rejection.
                // The pose stream carries the transform origin. Match the magnet
                // and the touch's CenterPosition using the synced hitbox offset.
                if (!port.TryCoopPosition(slot, out claimerPos)) claimerPos = player.lastPos;
                claimerFloor = player.floor;
                poseAge = Time.unscaledTime - player.poseUpdatedAt;
                if (poseAge > Port.CoinClaimPoseFreshSeconds
                    && Port.IsFinite(at.x) && Port.IsFinite(at.y)
                    && (at - livePos).sqrMagnitude <= Port.CoinClaimMaxDistanceSq)
                {
                    claimerPos = at;
                    port.State.coinClaimStalePoseAccepts++;
                }
            }
            // #20261129-5 / Batch3 #2: Tighten magnet exemption: never exempt personal coins or meta,
            // require mover.enabled, same room, and within 9u of livePos or registeredPos.
            bool coinMagnetWithin = false;
            if (found && !coin.isMeta && coin.personalOwnerSlot < 0 && coin.pickup != null)
            {
                PickupMover mover = coin.cachedMover != null ? coin.cachedMover : coin.pickup.GetComponent<PickupMover>();
                if (mover != null && mover.enabled
                    && ((claimerPos - livePos).sqrMagnitude <= Port.CoinMagnetMaxDistanceSq
                        || (claimerPos - registeredPos).sqrMagnitude <= Port.CoinMagnetMaxDistanceSq))
                {
                    Dungeonator.RoomHandler coinRoom = Port.CoinAttractRoomAt(livePos);
                    Dungeonator.RoomHandler claimerRoom = Port.CoinAttractRoomAt(claimerPos);
                    if (coinRoom == null || claimerRoom == null || ReferenceEquals(coinRoom, claimerRoom))
                        coinMagnetWithin = true;
                }
            }
            bool withinRange = (claimerPos - livePos).sqrMagnitude <= Port.CoinClaimMaxDistanceSq
                || (claimerPos - registeredPos).sqrMagnitude <= Port.CoinClaimMaxDistanceSq
                || coinMagnetWithin;
            // Meta currency also collects natively when its player leaves the room.
            if (!valid || claimerFloor != coin.floor
                || (!coin.isMeta && !withinRange)
                || port.IsCoopDown(slot))
            {
                port.State.coinCollectRejects++;
                if (coin != null) coin.claimRejects++;
                // #2361: a remote replica can have moved rooms since the last
                // spawn refresh. Repair its position, never relax the range gate.
                bool repairPose = valid && !withinRange && claimerFloor == coin.floor
                    && !coin.isMeta && coin.personalOwnerSlot < 0 && !port.IsCoopDown(slot)
                    && coin.phase == Port.CoinPhaseGrounded && coin.pickup != null;
                // The rejection is recorded too: a duplicate of the same claim
                // gets the same answer instead of a second look.
                RecordAndSendClaimAnswer(port, new CoinClaimResult {
                    ClaimId = claimId, CoinId = coinId,
                    Outcome = terminal ? (terminalState == CoinTerminalState.Collected
                        ? CoinClaimOutcome.GoneCollected : CoinClaimOutcome.GoneExpired)
                        : gone ? CoinClaimOutcome.RejectedGone : CoinClaimOutcome.Rejected,
                    ResultRevision = terminal ? terminalRevision : 0u,
                    Amount = coin != null ? coin.amount : 0 }, connection.handle);
                if (repairPose)
                {
                    Port.ReleaseHostCoinAttract(coin, Time.unscaledTime);
                    if (port.State.coinTerminals.IssueGroundedPose(coin.coinId, ref coin.revision))
                        port.SendWorldPacket(port.BuildCoinSpawn(coin), connection.handle);
                }
                // #239 R1/R2 diagnostics: `live` is the pose the check used, `reg` the
                // registered entry pose (the old source of the check), `poseAge` the age
                // of the authoritative player sample (- = no sample), and `attempts` how
                // many claims this coin has been refused already (- = the coin is not in
                // this host's live set, so there is no per-coin count to report).
                if (ShouldLogCoinClaim(port)) port.LogBoth("Coin claim rejected: coin=" + coinId + " claim=" + claimId + " slot=" + slot
                    + " gone=" + (gone ? 1 : 0)
                    + " distance=" + Vector2.Distance(claimerPos, livePos).ToString("F1")
                    + " live=" + livePos + " reg=" + registeredPos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2"))
                    + " attempts=" + (coin != null ? coin.claimRejects.ToString() : "-")
                    + " floor=" + claimerFloor + "/" + (coin != null ? coin.floor : 0)
                    // #239 A evidence: dHP = how close the host's copy was to the host player,
                    // dHC = how close it was to the position this claimant reported, shared = drift
                    // from the registered pose, mover = does this process's coin carry PickupMover.
                    + " dHP=" + (GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null
                        ? Vector2.Distance(livePos, GameManager.Instance.PrimaryPlayer.CenterPosition).ToString("F1") : "-")
                    + " dHC=" + Vector2.Distance(livePos, at).ToString("F1")
                    + " shared=" + Vector2.Distance(livePos, registeredPos).ToString("F1")
                    + " mover=" + (coin != null && coin.pickup != null
                        && coin.pickup.GetComponent<PickupMover>() != null ? 1 : 0));
                return;
            }
            // #239 plan v5 §2 AC2 / A-G2: record the distance the accepted claim actually
            // produced (same quantity the 4-unit check used; the check itself is untouched).
            RecordCoinClaimAccepted(port, coinId, claimId, claimerPos, livePos, poseAge,
                coin != null ? coin.claimRejects : -1);
            // #239 R1 evidence: a coin that used to be refused now lands, with the
            // distance that the live pose produced next to the registered pose it was
            // measured against before.
            if (coin.claimRejects > 0 && port.State.coinClaimLateAccepts < 8)
            {
                port.State.coinClaimLateAccepts++;
                port.LogBoth("Coin claim accepted after " + coin.claimRejects + " refusals: coin=" + coinId
                    + " claim=" + claimId + " distance=" + Vector2.Distance(claimerPos, livePos).ToString("F1")
                    + " live=" + livePos + " reg=" + registeredPos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2")));
            }
            if (coin.isMeta)
            {
                // 元货币为每人独立拾取：对兼容旧协议的 claim 只回复 Accepted、不进本局账本、
                // 也不全局终态移除，防止删除主机与其余客机的同类霸权币。
                RecordAndSendClaimAnswer(port, new CoinClaimResult {
                    ClaimId = claimId, CoinId = coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = 0, CommitSeq = 0UL,
                    CumulativeEarned = 0L, SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal },
                    connection.handle);
                port.State.metaCoinClaimsServed++;
                port.LogBoth("Meta coin " + coinId + " claim acknowledged for slot=" + slot
                    + " claim=" + claimId + " without global removal.");
                return;
            }
            int? credited;
            if (coin.personalOwnerSlot >= 0)
                GrantPersonalCoinReturn(port, coin, (byte)slot, claimId, connection.handle, out credited);
            else
                GrantTeamIncome(port, coin, (byte)slot, claimId, connection.handle, out credited);
        }

        internal void HandleCoinResult(Port port, byte[] packet)
        {
            if (!port.IsClient || !port.AcceptCoinPacket(ref packet)) return;
            if (!port.IsClient || packet.Length != Port.CoinResultPacketSize) return;
            CoinClaimResult result = new CoinClaimResult();
            result.ClaimId = BitConverter.ToUInt32(packet, 6);
            result.CoinId = BitConverter.ToUInt32(packet, 10);
            result.Outcome = packet[14];
            result.ResultRevision = BitConverter.ToUInt32(packet, 15);
            result.Amount = BitConverter.ToUInt16(packet, 19);
            result.CommitSeq = BitConverter.ToUInt64(packet, 21);
            result.CumulativeEarned = BitConverter.ToInt64(packet, 29);
            CoinClaimTransaction txn;
            if (!port.State.clientClaims.TryGetValue(result.ClaimId, out txn)) return;
            if (!txn.ApplyResult(result))
            {
                // The state machine decides what a refused answer means: a coin mismatch
                // is terminal (`Mismatched`, set inside `ApplyResult`), anything else is
                // simply not this transaction's answer and changes nothing.
                // P0-3: an answer that names a different coin than this transaction claims
                // must end here rather than retry forever (that is what kept one colliding
                // pair repeating 472 times).  Slot-prefixed claim ids make it unreachable
                // between well-behaved participants; this is the belt-and-braces end.
                if (txn.State != CoinClaimTransaction.Mismatched) return;
                port.State.clientClaims.Remove(result.ClaimId);
                ReleaseRejectedCoinClaim(port, txn);
                port.State.coinClaimMismatched++;
                if (ShouldLogCoinClaim(port)) port.LogBoth("Coin claim " + result.ClaimId + " answer mismatched (answer coin="
                    + result.CoinId + " txn coin=" + txn.CoinId + "): transaction terminated, not retried");
                return;
            }
            port.State.clientClaims.Remove(result.ClaimId);
            if (txn.State == CoinClaimTransaction.Rejected) ReleaseRejectedCoinClaim(port, txn);
            // #239 R2: a final "the coin is gone" answer ends this coin on this process
            // too - the transaction is already gone and the replica is retired instead
            // of being re-claimed on the next touch.
            if (txn.State == CoinClaimTransaction.Gone) ReleaseRejectedCoinClaim(port, txn);
            // Successful receipts wait for the authoritative commit/removal.
            // Rejection only re-arms another claim; it never credits a wallet.
            if (ShouldLogCoinClaim(port)) port.LogBoth("Coin claim " + result.ClaimId + " answered: coin=" + result.CoinId + " outcome="
                + CoinClaimOutcome.Name(result.Outcome) + " commit=" + result.CommitSeq
                + " attempts=" + txn.Attempts
                + " (" + txn.Describe() + ")");
        }

        private byte[] BuildCoinResult(Port port, CoinClaimResult result)
        {
            byte[] packet = new byte[Port.CoinResultPacketSize];
            CoinWords.U32(packet, 0, Port.Magic);
            packet[4] = Port.MsgCoinResult;
            packet[5] = Port.ProtocolRevision;
            CoinWords.U32(packet, 6, result.ClaimId);
            CoinWords.U32(packet, 10, result.CoinId);
            packet[14] = result.Outcome;
            CoinWords.U32(packet, 15, result.ResultRevision);
            CoinWords.U16(packet, 19, (ushort)Mathf.Clamp((int)result.Amount, 0, 10000));
            CoinWords.U64(packet, 21, result.CommitSeq);
            CoinWords.U64(packet, 29, unchecked((ulong)result.CumulativeEarned));
            return port.StampCoinPacket(packet);
        }

        private byte[] BuildClaimAnswer(Port port, uint claimId, uint coinId, byte outcome, uint revision, int amount,
            ulong commitSeq)
        {
            CoinClaimResult result = new CoinClaimResult();
            result.ClaimId = claimId;
            result.CoinId = coinId;
            result.Outcome = outcome;
            result.ResultRevision = revision;
            result.Amount = amount;
            result.CommitSeq = commitSeq;
            return BuildCoinResult(port, result);
        }

        // ---- the single income commit path (plan 6.2) ----

        // Host side: turn one real collection into one cumulative commit, apply
        // it locally through the same path the receivers use, and publish it with
        // per-receiver delivery state.
        internal int SweepFloorCoins(Port port, int floorGen, List<WorldCoin> scratch, ref int skipped)
        {
            scratch.Clear();
            foreach (KeyValuePair<uint, WorldCoin> pair in port.State.worldCoins)
            {
                WorldCoin coin = pair.Value;
                if (coin == null || coin.phase != Port.CoinPhaseGrounded || coin.floor != floorGen) continue;
                if (port.State.coinTerminals.IsTerminal(coin.coinId)) continue;
                if (coin.isMeta) { skipped++; continue; }
                scratch.Add(coin);
            }

            int coinsSwept = 0;
            for (int i = 0; i < scratch.Count; i++)
            {
                WorldCoin coin = scratch[i];
                int? credited = null;
                try
                {
                    if (coin.phase != Port.CoinPhaseGrounded || port.State.coinTerminals.IsTerminal(coin.coinId)) continue;
                    if (coin.personalOwnerSlot >= 0)
                        GrantPersonalCoinReturn(port, coin, (byte)coin.personalOwnerSlot, 0u, default(PeerHandle), out credited);
                    else
                        GrantTeamIncome(port, coin, 0, 0u, default(PeerHandle), out credited);
                }
                catch (Exception) { }
                if (credited.HasValue) coinsSwept += credited.Value;
                else skipped++;
            }
            return coinsSwept;
        }

        internal void GrantTeamIncome(Port port, WorldCoin coin, byte collectorSlot, uint claimId, PeerHandle claimant, out int? credited)
        {
            credited = null;
            port.TryRolloverHostCoins();
            if (coin == null || port.State.coinTerminals.IsTerminal(coin.coinId))
            {
                // P2-6 (H5): a claim whose coin is gone or already terminal used to return
                // here without any answer, so the claimant's transaction retried forever and
                // the coin was permanently lost to that player (the answer record may not
                // have survived a host change).  Every claim now gets a terminal answer: the
                // claim is rejected, the latch clears, and the transaction ends instead of
                // starving.  The wallet is untouched - nothing is minted.
                if (claimId != 0u)
                {
                    port.State.coinClaimTerminalRejects++;
                    // #239 R2: the coin is already terminal, so this answer is final:
                    // the claimant retires its replica instead of re-claiming a coin no
                    // commit can ever pay.
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    if (coin != null) port.State.coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(port, new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin != null ? coin.coinId : 0u,
                        Outcome = terminalState == CoinTerminalState.Collected ? CoinClaimOutcome.GoneCollected
                            : terminalState == CoinTerminalState.Expired ? CoinClaimOutcome.GoneExpired
                            : CoinClaimOutcome.RejectedGone,
                        ResultRevision = terminalRevision,
                        Amount = coin != null ? coin.amount : 0,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            if (!port.State.coinTerminals.CanMarkTerminal(coin.coinId))
            {
                port.State.coinIncomeProgress.RecordCapacityHold();
                return;
            }
            CoinOrigin origin = new CoinOrigin(coin.sourceEventId, coin.ordinal);
            uint contentHash = Port.CommitContentHash(port.IncomeBranch(), port.State.incomeLedger.CommitSeq + 1UL,
                port.State.incomeLedger.TotalCommitted + coin.amount, coin.coinId, coin.sourceEventId, coin.ordinal);
            IncomeCommit commit;
            if (!port.State.incomeLedger.TryCommit(coin.amount, coin.coinId, collectorSlot, origin, contentHash, out commit))
            {
                // The source key is already paid (another origin announced the
                // same event) or the dedup memory is full: never mint twice.
                port.State.coinCollectRejects++;
                if (ShouldLogCoinClaim(port)) port.LogBoth("Income commit refused: coin=" + coin.coinId + " origin=" + origin
                    + " dup=" + port.State.incomeLedger.DuplicateSourceEvents
                    + " conflicts=" + port.State.incomeLedger.SourceConflicts
                    + " holds=" + port.State.incomeLedger.HistoryHolds);
                IncomeCommit paid;
                bool known = port.State.incomeLedger.TryGetSourceCommit(origin, out paid);
                if (claimId != 0u)
                {
                    RecordAndSendClaimAnswer(port, new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = known ? CoinClaimOutcome.Duplicate : CoinClaimOutcome.Rejected,
                        ResultRevision = port.State.coinTerminals.RevisionOf(coin.coinId), Amount = coin.amount,
                        CommitSeq = known ? paid.CommitSeq : 0UL,
                        CumulativeEarned = known ? paid.CumulativeEarned : 0L,
                        SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
                }
                if (known)
                {
                    FinishCoin(port, coin, collectorSlot, paid.CommitSeq);
                    credited = 0;
                    port.HostAnnounceCoinRemoval(coin.coinId);
                }
                return;
            }
            credited = coin.amount;
            FinishCoin(port, coin, collectorSlot, commit.CommitSeq);
            commit.TerminalRevision = coin.revision;
            byte[] packet = port.BuildCoinGrant(commit, coin.amount);
            if (claimId != 0u)
                RecordAndSendClaimAnswer(port, new CoinClaimResult {
                    ClaimId = claimId, CoinId = coin.coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = coin.amount,
                    CommitSeq = commit.CommitSeq, CumulativeEarned = commit.CumulativeEarned,
                    SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
            ApplyIncomeCommit(port, commit, true);
            port.BroadcastRunPacket(packet);
            RegisterPendingIncomeCommit(port, commit, packet);
            port.LogBoth("Income commit " + commit.CommitSeq + ": +" + coin.amount
                + " (collector=slot" + collectorSlot + " claim=" + claimId
                + " cumulative=" + commit.CumulativeEarned + " origin=" + commit.Origin + ")");
        }

        // Personal wallet-spilled coins (Loot Bag / SpawnCurrencyManual): synchronized so
        // every peer sees them drop and can even help rescue them, but collected value returns
        // strictly to `coin.personalOwnerSlot` without entering `incomeLedger` or duplicating
        // across teammates.
        internal void GrantPersonalCoinReturn(Port port, WorldCoin coin, byte collectorSlot, uint claimId, PeerHandle claimant, out int? credited)
        {
            credited = null;
            port.TryRolloverHostCoins();
            if (coin == null || port.State.coinTerminals.IsTerminal(coin.coinId))
            {
                if (claimId != 0u)
                {
                    port.State.coinClaimTerminalRejects++;
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    if (coin != null) port.State.coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(port, new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin != null ? coin.coinId : 0u,
                        Outcome = terminalState == CoinTerminalState.Collected ? CoinClaimOutcome.GoneCollected
                            : terminalState == CoinTerminalState.Expired ? CoinClaimOutcome.GoneExpired
                            : CoinClaimOutcome.RejectedGone,
                        ResultRevision = terminalRevision,
                        Amount = coin != null ? coin.amount : 0,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            if (!port.State.coinTerminals.CanMarkTerminal(coin.coinId))
            {
                port.State.coinIncomeProgress.RecordCapacityHold();
                if (claimId != 0u)
                {
                    RecordAndSendClaimAnswer(port, new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = CoinClaimOutcome.Rejected,
                        ResultRevision = coin.revision,
                        Amount = coin.amount,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            if (WorldCoinPresentation.IsPersonalCoinExpired(coin))
            {
                bool expired = WorldCoinPresentation.TryExpireWorldCoin(port.State, coin);
                if (expired) port.HostAnnounceCoinRemoval(coin.coinId);
                else port.State.pendingCoinExpirations.Add(coin.coinId);
                if (claimId != 0u)
                {
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    port.State.coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(port, new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = expired ? CoinClaimOutcome.GoneExpired : CoinClaimOutcome.Expired,
                        ResultRevision = terminalRevision, Amount = coin.amount,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            FinishCoin(port, coin, collectorSlot, 0UL);
            int ownerSlot = coin.personalOwnerSlot;
            int amount = Mathf.Clamp(coin.amount, 0, 10000);
            PendingPersonalCoinCredit pending = null;
            Peer recipient = null;
            if (amount > 0 && ownerSlot == 0)
            {
                PlayerController hostPlayer = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (hostPlayer != null && hostPlayer.carriedConsumables != null)
                {
                    hostPlayer.carriedConsumables.Currency += amount;
                    credited = amount;
                    // The owner credit, not the flight target, owns the personal cue.
                    try
                    {
                        CurrencyPickup source = coin.pickup != null ? coin.pickup : port.CoinPickupFromWire(coin.pickupObjectId);
                        if (source != null)
                            port.TryPlayCoinAudio(Port.CoinPickupEventName(source.PickupObjectId), hostPlayer.gameObject);
                    }
                    catch (Exception) { /* Presentation cannot change the credit. */ }
                }
                else
                {
                    port.State.coinIncomeProgress.DeferPersonalCurrency(amount);
                    credited = amount;
                }
            }
            else if (amount > 0 && ownerSlot > 0)
            {
                pending = new PendingPersonalCoinCredit {
                    branch = port.IncomeBranch(), coinId = coin.coinId, revision = coin.revision,
                    ownerSlot = ownerSlot, ownerParticipantId = coin.announcedBy, collectorSlot = collectorSlot,
                    amount = amount, nextRetryAt = Time.unscaledTime + Port.CoinClaimRetrySeconds
                };
                recipient = PreparePersonalCredit(port, pending);
                if (pending.ownerParticipantId != Guid.Empty)
                {
                    port.State.pendingPersonalCoinCredits[coin.coinId] = pending;
                    credited = amount;
                    ownerSlot = pending.ownerSlot;
                }
            }
            if (credited.HasValue) port.State.personalCoinsReturned++;
            if (claimId != 0u)
                RecordAndSendClaimAnswer(port, new CoinClaimResult {
                    ClaimId = claimId, CoinId = coin.coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = coin.amount,
                    CommitSeq = 0UL, CumulativeEarned = 0L,
                    SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
            port.HostAnnounceCoinRemoval(coin.coinId);
            if (!credited.HasValue) return;
            if (recipient != null)
            {
                pending.attempts++;
                port.SendRunPacket(pending.packet, recipient.handle);
            }
            port.LogBoth("Personal coin " + coin.coinId + " returned: +" + amount
                + " to slot" + ownerSlot + " (collected by slot" + collectorSlot + ")");
        }

        internal void HandleCoinPersonalCredit(Port port, byte[] packet, Peer connection)
        {
            if (!port.Started) return;
            byte subType, ownerSlot, collectorSlot;
            Guid branch;
            uint coinId, revision;
            int amount;
            if (!PersonalCoinRules.TryRead(packet, Port.ProtocolRevision, out subType,
                out ownerSlot, out collectorSlot, out branch, out coinId, out revision, out amount)) return;
            Guid localBranch = port.IncomeBranch();
            if (localBranch == Guid.Empty || !branch.Equals(localBranch)) return;
            if (subType == PersonalCoinRules.SubTypeCredit)
            {
                if (!port.IsClient || port.LocalSlot <= 0 || ownerSlot != port.LocalSlot) return;
                PlayerController localPlayer = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (localPlayer == null || localPlayer.carriedConsumables == null) return;
                if (port.State.personalCoinCreditDedup.TryClaimCredit(branch, localBranch, port.LocalSlot, ownerSlot, coinId, amount))
                {
                    localPlayer.carriedConsumables.Currency += amount;
                    port.State.personalCoinsCreditsApplied++;
                    try { port.TryPlayCoinAudio(port.PersonalCoinPickupEventName(coinId, revision, ownerSlot, amount), localPlayer.gameObject); }
                    catch (Exception) { /* Still acknowledge the credited coin. */ }
                    port.LogBoth("Personal coin credit applied: coin=" + coinId + " +" + amount
                        + " (collected by slot" + collectorSlot + ")");
                }
                byte[] ack = PersonalCoinRules.BuildPacket(Port.Magic, Port.ProtocolRevision,
                    PersonalCoinRules.SubTypeAck, ownerSlot, collectorSlot,
                    localBranch, coinId, revision, amount);
                port.SendRunPacket(ack, port.ManualPeer);
                return;
            }
            if (subType == PersonalCoinRules.SubTypeAck)
            {
                if (!port.Hosting || connection == null || connection.assignedSlot != ownerSlot) return;
                PendingPersonalCoinCredit pending;
                if (port.State.pendingPersonalCoinCredits.TryGetValue(coinId, out pending)
                    && pending.revision == revision
                    && pending.branch.Equals(branch)
                    && pending.ownerParticipantId == connection.participantId)
                {
                    port.State.pendingPersonalCoinCredits.Remove(coinId);
                }
            }
        }

        // #239 A-G2: accepted-claim distance statistics (ring of 32 + max/last/count).  Evidence
        // only: no branch reads these values, and the claim decision above stays the 4-unit check.
        private void RecordCoinClaimAccepted(Port port, uint coinId, uint claimId, Vector2 claimerPos, Vector2 livePos, float poseAge, int refusals)
        {
            float distance = Vector2.Distance(claimerPos, livePos);
            port.State.coinClaimAcceptCount++;
            port.State.coinClaimAcceptDistanceLast = distance;
            if (distance > port.State.coinClaimAcceptDistanceMax) port.State.coinClaimAcceptDistanceMax = distance;
            port.State.coinClaimAcceptDistances[port.State.coinClaimAcceptRing] = distance;
            port.State.coinClaimAcceptRing = (port.State.coinClaimAcceptRing + 1) % port.State.coinClaimAcceptDistances.Length;
            if (ShouldLogCoinClaim(port))
                port.LogBoth("Coin claim accepted: coin=" + coinId + " claim=" + claimId
                    + " distance=" + distance.ToString("F1")
                    + " live=" + livePos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2"))
                    + " attempts=" + (refusals >= 0 ? refusals.ToString() : "-"));
        }

        private void RecordAndSendClaimAnswer(Port port, CoinClaimResult result, PeerHandle claimant)
        {
            CoinClaimResult stored;
            bool duplicate;
            if (!port.State.coinClaims.RecordOrAnswer(result, out stored, out duplicate) && !duplicate)
                port.State.coinClaimRejects++;
            if (claimant.IsValid) port.SendWorldPacket(BuildCoinResult(port, duplicate ? stored : result), claimant);
        }

        // The claimed coin becomes a terminal state and stops existing as a live
        // object; a late spawn/adopt for it is refused by the terminal ledger.
        // The collect animation is registered here, while the display copy still
        // resolves: removing the record first would leave the native coin in the
        // world with no flight to take it away.
        private void FinishCoin(Port port, WorldCoin coin, byte collectorSlot, ulong commitSeq)
        {
            if (!port.State.coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Collected, commitSeq)) return;
            coin.revision = port.State.coinTerminals.RevisionOf(coin.coinId);
            coin.phase = Port.CoinPhaseCollected;
            coin.collectorSlot = collectorSlot;
            port.StartCoinFlight(coin.coinId, collectorSlot);
            port.State.worldCoins.Remove(coin.coinId);
        }

        // Every process (host included) applies a commit through exactly this
        // function: the applicator decides, the native wallet and the journal are
        // the only side effects.
        internal void ApplyIncomeCommit(Port port, IncomeCommit commit, bool hostSide)
        {
            if (commit.BranchId != port.IncomeBranch())
            {
                port.State.coinIncomeProgress.RecordStaleBranch();
                if (port.State.coinIncomeProgress.IncomeStaleBranchRejects <= 3 || port.State.coinIncomeProgress.IncomeStaleBranchRejects % 50 == 0)
                    port.LogBoth("Income commit " + commit.CommitSeq + " refused: branch "
                        + WireSessionKey.ShortId(commit.BranchId) + " != local "
                        + WireSessionKey.ShortId(port.IncomeBranch())
                        + " (wallet=" + WireSessionKey.ShortId(port.LocalWallet().BranchId) + ")");
                return;
            }
            WalletApplication wallet = port.LocalWallet();
            bool ready = port.IncomeApplicationReady();
            bool importTerminal = !hostSide && commit.CoinId != 0u
                && commit.TerminalRevision > port.State.coinTerminals.CutRevision;
            if (!hostSide && commit.CoinId != 0u && (commit.TerminalRevision == 0u
                || (importTerminal && !port.State.coinTerminals.CanInstallTerminal(commit.CoinId,
                    CoinTerminalState.Collected, commit.TerminalRevision))))
            {
                HoldCoinGrant(port);
                return;
            }
            IncomeApplyResult result = IncomeApplicator.Apply(wallet, commit, ready);
            switch (result.Outcome)
            {
                case IncomeOutcome.Rejected:
                    port.State.coinIncomeProgress.RecordProtocolError();
                    return;
                case IncomeOutcome.StaleBranch:
                    port.State.coinIncomeProgress.RecordStaleBranch();
                    return;
                case IncomeOutcome.ProtocolError:
                    // Same commit number, different cumulative: this process and
                    // the host disagree about the commit, so it must not credit.
                    port.State.coinIncomeProgress.RecordProtocolError();
                    port.RequestIncomeBaseline("protocol-error");
                    return;
                case IncomeOutcome.RecoverRequired:
                    port.State.coinIncomeProgress.RecordRecoveryRequired();
                    port.RequestIncomeBaseline("cumulative-regression");
                    return;
                case IncomeOutcome.PendingNotReady:
                    port.State.coinIncomeProgress.RecordPendingNotReady();
                    return;
                case IncomeOutcome.Covered:
                    port.State.incomeCoveredDuplicates++;
                    break;
                case IncomeOutcome.Applied:
                    port.State.incomeAppliedCommits++;
                    if (result.Delta != 0L)
                    {
                        PlayerController player = GameManager.Instance != null
                            ? GameManager.Instance.PrimaryPlayer : null;
                        if (player != null && player.carriedConsumables != null)
                            player.carriedConsumables.Currency += (int)Math.Min(result.Delta, int.MaxValue);
                        port.State.coinIncomeProgress.RecordAppliedDelta(result.Delta);
                    }
                    break;
            }
            if (importTerminal)
            {
                bool alreadyTerminal = port.State.coinTerminals.IsTerminal(commit.CoinId);
                if (!port.State.coinTerminals.InstallTerminal(commit.CoinId, CoinTerminalState.Collected, commit.TerminalRevision))
                { HoldCoinGrant(port); return; }
                if (!alreadyTerminal) port.StartCoinFlight(commit.CoinId, commit.CollectorSlot);
            }
            if (result.NeedsPersist || wallet.Persist != PersistState.Clean) port.RequestIncomePersist();
            else if (port.IsClient) SendIncomeAck(port, commit.CommitSeq, Port.AckDurable);
            // A grant that arrived before the baseline is held, not dropped: the
            // retransmission or the baseline install will finish it.
        }

        internal void HoldCoinGrant(Port port)
        {
            port.State.coinIncomeProgress.RecordCapacityHold();
            port.State.InvalidatePair();
            if (port.Recovery.GameplayAllowed) port.Recovery.CancelInstall("coin-grant-incomplete");
            port.RequestIncomeBaseline("coin-grant-ledger");
        }

        internal void HandleCoinGrant(Port port, byte[] packet)
        {
            if (!port.IsClient || !port.AcceptCoinPacket(ref packet)) return;
            if (!port.IsClient || packet.Length != Port.CoinGrantPacketSize) return;
            IncomeCommit commit = new IncomeCommit();
            commit.BranchId = EnvelopeCodec.ReadGuid(packet, 6);
            commit.CommitSeq = BitConverter.ToUInt64(packet, 22);
            commit.CumulativeEarned = BitConverter.ToInt64(packet, 30);
            commit.CoinId = BitConverter.ToUInt32(packet, 38);
            commit.ContentHash = BitConverter.ToUInt32(packet, 42);
            commit.CollectorSlot = packet[48];
            commit.SourceEventId = BitConverter.ToUInt64(packet, 49);
            commit.Ordinal = BitConverter.ToUInt32(packet, 57);
            commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);
            if (!commit.IsValid)
            {
                port.State.coinIncomeProgress.RecordProtocolError();
                return;
            }
            ApplyIncomeCommit(port, commit, false);
            if (!port.State.incomeBaselineInstalled) port.RequestIncomeBaseline("grant-before-baseline");
        }

        internal byte WalletAckState(Port port)
        {
            WalletApplication wallet = port.LocalWallet();
            if (wallet.Persist == PersistState.Dirty || wallet.Persist == PersistState.Persisting
                || wallet.Persist == PersistState.Failed)
                return Port.AckInMemory;
            return Port.AckDurable;
        }

        // ---- per-receiver delivery and acknowledgement (plan 6.3/6.4) ----

        private void RegisterPendingIncomeCommit(Port port, IncomeCommit commit, byte[] packet)
        {
            PendingIncomeCommit pending = new PendingIncomeCommit();
            pending.commitSeq = commit.CommitSeq;
            pending.cumulativeEarned = commit.CumulativeEarned;
            pending.coinId = commit.CoinId;
            pending.packet = packet;
            pending.created = Time.unscaledTime;
            foreach (KeyValuePair<PeerHandle, Peer> pair in port.Peers)
            {
                Peer peer = pair.Value;
                if (peer.assignedSlot <= 0 || peer.assignedSlot > 3) continue;
                if (peer.lastRx >= Port.PeerTimeout) continue;
                PendingIncomeDelivery delivery = new PendingIncomeDelivery(
                    commit.CommitSeq, commit.CumulativeEarned, commit.CoinId, commit.CollectorSlot);
                delivery.Slot = (byte)peer.assignedSlot;
                delivery.Incarnation = peer.incarnationId;
                delivery.NextRetryAt = Time.unscaledTime + Port.CoinClaimRetrySeconds;
                pending.deliveries.Add(delivery);
            }
            port.State.pendingIncomeCommits[commit.CommitSeq] = pending;
        }

        internal void HandleCoinGrantAck(Port port, byte[] packet, Peer connection)
        {
            if (!port.Hosting || !port.AcceptCoinPacket(ref packet, connection, true)) return;
            if (!port.Hosting || packet.Length != Port.CoinGrantAckPacketSize) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            ulong durableCommit = BitConverter.ToUInt64(packet, 30);
            long durableEarned = BitConverter.ToInt64(packet, 38);
            uint walletRevision = BitConverter.ToUInt32(packet, 46);
            byte state = packet[50];
            // A baseline request (or a receiver that says its watermark is
            // inconsistent) is served first and deliberately before the branch
            // check: a client that has not installed a baseline yet does not know
            // this host's branch, which is exactly why it is asking.
            if (state == Port.AckNeedBaseline || state == Port.AckRecoverRequired)
            {
                if (connection != null)
                {
                    port.SendIncomeBaseline(connection, state == Port.AckRecoverRequired ? "recover-required" : "need-baseline");
                    if (state == Port.AckRecoverRequired) port.State.coinIncomeProgress.RecordRecoveryRequired();
                }
                return;
            }
            // The acknowledgement names its branch and its receiver: an ACK for
            // another branch, from an endpoint whose incarnation changed, or for
            // a commit this host never minted is refused (plan 6.4 rule 4).
            if (!branch.Equals(port.IncomeBranch()))
            {
                port.State.incomeAcksRejected++;
                return;
            }
            if (walletRevision == 0u)
            {
                // No wallet revision means no applied commit: this endpoint has
                // nothing to acknowledge.
                port.State.incomeAcksRejected++;
                return;
            }
            if (durableEarned < 0L || commitSeq > port.State.incomeLedger.CommitSeq)
            {
                // An acknowledgement for a commit this host never published, or
                // with a negative watermark, is refused (plan 6.4 rule 4).
                port.State.incomeAcksRejected++;
                return;
            }
            PendingIncomeCommit pending;
            if (!port.State.pendingIncomeCommits.TryGetValue(commitSeq, out pending)) return;
            for (int i = 0; i < pending.deliveries.Count; i++)
            {
                PendingIncomeDelivery delivery = pending.deliveries[i];
                if (connection == null || delivery.Slot != connection.assignedSlot) continue;
                if (!delivery.Incarnation.Equals(connection.incarnationId))
                {
                    port.State.incomeAcksRejected++;
                    return;
                }
                if (durableCommit >= delivery.CommitSeq)
                {
                    delivery.State = DeliveryState.Durable;
                    port.State.incomeAcksDurable++;
                }
                else
                {
                    // Applied in memory but not yet in the file: the delivery
                    // stays open and the host keeps retransmitting until the
                    // durable watermark covers it.
                    delivery.State = DeliveryState.InFlight;
                    port.State.incomeAcksSent++;
                }
                RetireFinishedDeliveries(port, commitSeq, pending);
                return;
            }
        }

        private void RetireFinishedDeliveries(Port port, ulong commitSeq, PendingIncomeCommit pending)
        {
            for (int i = 0; i < pending.deliveries.Count; i++)
                if (pending.deliveries[i].State == DeliveryState.Pending
                    || pending.deliveries[i].State == DeliveryState.InFlight)
                    return;
            port.State.pendingIncomeCommits.Remove(commitSeq);
            port.State.coinIncomeProgress.RecordDeliveryRetired();
        }

        internal void SendIncomeAck(Port port, ulong commitSeq, byte state)
        {
            if (!port.IsClient || port.LocalSlot <= 0 || !port.Started) return;
            WalletApplication wallet = port.LocalWallet();
            byte[] packet = new byte[Port.CoinGrantAckPacketSize];
            CoinWords.U32(packet, 0, Port.Magic);
            packet[4] = Port.MsgCoinGrantAck;
            packet[5] = Port.ProtocolRevision;
            Array.Copy(port.IncomeBranch().ToByteArray(), 0, packet, 6, 16);
            CoinWords.U64(packet, 22, commitSeq);
            CoinWords.U64(packet, 30, wallet.DurableAppliedCommit);
            CoinWords.U64(packet, 38, unchecked((ulong)wallet.DurableAppliedEarned));
            CoinWords.U32(packet, 46, wallet.WalletRevision);
            packet[50] = state;
            port.State.incomeAcksSent++;
            port.SendRunPacket(port.StampCoinPacket(packet), port.ManualPeer);
        }

        private Peer PreparePersonalCredit(Port port, PendingPersonalCoinCredit credit)
        {
            foreach (Peer peer in port.Peers.Values)
            {
                if (peer == null || peer.assignedSlot <= 0 || peer.lastRx >= Port.PeerTimeout
                    || peer.participantId == Guid.Empty) continue;
                if (credit.ownerParticipantId == Guid.Empty ? peer.assignedSlot != credit.ownerSlot
                    : peer.participantId != credit.ownerParticipantId) continue;
                if (credit.packet == null || peer.assignedSlot != credit.ownerSlot)
                {
                    credit.ownerParticipantId = peer.participantId;
                    credit.ownerSlot = peer.assignedSlot;
                    credit.packet = PersonalCoinRules.BuildPacket(Port.Magic, Port.ProtocolRevision,
                        PersonalCoinRules.SubTypeCredit, (byte)credit.ownerSlot, credit.collectorSlot,
                        credit.branch, credit.coinId, credit.revision, credit.amount);
                }
                return peer;
            }
            return null;
        }

        internal void TickPersonalCoinCredits(Port port, float now)
        {
            Guid currentBranch = port.IncomeBranch();
            List<uint> retiredCredits = null;
            foreach (KeyValuePair<uint, PendingPersonalCoinCredit> pair in port.State.pendingPersonalCoinCredits)
            {
                PendingPersonalCoinCredit credit = pair.Value;
                if (credit.branch != currentBranch)
                {
                    if (retiredCredits == null) retiredCredits = new List<uint>();
                    retiredCredits.Add(pair.Key);
                    continue;
                }
                if (now < credit.nextRetryAt) continue;
                Peer recipient = PreparePersonalCredit(port, credit);
                if (recipient == null) continue;
                credit.attempts++;
                credit.nextRetryAt = now + (credit.attempts > Port.CoinDeliveryAttemptBudget
                    ? Port.CoinDeliverySlowRetrySeconds : Port.CoinClaimRetrySeconds);
                port.SendRunPacket(credit.packet, recipient.handle);
            }
            if (retiredCredits != null)
                foreach (uint id in retiredCredits) port.State.pendingPersonalCoinCredits.Remove(id);
        }
    }
}
