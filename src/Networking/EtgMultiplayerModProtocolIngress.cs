#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Text;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.ProtocolIngressPort;
    using ActorKeys = EtgMultiplayerPlugin.ActorPacketAccess;
    using CombatKeys = EtgMultiplayerPlugin.CombatPacketAccess;
    using EconomyKeys = EtgMultiplayerPlugin.EconomyPacketAccess;
    using PlayerKeys = EtgMultiplayerPlugin.PlayerPacketAccess;
    using SessionKeys = EtgMultiplayerPlugin.SessionPacketAccess;
    using WorldKeys = EtgMultiplayerPlugin.WorldPacketAccess;

    // Routes admitted packets only. A complete batch is scanned before delivering any child;
    // client children return through the same physical plugin method as standalone packets.
    internal sealed class ProtocolIngressRoutes
    {
        private readonly EtgMultiplayerIngressState ingressState = new EtgMultiplayerIngressState();
        internal StateFrameCoalesceWire.CoalescedSubPacket[] UnpackScratch
        {
            get { return ingressState.UnpackScratch; }
        }

        internal void HandleWorldPacket(Port port, byte[] data, PeerHandle from)
        {
            // R6-P12: entry counter for the baseline chunk type - the dispatcher is the
            // first place the type chain runs, so this separates "never entered" from
            // "entered and consumed by an earlier branch".
            if (data[4] == WorldKeys.MsgGoopChunk) port.CountChunkEntry();
            // `MsgRunStats` 的两级计数：进没进 dispatch、进没进它自己的 case。
            // 客户端 `app=try0` 时这两级一放就能分出是"包没到"还是"到了被前面吃掉"。
            if (data[4] == PlayerKeys.MsgRunStats) port.CountStatsEntry();
            byte type = data[4];
            if (type == WorldKeys.MsgFloorDescriptor)
            {
                port.AcceptFloorDescriptor(data);
                return;
            }

            if (type == SessionKeys.MsgSessionStart || type == SessionKeys.MsgFloorSync)
            {
                // Legacy 0x04/0x05 cannot supply authoritative run rules. Only 0x0B starts a floor.
                return;
            }

            if (type == StateFrameCoalesceWire.Message)
            {
                HandleStateCoalescedBatch(port, data, from, true);
                return;
            }

            if (TryDownProgressAndActors(port.ProgressAndActors, type, data, from)) return;
            if (TryDownProjectilesAndEconomy(port.ProjectilesAndEconomy, type, data, from)) return;
            if (TryDownBossEffects(port.BossEffects, type, data)) return;
            if (TryDownPlayerPresentation(port.PlayerPresentation, type, data)) return;
            if (TryDownSceneAndRoom(port.SceneAndRoom, type, data, from)) return;
            if (TryDownActionsAndCorpses(port.ActionsAndCorpses, type, data, from)) return;
            if (TryDownEnemyAndChallenge(port.EnemyAndChallenge, type, data)) return;
            if (TryDownRunAndEquipment(port.RunAndEquipment, type, data, from)) return;
        }

        private static bool TryDownProgressAndActors(Port.ProgressAndActorsPort port, byte type, byte[] data, PeerHandle from)
        {
            if (type == PlayerKeys.MsgHuntProgress)
            {
                port.HandleHuntProgress(data);
                return true;
            }
            else if (type == PlayerKeys.MsgEnemyKillProgress)
            {
                if (port.IsClient) port.HandleEnemyKillProgress(data);
                return true;
            }
            else if (type == PlayerKeys.MsgBossFlagProgress)
            {
                if (port.IsClient) port.DispatchBossFlagProgress(data);
                return true;
            }
            else if (type == ActorKeys.MsgEnemySnap)
            {
                if (port.IsClient) port.HandleEnemySnap(data);
                return true;
            }
            else if (type == ActorKeys.MsgEnemyRemove)
            {
                // 前 400 批都计数；前 12 条里有大 ID 才记录整段前缀。
                if (port.IsClient && port.EnemyRemoveArrivals < 400)
                {
                    port.CountEnemyRemoveArrival();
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
                        var line = new StringBuilder("enemy removal arrival #").Append(port.EnemyRemoveArrivals).Append(" ids=");
                        for (int i = 0; i < observed; i++)
                        {
                            if (i != 0) line.Append(',');
                            line.Append((int)BitConverter.ToUInt16(data, 8 + 3 * i));
                        }
                        port.Log(line.ToString());
                    }
                }
                if (port.IsClient) port.HandleEnemyRemove(data);
                return true;
            }
            else if (type == ActorKeys.MsgEnemyDeath)
            {
                // R10.3: the descriptor always precedes the terminal for the same entity in the same tick,
                // so a receiver that sees this case has the death's own inputs by the time the replica is
                // retired.  (The first build registered it in the host's client-message chain instead, and
                // the wire showed the packets delivered while no process ever handled one.)
                if (port.IsClient) port.HandleEnemyDeath(data);
                return true;
            }
            else if (type == WorldKeys.MsgRoomSeal)
            {
                if (port.IsClient) port.HandleRoomSeal(data);
                return true;
            }
            else if (type == ActorKeys.MsgEnemySpawn)
            {
                if (port.IsClient)
                {
                    port.SpawnEnemy(data);
                }
                return true;
            }
            else if (type == ProjectileDescriptorWire.MsgEnemyTerminalDefinition)
            {
                // Host -> client only (plan 8.2.3): the reply to a directed
                // template request.  A client never sends it, so the host has no
                // dispatch case and cannot be made to cache a foreign guid.
                if (port.IsClient) port.HandleEnemyTerminalDefinition(data);
                return true;
            }
            else if (type == ProjectileDescriptorCatalog.MsgTemplateCatalog)
            {
                // Host -> client only (plan 8.2.1): the negotiated descriptor
                // table.  A client installs a complete, fingerprint-verified table
                // and requests it again when an id or fingerprint is unknown.
                if (port.IsClient) port.HandleTemplateCatalogChunk(data);
                return true;
            }
            else if (type == CombatKeys.MsgEnemyHitAck)
            {
                port.HandleEnemyHitAck(data);
                return true;
            }
            else if (type == WireProtocol.MsgEnemyHitBatchAck)
            {
                port.HandleEnemyHitBatchAck(data);
                return true;
            }
            else if (type == WireProtocol.MsgPlayerPoseBatch)
            {
                port.HandlePlayerPoseBatch(data, from);
                return true;
            }
            else if (type == PlayerKeys.MsgRunStats)
            {
                port.CountStatsDispatch();
                port.HandleRunStats(data);
                return true;
            }
            return false;
        }

        private static bool TryDownProjectilesAndEconomy(Port.ProjectilesAndEconomyPort port, byte type, byte[] data, PeerHandle from)
        {
            if (type == CombatKeys.MsgProjectileSnapshot) { port.HandleProjectileSnapshot(data); return true; }
            else if (type == CombatKeys.MsgProjectileRemove) { port.HandleProjectileRemove(data); return true; }
            else if (type == ProjectileDestroyAudioWire.Message) { if (port.IsClient) port.HandleProjectileDestroyAudio(data); return true; }
            else if (type == CombatKeys.MsgProjectileContactAck) { port.RemoveProjectileContact(BitConverter.ToUInt32(data, 8)); return true; }
            else if (type == ProjectileReflectionTransportWire.Message) { port.HandleProjectileReflectionTransport(data, from); return true; }
            else if (type == PlayerKeys.MsgVitalsSnapshot) { port.HandleVitalsSnapshot(data); return true; }
            else if (type == EconomyKeys.MsgSpiceState) { if (port.IsClient) port.HandleSpiceState(data); return true; }
            else if (type == EconomyKeys.MsgPickupSpawn) { if (port.IsClient) port.HandlePickupSpawn(data); return true; }
            else if (type == EconomyKeys.MsgSellPickup) { if (port.IsClient) port.HandleSellPickup(data); return true; }
            else if (type == EconomyKeys.MsgSellControl) { if (port.IsClient) port.HandleSellControl(data, from); return true; }
            else if (type == RatTheftVisualWire.Message) { if (port.IsClient) port.HandleRatTheftVisual(data); return true; }
            else if (type == WorldKeys.MsgGoopOps) { if (port.IsClient) port.HandleGoopOps(data); return true; }
            else if (type == WorldKeys.MsgGoopRequest) { if (port.IsClient) port.HandleGoopWatermark(data); return true; }
            else if (type == WorldKeys.MsgGoopDefinitions) { if (port.IsClient) port.HandleGoopDefinitions(data); return true; }
            else if (type == WorldKeys.MsgGoopBaselineBegin) { if (port.IsClient) port.HandleGoopBaselineBegin(data); return true; }
            else if (type == WorldKeys.MsgGoopChunk)
            {
                // R6-P12 localization: a chunk datagram that reached the dispatcher is
                // counted here, and one that reached the handler is counted there, so
                // "delivered but neither accepted nor rejected" can be attributed to
                // the layer that dropped it.
                port.CountChunkDispatch();
                if (port.IsClient) port.HandleGoopChunk(data);
                return true;
            }
            else if (type == WorldKeys.MsgGoopBaselineEnd) { if (port.IsClient) port.HandleGoopBaselineEnd(data); return true; }
            else if (type == WorldKeys.MsgGoopBaselineApplied) { if (port.Hosting) port.HandleGoopBaselineApplied(data, from); return true; }
            else if (type == EconomyKeys.MsgCoinSpawn) { if (port.IsClient) port.HandleCoinSpawn(data); return true; }
            else if (type == EconomyKeys.MsgCoinRemove) { if (port.IsClient) port.HandleCoinRemove(data); return true; }
            else if (type == EconomyKeys.MsgCoinGrant) { if (port.IsClient) port.HandleCoinGrant(data); return true; }
            else if (type == EconomyKeys.MsgCoinAdopt) { if (port.IsClient) port.HandleCoinAdopt(data); return true; }
            else if (type == EconomyKeys.MsgCoinLedger) { if (port.IsClient) port.HandleCoinLedger(data); return true; }
            else if (type == EconomyKeys.MsgCoinResult) { if (port.IsClient) port.HandleCoinResult(data); return true; }
            else if (type == EconomyKeys.MsgCoinBaseline) { if (port.IsClient) port.HandleCoinBaselineChunk(data); return true; }
            else if (type == PersonalCoinRules.MsgCoinPersonalCredit) { if (port.IsClient) port.HandlePersonalCredit(data); return true; }
            else if (type == EconomyKeys.MsgPickupRemove) { if (port.IsClient) port.HandlePickupRemove(data); return true; }
            else if (type == EconomyKeys.MsgPickupDropAck) { if (port.IsClient) port.HandlePickupDropAck(data); return true; }
            else if (type == EconomyKeys.MsgNpcTradeReply) { if (port.IsClient) port.HandleNpcTradeReply(data); return true; }
            else if (type == EconomyKeys.MsgPickupReject) { if (port.IsClient) port.HandlePickupReject(data); return true; }
            else if (type == SessionKeys.MsgSettlement) { port.HandleSettlement(data); return true; }
            else if (type == PlayerKeys.MsgCoopLife) { if (port.IsClient) port.HandleCoopLife(data); return true; }
            else if (type == GunSoulResetWire.Message) { if (port.IsClient) port.HandleGunSoulReset(data); return true; }
            else if (type == GunSoulResetWire.AckMessage) { if (port.IsClient) port.HandleOwnGunSoulAck(data); return true; }
            return false;
        }

        private static bool TryDownBossEffects(Port.BossEffectsPort port, byte type, byte[] data)
        {
            if (type == ActorKeys.MsgBossState) { if (port.IsClient) port.HandleBossState(data); return true; }
            else if (type == BossDialogueWire.Message) { if (port.IsClient) port.HandleBossDialogue(data); return true; }
            else if (type == BossPartsWire.MsgBossParts) { if (port.IsClient) port.HandleBossParts(data); return true; }
            else if (type == BossChildrenWire.MsgBossChildren) { if (port.IsClient) port.HandleBossChildren(data); return true; }
            else if (type == Port.BossEffectsPort.MsgMinigameAuthority) { if (port.IsClient) port.HandleMinigameAuthority(data); return true; }
            else if (type == MeduziPresentationWire.StateMessage) { if (port.IsClient) port.HandleMeduziVisual(data); return true; }
            else if (type == MeduziPresentationWire.ProjectileMessage) { if (port.IsClient) port.HandleMeduziProjectileVisual(data); return true; }
            else if (type == MeduziPresentationWire.AnimationMessage) { if (port.IsClient) port.HandleMeduziAnimation(data); return true; }
            else if (type == MeduziPresentationWire.EventMessage) { if (port.IsClient) port.HandleMeduziEvent(data); return true; }
            else if (type == MeduziCorpseWire.Message) { if (port.IsClient) port.HandleMeduziCorpseTerminal(BitConverter.ToUInt16(data, 8)); return true; }
            else if (type == EnemyLaserWire.MsgEnemyLaser) { if (port.IsClient) port.HandleEnemyLaser(data); return true; }
            else if (type == DaggerReticleWire.Message) { if (port.IsClient) port.HandleDaggerReticles(data); return true; }
            else if (type == StatueEyeWire.Message) { if (port.IsClient) port.HandleStatueEye(data); return true; }
            else if (type == GullOutroWire.Message) { if (port.IsClient) port.HandleGullOutro(data); return true; }
            else if (type == RoomLightingWire.Message) { if (port.IsClient) port.HandleRoomLighting(data); return true; }
            else if (type == BashelliskDeathWire.Message) { if (port.IsClient) port.HandleBashelliskDeath(data); return true; }
            else if (type == MimicBeamWire.Message) { if (port.IsClient) port.HandleMimicBeam(data); return true; }
            else if (type == DragunIntroWire.Message) { if (port.IsClient) port.HandleDragunIntro(data); return true; }
            else if (type == MineFlayerTrailWire.Message) { if (port.IsClient) port.HandleMineFlayerTrail(data); return true; }
            else if (type == CannonbalrogSmokeWire.Message) { if (port.IsClient) port.HandleCannonbalrogSmoke(data); return true; }
            else if (type == DemonWallDeathWire.Message) { if (port.IsClient) port.HandleDemonWallDeath(data); return true; }
            else if (type == HelicopterDeathWire.Message) { if (port.IsClient) port.ApplyHelicopterDeath(data); return true; }
            else if (type == EnemyExplosionWire.Message) { if (port.IsClient) port.HandleEnemyExplosionVisual(data); return true; }
            else if (type == CompatExploderVfxWire.Message) { if (port.IsClient) port.HandleCompatExploderVfx(data); return true; }
            else if (type == FuselierTrapWire.Message) { if (port.IsClient) port.HandleFuselierTraps(data); return true; }
            else if (type == ReinforcementVfxWire.Message) { if (port.IsClient) port.HandleReinforcementVfx(data); return true; }
            return false;
        }

        private static bool TryDownPlayerPresentation(Port.PlayerPresentationPort port, byte type, byte[] data)
        {
            if (type == AuthoredAudioDeliveryWire.Message) { if (port.IsClient) port.HandleAuthoredAudioDelivery(data); return true; }
            else if (type == PlayerImpactAudioWire.Message) { if (port.IsClient) port.HandlePlayerImpactAudio(data); return true; }
            // #639：玩家着火跨阈值红径向爆点（主机 → 全体；客机只调原生同一串粒子调用）。
            else if (type == PlayerBurnBurstWire.Message) { if (port.IsClient) port.HandlePlayerBurnBurst(data); return true; }
            else if (type == CoopSignalWire.Message) { if (port.IsClient) port.HandleCoopSignal(data); return true; }
            // #640/#647：玩家道具一次性 poof（主机 → 全体；客机按 itemId 取同一份 prefab 重放）。
            else if (type == PlayerItemPoofWire.Message) { if (port.IsClient) port.HandlePlayerItemPoof(data); return true; }
            else if (type == CompatAttachedVfxWire.Message) { if (port.IsClient) port.HandleCompatAttachedVfx(data); return true; }
            // PR17：固定世界坐标的一次性物品特效（0x3F，纯视觉只播一次）。
            else if (type == CompatWorldPointVfxWire.Message) { if (port.IsClient) port.HandleCompatWorldPointVfx(data); return true; }
            else if (type == PlayerDustWire.Message) { if (port.IsClient) port.HandlePlayerDust(data); return true; }
            else if (type == ConsumablePickupVfxWire.Message) { if (port.IsClient) port.HandleConsumablePickupVfx(data); return true; }
            // #642：可踢物 Interact 的那一声（主机 → 全体；客机在 host primary 的位置重放一次）。
            else if (type == KickableKickAudioWire.Message) { if (port.IsClient) port.HandleKickableKickAudio(data); return true; }
            // #643：玩家围巾的持续网格（主机 → 全体；客机按槽位重建自己那份表现）。
            else if (type == ScarfMeshWire.Message) { if (port.IsClient) port.HandleScarfMesh(data); return true; }
            else if (type == PlayerCheeseWire.Message) { if (port.IsClient) port.AcceptPlayerCheese(PlayerCheeseWire.ReadValidated(data)); return true; }
            else if (type == PlayerCardboardWire.Message) { if (port.IsClient) port.AcceptPlayerCardboard(PlayerCardboardWire.ReadValidated(data)); return true; }
            else if (type == PlayerCigaretteWire.StateMessage || type == PlayerCigaretteWire.EventMessage)
            { if (port.IsClient) port.ReceivePlayerCigarette(data); return true; }
            else if (type == PlayerDownwellAfterImageWire.StateMessage || type == PlayerDownwellAfterImageWire.EventMessage)
            { if (port.IsClient) port.ReceivePlayerDownwellAfterImage(data); return true; }
            else if (type == PlayerCosmicWire.Message) { if (port.IsClient) port.ReceivePlayerCosmic(data); return true; }
            else if (type == CompatPersistentVisualWire.Message) { if (port.IsClient) port.ReceiveCompatPersistentVisual(data); return true; }
            else if (type == PlayerBattleStandardWire.Message) { if (port.IsClient) port.ReceivePlayerBattleStandard(data); return true; }
            else if (type == PlayerRageFaceWire.StateMessage || type == PlayerRageFaceWire.EventMessage) { if (port.IsClient) port.ReceivePlayerRageFace(data); return true; }
            else if (type == PlayerJetpackWire.Message) { if (port.IsClient) port.ReceivePlayerJetpack(data); return true; }
            else if (type == GunLightWire.Message) { if (port.IsClient) port.ReceiveGunLight(data); return true; }
            else if (type == TalkingGunWire.StateMessage) { if (port.IsClient) port.ReceiveTalkingGun(data); return true; }
            else if (type == BlackHolePresentationWire.StateMessage || type == BlackHolePresentationWire.EndMessage) { if (port.IsClient) port.ReceiveBlackHole(data); return true; }
            else if (type == InstantSingleVisualWire.Message) { if (port.IsClient) port.ReceiveInstantSingleVisual(data); return true; }
            else if (type == CompatProjectileImpactVfxWire.Message) { if (port.IsClient) port.ReceiveCompatProjectileImpactVfx(data); return true; }
            else if (type == PlayerArmorDropWire.Message) { if (port.IsClient) port.HandlePlayerArmorDrop(data); return true; }
            else if (type == MovingHazardWire.Message) { if (port.IsClient) port.HandleMovingHazards(data); return true; }
            // #220：主机对客机上行帧的接收 ACK（客机只用于停止自己的重发窗口）。
            else if (type == AuthoredAudioDeliveryWire.AckMessage) { if (port.IsClient) port.HandleAuthoredAudioUplinkAck(data); return true; }
            return false;
        }

        private static bool TryDownSceneAndRoom(Port.SceneAndRoomPort port, byte type, byte[] data, PeerHandle from)
        {
            if (type == TreadnaughtPresentationWire.Message) { if (port.IsClient) port.HandleTreadnaughtPresentation(data); return true; }
            else if (type == BeholsterChargeWire.Message) { if (port.IsClient) port.HandleBeholsterCharge(data); return true; }
            else if (type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose) { if (port.IsClient) port.HandleBabyDragun(data); return true; }
            else if (type == BossDeathViewWire.MsgBossDeathView) { if (port.IsClient) port.HandleBossDeathView(data); return true; }
            else if (type == PastSceneWire.Message || type == PastSceneWire.MsgPastSceneControl) { if (port.IsClient) port.HandlePastScene(data); return true; }
            else if (type == BossMusicWire.Message) { if (port.IsClient) port.HandleBossMusic(data); return true; }
            else if (type == BossActorVisualWire.Message) { if (port.IsClient) port.HandleBossActorVisual(data); return true; }
            else if (type == LichCosmicWire.Message) { if (port.IsClient) port.HandleLichCosmic(data); return true; }
            else if (type == EnemyVfxWire.Message) { if (port.IsClient) port.HandleEnemyVfx(data); return true; }
            else if (type == EnemyChildAnimatorWire.Message) { if (port.IsClient) port.HandleEnemyChildAnimator(data); return true; }
            else if (type == PlayerKeys.MsgSuperhotState) { if (port.IsClient) port.HandleSuperhotState(data); return true; }
            else if (type == CombatKeys.MsgRocketState) { if (port.IsClient) port.HandleRocketState(data); return true; }
            else if (type == CombatKeys.MsgRocketEnd) { if (port.IsClient) port.HandleRocketEnd(data); return true; }
            else if (type == WorldKeys.MsgRoomState) { if (port.IsClient) port.HandleRoomState(data); return true; }
            else if (type == DrillRoomWire.Message) { if (port.IsClient) port.HandleDrillRoomEvent(data); return true; }
            else if (type == WorldKeys.MsgTableFlip) { if (port.IsClient) port.HandleTableFlip(data); return true; }
            else if (type == WorldKeys.MsgEnvironmentState) { if (port.IsClient) port.HandleEnvironmentState(data); return true; }
            else if (type == CrestOfferingWire.Message) { if (port.IsClient) port.HandleCrestOfferingPacket(data, from); return true; }
            else if (type == GenerationAuthorityWire.MsgGenAuthority) { if (port.IsClient) port.HandleGenAuthorityChunk(data); return true; }
            return false;
        }

        private static bool TryDownActionsAndCorpses(Port.ActionsAndCorpsesPort port, byte type, byte[] data, PeerHandle from)
        {
            if (type == WireProtocol.MsgBlankBossCap)
            {
                // DispatchWorldEnvelope has already sliced out the inner frame, so its header starts at 0.
                if (port.CurrentConsumableHost(from) && data.Length == 8 + BlankBossCapWire.WireByteLength)
                    port.TryHandleBlankBossCapPacketFromHost(data, 8, BlankBossCapWire.WireByteLength);
                return true;
            }
            else if (type == CombatKeys.MsgBlankUsed) { if (port.IsClient) port.HandleBlankRelay(data); return true; }
            // R9.2: the host's answer to a submitted active-item strike, for every peer (the owner
            // stops retransmitting, everyone plays the item's own effect at the accepted point).
            else if (type == EconomyKeys.MsgActiveItemUsed) { port.HandleActiveItemUsed(data); return true; }
            else if (type == EconomyKeys.MsgDamageCredit) { port.HandleDamageCredit(data); return true; }
            else if (type == CombatKeys.MsgBlankAck) { port.HandleBlankAck(data); return true; }
            else if (type == WorldKeys.MsgEnvironmentAck) { if (port.IsClient) port.HandleEnvironmentAck(data); return true; }
            else if (type == WorldKeys.MsgMineCartState) { if (port.IsClient) port.HandleMineCartState(data); return true; }
            else if (type == PlayerKeys.MsgSpectrePhase) { if (port.IsClient) port.HandleSpectrePhase(data); return true; }
            else if (type == PlayerKeys.MsgPlayerName) { port.HandlePlayerNamePacket(data); return true; }
            else if (type == SessionKeys.MsgLeaveSession) { if (port.IsClient) port.HandleRemoteLeave(); return true; }
            else if (type == ActorKeys.MsgBossAssembly) { if (port.IsClient) port.HandleBossAssembly(data); return true; }
            else if (type == DoorLordSceneWire.Message) { if (port.IsClient) port.HandleDoorLordScene(data); return true; }
            else if (type == EconomyKeys.MsgPickupShareResult) { if (port.IsClient) port.HandlePickupShareResult(data); return true; }
            else if (type == CombatKeys.MsgPlayerShots) { if (port.IsClient) port.HandlePlayerShots(data); return true; }
            else if (type == CombatKeys.MsgPlayerShotEnds) { if (port.IsClient) port.HandlePlayerShotEnds(data); return true; }
            else if (type == BigShotgunWire.Message) { if (port.IsClient) port.HandleBigShotgunVisual(data); return true; }
            else if (type == InstantSlowWire.Message) { port.HandleInstantSlow(data, from); return true; }
            else if (type == CoopPastDuelWire.Message) { port.HandleCoopPastDuel(data); return true; }
            else if (type == WorldKeys.MsgCorpseState) { if (port.IsClient) port.HandleCorpseState(data); return true; }
            else if (type == WorldKeys.MsgCorpseRemove) { if (port.IsClient) port.HandleCorpseRemove(data); return true; }
            else if (type == WorldKeys.MsgCorpseKick) { if (port.Hosting) port.HandleCorpseKick(data); return true; }
            else if (type == WorldKeys.MsgCorpseBlastFx) { if (port.IsClient) port.HandleCorpseBlastFx(data); return true; }
            return false;
        }

        private static bool TryDownEnemyAndChallenge(Port.EnemyAndChallengePort port, byte type, byte[] data)
        {
            if (type == ActorKeys.MsgEnemyStatus) { if (port.IsClient) port.HandleEnemyStatus(data); return true; }
            // #240：主机权威的敌人血量（按实例级线上 id；既有的 Boss 帧通道只覆盖带血条的敌人）。
            else if (type == EnemyHealthWire.Message) { if (port.IsClient) port.HandleEnemyHealth(data); return true; }
            // #207：主机权威的 SnakeGuy vfx 子物体相位（子路径 + clip 名 + frame + 局部变换，
            // 独立于根 0x10；旧端在两处静默丢弃该 opcode）。
            else if (type == EnemyChildAnimWire.Message) { if (port.IsClient) port.HandleEnemyChildAnim(data); return true; }
            // #203：主机权威的 Tarnisher 独立子物体相位（vfx/shadow 路径/挂点 + clip 名 + frame
            // + 局部变换，独立于根 0x10；旧端在两处静默丢弃该 opcode）。
            else if (type == EnemySubPartsWire.Message) { if (port.IsClient) port.HandleEnemySubParts(data); return true; }
            // #77：子弹王侍从的一次性事件（权杖落地 / 掉帽子）。主机权威的原生副作用变成可回放事件；
            // 客机只按事件重放，绝不自己发。旧端在 IsCompletePacket 的 default、IsWorldPayload 白名单与
            // TransportPolicy 三处静默丢弃它（行为退回到今天：权杖不落、帽子不飞）。
            else if (type == BulletKingToadieWire.Message) { if (port.IsClient) port.HandleBulletKingToadieEvents(data); return true; }
            // #193：DynamiteGuy 的 vfx/spark 独立子物体相位（floor 作用域、加法型）。
            else if (type == EnemyChildPoseWire.Message) { if (port.IsClient) port.HandleEnemyChildPose(data); return true; }
            // #196：CoalGuy 的 eyes 独立子物体相位（floor 作用域、加法型；票面唯一具名挂点）。
            else if (type == EnemyChildAnimationWire.Message) { if (port.IsClient) port.HandleEnemyChildAnimation(data); return true; }
            // #205：Mouser 死亡碎片簇事实（主机 → 全体，Event/ReliableNoNagle 加法型；只传事实，
            // 客机用本端同 prefab 的原生 SpawnManager.SpawnDebris + DebrisObject.Trigger 重放）。
            else if (type == ActorKeys.MsgEnemyShardBurst) { if (port.IsClient) port.HandleEnemyShardBurst(data); return true; }
            // #1459：敌人变形一次性可靠事件（主机 → 全体，floor 作用域，加法型）。
            else if (type == EnemyTransmogrifyWire.Message) { if (port.IsClient) port.HandleEnemyTransmogrify(data); return true; }
            // #370：死亡附属物（头盔/死亡 debris launcher）事实包。只用 kind+index，预制体取本端同一具。
            else if (type == EnemyDeathDropWire.Message) { if (port.IsClient) port.HandleEnemyDeathDrop(data); return true; }
            // #371：形态状态包。接收端只贴「隐藏/无碰撞」这两个原生动画事件本身会造成的结果。
            else if (type == EnemyFormWire.Message) { if (port.IsClient) port.HandleEnemyForm(data); return true; }
            else if (type == StatusCrystalsWire.Message) { if (port.IsClient) port.HandleStatusCrystals(data); return true; }
            else if (type == ChallengeRoomWire.Message) { if (port.IsClient) port.HandleRoomChallengePacket(data); return true; }
            else if (type == NpcOxSourceWire.Message) { if (port.IsClient) port.HandleNpcOxSource(data); return true; }
            else if (type == AdrenalineWire.Message) { if (port.IsClient) port.HandleAdrenalinePacket(data); return true; }
            else if (type == ChallengeCircleWire.Message) { if (port.IsClient) port.HandleCircleBurstChallengePacket(data); return true; }
            else if (type == ChallengeFriendlyFireWire.Message) { if (port.IsClient) port.HandleChallengeFriendlyFirePacket(data); return true; }
            else if (type == ForgeHammerWire.Message) { if (port.IsClient) port.HandleForgeHammer(data); return true; }
            else if (type == GripMasterBanishWire.Message)
            {
                GripMasterBanishEvent message;
                if (port.IsClient && GripMasterBanishWire.TryRead(data, WireProtocol.Revision, out message))
                    port.HandleGripMasterBanish(message, 0);
                return true;
            }
            else if (type == BelloReactionWire.Message) { if (port.IsClient) port.HandleBelloReaction(data); return true; }
            else if (type == NpcDoctorWire.Message) { if (port.IsClient) port.HandleDoctorFrame(data); return true; }
            else if (type == NpcTutorialWire.Message) { if (port.IsClient) port.HandleNpcTutorialKill(data); return true; }
            else if (type == GhostShotWire.MsgGhostShotState) { if (port.IsClient) port.HandleGhostShotState(data); return true; }
            else if (type == GhostShotWire.MsgGhostShotEnd) { if (port.IsClient) port.HandleGhostShotEnd(data); return true; }
            return false;
        }

        private static bool TryDownRunAndEquipment(Port.RunAndEquipmentPort port, byte type, byte[] data, PeerHandle from)
        {
            // P5-10：主机的权威 Magnificence 状态（item + generated + 各槽位回执）。
            if (type == EconomyKeys.MsgMagnificenceState) { if (port.IsClient) port.AcceptMagnificenceState(data); return true; }
            // P5-26：主机的 Jam 判定与整层集合（客户端只重放，绝不自己掷点）。
            else if (type == ActorKeys.MsgJammedAssign) { if (port.IsClient) port.HandleJammedAssign(data); return true; }
            else if (type == ActorKeys.MsgJammedState) { if (port.IsClient) port.HandleJammedState(data); return true; }
            // P5-5：主机裁决的"本层有没有 Lord of the Jammed"（客户端据此生成/拆掉**本地**实体；
            // 触发上报 0x92 走主机侧的路由 `HandleClientWorldPacket`，槽位要取连接的分配结果）。
            else if (type == ActorKeys.MsgLotJState) { if (port.IsClient) port.AcceptLordOfTheJammedState(data); return true; }
            // P5-6：主机下行的每槽位属性镜像（客户端只读，不再自己推断别人的属性）。
            else if (type == PlayerStatsWire.MsgPlayerStatsSnapshot)
            {
                if (port.IsClient) port.HandlePlayerStatsSnapshot(data);
                return true;
            }
            // P5-12/P5-13：同伴/Guon 的全量表与显式移除（持有端与主机两向都要处理：
            // 持有端自己也要收主机的全量表，主机既发也收，客户端只收）。
            else if (type == CompanionsWire.MsgState) { if (port.IsClient || port.Hosting) port.HandleCompanionState(data); return true; }
            else if (type == CompanionsWire.MsgEnds) { if (port.IsClient || port.Hosting) port.HandleCompanionEnds(data); return true; }
            else if (type == CompanionPetWire.Message) { if (port.IsClient) port.HandleCompanionPet(data); return true; }
            // 门锁（判定④）：主机权威状态（客户端据此在本地开/关同一扇门）。
            else if (type == DoorLockWire.MsgDoorLockState)
            {
                if (data.Length == SharedKeyWire.Size)
                {
                    if (port.CurrentConsumableHost(from)) port.TryHandleSharedKeyPacketFromHost(data, 0, data.Length);
                }
                else if (port.IsClient && data.Length == DoorLockWire.StateSize) port.HandleDoorLockState(data);
                return true;
            }
            // P5-19：主机对"我缓存了哪几口箱"的回执与权威移除（客户端据此停下重发 / 撤掉本地副本）。
            else if (type == ChestCarryWire.MsgChestCarryAck) { if (port.IsClient) port.HandleChestCarryAck(data); return true; }
            else if (type == ChestCarryWire.MsgChestCarryRemove) { if (port.IsClient) port.HandleChestCarryRemove(data); return true; }
            // P5-19①（Revision 65）：主机对地图点选传送请求的裁决（放行才执行原生传送）。
            else if (type == MapTeleportWire.MsgMapTeleportVerdict) { if (port.IsClient) port.HandleMapTeleportVerdict(data); return true; }
            // P5-7：神龛的使用请求（主机 → 全体 的**世界物件结果重放**，复用 0x96 那条 28 字节包）
            // 与权威状态（0x97，兼作 ACK）。
            else if (type == ShrineRules.MsgUse) { if (port.IsClient) port.HandleShrineUseRelayPacket(data); return true; }
            else if (type == ShrineRules.MsgState) { if (port.IsClient) port.HandleShrineStatePacket(data); return true; }
            // P5-11：生命分配器的权威表（主机 → 全体；客户端据此镜像进原生静态）。
            else if (type == EtgMultiplayerHeartStorageWire.MsgStorage)
            {
                if (port.IsClient) port.HandleHeartStoragePacket(data);
                return true;
            }
            else if (type == CombatKeys.MsgPlayerMesh)
            {
                if (port.IsClient) port.HandlePlayerMesh(data);
                return true;
            }
            else if (type == CombatKeys.MsgPlayerMeshEnds)
            {
                if (port.IsClient) port.HandlePlayerMeshEnds(data);
                return true;
            }
            else if (type == PlayerKeys.MsgWeaponDescriptor) { if (port.IsClient) port.AcceptWeaponDescriptorPacket(data); return true; }
            else if (type == PlayerKeys.MsgWeaponDescriptorRequest) { if (port.IsClient) port.HandleWeaponDescriptorRequestFromHost(data); return true; }
            return false;
        }

        internal void HandleStateCoalescedBatch(Port port, byte[] data, PeerHandle source, bool clientReceiving)
        {
            int count;
            if (!StateFrameCoalesceWire.TryUnpackSlices(data, 0, data.Length, UnpackScratch, out count))
            {
                port.RejectBatch();
                return;
            }
            DispatchStateCoalescedBatch(port, data, source, clientReceiving, count);
        }

        internal void DispatchStateCoalescedBatch(Port port, byte[] data, PeerHandle source, bool clientReceiving, int count)
        {
            bool profileChildren = port.ProfileEnabled;
            for (int i = 0; i < count; i++)
            {
                StateFrameCoalesceWire.CoalescedSubPacket slice = UnpackScratch[i];
                bool valid;
                bool validated = Port.TryValidatePacketShape(data, slice.Offset, slice.Length, slice.Opcode, out valid);
                if (validated && !valid) continue;
                bool borrow = validated && Port.CanBorrowEnvelopeInner(slice.Opcode);
                byte[] sub = borrow ? ingressState.RealtimeBuffers[slice.Length] : null;
                if (sub == null)
                {
                    sub = new byte[slice.Length];
                    if (borrow) ingressState.RealtimeBuffers[slice.Length] = sub;
                }
                Buffer.BlockCopy(data, slice.Offset, sub, 0, slice.Length);
                if (!validated && !Port.IsCompletePacket(sub)) continue;
                long childStart = profileChildren ? port.ElapsedTicks : 0L;
                if (clientReceiving) port.DispatchClientWorldPacket(sub, source);
                else port.HandleClientWorldPacket(sub, source);
                if (profileChildren) port.ProfileCoalescedChild(slice.Opcode, port.ElapsedTicks - childStart);
            }
        }
    }
}
#endif
