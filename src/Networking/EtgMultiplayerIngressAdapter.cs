#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Text;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long runStatsDispatchReached, hwpStatsEntered;

        private readonly EtgMultiplayerGoopIngressCountersCore goopIngressCounters = new EtgMultiplayerGoopIngressCountersCore();
        // R6-P12 source-gate counters (HandlePacket and HandleWorldEnvelope) plus the
        // envelope floor gate, all split for the baseline chunk type.
        private long srcMismatch;
        private long srcMismatchChunk;
        // 规格 B：收到过多少次"没有连接记录"的显式离开（诊断用，正常恒 0）。
        private long peerLeaveRequests;
        private long envSrcMismatch;
        private long envSrcMismatchChunk;
        private long envFloorRejectsChunk;
        private long envChunkToDispatch;
        private long hwpChunkEntered;
        // R6-P12: never-reset envelope-gate tallies for the goop baseline transfer
        // (chunk/begin/end), because the session-scoped counters are cleared exactly
        // when the interesting refusals happen.
        private long envChunkEpochRejectsEver;
        private long envBeginEpochRejectsEver;
        private long envEndEpochRejectsEver;
        private long envChunkWireRejectsEver;
        private long envBeginWireRejectsEver;
        private long envEndWireRejectsEver;
        private long envChunkFloorRejectsEver;
        private long envBeginFloorRejectsEver;
        private long envEndFloorRejectsEver;
        private long unwrappedWorldDrops;

        private readonly ProtocolIngressRoutes ingressRoutes =
            new ProtocolIngressRoutes();

        private StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch
        {
            get { return ingressRoutes.UnpackScratch; }
        }

        private bool CurrentConsumableHost(PeerHandle from)
        {
            Peer host;
            return IsClient && sessionStarted && from.Equals(manualPeer) && currentEnvelopeBinding != 0
                && remotePlayers.TryGetValue(0, out host) && RemoteIdentityAdmitted(0, currentEnvelopeBinding, host);
        }

        // Harmony selectors target this private instance method, including both world/ACK paths.
        private void HandleWorldPacket(byte[] data, PeerHandle from)
        {
            ingressRoutes.HandleWorldPacket(new ProtocolIngressPort(this), data, from);
        }

        private void HandleStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving)
        {
            ingressRoutes.HandleStateCoalescedBatch(new ProtocolIngressPort(this), data, source, clientReceiving);
        }

        // Envelope admission may already have populated this instance's unpack scratch.
        private void DispatchStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving, int count)
        {
            ingressRoutes.DispatchStateCoalescedBatch(new ProtocolIngressPort(this), data, source, clientReceiving, count, NegotiatedTrailSource(source));
        }

        // A value port carries the originating plugin, never a process-wide instance.
        internal struct ProtocolIngressPort : ProtocolIngressRoutes.IPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ProtocolIngressPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            public bool TryHandleControl(byte type, byte[] data)
            {
                if (type == GoopWire.MsgGoopChunk) owner.hwpChunkEntered++;
                if (type == MsgRunStats) owner.hwpStatsEntered++;
                if (type == MsgFloorDescriptor)
                {
                    owner.AcceptFloorDescriptor(data);
                    return true;
                }
                return type == MsgSessionStart || type == MsgFloorSync;
            }

            public void RejectBatch()
            {
                owner.sessionAdmission.RecordEnvelopeReject();
                owner.ProfileInvalidPacket(StateFrameCoalesceWire.Message);
            }

            public bool CanBorrowEnvelopeInner(byte opcode) { return EtgMultiplayerPlugin.CanBorrowEnvelopeInner(opcode); }
            public bool ProfileEnabled { get { return owner.profileEnabled; } }
            public long ElapsedTicks { get { return owner.profileClock.ElapsedTicks; } }
            public void DispatchClientWorldPacket(byte[] data, PeerHandle source) { owner.DispatchClientWorldPacket(data, source); }
            public void HandleClientWorldPacket(byte[] data, PeerHandle source) { owner.HandleClientWorldPacket(data, source); }
            public void ProfileCoalescedChild(byte opcode, long ticks) { owner.ProfileCoalescedChild(opcode, ticks); }

            private void SpawnEnemy(byte[] data)
            {
                // Before Awake binds the domains, stay on this plugin instance.
                global::EtgMultiplayer.EtgDomainRouteBinding routes = owner.domainRoutes;
                if (routes == null) ((global::EtgMultiplayer.IEtgEnemyLifecycleRoute)owner).SpawnEnemy(data);
                else routes.SpawnEnemy(data);
            }

            private void HandlePlayerMesh(byte[] data)
            {
                PlayerShotOwnerLease lease;
                owner.HandleTransportPlayerMesh(data, out lease);
            }

            private void HandlePlayerMeshEnds(byte[] data)
            {
                PlayerShotOwnerLease lease;
                owner.HandlePlayerMeshEnds(data, out lease);
            }

            public bool TryDownProgressAndActors(byte type, byte[] data, PeerHandle from)
            {
                if (type == MsgHuntProgress)
                {
                    owner.HandleHuntProgress(data);
                    return true;
                }
                else if (type == MsgEnemyKillProgress)
                {
                    if (owner.IsClient) owner.HandleEnemyKillProgress(data);
                    return true;
                }
                else if (type == MsgBossFlagProgress)
                {
                    if (owner.IsClient) owner.DispatchBossFlagProgress(data);
                    return true;
                }
                else if (type == EnemySnapWire.Message)
                {
                    if (owner.IsClient) owner.HandleEnemySnap(data);
                    return true;
                }
                else if (type == ActorPacketWire.MsgEnemyRemove)
                {
                    // 前 400 批都计数；前 12 条里有大 ID 才记录整段前缀。
                    if (owner.IsClient && owner.enemyRemoveArrivals < 400)
                    {
                        owner.enemyRemoveArrivals++;
                        int observed = 0;
                        bool interesting = false;
                        int count = data.Length > 6 ? Math.Min((int)data[6], 12) : 0;
                        for (; observed < count; observed++)
                        {
                            int at = 8 + 3 * observed;
                            if (at + 2 > data.Length) break;
                            if (BitConverter.ToUInt16(data, at) >= 20) interesting = true;
                        }
                        if (interesting)
                        {
                            var line = new StringBuilder("enemy removal arrival #").Append(owner.enemyRemoveArrivals).Append(" ids=");
                            for (int i = 0; i < observed; i++)
                            {
                                if (i != 0) line.Append(',');
                                line.Append((int)BitConverter.ToUInt16(data, 8 + 3 * i));
                            }
                            owner.LogBoth(line.ToString());
                        }
                    }
                    if (owner.IsClient) owner.HandleEnemyRemove(data);
                    return true;
                }
                else if (type == DeathStreamWire.MsgEnemyDeath)
                {
                    // R10.3: the descriptor always precedes the terminal for the same entity in the same tick,
                    // so a receiver that sees this case has the death's own inputs by the time the replica is
                    // retired.  (The first build registered it in the host's client-message chain instead, and
                    // the wire showed the packets delivered while no process ever handled one.)
                    if (owner.IsClient) owner.HandleEnemyDeath(data);
                    return true;
                }
                else if (type == MsgRoomSeal)
                {
                    if (owner.IsClient) owner.HandleRoomSeal(data);
                    return true;
                }
                else if (type == ActorPacketWire.MsgEnemySpawn)
                {
                    if (owner.IsClient)
                    {
                        SpawnEnemy(data);
                    }
                    return true;
                }
                else if (type == ProjectileDescriptorWire.MsgEnemyTerminalDefinition)
                {
                    // Host -> client only (plan 8.2.3): the reply to a directed
                    // template request.  A client never sends it, so the host has no
                    // dispatch case and cannot be made to cache a foreign guid.
                    if (owner.IsClient) owner.HandleEnemyTerminalDefinition(data);
                    return true;
                }
                else if (type == ProjectileDescriptorCatalog.MsgTemplateCatalog)
                {
                    // Host -> client only (plan 8.2.1): the negotiated descriptor
                    // table.  A client installs a complete, fingerprint-verified table
                    // and requests it again when an id or fingerprint is unknown.
                    if (owner.IsClient) owner.HandleTemplateCatalogChunk(data);
                    return true;
                }
                else if (type == MsgEnemyHitAck)
                {
                    owner.HandleEnemyHitAck(data);
                    return true;
                }
                else if (type == WireProtocol.MsgEnemyHitBatchAck)
                {
                    owner.HandleEnemyHitBatchAck(data);
                    return true;
                }
                else if (type == WireProtocol.MsgPlayerPoseBatch)
                {
                    owner.HandlePlayerPoseBatch(data, from);
                    return true;
                }
                else if (type == MsgRunStats)
                {
                    owner.runStatsDispatchReached++;
                    owner.HandleRunStats(data);
                    return true;
                }
                return false;
            }

            public bool TryDownProjectilesAndEconomy(byte type, byte[] data, PeerHandle from)
            {
                if (type == MsgProjectileSnapshot) { owner.HandleProjectileSnapshot(data); return true; }
                else if (type == MsgProjectileRemove) { owner.HandleProjectileRemove(data); return true; }
                else if (type == ProjectileDestroyAudioWire.Message) { if (owner.IsClient) owner.HandleProjectileDestroyAudio(data); return true; }
                else if (type == MsgProjectileContactAck) { owner.pendingProjectileContacts.Remove(BitConverter.ToUInt32(data, 8)); return true; }
                else if (type == ProjectileReflectionTransportWire.Message) { owner.HandleProjectileReflectionTransport(data, from); return true; }
                else if (type == MsgVitalsSnapshot) { owner.HandleVitalsSnapshot(data); return true; }
                else if (type == SpiceWire.Message) { if (owner.IsClient) owner.HandleSpiceState(data); return true; }
                else if (type == PickupWire.Spawn) { if (owner.IsClient) owner.HandlePickupSpawn(data); return true; }
                else if (type == SellWire.Pickup) { if (owner.IsClient) owner.HandleSellPickup(data); return true; }
                else if (type == SellWire.Control) { if (owner.IsClient) owner.HandleSellControl(data, from); return true; }
                else if (type == RatTheftVisualWire.Message) { if (owner.IsClient) owner.HandleRatTheftVisual(data); return true; }
                else if (type == MsgGoopOps) { if (owner.IsClient) owner.HandleGoopOps(data); return true; }
                else if (type == MsgGoopRequest) { if (owner.IsClient) owner.HandleGoopWatermark(data); return true; }
                else if (type == MsgGoopDefinitions) { if (owner.IsClient) owner.HandleGoopDefinitions(data); return true; }
                else if (type == MsgGoopBaselineBegin) { if (owner.IsClient) owner.HandleGoopBaselineBegin(data); return true; }
                else if (type == MsgGoopChunk)
                {
                    // R6-P12 localization: a chunk datagram that reached the dispatcher is
                    // counted here, and one that reached the handler is counted there, so
                    // "delivered but neither accepted nor rejected" can be attributed to
                    // the layer that dropped it.
                    owner.goopIngressCounters.NoteChunkDispatch();
                    if (owner.IsClient) owner.HandleGoopChunk(data);
                    return true;
                }
                else if (type == MsgGoopBaselineEnd) { if (owner.IsClient) owner.HandleGoopBaselineEnd(data); return true; }
                else if (type == MsgGoopBaselineApplied) { if (owner.hosting) owner.HandleGoopBaselineApplied(data, from); return true; }
                else if (type == CoinWire.Spawn) { if (owner.IsClient) owner.HandleCoinSpawn(data); return true; }
                else if (type == CoinWire.Remove) { if (owner.IsClient) owner.HandleCoinRemove(data); return true; }
                else if (type == CoinWire.Grant) { if (owner.IsClient) owner.HandleCoinGrant(data); return true; }
                else if (type == CoinWire.Adopt) { if (owner.IsClient) owner.HandleCoinAdopt(data); return true; }
                else if (type == CoinWire.Ledger) { if (owner.IsClient) owner.HandleCoinLedger(data); return true; }
                else if (type == CoinWire.Result) { if (owner.IsClient) owner.HandleCoinResult(data); return true; }
                else if (type == CoinBaselineWire.Message) { if (owner.IsClient) owner.HandleCoinBaselineChunk(data); return true; }
                else if (type == PersonalCoinRules.MsgCoinPersonalCredit) { if (owner.IsClient) owner.HandleCoinPersonalCredit(data, null); return true; }
                else if (type == PickupWire.Remove) { if (owner.IsClient) owner.HandlePickupRemove(data); return true; }
                else if (type == PickupWire.DropAck) { if (owner.IsClient) owner.HandlePickupDropAck(data); return true; }
                else if (type == NpcTradeWire.Reply) { if (owner.IsClient) owner.HandleNpcTradeReply(data); return true; }
                else if (type == PickupWire.Reject) { if (owner.IsClient) owner.HandlePickupReject(data); return true; }
                else if (type == MsgSettlement) { owner.HandleSettlement(data); return true; }
                else if (type == MsgCoopLife) { if (owner.IsClient) owner.HandleCoopLife(data); return true; }
                else if (type == GunSoulResetWire.Message) { if (owner.IsClient) owner.HandleGunSoulReset(data); return true; }
                else if (type == GunSoulResetWire.AckMessage) { if (owner.IsClient) owner.HandleGunSoulAck(data, owner.mySlot); return true; }
                return false;
            }

            public bool TryDownBossEffects(byte type, byte[] data)
            {
                if (type == ActorPacketWire.MsgBossState) { if (owner.IsClient) owner.HandleBossState(data); return true; }
                else if (type == BossDialogueWire.Message) { if (owner.IsClient) owner.HandleBossDialogue(data); return true; }
                else if (type == BossPartsWire.MsgBossParts) { if (owner.IsClient) owner.HandleBossParts(data); return true; }
                else if (type == BossChildrenWire.MsgBossChildren) { if (owner.IsClient) owner.HandleBossChildren(data); return true; }
                else if (type == MsgMinigameAuthority) { if (owner.IsClient) owner.HandleMinigameAuthority(data); return true; }
                else if (type == MeduziPresentationWire.StateMessage) { if (owner.IsClient) owner.HandleMeduziVisual(data); return true; }
                else if (type == MeduziPresentationWire.ProjectileMessage) { if (owner.IsClient) owner.HandleMeduziProjectileVisual(data); return true; }
                else if (type == MeduziPresentationWire.AnimationMessage) { if (owner.IsClient) owner.HandleMeduziAnimation(data); return true; }
                else if (type == MeduziPresentationWire.EventMessage) { if (owner.IsClient) owner.HandleMeduziEvent(data); return true; }
                else if (type == MeduziCorpseWire.Message) { if (owner.IsClient) owner.HandleMeduziCorpseTerminal(BitConverter.ToUInt16(data, 8)); return true; }
                else if (type == EnemyLaserWire.MsgEnemyLaser) { if (owner.IsClient) owner.HandleEnemyLaser(data); return true; }
                else if (type == DaggerReticleWire.Message) { if (owner.IsClient) owner.HandleDaggerReticles(data); return true; }
                else if (type == StatueEyeWire.Message) { if (owner.IsClient) owner.HandleStatueEye(data); return true; }
                else if (type == GullOutroWire.Message) { if (owner.IsClient) owner.HandleGullOutro(data); return true; }
                else if (type == RoomLightingWire.Message) { if (owner.IsClient) owner.HandleRoomLighting(data); return true; }
                else if (type == BashelliskDeathWire.Message) { if (owner.IsClient) owner.HandleBashelliskDeath(data); return true; }
                else if (type == MimicBeamWire.Message) { if (owner.IsClient) owner.HandleMimicBeam(data); return true; }
                else if (type == DragunIntroWire.Message) { if (owner.IsClient) owner.HandleDragunIntro(data); return true; }
                else if (type == MineFlayerTrailWire.Message) { if (owner.IsClient) owner.HandleMineFlayerTrail(data); return true; }
                else if (type == CannonbalrogSmokeWire.Message) { if (owner.IsClient) owner.HandleCannonbalrogSmoke(data); return true; }
                else if (type == DemonWallDeathWire.Message) { if (owner.IsClient) owner.HandleDemonWallDeath(data); return true; }
                else if (type == HelicopterDeathWire.Message) { if (owner.IsClient) owner.ApplyHelicopterDeath(data); return true; }
                else if (type == EnemyExplosionWire.Message) { if (owner.IsClient) owner.HandleEnemyExplosionVisual(data); return true; }
                else if (type == CompatExploderVfxWire.Message) { if (owner.IsClient) owner.HandleCompatExploderVfx(data); return true; }
                else if (type == FuselierTrapWire.Message) { if (owner.IsClient) owner.HandleFuselierTraps(data); return true; }
                else if (type == ReinforcementVfxWire.Message) { if (owner.IsClient) owner.HandleReinforcementVfx(data); return true; }
                return false;
            }

            public bool TryDownPlayerPresentation(byte type, byte[] data)
            {
                if (type == AuthoredAudioDeliveryWire.Message || AuthoredAudioDeliveryWire.IsProjectileEnd(data, ProtocolRevision)) { if (owner.IsClient) owner.HandleAuthoredAudioDelivery(data); return true; }
                else if (type == PlayerImpactAudioWire.Message) { if (owner.IsClient) owner.HandlePlayerImpactAudio(data); return true; }
                // #639：玩家着火跨阈值红径向爆点（主机 → 全体；客机只调原生同一串粒子调用）。
                else if (type == PlayerBurnBurstWire.Message) { if (owner.IsClient) owner.HandlePlayerBurnBurst(data); return true; }
                else if (type == CoopSignalWire.Message) { if (owner.IsClient) owner.HandleCoopSignal(data); return true; }
                // #640/#647：玩家道具一次性 poof（主机 → 全体；客机按 itemId 取同一份 prefab 重放）。
                else if (type == PlayerItemPoofWire.Message) { if (owner.IsClient) owner.HandlePlayerItemPoof(data); return true; }
                else if (type == CompatAttachedVfxWire.Message) { if (owner.IsClient) owner.HandleCompatAttachedVfx(data); return true; }
                // PR17：固定世界坐标的一次性物品特效（0x3F，纯视觉只播一次）。
                else if (type == CompatWorldPointVfxWire.Message) { if (owner.IsClient) owner.HandleCompatWorldPointVfx(data); return true; }
                else if (type == PlayerDustWire.Message) { if (owner.IsClient) owner.HandlePlayerDust(data); return true; }
                else if (type == ConsumablePickupVfxWire.Message) { if (owner.IsClient) owner.HandleConsumablePickupVfx(data); return true; }
                // #642：可踢物 Interact 的那一声（主机 → 全体；客机在 host primary 的位置重放一次）。
                else if (type == KickableKickAudioWire.Message) { if (owner.IsClient) owner.HandleKickableKickAudio(data); return true; }
                // #643：玩家围巾的持续网格（主机 → 全体；客机按槽位重建自己那份表现）。
                else if (type == ScarfMeshWire.Message) { if (owner.IsClient) owner.HandleScarfMesh(data); return true; }
                else if (type == PlayerCheeseWire.Message) { if (owner.IsClient) owner.AcceptPlayerCheese(PlayerCheeseWire.ReadValidated(data)); return true; }
                else if (type == PlayerCardboardWire.Message) { if (owner.IsClient) owner.AcceptPlayerCardboard(PlayerCardboardWire.ReadValidated(data)); return true; }
                else if (type == PlayerCigaretteWire.StateMessage || type == PlayerCigaretteWire.EventMessage)
                { if (owner.IsClient) owner.ReceivePlayerCigarette(data); return true; }
                else if (type == PlayerDownwellAfterImageWire.StateMessage || type == PlayerDownwellAfterImageWire.EventMessage)
                { if (owner.IsClient) owner.ReceivePlayerDownwellAfterImage(data); return true; }
                else if (type == PlayerCosmicWire.Message) { if (owner.IsClient) owner.ReceivePlayerCosmic(data); return true; }
                else if (type == CompatPersistentVisualWire.Message) { if (owner.IsClient) owner.ReceiveCompatPersistentVisual(data); return true; }
                else if (type == PlayerBattleStandardWire.Message) { if (owner.IsClient) owner.ReceivePlayerBattleStandard(data); return true; }
                else if (type == PlayerRageFaceWire.StateMessage || type == PlayerRageFaceWire.EventMessage) { if (owner.IsClient) owner.ReceivePlayerRageFace(data); return true; }
                else if (type == PlayerJetpackWire.Message) { if (owner.IsClient) owner.ReceivePlayerJetpack(data); return true; }
                else if (type == GunLightWire.Message) { if (owner.IsClient) owner.ReceiveGunLight(data); return true; }
                else if (type == TalkingGunWire.StateMessage) { if (owner.IsClient) owner.ReceiveTalkingGun(data); return true; }
                else if (type == BlackHolePresentationWire.StateMessage || type == BlackHolePresentationWire.EndMessage) { if (owner.IsClient) owner.ReceiveBlackHole(data); return true; }
                else if (type == InstantSingleVisualWire.Message) { if (owner.IsClient) owner.ReceiveInstantSingleVisual(data); return true; }
                else if (type == CompatProjectileImpactVfxWire.Message) { if (owner.IsClient) owner.ReceiveCompatProjectileImpactVfx(data); return true; }
                else if (type == PlayerArmorDropWire.Message) { if (owner.IsClient) owner.HandlePlayerArmorDrop(data); return true; }
                else if (type == MovingHazardWire.Message) { if (owner.IsClient) owner.HandleMovingHazards(data); return true; }
                // #220：主机对客机上行帧的接收 ACK（客机只用于停止自己的重发窗口）。
                else if (type == AuthoredAudioDeliveryWire.AckMessage && AuthoredAudioDeliveryWire.IsStorageAck(data, ProtocolRevision)) { if (owner.IsClient) owner.HandleAuthoredAudioUplinkAck(data); return true; }
                return false;
            }

            public bool TryDownSceneAndRoom(byte type, byte[] data, PeerHandle from)
            {
                if (type == TreadnaughtPresentationWire.Message) { if (owner.IsClient) owner.HandleTreadnaughtPresentation(data); return true; }
                else if (type == BeholsterChargeWire.Message) { if (owner.IsClient) owner.HandleBeholsterCharge(data); return true; }
                else if (type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose) { if (owner.IsClient) owner.HandleBabyDragun(data); return true; }
                else if (type == BossDeathViewWire.MsgBossDeathView) { if (owner.IsClient) owner.HandleBossDeathView(data); return true; }
                else if (type == PastSceneWire.Message || type == PastSceneWire.MsgPastSceneControl) { if (owner.IsClient) owner.HandlePastScene(data); return true; }
                else if (type == BossMusicWire.Message) { if (owner.IsClient) owner.HandleBossMusic(data); return true; }
                else if (type == BossActorVisualWire.Message) { if (owner.IsClient) owner.HandleBossActorVisual(data); return true; }
                else if (type == LichCosmicWire.Message) { if (owner.IsClient) owner.HandleLichCosmic(data); return true; }
                else if (type == EnemyVfxWire.Message) { if (owner.IsClient) owner.HandleEnemyVfx(data); return true; }
                else if (type == EnemyChildAnimatorWire.Message) { if (owner.IsClient) owner.HandleEnemyChildAnimator(data); return true; }
                else if (type == MsgSuperhotState) { if (owner.IsClient) owner.HandleSuperhotState(data); return true; }
                else if (type == MsgRocketState) { if (owner.IsClient) owner.HandleRocketState(data); return true; }
                else if (type == MsgRocketEnd) { if (owner.IsClient) owner.HandleRocketEnd(data); return true; }
                else if (type == MsgRoomState) { if (owner.IsClient) owner.HandleRoomState(data); return true; }
                else if (type == DrillRoomWire.Message) { if (owner.IsClient) owner.HandleDrillRoomEvent(data); return true; }
                else if (type == MsgTableFlip) { if (owner.IsClient) owner.HandleTableFlip(data); return true; }
                else if (type == MsgEnvironmentState) { if (owner.IsClient) owner.HandleEnvironmentState(data); return true; }
                else if (type == CrestOfferingWire.Message) { if (owner.IsClient) owner.HandleCrestOfferingPacket(data, from); return true; }
                else if (type == GenerationAuthorityWire.MsgGenAuthority) { if (owner.IsClient) owner.HandleGenAuthorityChunk(data); return true; }
                return false;
            }

            public bool TryDownActionsAndCorpses(byte type, byte[] data, PeerHandle from)
            {
                if (type == WireProtocol.MsgBlankBossCap)
                {
                    // DispatchWorldEnvelope has already sliced out the inner frame, so its header starts at 0.
                    if (owner.CurrentConsumableHost(from) && data.Length == 8 + BlankBossCapWire.WireByteLength)
                        owner.TryHandleBlankBossCapPacketFromHost(data, 8, BlankBossCapWire.WireByteLength);
                    return true;
                }
                else if (type == MsgBlankUsed) { if (owner.IsClient) owner.HandleBlankRelay(data); return true; }
                // R9.2: the host's answer to a submitted active-item strike, for every peer (the owner
                // stops retransmitting, everyone plays the item's own effect at the accepted point).
                else if (type == ActiveItemWire.Used) { owner.HandleActiveItemUsed(data); return true; }
                else if (type == ActiveItemWire.DamageCredit) { owner.HandleDamageCredit(data); return true; }
                else if (type == MsgBlankAck) { owner.HandleBlankAck(data); return true; }
                else if (type == MsgEnvironmentAck) { if (owner.IsClient) owner.HandleEnvironmentAck(data); return true; }
                else if (type == MsgMineCartState) { if (owner.IsClient) owner.HandleMineCartState(data); return true; }
                else if (type == MsgSpectrePhase) { if (owner.IsClient) owner.HandleSpectrePhase(data); return true; }
                else if (type == MsgPlayerName) { owner.HandlePlayerNamePacket(data); return true; }
                else if (type == MsgLeaveSession) { if (owner.IsClient) owner.HandleRemoteLeave(); return true; }
                else if (type == ActorPacketWire.MsgBossAssembly) { if (owner.IsClient) owner.HandleBossAssembly(data); return true; }
                else if (type == DoorLordSceneWire.Message) { if (owner.IsClient) owner.HandleDoorLordScene(data); return true; }
                else if (type == PickupWire.ShareResult) { if (owner.IsClient) owner.HandlePickupShareResult(data); return true; }
                else if (type == MsgPlayerShots) { if (owner.IsClient) owner.HandlePlayerShots(data, owner.NegotiatedMarker77Source(from)); return true; }
                else if (type == MsgPlayerShotEnds) { if (owner.IsClient) owner.HandlePlayerShotEnds(data); return true; }
                else if (type == BigShotgunWire.Message) { if (owner.IsClient) owner.HandleBigShotgunVisual(data); return true; }
                else if (type == InstantSlowWire.Message) { owner.HandleInstantSlow(data, from); return true; }
                else if (type == CoopPastDuelWire.Message) { owner.HandleCoopPastDuel(data); return true; }
                else if (type == MsgCorpseState) { if (owner.IsClient) owner.HandleCorpseState(data); return true; }
                else if (type == MsgCorpseRemove) { if (owner.IsClient) owner.HandleCorpseRemove(data); return true; }
                else if (type == MsgCorpseKick) { if (owner.hosting) owner.HandleCorpseKick(data); return true; }
                else if (type == MsgCorpseBlastFx) { if (owner.IsClient) owner.HandleCorpseBlastFx(data); return true; }
                return false;
            }

            public bool TryDownEnemyAndChallenge(byte type, byte[] data)
            {
                if (type == EnemyStatusWire.Message) { if (owner.IsClient) owner.HandleEnemyStatus(data); return true; }
                // #240：主机权威的敌人血量（按实例级线上 id；既有的 Boss 帧通道只覆盖带血条的敌人）。
                else if (type == EnemyHealthWire.Message) { if (owner.IsClient) owner.HandleEnemyHealth(data); return true; }
                // #207：主机权威的 SnakeGuy vfx 子物体相位（子路径 + clip 名 + frame + 局部变换，
                // 独立于根 0x10；旧端在两处静默丢弃该 opcode）。
                else if (type == EnemyChildAnimWire.Message) { if (owner.IsClient) owner.HandleEnemyChildAnim(data); return true; }
                // #203：主机权威的 Tarnisher 独立子物体相位（vfx/shadow 路径/挂点 + clip 名 + frame
                // + 局部变换，独立于根 0x10；旧端在两处静默丢弃该 opcode）。
                else if (type == EnemySubPartsWire.Message) { if (owner.IsClient) owner.HandleEnemySubParts(data); return true; }
                // #77：子弹王侍从的一次性事件（权杖落地 / 掉帽子）。主机权威的原生副作用变成可回放事件；
                // 客机只按事件重放，绝不自己发。旧端在 IsCompletePacket 的 default、IsWorldPayload 白名单与
                // TransportPolicy 三处静默丢弃它（行为退回到今天：权杖不落、帽子不飞）。
                else if (type == BulletKingToadieWire.Message) { if (owner.IsClient) owner.HandleBulletKingToadieEvents(data); return true; }
                // #193：DynamiteGuy 的 vfx/spark 独立子物体相位（floor 作用域、加法型）。
                else if (type == EnemyChildPoseWire.Message) { if (owner.IsClient) owner.HandleEnemyChildPose(data); return true; }
                // #196：CoalGuy 的 eyes 独立子物体相位（floor 作用域、加法型；票面唯一具名挂点）。
                else if (type == EnemyChildAnimationWire.Message) { if (owner.IsClient) owner.HandleEnemyChildAnimation(data); return true; }
                // #205：Mouser 死亡碎片簇事实（主机 → 全体，Event/ReliableNoNagle 加法型；只传事实，
                // 客机用本端同 prefab 的原生 SpawnManager.SpawnDebris + DebrisObject.Trigger 重放）。
                else if (type == EnemyShardFxWire.Message) { if (owner.IsClient) owner.HandleEnemyShardBurst(data); return true; }
                // #1459：敌人变形一次性可靠事件（主机 → 全体，floor 作用域，加法型）。
                else if (type == EnemyTransmogrifyWire.Message) { if (owner.IsClient) owner.HandleEnemyTransmogrify(data); return true; }
                // #370：死亡附属物（头盔/死亡 debris launcher）事实包。只用 kind+index，预制体取本端同一具。
                else if (type == EnemyDeathDropWire.Message) { if (owner.IsClient) owner.HandleEnemyDeathDrop(data); return true; }
                // #371：形态状态包。接收端只贴「隐藏/无碰撞」这两个原生动画事件本身会造成的结果。
                else if (type == EnemyFormWire.Message) { if (owner.IsClient) owner.HandleEnemyForm(data); return true; }
                else if (type == StatusCrystalsWire.Message) { if (owner.IsClient) owner.HandleStatusCrystals(data); return true; }
                else if (type == ChallengeRoomWire.Message) { if (owner.IsClient) owner.HandleRoomChallengePacket(data); return true; }
                else if (type == NpcOxSourceWire.Message) { if (owner.IsClient) owner.HandleNpcOxSource(data); return true; }
                else if (type == AdrenalineWire.Message) { if (owner.IsClient) owner.HandleAdrenalinePacket(data); return true; }
                else if (type == ChallengeCircleWire.Message) { if (owner.IsClient) owner.HandleCircleBurstChallengePacket(data); return true; }
                else if (type == ChallengeFriendlyFireWire.Message) { if (owner.IsClient) owner.HandleChallengeFriendlyFirePacket(data); return true; }
                else if (type == ForgeHammerWire.Message) { if (owner.IsClient) owner.HandleForgeHammer(data); return true; }
                else if (type == GripMasterBanishWire.Message)
                {
                    GripMasterBanishEvent message;
                    if (owner.IsClient && GripMasterBanishWire.TryRead(data, WireProtocol.Revision, out message))
                        owner.HandleGripMasterBanish(message, 0);
                    return true;
                }
                else if (type == BelloReactionWire.Message) { if (owner.IsClient) owner.HandleBelloReaction(data); return true; }
                else if (type == NpcDoctorWire.Message) { if (owner.IsClient) owner.HandleDoctorFrame(data); return true; }
                else if (type == NpcTutorialWire.Message) { if (owner.IsClient) owner.HandleNpcTutorialKill(data); return true; }
                else if (type == GhostShotWire.MsgGhostShotState) { if (owner.IsClient) owner.HandleGhostShotState(data); return true; }
                else if (type == GhostShotWire.MsgGhostShotEnd) { if (owner.IsClient) owner.HandleGhostShotEnd(data); return true; }
                return false;
            }

            public bool TryDownRunAndEquipment(byte type, byte[] data, PeerHandle from)
            {
                // P5-10：主机的权威 Magnificence 状态（item + generated + 各槽位回执）。
                if (type == MagnificenceWire.State) { if (owner.IsClient) owner.AcceptMagnificenceState(data); return true; }
                // P5-26：主机的 Jam 判定与整层集合（客户端只重放，绝不自己掷点）。
                else if (type == JammedRules.MsgAssign) { if (owner.IsClient) owner.HandleJammedAssign(data); return true; }
                else if (type == JammedRules.MsgState) { if (owner.IsClient) owner.HandleJammedState(data); return true; }
                // P5-5：主机裁决的"本层有没有 Lord of the Jammed"（客户端据此生成/拆掉**本地**实体；
                // 触发上报 0x92 走主机侧的路由 `HandleClientWorldPacket`，槽位要取连接的分配结果）。
                else if (type == LordOfTheJammedRules.MsgState) { if (owner.IsClient) owner.AcceptLordOfTheJammedState(data); return true; }
                // P5-6：主机下行的每槽位属性镜像（客户端只读，不再自己推断别人的属性）。
                else if (type == PlayerStatsWire.MsgPlayerStatsSnapshot)
                {
                    if (owner.IsClient) owner.HandlePlayerStatsSnapshot(data);
                    return true;
                }
                // P5-12/P5-13：同伴/Guon 的全量表与显式移除（持有端与主机两向都要处理：
                // 持有端自己也要收主机的全量表，主机既发也收，客户端只收）。
                else if (type == CompanionsWire.MsgState) { if (owner.IsClient || owner.hosting) owner.HandleCompanionState(data); return true; }
                else if (type == CompanionsWire.MsgEnds) { if (owner.IsClient || owner.hosting) owner.HandleCompanionEnds(data); return true; }
                else if (type == CompanionPetWire.Message) { if (owner.IsClient) owner.HandleCompanionPet(data); return true; }
                // 门锁（判定④）：主机权威状态（客户端据此在本地开/关同一扇门）。
                else if (type == DoorLockWire.MsgDoorLockState)
                {
                    if (data.Length == SharedKeyWire.Size)
                    {
                        if (owner.CurrentConsumableHost(from)) owner.TryHandleSharedKeyPacketFromHost(data, 0, data.Length);
                    }
                    else if (owner.IsClient && data.Length == DoorLockWire.StateSize) owner.HandleDoorLockState(data);
                    return true;
                }
                // P5-19：主机对"我缓存了哪几口箱"的回执与权威移除（客户端据此停下重发 / 撤掉本地副本）。
                else if (type == ChestCarryWire.MsgChestCarryAck) { if (owner.IsClient) owner.HandleChestCarryAck(data); return true; }
                else if (type == ChestCarryWire.MsgChestCarryRemove) { if (owner.IsClient) owner.HandleChestCarryRemove(data); return true; }
                // P5-19①（Revision 65）：主机对地图点选传送请求的裁决（放行才执行原生传送）。
                else if (type == MapTeleportWire.MsgMapTeleportVerdict) { if (owner.IsClient) owner.HandleMapTeleportVerdict(data); return true; }
                // P5-7：神龛的使用请求（主机 → 全体 的**世界物件结果重放**，复用 0x96 那条 28 字节包）
                // 与权威状态（0x97，兼作 ACK）。
                else if (type == ShrineRules.MsgUse) { if (owner.IsClient) owner.HandleShrineUseRelayPacket(data); return true; }
                else if (type == ShrineRules.MsgState) { if (owner.IsClient) owner.HandleShrineStatePacket(data); return true; }
                // P5-11：生命分配器的权威表（主机 → 全体；客户端据此镜像进原生静态）。
                else if (type == EtgMultiplayerHeartStorageWire.MsgStorage)
                {
                    if (owner.IsClient) owner.HandleHeartStoragePacket(data);
                    return true;
                }
                else if (type == MsgPlayerMesh)
                {
                    if (owner.IsClient) HandlePlayerMesh(data);
                    return true;
                }
                else if (type == MsgPlayerMeshEnds)
                {
                    if (owner.IsClient) HandlePlayerMeshEnds(data);
                    return true;
                }
                else if (type == MsgWeaponDescriptor) { if (owner.IsClient) owner.AcceptWeaponDescriptorPacket(data); return true; }
                else if (type == MsgWeaponDescriptorRequest) { if (owner.IsClient) owner.HandleWeaponDescriptorRequestFromHost(data); return true; }
                return false;
            }
        }
    }
}
#endif
