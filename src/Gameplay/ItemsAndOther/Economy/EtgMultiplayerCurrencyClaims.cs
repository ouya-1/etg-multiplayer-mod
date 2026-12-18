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
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPickupShare = 0x58;
        private const byte MsgPickupShareResult = 0x59;
        private readonly HashSet<int> publishedPickupIds = new HashSet<int>();
        private readonly PickupShareInputLatchCore pickupShareInputLatch = new PickupShareInputLatchCore();
        private bool shareKeyConsumed { get { return pickupShareInputLatch.IsConsumed; } }
        private long pickupSharesCommitted;

        private sealed class PickupShareInputLatchCore
        {
            private bool shareKeyConsumed;

            internal bool IsConsumed { get { return shareKeyConsumed; } }
            internal void ConsumePress() { shareKeyConsumed = true; }
            internal void ReleasePress() { shareKeyConsumed = false; }
        }

        private static bool ReadShareKey(bool pressedThisFrame)
        {
            EtgMultiplayerPlugin plugin = Instance;
            KeyCode key = plugin != null && plugin.cfgShareKey != null
                ? plugin.cfgShareKey.Value : KeyCode.F;
            return pressedThisFrame ? Input.GetKeyDown(key) : Input.GetKey(key);
        }

        private bool CanUsePickupSharing()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            return sessionStarted && player != null && LocalVitalsReady() && !gm.IsPaused && !GameManager.IsBossIntro
                && !CheckpointLocalBlocked
                && !clientBossIntro && !panelOpen && !localDowned && !settlementPending && !settlementFinalized
                && player.CurrentInputState == PlayerInputState.AllInput
                && !player.IsInputOverridden
                && FindLocalRescueTarget(player) < 0;
        }

        private NetPickup NearestPrivatePickup()
        {
            if (!CanUsePickupSharing()) return null;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Vector2 position = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            return PickupSharingService.Nearest<NetPickup, SharingPort>(new SharingPort(this), netPickupsById.Values, player, position);
        }

        private NetPickup PrivatePickupToShare()
        {
            // V 手动切换后，详情、描边和 F 共享必须指向同一件；自动模式仍取最近私有物。
            // 两种模式都先过同一个可用性闸门（倒地/暂停/结算时提示不该说“F 共享”）。
            if (!CanUsePickupSharing()) return null;
            if (pickupHighlightManual)
            {
                PickupHighlightCandidate selected;
                if (TryGetSelectedPickupHighlight(out selected))
                {
                    NetPickup entry = null;
                    RewardPedestal ped = selected.native as RewardPedestal;
                    bool found = ped != null
                        ? pedestalPickups.TryGetValue(ped, out entry)
                        : (selected.pickup != null && netPickupsByObject.TryGetValue(selected.pickup.GetInstanceID(), out entry));
                    if (found && entry != null && entry.owner == participantId && entry.owner != Guid.Empty
                        && !entry.claimed && !entry.pendingClaim && PickupPresentationActive(entry)
                        && PickupShareRoomMatch(GameManager.Instance.PrimaryPlayer.CurrentRoom, entry.position.GetAbsoluteRoom()))
                        return entry;
                }
                return null;
            }
            return NearestPrivatePickup();
        }

        private void TickPickupSharingInput()
        {
            if (!ReadShareKey(false)) pickupShareInputLatch.ReleasePress();
            if (!ReadShareKey(true) || !CanUsePickupSharing()) return;
            NetPickup entry = PrivatePickupToShare();
            if (entry == null) return;
            pickupShareInputLatch.ConsumePress();
            RequestPickupSharing(entry.netId);
        }

        private bool RequestPickupSharing(int id)
        {
            return PickupSharingService.Request<NetPickup, SharingPort>(new SharingPort(this), id);
        }

        private static bool IsSecretRoom(RoomHandler room) { return PickupSharingService.IsSecretRoom(room); }
        private static bool IsOpenedSecretRoom(RoomHandler room) { return PickupSharingService.IsOpenedSecretRoom(room); }
        private static bool PickupShareRoomMatch(RoomHandler a, RoomHandler b) { return PickupSharingService.PickupShareRoomMatch(a, b); }

        private bool PickupShareInReach(int slot, NetPickup entry)
        {
            Vector2 position;
            if ((entry.pedestalVariant == 0 && (entry.pickup == null || entry.pickup.IsBeingSold))
                || IsCoopDown(slot) || !TryCoopPosition(slot, out position)) return false;
            GameManager gm = GameManager.Instance;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            IntVector2 ground = entry.position.ToIntVector2(VectorConversions.Floor);
            DungeonData data = gm.Dungeon.data;
            if (!PickupSharingService.WithinRadius((position - entry.position).sqrMagnitude)) return false;
            if (!data.CheckInBoundsAndValid(cell) || !data.CheckInBoundsAndValid(ground)) return false;
            return PickupShareRoomMatch(data.GetAbsoluteRoomFromPosition(cell), data.GetAbsoluteRoomFromPosition(ground));
        }

        private void SendPickupShare(NetPickup entry)
        {
            entry.shareSentAt = Time.unscaledTime;
            SendWorldPacket(BuildPickupControl(MsgPickupShare, entry.netId), manualPeer);
        }

        private void PublishPickupDefinition(NetPickup entry)
        {
            byte[] packet = null;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
                    && (entry.owner == Guid.Empty || peer.participantId == entry.owner))
                {
                    if (packet == null)
                    {
                        packet = BuildPickupMessage(MsgPickupSpawn, entry.netId, entry.state, entry.position, entry.owner, 0);
                        if (packet == null) return;
                        packet[23] = entry.pedestalVariant;
                    }
                    SendWorldPacket(packet, peer.handle);
                }
        }

        private void ShowPublishedPickup(NetPickup entry)
        {
            entry.owner = Guid.Empty;
            entry.pendingShare = false;
            publishedPickupIds.Add(entry.netId);
            if (entry.pedestalVariant != 0) { EnsurePedestalView(entry); return; }
            if (entry.pickup == null) return;
            if (entry.hiddenDropRenderers != null)
            {
                entry.pickup.enabled = true;
                Gun droppedGun = entry.pickup as Gun;
                if (droppedGun != null) droppedGun.RegisterMinimapIcon();
                foreach (Renderer renderer in entry.hiddenDropRenderers)
                    if (renderer != null) renderer.enabled = true;
                entry.hiddenDropRenderers = null;
                entry.position = entry.pickup.transform.position;
            }
            GameObject root = entry.debris != null ? entry.debris.gameObject : entry.pickup.gameObject;
            root.SetActive(true);
            AlignSharedPickup(entry);
            IPlayerInteractable interactable = entry.pickup as IPlayerInteractable;
            if (interactable != null && !RoomHandler.unassignedInteractableObjects.Contains(interactable))
            {
                RoomHandler room = entry.position.GetAbsoluteRoom();
                if (room != null && !room.IsRegistered(interactable)) room.RegisterInteractable(interactable);
                if (room != null && room.connectedRooms != null)
                {
                    for (int i = 0; i < room.connectedRooms.Count; i++)
                    {
                        RoomHandler adj = room.connectedRooms[i];
                        if ((IsOpenedSecretRoom(adj) || IsOpenedSecretRoom(room)) && !adj.IsRegistered(interactable))
                            adj.RegisterInteractable(interactable);
                    }
                }
            }
        }

        private void HandlePickupShare(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!hosting || IsClient || !peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            int id = BitConverter.ToInt32(packet, 8);
            bool accepted = PickupSharingService.Authorize<NetPickup, SharingPort>(new SharingPort(this), id, peer.participantId, peer.assignedSlot);
            byte[] result = BuildPickupControl(MsgPickupShareResult, id);
            result[12] = accepted ? (byte)1 : (byte)0;
            SendWorldPacket(result, source);
        }

        private void HandlePickupShareResult(byte[] packet)
        {
            PickupSharingService.ApplyResult<NetPickup, SharingPort>(new SharingPort(this), packet);
        }

        // Native pickup/peer access only. This adapter deliberately does not touch the coin claim ledger.
        private struct SharingPort : PickupSharingService.Port<NetPickup>
        {
            private readonly EtgMultiplayerPlugin p;
            internal SharingPort(EtgMultiplayerPlugin plugin) { p = plugin; }
            public bool CanUse() { return p.CanUsePickupSharing(); }
            public bool Find(int id, out NetPickup entry) { return p.netPickupsById.TryGetValue(id, out entry); }
            public Guid LocalOwner { get { return p.participantId; } }
            public bool Client { get { return p.IsClient; } }
            public int LocalSlot { get { return p.mySlot; } }
            public Guid Owner(NetPickup e) { return e.owner; }
            public bool Claimed(NetPickup e) { return e.claimed; }
            public bool PendingClaim(NetPickup e) { return e.pendingClaim; }
            public bool Pending(NetPickup e) { return e.pendingShare; }
            public void SetPending(NetPickup e, bool value) { e.pendingShare = value; }
            public bool Reach(int slot, NetPickup e) { return p.PickupShareInReach(slot, e); }
            public void Send(NetPickup e) { p.SendPickupShare(e); }
            public int Id(NetPickup e) { return e.netId; }
            public bool Active(NetPickup e) { return PickupPresentationActive(e); }
            public Vector2 Position(NetPickup e) { return e.position; }
            public RoomHandler Room(Vector2 ground) { return ground.GetAbsoluteRoom(); }
            public bool HasOutcome(NetPickup e) { return p.pickupOutcomes.ContainsKey(e.netId); }
            public void Rainbow(NetPickup e) { p.CommitRainbowChoice(e); }
            public void Show(NetPickup e) { p.ShowPublishedPickup(e); }
            public void CountAndLog(NetPickup e) {
                p.pickupSharesCommitted++;
                p.LogBoth("Pickup shared explicitly: netId=" + e.netId + " id=" + e.pickupObjectId);
            }
            public void Publish(NetPickup e) { p.PublishPickupDefinition(e); }
            public bool Settling { get { return p.settlementPending || p.settlementFinalized; } }
        }

        // ---- claim transaction (plan 6.4 rules 1-3) ----

        // The touch opens a transaction with its own id.  Until an answer
        // arrives the coin stays un-pickable (no local mint, no second claim
        // path) and the transaction is retried; exhausting the fast budget is a
        // visible pending-recovery state, not a silent local credit.
        private void BeginLocalCoinClaim(WorldCoin coin, PlayerController player)
        {
            if (currencyState.coinTerminals.IsTerminal(coin.coinId) || coin.phase != CoinPhaseGrounded) return;
            foreach (CoinClaimTransaction pending in currencyState.clientClaims.Values)
                if (pending.CoinId == coin.coinId) return;
            if (Time.unscaledTime < coin.claimRetryAt)
            {
                if (coin.pickup != null) ResetCoinPickupLatch(coin.pickup);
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
            if (coin.claimAttempts > CoinClaimAttemptBudget)
            {
                coin.claimRetryAt = Time.unscaledTime + CoinClaimSlowRetrySeconds;
                if (!coin.claimStarved)
                {
                    coin.claimStarved = true;
                    currencyState.coinIncomeProgress.RecordClaimStarved();
                    LogBoth("Coin " + coin.coinId + " claim attempts reached the "
                        + CoinClaimAttemptBudget + "-attempt budget: fast re-claims stop,"
                        + " slow retry every " + CoinClaimSlowRetrySeconds + "s (attempts="
                        + coin.claimAttempts + " refusals=" + coin.claimRejects + ")");
                }
            }
            CoinClaimTransaction txn = new CoinClaimTransaction();
            txn.ClaimId = NextCoinClaimId();
            txn.CoinId = coin.coinId;
            txn.State = CoinClaimTransaction.Open;
            txn.Latched = true;
            txn.FirstSentAt = Time.unscaledTime;
            txn.OriginalReceivedAt = Time.unscaledTime;
            txn.Attempts = 1;
            txn.NextRetryAt = Time.unscaledTime + CoinClaimRetrySeconds;
            currencyState.clientClaims[txn.ClaimId] = txn;
            // Hold the coin: the native pickup path must not run while the
            // claim is unresolved.
            if (coin.pickup != null)
            {
                coin.pickup.PreventPickup = true;
                ResetCoinPickupLatch(coin.pickup);
            }
            SendWorldPacket(BuildCoinClaim(coin.coinId, txn.ClaimId, player.CenterPosition),
                manualPeer);
        }

        private bool ShouldLogCoinClaim()
        {
            float now = Time.unscaledTime;
            if (currencyState.coinClaimLogBurst >= 8 && now < currencyState.coinClaimLogNextAt) return false;
            if (currencyState.coinClaimLogBurst < 8) currencyState.coinClaimLogBurst++;
            currencyState.coinClaimLogNextAt = now + 5f;
            return true;
        }

        private void ReleaseRejectedCoinClaim(CoinClaimTransaction txn)
        {
            WorldCoin coin;
            // A final refusal retires this display. A retained authority record
            // keeps its real terminal state; a missing record needs the baseline.
            if (txn.State == CoinClaimTransaction.Gone)
            {
                bool retained = txn.TerminalState != 0 && currencyState.coinTerminals.InstallTerminal(txn.CoinId,
                    txn.TerminalState, txn.ResultRevision);
                DestroyCoinReplica(txn.CoinId);
                if (!retained)
                {
                    currencyState.InvalidatePair();
                    if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-gone-incomplete");
                    RequestIncomeBaseline("coin-gone-ledger");
                }
                currencyState.coinClaimGoneRejects++;
                LogBoth("Coin claim " + txn.ClaimId + " answered gone: coin=" + txn.CoinId
                    + " terminal=" + txn.TerminalState + " revision=" + txn.ResultRevision
                    + " attempts=" + txn.Attempts + " (no further claims)");
                return;
            }
            if (!currencyState.worldCoins.TryGetValue(txn.CoinId, out coin) || coin.pickup == null
                || currencyState.coinTerminals.IsTerminal(txn.CoinId) || coin.phase != CoinPhaseGrounded) return;
            foreach (CoinClaimTransaction pending in currencyState.clientClaims.Values)
                if (pending.CoinId == txn.CoinId) return;
            float retryAt = Time.unscaledTime + CoinRejectedTouchRetrySeconds;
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
            ResetCoinPickupLatch(coin.pickup);
            coin.pickup.PreventPickup = false;
        }

        private void HandleCoinClaim(byte[] packet, Peer connection)
        {
            if (!hosting || !AcceptCoinPacket(ref packet, connection)) return;
            if (!hosting || packet.Length != CoinClaimPacketSize || connection == null) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            uint claimId = BitConverter.ToUInt32(packet, 10);
            Vector2 at = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            if (claimId == 0u || connection.assignedSlot < 1 || connection.assignedSlot > 3
                || CoinClaimIdNamespace.SlotOf(claimId) != connection.assignedSlot
                || CoinClaimIdNamespace.CounterOf(claimId) == 0u || !IsFinite(at.x) || !IsFinite(at.y)) return;

            if (currentEnvelopeBinding != connection.originBinding) return;
            currencyState.coinClaims.BindIncarnation((byte)connection.assignedSlot, connection.incarnationId);

            // A repeat of a claim id we already answered is answered from the
            // record: the coin is not granted twice and the claimant's latch
            // does get cleared (the frozen path returned nothing).
            CoinClaimResult previous;
            if (currencyState.coinClaims.TryGet(claimId, out previous))
            {
                SendWorldPacket(BuildCoinResult(previous), connection.handle);
                // Accepted meta claims have no income commit: only a removal can
                // settle their retry. The receipt predates FinishCoin's revision.
                if (previous.Outcome == CoinClaimOutcome.Accepted && previous.CommitSeq == 0UL
                    && currencyState.coinTerminals.IsTerminal(previous.CoinId)) HostAnnounceCoinRemoval(previous.CoinId);
                currencyState.coinClaimDuplicatesAnswered++;
                // Worth a line: a claimant whose id collides with another
                // participant's gets an answer for a different coin, and its
                // transaction then retries forever (weak80 T05-02 path).
                if (ShouldLogCoinClaim()) LogBoth("Coin claim " + claimId + " duplicate answered: stored coin=" + previous.CoinId
                    + " outcome=" + CoinClaimOutcome.Name(previous.Outcome)
                    + " requested coin=" + coinId + " slot=" + connection.assignedSlot);
                return;
            }
            currencyState.coinClaimsReceived++;

            WorldCoin coin;
            int slot = connection.assignedSlot;
            bool found = currencyState.worldCoins.TryGetValue(coinId, out coin);
            byte terminalState;
            uint terminalRevision;
            bool terminal = currencyState.coinTerminals.TryGet(coinId, out terminalState, out terminalRevision)
                && terminalState != CoinTerminalState.Grounded;
            // #239 R2: "this coin is not here (any more)" has to be answered
            // differently from "you are too far away".  `Rejected` re-arms the claim,
            // so answering a missing coin that way is what made one client re-claim a
            // coin the host had already retired for as long as it stayed in the world.
            // Coin ids are allocated monotonically and never reused, so an id below
            // `nextCoinId` was minted here and cannot come back: final.  An id this
            // host never minted is only an unknown/stale claim and stays retryable.
            bool gone = terminal || (!found && coinId != 0u && coinId < currencyState.nextCoinId);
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
                if (IsFinite(live.x) && IsFinite(live.y)) livePos = live;
            }
            Vector2 claimerPos = at;
            int claimerFloor = coin != null ? coin.floor : myFloor;
            float poseAge = -1f;
            Peer player;
            if (valid && remotePlayers.TryGetValue(slot, out player) && player.hasPos)
            {
                // Validate against the authoritative pose, never against the
                // claim packet's own position - unless that sample is stale.  The
                // pose stream is unreliable, so under packet loss the host's
                // position for a running player can be a second behind; the coin's
                // identity, value and terminal state stay host-authoritative
                // either way, so an old sample must not turn a real pickup into a
                // rejection.
                claimerPos = player.lastPos;
                claimerFloor = player.floor;
                poseAge = Time.unscaledTime - player.poseUpdatedAt;
                if (poseAge > CoinClaimPoseFreshSeconds
                    && IsFinite(at.x) && IsFinite(at.y)
                    && (at - livePos).sqrMagnitude <= CoinClaimMaxDistanceSq)
                {
                    claimerPos = at;
                    currencyState.coinClaimStalePoseAccepts++;
                }
            }
            // #20261129-5 / Batch3 #2: Tighten magnet exemption: never exempt personal coins or meta,
            // require mover.enabled, same room, and within 9u of livePos or registeredPos.
            bool coinMagnetWithin = false;
            if (found && !coin.isMeta && coin.personalOwnerSlot < 0 && coin.pickup != null)
            {
                PickupMover mover = coin.cachedMover != null ? coin.cachedMover : coin.pickup.GetComponent<PickupMover>();
                if (mover != null && mover.enabled
                    && ((claimerPos - livePos).sqrMagnitude <= CoinMagnetMaxDistanceSq
                        || (claimerPos - registeredPos).sqrMagnitude <= CoinMagnetMaxDistanceSq))
                {
                    Dungeonator.RoomHandler coinRoom = CoinAttractRoomAt(livePos);
                    Dungeonator.RoomHandler claimerRoom = CoinAttractRoomAt(claimerPos);
                    if (coinRoom == null || claimerRoom == null || ReferenceEquals(coinRoom, claimerRoom))
                        coinMagnetWithin = true;
                }
            }
            bool withinRange = (claimerPos - livePos).sqrMagnitude <= CoinClaimMaxDistanceSq
                || (claimerPos - registeredPos).sqrMagnitude <= CoinClaimMaxDistanceSq
                || coinMagnetWithin;
            // Meta currency also collects natively when its player leaves the room.
            if (!valid || claimerFloor != coin.floor
                || (!coin.isMeta && !withinRange)
                || IsCoopDown(slot))
            {
                currencyState.coinCollectRejects++;
                if (coin != null) coin.claimRejects++;
                // #2361: a remote replica can have moved rooms since the last
                // spawn refresh. Repair its position, never relax the range gate.
                bool repairPose = valid && !withinRange && claimerFloor == coin.floor
                    && !coin.isMeta && coin.personalOwnerSlot < 0 && !IsCoopDown(slot)
                    && coin.phase == CoinPhaseGrounded && coin.pickup != null;
                // The rejection is recorded too: a duplicate of the same claim
                // gets the same answer instead of a second look.
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coinId,
                    Outcome = terminal ? (terminalState == CoinTerminalState.Collected
                        ? CoinClaimOutcome.GoneCollected : CoinClaimOutcome.GoneExpired)
                        : gone ? CoinClaimOutcome.RejectedGone : CoinClaimOutcome.Rejected,
                    ResultRevision = terminal ? terminalRevision : 0u,
                    Amount = coin != null ? coin.amount : 0 }, connection.handle);
                if (repairPose)
                {
                    ReleaseHostCoinAttract(coin, Time.unscaledTime);
                    if (currencyState.coinTerminals.IssueGroundedPose(coin.coinId, ref coin.revision))
                        SendWorldPacket(BuildCoinSpawn(coin), connection.handle);
                }
                // #239 R1/R2 diagnostics: `live` is the pose the check used, `reg` the
                // registered entry pose (the old source of the check), `poseAge` the age
                // of the authoritative player sample (- = no sample), and `attempts` how
                // many claims this coin has been refused already (- = the coin is not in
                // this host's live set, so there is no per-coin count to report).
                if (ShouldLogCoinClaim()) LogBoth("Coin claim rejected: coin=" + coinId + " claim=" + claimId + " slot=" + slot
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
            RecordCoinClaimAccepted(coinId, claimId, claimerPos, livePos, poseAge,
                coin != null ? coin.claimRejects : -1);
            // #239 R1 evidence: a coin that used to be refused now lands, with the
            // distance that the live pose produced next to the registered pose it was
            // measured against before.
            if (coin.claimRejects > 0 && currencyState.coinClaimLateAccepts < 8)
            {
                currencyState.coinClaimLateAccepts++;
                LogBoth("Coin claim accepted after " + coin.claimRejects + " refusals: coin=" + coinId
                    + " claim=" + claimId + " distance=" + Vector2.Distance(claimerPos, livePos).ToString("F1")
                    + " live=" + livePos + " reg=" + registeredPos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2")));
            }
            if (coin.isMeta)
            {
                // 元货币为每人独立拾取：对兼容旧协议的 claim 只回复 Accepted、不进本局账本、
                // 也不全局终态移除，防止删除主机与其余客机的同类霸权币。
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = 0, CommitSeq = 0UL,
                    CumulativeEarned = 0L, SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal },
                    connection.handle);
                currencyState.metaCoinClaimsServed++;
                LogBoth("Meta coin " + coinId + " claim acknowledged for slot=" + slot
                    + " claim=" + claimId + " without global removal.");
                return;
            }
            if (coin.personalOwnerSlot >= 0)
                GrantPersonalCoinReturn(coin, (byte)slot, claimId, connection.handle);
            else
                GrantTeamIncome(coin, (byte)slot, claimId, connection.handle);
        }

        private void HandleCoinResult(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinResultPacketSize) return;
            CoinClaimResult result = new CoinClaimResult();
            result.ClaimId = BitConverter.ToUInt32(packet, 6);
            result.CoinId = BitConverter.ToUInt32(packet, 10);
            result.Outcome = packet[14];
            result.ResultRevision = BitConverter.ToUInt32(packet, 15);
            result.Amount = BitConverter.ToUInt16(packet, 19);
            result.CommitSeq = BitConverter.ToUInt64(packet, 21);
            result.CumulativeEarned = BitConverter.ToInt64(packet, 29);
            CoinClaimTransaction txn;
            if (!currencyState.clientClaims.TryGetValue(result.ClaimId, out txn)) return;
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
                currencyState.clientClaims.Remove(result.ClaimId);
                ReleaseRejectedCoinClaim(txn);
                currencyState.coinClaimMismatched++;
                if (ShouldLogCoinClaim()) LogBoth("Coin claim " + result.ClaimId + " answer mismatched (answer coin="
                    + result.CoinId + " txn coin=" + txn.CoinId + "): transaction terminated, not retried");
                return;
            }
            currencyState.clientClaims.Remove(result.ClaimId);
            if (txn.State == CoinClaimTransaction.Rejected) ReleaseRejectedCoinClaim(txn);
            // #239 R2: a final "the coin is gone" answer ends this coin on this process
            // too - the transaction is already gone and the replica is retired instead
            // of being re-claimed on the next touch.
            if (txn.State == CoinClaimTransaction.Gone) ReleaseRejectedCoinClaim(txn);
            // Successful receipts wait for the authoritative commit/removal.
            // Rejection only re-arms another claim; it never credits a wallet.
            if (ShouldLogCoinClaim()) LogBoth("Coin claim " + result.ClaimId + " answered: coin=" + result.CoinId + " outcome="
                + CoinClaimOutcome.Name(result.Outcome) + " commit=" + result.CommitSeq
                + " attempts=" + txn.Attempts
                + " (" + txn.Describe() + ")");
        }

        private byte[] BuildCoinResult(CoinClaimResult result)
        {
            byte[] packet = new byte[CoinResultPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinResult;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = result.ClaimId }.Put32(packet, 6);
            new StatsBytes { U32 = result.CoinId }.Put32(packet, 10);
            packet[14] = result.Outcome;
            new StatsBytes { U32 = result.ResultRevision }.Put32(packet, 15);
            new StatsBytes { U16 = (ushort)Mathf.Clamp((int)result.Amount, 0, 10000) }.Put16(packet, 19);
            new StatsBytes { U64 = result.CommitSeq }.Put64(packet, 21);
            new StatsBytes { U64 = unchecked((ulong)result.CumulativeEarned) }.Put64(packet, 29);
            return StampCoinPacket(packet);
        }

        private byte[] BuildClaimAnswer(uint claimId, uint coinId, byte outcome, uint revision, int amount,
            ulong commitSeq)
        {
            CoinClaimResult result = new CoinClaimResult();
            result.ClaimId = claimId;
            result.CoinId = coinId;
            result.Outcome = outcome;
            result.ResultRevision = revision;
            result.Amount = amount;
            result.CommitSeq = commitSeq;
            return BuildCoinResult(result);
        }

        // ---- the single income commit path (plan 6.2) ----

        // Host side: turn one real collection into one cumulative commit, apply
        // it locally through the same path the receivers use, and publish it with
        // per-receiver delivery state.
        private void GrantTeamIncome(WorldCoin coin, byte collectorSlot, uint claimId, PeerHandle claimant)
        {
            TryRolloverHostCoins();
            if (coin == null || currencyState.coinTerminals.IsTerminal(coin.coinId))
            {
                // P2-6 (H5): a claim whose coin is gone or already terminal used to return
                // here without any answer, so the claimant's transaction retried forever and
                // the coin was permanently lost to that player (the answer record may not
                // have survived a host change).  Every claim now gets a terminal answer: the
                // claim is rejected, the latch clears, and the transaction ends instead of
                // starving.  The wallet is untouched - nothing is minted.
                if (claimId != 0u)
                {
                    currencyState.coinClaimTerminalRejects++;
                    // #239 R2: the coin is already terminal, so this answer is final:
                    // the claimant retires its replica instead of re-claiming a coin no
                    // commit can ever pay.
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    if (coin != null) currencyState.coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(new CoinClaimResult {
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
            if (!currencyState.coinTerminals.CanMarkTerminal(coin.coinId))
            {
                currencyState.coinIncomeProgress.RecordCapacityHold();
                return;
            }
            CoinOrigin origin = new CoinOrigin(coin.sourceEventId, coin.ordinal);
            uint contentHash = CommitContentHash(IncomeBranch(), currencyState.incomeLedger.CommitSeq + 1UL,
                currencyState.incomeLedger.TotalCommitted + coin.amount, coin.coinId, coin.sourceEventId, coin.ordinal);
            IncomeCommit commit;
            if (!currencyState.incomeLedger.TryCommit(coin.amount, coin.coinId, collectorSlot, origin, contentHash, out commit))
            {
                // The source key is already paid (another origin announced the
                // same event) or the dedup memory is full: never mint twice.
                currencyState.coinCollectRejects++;
                if (ShouldLogCoinClaim()) LogBoth("Income commit refused: coin=" + coin.coinId + " origin=" + origin
                    + " dup=" + currencyState.incomeLedger.DuplicateSourceEvents
                    + " conflicts=" + currencyState.incomeLedger.SourceConflicts
                    + " holds=" + currencyState.incomeLedger.HistoryHolds);
                IncomeCommit paid;
                bool known = currencyState.incomeLedger.TryGetSourceCommit(origin, out paid);
                if (claimId != 0u)
                {
                    RecordAndSendClaimAnswer(new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = known ? CoinClaimOutcome.Duplicate : CoinClaimOutcome.Rejected,
                        ResultRevision = currencyState.coinTerminals.RevisionOf(coin.coinId), Amount = coin.amount,
                        CommitSeq = known ? paid.CommitSeq : 0UL,
                        CumulativeEarned = known ? paid.CumulativeEarned : 0L,
                        SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
                }
                if (known)
                {
                    FinishCoin(coin, collectorSlot, paid.CommitSeq);
                    HostAnnounceCoinRemoval(coin.coinId);
                }
                return;
            }
            FinishCoin(coin, collectorSlot, commit.CommitSeq);
            commit.TerminalRevision = coin.revision;
            byte[] packet = BuildCoinGrant(commit, coin.amount);
            if (claimId != 0u)
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coin.coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = coin.amount,
                    CommitSeq = commit.CommitSeq, CumulativeEarned = commit.CumulativeEarned,
                    SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
            ApplyIncomeCommit(commit, true);
            BroadcastRunPacket(packet);
            RegisterPendingIncomeCommit(commit, packet);
            LogBoth("Income commit " + commit.CommitSeq + ": +" + coin.amount
                + " (collector=slot" + collectorSlot + " claim=" + claimId
                + " cumulative=" + commit.CumulativeEarned + " origin=" + commit.Origin + ")");
        }

        // Personal wallet-spilled coins (Loot Bag / SpawnCurrencyManual): synchronized so
        // every peer sees them drop and can even help rescue them, but collected value returns
        // strictly to `coin.personalOwnerSlot` without entering `incomeLedger` or duplicating
        // across teammates.
        private void GrantPersonalCoinReturn(WorldCoin coin, byte collectorSlot, uint claimId, PeerHandle claimant)
        {
            TryRolloverHostCoins();
            if (coin == null || currencyState.coinTerminals.IsTerminal(coin.coinId))
            {
                if (claimId != 0u)
                {
                    currencyState.coinClaimTerminalRejects++;
                    byte terminalState = 0;
                    uint terminalRevision = 0u;
                    if (coin != null) currencyState.coinTerminals.TryGet(coin.coinId, out terminalState, out terminalRevision);
                    RecordAndSendClaimAnswer(new CoinClaimResult {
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
            if (!currencyState.coinTerminals.CanMarkTerminal(coin.coinId))
            {
                currencyState.coinIncomeProgress.RecordCapacityHold();
                if (claimId != 0u)
                {
                    RecordAndSendClaimAnswer(new CoinClaimResult {
                        ClaimId = claimId, CoinId = coin.coinId,
                        Outcome = CoinClaimOutcome.Rejected,
                        ResultRevision = coin.revision,
                        Amount = coin.amount,
                        CommitSeq = 0UL, CumulativeEarned = 0L }, claimant);
                }
                return;
            }
            FinishCoin(coin, collectorSlot, 0UL);
            if (claimId != 0u)
                RecordAndSendClaimAnswer(new CoinClaimResult {
                    ClaimId = claimId, CoinId = coin.coinId, Outcome = CoinClaimOutcome.Accepted,
                    ResultRevision = coin.revision, Amount = coin.amount,
                    CommitSeq = 0UL, CumulativeEarned = 0L,
                    SourceEventId = coin.sourceEventId, Ordinal = coin.ordinal }, claimant);
            HostAnnounceCoinRemoval(coin.coinId);
            int ownerSlot = coin.personalOwnerSlot;
            int amount = Mathf.Clamp(coin.amount, 0, 10000);
            if (ownerSlot == 0)
            {
                if (amount > 0)
                {
                    PlayerController hostPlayer = GameManager.HasInstance && GameManager.Instance != null
                        ? GameManager.Instance.PrimaryPlayer : null;
                    if (hostPlayer != null && hostPlayer.carriedConsumables != null)
                    {
                        hostPlayer.carriedConsumables.Currency += amount;
                        currencyState.personalCoinsReturned++;
                        // The owner credit, not the flight target, owns the personal cue.
                        try
                        {
                            CurrencyPickup source = coin.pickup != null ? coin.pickup : CoinPickupFromWire(coin.pickupObjectId);
                            if (source != null)
                                TryPlayCoinAudio(CoinPickupEventName(source.PickupObjectId), hostPlayer.gameObject);
                        }
                        catch (Exception) { /* Presentation cannot change the credit. */ }
                    }
                    else
                    {
                        currencyState.coinIncomeProgress.DeferPersonalCurrency(amount);
                        currencyState.personalCoinsReturned++;
                    }
                }
            }
            else if (ownerSlot > 0 && amount > 0)
            {
                Peer ownerPeer = FindPeerBySlot(ownerSlot);
                Guid ownerParticipant = ownerPeer != null ? ownerPeer.participantId : coin.announcedBy;
                if (ownerPeer != null || ownerParticipant != Guid.Empty)
                {
                    Guid branch = IncomeBranch();
                    byte[] pkt = PersonalCoinRules.BuildPacket(Magic, ProtocolRevision,
                        PersonalCoinRules.SubTypeCredit, (byte)ownerSlot, collectorSlot,
                        branch, coin.coinId, coin.revision, amount);
                    if (ownerPeer != null) SendRunPacket(pkt, ownerPeer.handle);
                    PendingPersonalCoinCredit pending = new PendingPersonalCoinCredit();
                    pending.branch = branch;
                    pending.coinId = coin.coinId;
                    pending.revision = coin.revision;
                    pending.ownerSlot = ownerSlot;
                    pending.collectorSlot = collectorSlot;
                    pending.ownerParticipantId = ownerParticipant;
                    pending.amount = amount;
                    pending.packet = pkt;
                    pending.nextRetryAt = Time.unscaledTime + CoinClaimRetrySeconds;
                    pending.attempts = ownerPeer != null ? 1 : 0;
                    currencyState.pendingPersonalCoinCredits[coin.coinId] = pending;
                    currencyState.personalCoinsReturned++;
                }
            }
            LogBoth("Personal coin " + coin.coinId + " returned: +" + amount
                + " to slot" + ownerSlot + " (collected by slot" + collectorSlot + ")");
        }

        private void HandleCoinPersonalCredit(byte[] packet, Peer connection)
        {
            if (!sessionStarted) return;
            byte subType, ownerSlot, collectorSlot;
            Guid branch;
            uint coinId, revision;
            int amount;
            if (!PersonalCoinRules.TryRead(packet, ProtocolRevision, out subType,
                out ownerSlot, out collectorSlot, out branch, out coinId, out revision, out amount)) return;
            Guid localBranch = IncomeBranch();
            if (localBranch == Guid.Empty || !branch.Equals(localBranch)) return;
            if (subType == PersonalCoinRules.SubTypeCredit)
            {
                if (!IsClient || mySlot <= 0 || ownerSlot != mySlot) return;
                PlayerController localPlayer = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.PrimaryPlayer : null;
                if (localPlayer == null || localPlayer.carriedConsumables == null) return;
                if (currencyState.personalCoinCreditDedup.TryClaimCredit(branch, localBranch, mySlot, ownerSlot, coinId, amount))
                {
                    localPlayer.carriedConsumables.Currency += amount;
                    currencyState.personalCoinsCreditsApplied++;
                    try { TryPlayCoinAudio(PersonalCoinPickupEventName(coinId, revision, ownerSlot, amount), localPlayer.gameObject); }
                    catch (Exception) { /* Still acknowledge the credited coin. */ }
                    LogBoth("Personal coin credit applied: coin=" + coinId + " +" + amount
                        + " (collected by slot" + collectorSlot + ")");
                }
                byte[] ack = PersonalCoinRules.BuildPacket(Magic, ProtocolRevision,
                    PersonalCoinRules.SubTypeAck, ownerSlot, collectorSlot,
                    localBranch, coinId, revision, amount);
                SendRunPacket(ack, manualPeer);
                return;
            }
            if (subType == PersonalCoinRules.SubTypeAck)
            {
                if (!hosting || connection == null || connection.assignedSlot != ownerSlot) return;
                PendingPersonalCoinCredit pending;
                if (currencyState.pendingPersonalCoinCredits.TryGetValue(coinId, out pending)
                    && pending.revision == revision
                    && pending.branch.Equals(branch)
                    && (pending.ownerParticipantId == Guid.Empty
                        || pending.ownerParticipantId.Equals(connection.participantId)))
                {
                    currencyState.pendingPersonalCoinCredits.Remove(coinId);
                }
            }
        }

        // #239 A-G2: accepted-claim distance statistics (ring of 32 + max/last/count).  Evidence
        // only: no branch reads these values, and the claim decision above stays the 4-unit check.
        private void RecordCoinClaimAccepted(uint coinId, uint claimId, Vector2 claimerPos, Vector2 livePos, float poseAge, int refusals)
        {
            float distance = Vector2.Distance(claimerPos, livePos);
            currencyState.coinClaimAcceptCount++;
            currencyState.coinClaimAcceptDistanceLast = distance;
            if (distance > currencyState.coinClaimAcceptDistanceMax) currencyState.coinClaimAcceptDistanceMax = distance;
            currencyState.coinClaimAcceptDistances[currencyState.coinClaimAcceptRing] = distance;
            currencyState.coinClaimAcceptRing = (currencyState.coinClaimAcceptRing + 1) % currencyState.coinClaimAcceptDistances.Length;
            if (ShouldLogCoinClaim())
                LogBoth("Coin claim accepted: coin=" + coinId + " claim=" + claimId
                    + " distance=" + distance.ToString("F1")
                    + " live=" + livePos
                    + " poseAge=" + (poseAge < 0f ? "-" : poseAge.ToString("F2"))
                    + " attempts=" + (refusals >= 0 ? refusals.ToString() : "-"));
        }

        private void RecordAndSendClaimAnswer(CoinClaimResult result, PeerHandle claimant)
        {
            CoinClaimResult stored;
            bool duplicate;
            if (!currencyState.coinClaims.RecordOrAnswer(result, out stored, out duplicate) && !duplicate)
                currencyState.coinClaimRejects++;
            if (claimant.IsValid) SendWorldPacket(BuildCoinResult(duplicate ? stored : result), claimant);
        }

        // The claimed coin becomes a terminal state and stops existing as a live
        // object; a late spawn/adopt for it is refused by the terminal ledger.
        // The collect animation is registered here, while the display copy still
        // resolves: removing the record first would leave the native coin in the
        // world with no flight to take it away.
        private void FinishCoin(WorldCoin coin, byte collectorSlot, ulong commitSeq)
        {
            if (!currencyState.coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Collected, commitSeq)) return;
            coin.revision = currencyState.coinTerminals.RevisionOf(coin.coinId);
            coin.phase = CoinPhaseCollected;
            coin.collectorSlot = collectorSlot;
            StartCoinFlight(coin.coinId, collectorSlot);
            currencyState.worldCoins.Remove(coin.coinId);
        }

        // Every process (host included) applies a commit through exactly this
        // function: the applicator decides, the native wallet and the journal are
        // the only side effects.
        private void ApplyIncomeCommit(IncomeCommit commit, bool hostSide)
        {
            if (commit.BranchId != IncomeBranch())
            {
                currencyState.coinIncomeProgress.RecordStaleBranch();
                if (currencyState.coinIncomeProgress.IncomeStaleBranchRejects <= 3 || currencyState.coinIncomeProgress.IncomeStaleBranchRejects % 50 == 0)
                    LogBoth("Income commit " + commit.CommitSeq + " refused: branch "
                        + WireSessionKey.ShortId(commit.BranchId) + " != local "
                        + WireSessionKey.ShortId(IncomeBranch())
                        + " (wallet=" + WireSessionKey.ShortId(LocalWallet().BranchId) + ")");
                return;
            }
            WalletApplication wallet = LocalWallet();
            bool ready = IncomeApplicationReady();
            bool importTerminal = !hostSide && commit.CoinId != 0u
                && commit.TerminalRevision > currencyState.coinTerminals.CutRevision;
            if (!hostSide && commit.CoinId != 0u && (commit.TerminalRevision == 0u
                || (importTerminal && !currencyState.coinTerminals.CanInstallTerminal(commit.CoinId,
                    CoinTerminalState.Collected, commit.TerminalRevision))))
            {
                HoldCoinGrant();
                return;
            }
            IncomeApplyResult result = IncomeApplicator.Apply(wallet, commit, ready);
            switch (result.Outcome)
            {
                case IncomeOutcome.Rejected:
                    currencyState.coinIncomeProgress.RecordProtocolError();
                    return;
                case IncomeOutcome.StaleBranch:
                    currencyState.coinIncomeProgress.RecordStaleBranch();
                    return;
                case IncomeOutcome.ProtocolError:
                    // Same commit number, different cumulative: this process and
                    // the host disagree about the commit, so it must not credit.
                    currencyState.coinIncomeProgress.RecordProtocolError();
                    RequestIncomeBaseline("protocol-error");
                    return;
                case IncomeOutcome.RecoverRequired:
                    currencyState.coinIncomeProgress.RecordRecoveryRequired();
                    RequestIncomeBaseline("cumulative-regression");
                    return;
                case IncomeOutcome.PendingNotReady:
                    currencyState.coinIncomeProgress.RecordPendingNotReady();
                    return;
                case IncomeOutcome.Covered:
                    currencyState.incomeCoveredDuplicates++;
                    break;
                case IncomeOutcome.Applied:
                    currencyState.incomeAppliedCommits++;
                    if (result.Delta != 0L)
                    {
                        PlayerController player = GameManager.Instance != null
                            ? GameManager.Instance.PrimaryPlayer : null;
                        if (player != null && player.carriedConsumables != null)
                            player.carriedConsumables.Currency += (int)Math.Min(result.Delta, int.MaxValue);
                        currencyState.coinIncomeProgress.RecordAppliedDelta(result.Delta);
                    }
                    break;
            }
            if (importTerminal)
            {
                bool alreadyTerminal = currencyState.coinTerminals.IsTerminal(commit.CoinId);
                if (!currencyState.coinTerminals.InstallTerminal(commit.CoinId, CoinTerminalState.Collected, commit.TerminalRevision))
                { HoldCoinGrant(); return; }
                if (!alreadyTerminal) StartCoinFlight(commit.CoinId, commit.CollectorSlot);
            }
            if (result.NeedsPersist || wallet.Persist != PersistState.Clean) RequestIncomePersist();
            else if (IsClient) SendIncomeAck(commit.CommitSeq, AckDurable);
            // A grant that arrived before the baseline is held, not dropped: the
            // retransmission or the baseline install will finish it.
        }

        private void HoldCoinGrant()
        {
            currencyState.coinIncomeProgress.RecordCapacityHold();
            currencyState.InvalidatePair();
            if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-grant-incomplete");
            RequestIncomeBaseline("coin-grant-ledger");
        }

        private void HandleCoinGrant(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinGrantPacketSize) return;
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
                currencyState.coinIncomeProgress.RecordProtocolError();
                return;
            }
            ApplyIncomeCommit(commit, false);
            if (!currencyState.incomeBaselineInstalled) RequestIncomeBaseline("grant-before-baseline");
        }

        private byte WalletAckState()
        {
            WalletApplication wallet = LocalWallet();
            if (wallet.Persist == PersistState.Dirty || wallet.Persist == PersistState.Persisting
                || wallet.Persist == PersistState.Failed)
                return AckInMemory;
            return AckDurable;
        }

        // ---- per-receiver delivery and acknowledgement (plan 6.3/6.4) ----

        private void RegisterPendingIncomeCommit(IncomeCommit commit, byte[] packet)
        {
            PendingIncomeCommit pending = new PendingIncomeCommit();
            pending.commitSeq = commit.CommitSeq;
            pending.cumulativeEarned = commit.CumulativeEarned;
            pending.coinId = commit.CoinId;
            pending.packet = packet;
            pending.created = Time.unscaledTime;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                if (peer.assignedSlot <= 0 || peer.assignedSlot > 3) continue;
                if (peer.lastRx >= PeerTimeout) continue;
                PendingIncomeDelivery delivery = new PendingIncomeDelivery(
                    commit.CommitSeq, commit.CumulativeEarned, commit.CoinId, commit.CollectorSlot);
                delivery.Slot = (byte)peer.assignedSlot;
                delivery.Incarnation = peer.incarnationId;
                delivery.NextRetryAt = Time.unscaledTime + CoinClaimRetrySeconds;
                pending.deliveries.Add(delivery);
            }
            currencyState.pendingIncomeCommits[commit.CommitSeq] = pending;
        }

        private void HandleCoinGrantAck(byte[] packet, Peer connection)
        {
            if (!hosting || !AcceptCoinPacket(ref packet, connection, true)) return;
            if (!hosting || packet.Length != CoinGrantAckPacketSize) return;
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
            if (state == AckNeedBaseline || state == AckRecoverRequired)
            {
                if (connection != null)
                {
                    SendIncomeBaseline(connection, state == AckRecoverRequired ? "recover-required" : "need-baseline");
                    if (state == AckRecoverRequired) currencyState.coinIncomeProgress.RecordRecoveryRequired();
                }
                return;
            }
            // The acknowledgement names its branch and its receiver: an ACK for
            // another branch, from an endpoint whose incarnation changed, or for
            // a commit this host never minted is refused (plan 6.4 rule 4).
            if (!branch.Equals(IncomeBranch()))
            {
                currencyState.incomeAcksRejected++;
                return;
            }
            if (walletRevision == 0u)
            {
                // No wallet revision means no applied commit: this endpoint has
                // nothing to acknowledge.
                currencyState.incomeAcksRejected++;
                return;
            }
            if (durableEarned < 0L || commitSeq > currencyState.incomeLedger.CommitSeq)
            {
                // An acknowledgement for a commit this host never published, or
                // with a negative watermark, is refused (plan 6.4 rule 4).
                currencyState.incomeAcksRejected++;
                return;
            }
            PendingIncomeCommit pending;
            if (!currencyState.pendingIncomeCommits.TryGetValue(commitSeq, out pending)) return;
            for (int i = 0; i < pending.deliveries.Count; i++)
            {
                PendingIncomeDelivery delivery = pending.deliveries[i];
                if (connection == null || delivery.Slot != connection.assignedSlot) continue;
                if (!delivery.Incarnation.Equals(connection.incarnationId))
                {
                    currencyState.incomeAcksRejected++;
                    return;
                }
                if (durableCommit >= delivery.CommitSeq)
                {
                    delivery.State = DeliveryState.Durable;
                    currencyState.incomeAcksDurable++;
                }
                else
                {
                    // Applied in memory but not yet in the file: the delivery
                    // stays open and the host keeps retransmitting until the
                    // durable watermark covers it.
                    delivery.State = DeliveryState.InFlight;
                    currencyState.incomeAcksSent++;
                }
                RetireFinishedDeliveries(commitSeq, pending);
                return;
            }
        }

        private void RetireFinishedDeliveries(ulong commitSeq, PendingIncomeCommit pending)
        {
            for (int i = 0; i < pending.deliveries.Count; i++)
                if (pending.deliveries[i].State == DeliveryState.Pending
                    || pending.deliveries[i].State == DeliveryState.InFlight)
                    return;
            currencyState.pendingIncomeCommits.Remove(commitSeq);
            currencyState.coinIncomeProgress.RecordDeliveryRetired();
        }

        private void SendIncomeAck(ulong commitSeq, byte state)
        {
            if (!IsClient || mySlot <= 0 || !sessionStarted) return;
            WalletApplication wallet = LocalWallet();
            byte[] packet = new byte[CoinGrantAckPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinGrantAck;
            packet[5] = ProtocolRevision;
            Array.Copy(IncomeBranch().ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = commitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = wallet.DurableAppliedCommit }.Put64(packet, 30);
            new StatsBytes { U64 = unchecked((ulong)wallet.DurableAppliedEarned) }.Put64(packet, 38);
            new StatsBytes { U32 = wallet.WalletRevision }.Put32(packet, 46);
            packet[50] = state;
            currencyState.incomeAcksSent++;
            SendRunPacket(StampCoinPacket(packet), manualPeer);
        }

        private Peer FindPeerForPersonalCredit(PendingPersonalCoinCredit credit)
        {
            if (credit.ownerParticipantId != Guid.Empty)
            {
                foreach (Peer peer in peers.Values)
                {
                    if (peer != null && peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
                        && peer.participantId.Equals(credit.ownerParticipantId))
                        return peer;
                }
            }
            return FindPeerBySlot(credit.ownerSlot);
        }
    }
}
