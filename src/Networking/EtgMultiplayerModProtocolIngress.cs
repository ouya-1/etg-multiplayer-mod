#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Text;
using System.Collections.Generic;
using SubPartView = EtgMultiplayer.EnemySubParts.SubPartView;
using PendingSubPart = EtgMultiplayer.EnemySubParts.PendingSubPart;
using ToadieScepterView = EtgMultiplayer.EnemySubParts.ToadieScepterView;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Keep the census root and the real-play diagnostic fields on the plugin.
        internal sealed class EnemySubPartsState
        {
            internal readonly Dictionary<int, SubPartView> enemySubPartViews = new Dictionary<int, SubPartView>();
            internal readonly Dictionary<long, PendingSubPart> enemySubPartsPending = new Dictionary<long, PendingSubPart>();
            internal readonly Dictionary<long, uint> enemySubPartsAppliedSeq = new Dictionary<long, uint>();
            // #77 part 2 的三张独立表：**绝不**复用 (id<<1)|part 的既有键（part=2 会与 id+1 的 part=0 撞键）。
            internal readonly Dictionary<int, ToadieScepterView> toadieScepterViews =
                new Dictionary<int, ToadieScepterView>();
            internal readonly Dictionary<int, PendingSubPart> toadieScepterPending =
                new Dictionary<int, PendingSubPart>();
            internal readonly Dictionary<int, uint> toadieScepterAppliedSeq = new Dictionary<int, uint>();
            internal readonly List<EnemySubPartsWire.Record> enemySubPartsBatch = new List<EnemySubPartsWire.Record>();
            internal readonly EnemySubPartsWire.Record enemySubPartsScratch = new EnemySubPartsWire.Record();
            internal readonly List<int> enemySubPartsScratchIds = new List<int>();
            internal readonly List<long> enemySubPartsScratchKeys = new List<long>();
            internal readonly List<int> enemySubPartsScratchKeysToadie = new List<int>();
            internal float enemySubPartsLastSample;
            internal float enemySubPartsPendingTimer;
            internal float enemySubPartsLogTimer;
            internal int enemySubPartsQueued;
            internal long toadieSceptersSent, toadieSceptersApplied, toadieSceptersStopped;
            internal long toadieSceptersDetached, toadieSceptersStale, toadieSceptersClipMissing;
            internal long enemySubPartsLogLines;
        }

        private readonly EnemySubPartsState partsState = new EnemySubPartsState();
        private long enemySubPartsSentRecords, enemySubPartsReceived, enemySubPartsApplied;
        private long enemySubPartsInvalid, enemySubPartsStaleSeq, enemySubPartsMissing;
        private long enemySubPartsClipMissing, enemySubPartsAnimatorEnabled, enemySubPartsShadowApplied;
        private long enemySubPartsSpriteMismatch, enemySubPartsPendingDropped, enemySubPartsResolveFailed;

        private EnemySubParts enemySubParts;
        private EnemySubParts SubParts
        {
            get { return enemySubParts ?? (enemySubParts = new EnemySubParts(new EnemySubPartsPort(this), partsState)); }
        }

        private void BroadcastEnemySubParts() { SubParts.BroadcastEnemySubParts(); }
        private void HandleEnemySubParts(byte[] data) { SubParts.HandleEnemySubParts(data); }
        private void TickEnemySubParts(float dt) { SubParts.TickEnemySubParts(dt); }
        private void ClearEnemySubPartsState() { SubParts.ClearEnemySubPartsState(); }
        private static void HideTerminalMuleShadow(EnemyState state) { EnemySubParts.HideTerminalMuleShadow(state.guid, state.actor); }

        internal sealed class EnemySubPartsPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal EnemySubPartsPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal int Count { get { return owner.enemyStates.Count; } }
            internal bool Contains(int id) { return owner.enemyStates.ContainsKey(id); }
            internal bool Send(byte[] packet) { return owner.BroadcastWorldPacket(packet); }
            internal void Log(string value) { owner.LogBoth(value); }
            internal static bool Newer(uint seq, uint previous) { return IsEnemySampleNewer(seq, previous); }

            internal void SampleEnemies(EnemySubParts parts)
            {
                foreach (KeyValuePair<int, EnemyState> kv in owner.enemyStates)
                {
                    EnemyState state = kv.Value;
                    if (state != null && state.actor != null) parts.SampleEnemy(kv.Key, state.actor, state.guid, state.floor);
                }
            }

            internal AIActor Actor(int id, out string guid)
            {
                EnemyState state;
                if (owner.enemyStates.TryGetValue(id, out state) && state != null) { guid = state.guid; return state.actor; }
                guid = null;
                return null;
            }

            internal bool TryShadow(int id, out AIActor actor, out bool visible)
            {
                EnemyState state;
                if (owner.enemyStates.TryGetValue(id, out state))
                {
                    actor = state.actor;
                    visible = state.hasSampleSeq && !state.inactive && !state.gone && !state.clientTerminal;
                    return true;
                }
                actor = null;
                visible = false;
                return false;
            }

            internal long enemySubPartsSentRecords { get { return owner.enemySubPartsSentRecords; } set { owner.enemySubPartsSentRecords = value; } }
            internal long enemySubPartsReceived { get { return owner.enemySubPartsReceived; } set { owner.enemySubPartsReceived = value; } }
            internal long enemySubPartsApplied { get { return owner.enemySubPartsApplied; } set { owner.enemySubPartsApplied = value; } }
            internal long enemySubPartsInvalid { get { return owner.enemySubPartsInvalid; } set { owner.enemySubPartsInvalid = value; } }
            internal long enemySubPartsStaleSeq { get { return owner.enemySubPartsStaleSeq; } set { owner.enemySubPartsStaleSeq = value; } }
            internal long enemySubPartsMissing { get { return owner.enemySubPartsMissing; } set { owner.enemySubPartsMissing = value; } }
            internal long enemySubPartsClipMissing { get { return owner.enemySubPartsClipMissing; } set { owner.enemySubPartsClipMissing = value; } }
            internal long enemySubPartsAnimatorEnabled { get { return owner.enemySubPartsAnimatorEnabled; } set { owner.enemySubPartsAnimatorEnabled = value; } }
            internal long enemySubPartsShadowApplied { get { return owner.enemySubPartsShadowApplied; } set { owner.enemySubPartsShadowApplied = value; } }
            internal long enemySubPartsSpriteMismatch { get { return owner.enemySubPartsSpriteMismatch; } set { owner.enemySubPartsSpriteMismatch = value; } }
            internal long enemySubPartsPendingDropped { get { return owner.enemySubPartsPendingDropped; } set { owner.enemySubPartsPendingDropped = value; } }
            internal long enemySubPartsResolveFailed { get { return owner.enemySubPartsResolveFailed; } set { owner.enemySubPartsResolveFailed = value; } }
        }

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

        private readonly EtgMultiplayerIngressState ingressState = new EtgMultiplayerIngressState();
        private StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch
        {
            get { return ingressState.UnpackScratch; }
        }

        private bool CurrentConsumableHost(PeerHandle from)
        {
            Peer host;
            return IsClient && sessionStarted && from.Equals(manualPeer) && currentEnvelopeBinding != 0
                && remotePlayers.TryGetValue(0, out host) && RemoteIdentityAdmitted(0, currentEnvelopeBinding, host);
        }

        private void HandleWorldPacket(byte[] data, PeerHandle from)
        {
            // R6-P12: entry counter for the baseline chunk type - the dispatcher is the
            // first place the type chain runs, so this separates "never entered" from
            // "entered and consumed by an earlier branch".
            if (data[4] == MsgGoopChunk) hwpChunkEntered++;
            // `MsgRunStats` 的两级计数：进没进 dispatch、进没进它自己的 case。
            // 客户端 `app=try0` 时这两级一放就能分出是"包没到"还是"到了被前面吃掉"。
            if (data[4] == MsgRunStats) hwpStatsEntered++;
            byte type = data[4];
            if (type == MsgFloorDescriptor)
            {
                AcceptFloorDescriptor(data);
                return;
            }

            if (type == MsgSessionStart || type == MsgFloorSync)
            {
                // Legacy 0x04/0x05 cannot supply authoritative run rules. Only 0x0B starts a floor.
                return;
            }

            if (type == StateFrameCoalesceWire.Message)
            {
                HandleStateCoalescedBatch(data, from, true);
                return;
            }

            if (TryDownProgressAndActors(type, data, from)) return;
            if (TryDownProjectilesAndEconomy(type, data, from)) return;
            if (TryDownBossEffects(type, data)) return;
            if (TryDownPlayerPresentation(type, data)) return;
            if (TryDownSceneAndRoom(type, data, from)) return;
            if (TryDownActionsAndCorpses(type, data, from)) return;
            if (TryDownEnemyAndChallenge(type, data)) return;
            if (TryDownRunAndEquipment(type, data, from)) return;
        }

        private bool TryDownProgressAndActors(byte type, byte[] data, PeerHandle from)
        {
            if (type == MsgHuntProgress)
            {
                HandleHuntProgress(data);
                return true;
            }
            else if (type == MsgEnemyKillProgress)
            {
                if (IsClient) HandleEnemyKillProgress(data);
                return true;
            }
            else if (type == MsgBossFlagProgress)
            {
                if (IsClient) DispatchBossFlagProgress(data);
                return true;
            }
            else if (type == MsgEnemySnap)
            {
                if (IsClient) HandleEnemySnap(data);
                return true;
            }
            else if (type == MsgEnemyRemove)
            {
                // 前 400 批都计数；前 12 条里有大 ID 才记录整段前缀。
                if (IsClient && enemyRemoveArrivals < 400)
                {
                    enemyRemoveArrivals++;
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
                        var line = new StringBuilder("enemy removal arrival #").Append(enemyRemoveArrivals).Append(" ids=");
                        for (int i = 0; i < observed; i++)
                        {
                            if (i != 0) line.Append(',');
                            line.Append((int)BitConverter.ToUInt16(data, 8 + 3 * i));
                        }
                        LogBoth(line.ToString());
                    }
                }
                if (IsClient) HandleEnemyRemove(data);
                return true;
            }
            else if (type == MsgEnemyDeath)
            {
                // R10.3: the descriptor always precedes the terminal for the same entity in the same tick,
                // so a receiver that sees this case has the death's own inputs by the time the replica is
                // retired.  (The first build registered it in the host's client-message chain instead, and
                // the wire showed the packets delivered while no process ever handled one.)
                if (IsClient) HandleEnemyDeath(data);
                return true;
            }
            else if (type == MsgRoomSeal)
            {
                if (IsClient) HandleRoomSeal(data);
                return true;
            }
            else if (type == MsgEnemySpawn)
            {
                if (IsClient)
                {
                    // Calls before Awake binds the domains still belong to this instance.
                    EtgDomainRouteBinding routes = domainRoutes;
                    if (routes == null) ((IEtgEnemyLifecycleRoute)this).SpawnEnemy(data);
                    else routes.SpawnEnemy(data);
                }
                return true;
            }
            else if (type == ProjectileDescriptorWire.MsgEnemyTerminalDefinition)
            {
                // Host -> client only (plan 8.2.3): the reply to a directed
                // template request.  A client never sends it, so the host has no
                // dispatch case and cannot be made to cache a foreign guid.
                if (IsClient) HandleEnemyTerminalDefinition(data);
                return true;
            }
            else if (type == ProjectileDescriptorCatalog.MsgTemplateCatalog)
            {
                // Host -> client only (plan 8.2.1): the negotiated descriptor
                // table.  A client installs a complete, fingerprint-verified table
                // and requests it again when an id or fingerprint is unknown.
                if (IsClient) HandleTemplateCatalogChunk(data);
                return true;
            }
            else if (type == MsgEnemyHitAck)
            {
                HandleEnemyHitAck(data);
                return true;
            }
            else if (type == WireProtocol.MsgEnemyHitBatchAck)
            {
                HandleEnemyHitBatchAck(data);
                return true;
            }
            else if (type == WireProtocol.MsgPlayerPoseBatch)
            {
                HandlePlayerPoseBatch(data, from);
                return true;
            }
            else if (type == MsgRunStats)
            {
                runStatsDispatchReached++;
                HandleRunStats(data);
                return true;
            }
            return false;
        }

        private bool TryDownProjectilesAndEconomy(byte type, byte[] data, PeerHandle from)
        {
            if (type == MsgProjectileSnapshot) { HandleProjectileSnapshot(data); return true; }
            else if (type == MsgProjectileRemove) { HandleProjectileRemove(data); return true; }
            else if (type == ProjectileDestroyAudioWire.Message) { if (IsClient) HandleProjectileDestroyAudio(data); return true; }
            else if (type == MsgProjectileContactAck) { pendingProjectileContacts.Remove(BitConverter.ToUInt32(data, 8)); return true; }
            else if (type == ProjectileReflectionTransportWire.Message) { HandleProjectileReflectionTransport(data, from); return true; }
            else if (type == MsgVitalsSnapshot) { HandleVitalsSnapshot(data); return true; }
            else if (type == MsgSpiceState) { if (IsClient) HandleSpiceState(data); return true; }
            else if (type == MsgPickupSpawn) { if (IsClient) HandlePickupSpawn(data); return true; }
            else if (type == MsgSellPickup) { if (IsClient) HandleSellPickup(data); return true; }
            else if (type == MsgSellControl) { if (IsClient) HandleSellControl(data, from); return true; }
            else if (type == RatTheftVisualWire.Message) { if (IsClient) HandleRatTheftVisual(data); return true; }
            else if (type == MsgGoopOps) { if (IsClient) HandleGoopOps(data); return true; }
            else if (type == MsgGoopRequest) { if (IsClient) HandleGoopWatermark(data); return true; }
            else if (type == MsgGoopDefinitions) { if (IsClient) HandleGoopDefinitions(data); return true; }
            else if (type == MsgGoopBaselineBegin) { if (IsClient) HandleGoopBaselineBegin(data); return true; }
            else if (type == MsgGoopChunk)
            {
                // R6-P12 localization: a chunk datagram that reached the dispatcher is
                // counted here, and one that reached the handler is counted there, so
                // "delivered but neither accepted nor rejected" can be attributed to
                // the layer that dropped it.
                goopIngressCounters.NoteChunkDispatch();
                if (IsClient) HandleGoopChunk(data);
                return true;
            }
            else if (type == MsgGoopBaselineEnd) { if (IsClient) HandleGoopBaselineEnd(data); return true; }
            else if (type == MsgGoopBaselineApplied) { if (hosting) HandleGoopBaselineApplied(data, from); return true; }
            else if (type == MsgCoinSpawn) { if (IsClient) HandleCoinSpawn(data); return true; }
            else if (type == MsgCoinRemove) { if (IsClient) HandleCoinRemove(data); return true; }
            else if (type == MsgCoinGrant) { if (IsClient) HandleCoinGrant(data); return true; }
            else if (type == MsgCoinAdopt) { if (IsClient) HandleCoinAdopt(data); return true; }
            else if (type == MsgCoinLedger) { if (IsClient) HandleCoinLedger(data); return true; }
            else if (type == MsgCoinResult) { if (IsClient) HandleCoinResult(data); return true; }
            else if (type == MsgCoinBaseline) { if (IsClient) HandleCoinBaselineChunk(data); return true; }
            else if (type == PersonalCoinRules.MsgCoinPersonalCredit) { if (IsClient) HandleCoinPersonalCredit(data, null); return true; }
            else if (type == MsgPickupRemove) { if (IsClient) HandlePickupRemove(data); return true; }
            else if (type == MsgPickupDropAck) { if (IsClient) HandlePickupDropAck(data); return true; }
            else if (type == MsgNpcTradeReply) { if (IsClient) HandleNpcTradeReply(data); return true; }
            else if (type == MsgPickupReject) { if (IsClient) HandlePickupReject(data); return true; }
            else if (type == MsgSettlement) { HandleSettlement(data); return true; }
            else if (type == MsgCoopLife) { if (IsClient) HandleCoopLife(data); return true; }
            else if (type == GunSoulResetWire.Message) { if (IsClient) HandleGunSoulReset(data); return true; }
            else if (type == GunSoulResetWire.AckMessage) { if (IsClient) HandleGunSoulAck(data, mySlot); return true; }
            return false;
        }

        private bool TryDownBossEffects(byte type, byte[] data)
        {
            if (type == MsgBossState) { if (IsClient) HandleBossState(data); return true; }
            else if (type == BossDialogueWire.Message) { if (IsClient) HandleBossDialogue(data); return true; }
            else if (type == BossPartsWire.MsgBossParts) { if (IsClient) HandleBossParts(data); return true; }
            else if (type == BossChildrenWire.MsgBossChildren) { if (IsClient) HandleBossChildren(data); return true; }
            else if (type == MsgMinigameAuthority) { if (IsClient) HandleMinigameAuthority(data); return true; }
            else if (type == MsgMeduziVisual) { if (IsClient) HandleMeduziVisual(data); return true; }
            else if (type == MsgMeduziProjectileVisual) { if (IsClient) HandleMeduziProjectileVisual(data); return true; }
            else if (type == MsgMeduziAnimation) { if (IsClient) HandleMeduziAnimation(data); return true; }
            else if (type == MsgMeduziEvent) { if (IsClient) HandleMeduziEvent(data); return true; }
            else if (type == MeduziCorpseWire.Message) { if (IsClient) HandleMeduziCorpseTerminal(BitConverter.ToUInt16(data, 8)); return true; }
            else if (type == EnemyLaserWire.MsgEnemyLaser) { if (IsClient) HandleEnemyLaser(data); return true; }
            else if (type == DaggerReticleWire.Message) { if (IsClient) HandleDaggerReticles(data); return true; }
            else if (type == StatueEyeWire.Message) { if (IsClient) HandleStatueEye(data); return true; }
            else if (type == GullOutroWire.Message) { if (IsClient) HandleGullOutro(data); return true; }
            else if (type == RoomLightingWire.Message) { if (IsClient) HandleRoomLighting(data); return true; }
            else if (type == BashelliskDeathWire.Message) { if (IsClient) HandleBashelliskDeath(data); return true; }
            else if (type == MimicBeamWire.Message) { if (IsClient) HandleMimicBeam(data); return true; }
            else if (type == DragunIntroWire.Message) { if (IsClient) HandleDragunIntro(data); return true; }
            else if (type == MineFlayerTrailWire.Message) { if (IsClient) HandleMineFlayerTrail(data); return true; }
            else if (type == CannonbalrogSmokeWire.Message) { if (IsClient) HandleCannonbalrogSmoke(data); return true; }
            else if (type == DemonWallDeathWire.Message) { if (IsClient) HandleDemonWallDeath(data); return true; }
            else if (type == HelicopterDeathWire.Message) { if (IsClient) ApplyHelicopterDeath(data); return true; }
            else if (type == EnemyExplosionWire.Message) { if (IsClient) HandleEnemyExplosionVisual(data); return true; }
            else if (type == CompatExploderVfxWire.Message) { if (IsClient) HandleCompatExploderVfx(data); return true; }
            else if (type == FuselierTrapWire.Message) { if (IsClient) HandleFuselierTraps(data); return true; }
            else if (type == ReinforcementVfxWire.Message) { if (IsClient) HandleReinforcementVfx(data); return true; }
            return false;
        }

        private bool TryDownPlayerPresentation(byte type, byte[] data)
        {
            if (type == AuthoredAudioDeliveryWire.Message) { if (IsClient) HandleAuthoredAudioDelivery(data); return true; }
            else if (type == PlayerImpactAudioWire.Message) { if (IsClient) HandlePlayerImpactAudio(data); return true; }
            // #639：玩家着火跨阈值红径向爆点（主机 → 全体；客机只调原生同一串粒子调用）。
            else if (type == PlayerBurnBurstWire.Message) { if (IsClient) HandlePlayerBurnBurst(data); return true; }
            else if (type == CoopSignalWire.Message) { if (IsClient) HandleCoopSignal(data); return true; }
            // #640/#647：玩家道具一次性 poof（主机 → 全体；客机按 itemId 取同一份 prefab 重放）。
            else if (type == PlayerItemPoofWire.Message) { if (IsClient) HandlePlayerItemPoof(data); return true; }
            else if (type == CompatAttachedVfxWire.Message) { if (IsClient) HandleCompatAttachedVfx(data); return true; }
            // PR17：固定世界坐标的一次性物品特效（0x3F，纯视觉只播一次）。
            else if (type == CompatWorldPointVfxWire.Message) { if (IsClient) HandleCompatWorldPointVfx(data); return true; }
            else if (type == PlayerDustWire.Message) { if (IsClient) HandlePlayerDust(data); return true; }
            else if (type == ConsumablePickupVfxWire.Message) { if (IsClient) HandleConsumablePickupVfx(data); return true; }
            // #642：可踢物 Interact 的那一声（主机 → 全体；客机在 host primary 的位置重放一次）。
            else if (type == KickableKickAudioWire.Message) { if (IsClient) HandleKickableKickAudio(data); return true; }
            // #643：玩家围巾的持续网格（主机 → 全体；客机按槽位重建自己那份表现）。
            else if (type == ScarfMeshWire.Message) { if (IsClient) HandleScarfMesh(data); return true; }
            else if (type == PlayerCheeseWire.Message) { if (IsClient) AcceptPlayerCheese(PlayerCheeseWire.ReadValidated(data)); return true; }
            else if (type == PlayerCardboardWire.Message) { if (IsClient) AcceptPlayerCardboard(PlayerCardboardWire.ReadValidated(data)); return true; }
            else if (type == MsgPlayerCigaretteState || type == MsgPlayerCigaretteEvent)
            { if (IsClient) ReceivePlayerCigarette(data); return true; }
            else if (type == MsgPlayerDownwellAfterImageState || type == MsgPlayerDownwellAfterImageEvent)
            { if (IsClient) ReceivePlayerDownwellAfterImage(data); return true; }
            else if (type == MsgPlayerCosmic) { if (IsClient) ReceivePlayerCosmic(data); return true; }
            else if (type == MsgCompatPersistentVisual) { if (IsClient) ReceiveCompatPersistentVisual(data); return true; }
            else if (type == MsgPlayerBattleStandardState) { if (IsClient) ReceivePlayerBattleStandard(data); return true; }
            else if (type == MsgPlayerRageFaceState || type == MsgPlayerRageFaceEvent) { if (IsClient) ReceivePlayerRageFace(data); return true; }
            else if (type == MsgPlayerJetpackState) { if (IsClient) ReceivePlayerJetpack(data); return true; }
            else if (type == MsgGunLightState) { if (IsClient) ReceiveGunLight(data); return true; }
            else if (type == MsgTalkingGunState) { if (IsClient) ReceiveTalkingGun(data); return true; }
            else if (type == MsgBlackHoleState || type == MsgBlackHoleEnd) { if (IsClient) ReceiveBlackHole(data); return true; }
            else if (type == MsgInstantSingleVisual) { if (IsClient) ReceiveInstantSingleVisual(data); return true; }
            else if (type == MsgCompatProjectileImpactVfx) { if (IsClient) ReceiveCompatProjectileImpactVfx(data); return true; }
            else if (type == MsgPlayerArmorDrop) { if (IsClient) HandlePlayerArmorDrop(data); return true; }
            else if (type == MovingHazardWire.Message) { if (IsClient) HandleMovingHazards(data); return true; }
            // #220：主机对客机上行帧的接收 ACK（客机只用于停止自己的重发窗口）。
            else if (type == AuthoredAudioDeliveryWire.AckMessage) { if (IsClient) HandleAuthoredAudioUplinkAck(data); return true; }
            return false;
        }

        private bool TryDownSceneAndRoom(byte type, byte[] data, PeerHandle from)
        {
            if (type == TreadnaughtPresentationWire.Message) { if (IsClient) HandleTreadnaughtPresentation(data); return true; }
            else if (type == BeholsterChargeWire.Message) { if (IsClient) HandleBeholsterCharge(data); return true; }
            else if (type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose) { if (IsClient) HandleBabyDragun(data); return true; }
            else if (type == BossDeathViewWire.MsgBossDeathView) { if (IsClient) HandleBossDeathView(data); return true; }
            else if (type == PastSceneWire.Message || type == PastSceneWire.MsgPastSceneControl) { if (IsClient) HandlePastScene(data); return true; }
            else if (type == BossMusicWire.Message) { if (IsClient) HandleBossMusic(data); return true; }
            else if (type == BossActorVisualWire.Message) { if (IsClient) HandleBossActorVisual(data); return true; }
            else if (type == LichCosmicWire.Message) { if (IsClient) HandleLichCosmic(data); return true; }
            else if (type == EnemyVfxWire.Message) { if (IsClient) HandleEnemyVfx(data); return true; }
            else if (type == EnemyChildAnimatorWire.Message) { if (IsClient) HandleEnemyChildAnimator(data); return true; }
            else if (type == MsgSuperhotState) { if (IsClient) HandleSuperhotState(data); return true; }
            else if (type == MsgRocketState) { if (IsClient) HandleRocketState(data); return true; }
            else if (type == MsgRocketEnd) { if (IsClient) HandleRocketEnd(data); return true; }
            else if (type == MsgRoomState) { if (IsClient) HandleRoomState(data); return true; }
            else if (type == DrillRoomWire.Message) { if (IsClient) HandleDrillRoomEvent(data); return true; }
            else if (type == MsgTableFlip) { if (IsClient) HandleTableFlip(data); return true; }
            else if (type == MsgEnvironmentState) { if (IsClient) HandleEnvironmentState(data); return true; }
            else if (type == CrestOfferingWire.Message) { if (IsClient) HandleCrestOfferingPacket(data, from); return true; }
            else if (type == MsgGenAuthority) { if (IsClient) HandleGenAuthorityChunk(data); return true; }
            return false;
        }

        private bool TryDownActionsAndCorpses(byte type, byte[] data, PeerHandle from)
        {
            if (type == MsgBlankBossCap)
            {
                // DispatchWorldEnvelope has already sliced out the inner frame, so its header starts at 0.
                if (CurrentConsumableHost(from) && data.Length == 8 + BlankBossCapWire.WireByteLength)
                    TryHandleBlankBossCapPacketFromHost(data, 8, BlankBossCapWire.WireByteLength);
                return true;
            }
            else if (type == MsgBlankUsed) { if (IsClient) HandleBlankRelay(data); return true; }
            // R9.2: the host's answer to a submitted active-item strike, for every peer (the owner
            // stops retransmitting, everyone plays the item's own effect at the accepted point).
            else if (type == MsgActiveItemUsed) { HandleActiveItemUsed(data); return true; }
            else if (type == MsgDamageCredit) { HandleDamageCredit(data); return true; }
            else if (type == MsgBlankAck) { HandleBlankAck(data); return true; }
            else if (type == MsgEnvironmentAck) { if (IsClient) HandleEnvironmentAck(data); return true; }
            else if (type == MsgMineCartState) { if (IsClient) HandleMineCartState(data); return true; }
            else if (type == MsgSpectrePhase) { if (IsClient) HandleSpectrePhase(data); return true; }
            else if (type == MsgPlayerName) { HandlePlayerNamePacket(data); return true; }
            else if (type == MsgLeaveSession) { if (IsClient) HandleRemoteLeave(); return true; }
            else if (type == MsgBossAssembly) { if (IsClient) HandleBossAssembly(data); return true; }
            else if (type == DoorLordSceneWire.Message) { if (IsClient) HandleDoorLordScene(data); return true; }
            else if (type == MsgPickupShareResult) { if (IsClient) HandlePickupShareResult(data); return true; }
            else if (type == MsgPlayerShots) { if (IsClient) HandlePlayerShots(data); return true; }
            else if (type == MsgPlayerShotEnds) { if (IsClient) HandlePlayerShotEnds(data); return true; }
            else if (type == BigShotgunWire.Message) { if (IsClient) HandleBigShotgunVisual(data); return true; }
            else if (type == InstantSlowWire.Message) { HandleInstantSlow(data, from); return true; }
            else if (type == CoopPastDuelWire.Message) { HandleCoopPastDuel(data); return true; }
            else if (type == MsgCorpseState) { if (IsClient) HandleCorpseState(data); return true; }
            else if (type == MsgCorpseRemove) { if (IsClient) HandleCorpseRemove(data); return true; }
            else if (type == MsgCorpseKick) { if (hosting) HandleCorpseKick(data); return true; }
            else if (type == MsgCorpseBlastFx) { if (IsClient) HandleCorpseBlastFx(data); return true; }
            return false;
        }

        private bool TryDownEnemyAndChallenge(byte type, byte[] data)
        {
            if (type == MsgEnemyStatus) { if (IsClient) HandleEnemyStatus(data); return true; }
            // #240：主机权威的敌人血量（按实例级线上 id；既有的 Boss 帧通道只覆盖带血条的敌人）。
            else if (type == EnemyHealthWire.Message) { if (IsClient) HandleEnemyHealth(data); return true; }
            // #207：主机权威的 SnakeGuy vfx 子物体相位（子路径 + clip 名 + frame + 局部变换，
            // 独立于根 0x10；旧端在两处静默丢弃该 opcode）。
            else if (type == EnemyChildAnimWire.Message) { if (IsClient) HandleEnemyChildAnim(data); return true; }
            // #203：主机权威的 Tarnisher 独立子物体相位（vfx/shadow 路径/挂点 + clip 名 + frame
            // + 局部变换，独立于根 0x10；旧端在两处静默丢弃该 opcode）。
            else if (type == EnemySubPartsWire.Message) { if (IsClient) HandleEnemySubParts(data); return true; }
            // #77：子弹王侍从的一次性事件（权杖落地 / 掉帽子）。主机权威的原生副作用变成可回放事件；
            // 客机只按事件重放，绝不自己发。旧端在 IsCompletePacket 的 default、IsWorldPayload 白名单与
            // TransportPolicy 三处静默丢弃它（行为退回到今天：权杖不落、帽子不飞）。
            else if (type == BulletKingToadieWire.Message) { if (IsClient) HandleBulletKingToadieEvents(data); return true; }
            // #193：DynamiteGuy 的 vfx/spark 独立子物体相位（floor 作用域、加法型）。
            else if (type == EnemyChildPoseWire.Message) { if (IsClient) HandleEnemyChildPose(data); return true; }
            // #196：CoalGuy 的 eyes 独立子物体相位（floor 作用域、加法型；票面唯一具名挂点）。
            else if (type == EnemyChildAnimationWire.Message) { if (IsClient) HandleEnemyChildAnimation(data); return true; }
            // #205：Mouser 死亡碎片簇事实（主机 → 全体，Event/ReliableNoNagle 加法型；只传事实，
            // 客机用本端同 prefab 的原生 SpawnManager.SpawnDebris + DebrisObject.Trigger 重放）。
            else if (type == MsgEnemyShardBurst) { if (IsClient) HandleEnemyShardBurst(data); return true; }
            // #1459：敌人变形一次性可靠事件（主机 → 全体，floor 作用域，加法型）。
            else if (type == EnemyTransmogrifyWire.Message) { if (IsClient) HandleEnemyTransmogrify(data); return true; }
            // #370：死亡附属物（头盔/死亡 debris launcher）事实包。只用 kind+index，预制体取本端同一具。
            else if (type == EnemyDeathDropWire.Message) { if (IsClient) HandleEnemyDeathDrop(data); return true; }
            // #371：形态状态包。接收端只贴「隐藏/无碰撞」这两个原生动画事件本身会造成的结果。
            else if (type == EnemyFormWire.Message) { if (IsClient) HandleEnemyForm(data); return true; }
            else if (type == StatusCrystalsWire.Message) { if (IsClient) HandleStatusCrystals(data); return true; }
            else if (type == ChallengeRoomWire.Message) { if (IsClient) HandleRoomChallengePacket(data); return true; }
            else if (type == NpcOxSourceWire.Message) { if (IsClient) HandleNpcOxSource(data); return true; }
            else if (type == AdrenalineWire.Message) { if (IsClient) HandleAdrenalinePacket(data); return true; }
            else if (type == ChallengeCircleWire.Message) { if (IsClient) HandleCircleBurstChallengePacket(data); return true; }
            else if (type == ChallengeFriendlyFireWire.Message) { if (IsClient) HandleChallengeFriendlyFirePacket(data); return true; }
            else if (type == ForgeHammerWire.Message) { if (IsClient) HandleForgeHammer(data); return true; }
            else if (type == GripMasterBanishWire.Message)
            {
                GripMasterBanishEvent message;
                if (IsClient && GripMasterBanishWire.TryRead(data, ProtocolRevision, out message))
                    HandleGripMasterBanish(message, 0);
                return true;
            }
            else if (type == BelloReactionWire.Message) { if (IsClient) HandleBelloReaction(data); return true; }
            else if (type == NpcDoctorWire.Message) { if (IsClient) HandleDoctorFrame(data); return true; }
            else if (type == NpcTutorialWire.Message) { if (IsClient) HandleNpcTutorialKill(data); return true; }
            else if (type == GhostShotWire.MsgGhostShotState) { if (IsClient) HandleGhostShotState(data); return true; }
            else if (type == GhostShotWire.MsgGhostShotEnd) { if (IsClient) HandleGhostShotEnd(data); return true; }
            return false;
        }

        private bool TryDownRunAndEquipment(byte type, byte[] data, PeerHandle from)
        {
            // P5-10：主机的权威 Magnificence 状态（item + generated + 各槽位回执）。
            if (type == MsgMagnificenceState) { if (IsClient) AcceptMagnificenceState(data); return true; }
            // P5-26：主机的 Jam 判定与整层集合（客户端只重放，绝不自己掷点）。
            else if (type == MsgJammedAssign) { if (IsClient) HandleJammedAssign(data); return true; }
            else if (type == MsgJammedState) { if (IsClient) HandleJammedState(data); return true; }
            // P5-5：主机裁决的"本层有没有 Lord of the Jammed"（客户端据此生成/拆掉**本地**实体；
            // 触发上报 0x92 走主机侧的路由 `HandleClientWorldPacket`，槽位要取连接的分配结果）。
            else if (type == MsgLotJState) { if (IsClient) AcceptLordOfTheJammedState(data); return true; }
            // P5-6：主机下行的每槽位属性镜像（客户端只读，不再自己推断别人的属性）。
            else if (type == PlayerStatsWire.MsgPlayerStatsSnapshot)
            {
                if (IsClient) HandlePlayerStatsSnapshot(data);
                return true;
            }
            // P5-12/P5-13：同伴/Guon 的全量表与显式移除（持有端与主机两向都要处理：
            // 持有端自己也要收主机的全量表，主机既发也收，客户端只收）。
            else if (type == CompanionsWire.MsgState) { if (IsClient || hosting) HandleCompanionState(data); return true; }
            else if (type == CompanionsWire.MsgEnds) { if (IsClient || hosting) HandleCompanionEnds(data); return true; }
            else if (type == CompanionPetWire.Message) { if (IsClient) HandleCompanionPet(data); return true; }
            // 门锁（判定④）：主机权威状态（客户端据此在本地开/关同一扇门）。
            else if (type == DoorLockWire.MsgDoorLockState)
            {
                if (data.Length == SharedKeyWire.Size)
                {
                    if (CurrentConsumableHost(from)) TryHandleSharedKeyPacketFromHost(data, 0, data.Length);
                }
                else if (IsClient && data.Length == DoorLockWire.StateSize) HandleDoorLockState(data);
                return true;
            }
            // P5-19：主机对"我缓存了哪几口箱"的回执与权威移除（客户端据此停下重发 / 撤掉本地副本）。
            else if (type == ChestCarryWire.MsgChestCarryAck) { if (IsClient) HandleChestCarryAck(data); return true; }
            else if (type == ChestCarryWire.MsgChestCarryRemove) { if (IsClient) HandleChestCarryRemove(data); return true; }
            // P5-19①（Revision 65）：主机对地图点选传送请求的裁决（放行才执行原生传送）。
            else if (type == MapTeleportWire.MsgMapTeleportVerdict) { if (IsClient) HandleMapTeleportVerdict(data); return true; }
            // P5-7：神龛的使用请求（主机 → 全体 的**世界物件结果重放**，复用 0x96 那条 28 字节包）
            // 与权威状态（0x97，兼作 ACK）。
            else if (type == ShrineRules.MsgUse) { if (IsClient) HandleShrineUseRelayPacket(data); return true; }
            else if (type == ShrineRules.MsgState) { if (IsClient) HandleShrineStatePacket(data); return true; }
            // P5-11：生命分配器的权威表（主机 → 全体；客户端据此镜像进原生静态）。
            else if (type == EtgMultiplayerHeartStorageWire.MsgStorage)
            {
                if (IsClient) HandleHeartStoragePacket(data);
                return true;
            }
            else if (type == MsgPlayerMesh)
            {
                PlayerShotOwnerLease lease;
                if (IsClient) HandlePlayerMesh(data, out lease);
                return true;
            }
            else if (type == MsgPlayerMeshEnds)
            {
                PlayerShotOwnerLease lease;
                if (IsClient) HandlePlayerMeshEnds(data, out lease);
                return true;
            }
            else if (type == MsgWeaponDescriptor) { if (IsClient) AcceptWeaponDescriptorPacket(data); return true; }
            else if (type == MsgWeaponDescriptorRequest) { if (IsClient) HandleWeaponDescriptorRequestFromHost(data); return true; }
            return false;
        }

        private void HandleStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving)
        {
            int count;
            if (!StateFrameCoalesceWire.TryUnpackSlices(data, 0, data.Length, coalescedUnpackScratch, out count))
            {
                sessionAdmission.RecordEnvelopeReject();
                ProfileInvalidPacket(StateFrameCoalesceWire.Message);
                return;
            }
            DispatchStateCoalescedBatch(data, source, clientReceiving, count);
        }

        private void DispatchStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving, int count)
        {
            bool profileChildren = profileEnabled;
            for (int i = 0; i < count; i++)
            {
                StateFrameCoalesceWire.CoalescedSubPacket slice = coalescedUnpackScratch[i];
                bool valid;
                bool validated = TryValidatePacketShape(data, slice.Offset, slice.Length, slice.Opcode, out valid);
                if (validated && !valid) continue;
                bool borrow = validated && CanBorrowEnvelopeInner(slice.Opcode);
                byte[] sub = borrow ? ingressState.RealtimeBuffers[slice.Length] : null;
                if (sub == null)
                {
                    sub = new byte[slice.Length];
                    if (borrow) ingressState.RealtimeBuffers[slice.Length] = sub;
                }
                Buffer.BlockCopy(data, slice.Offset, sub, 0, slice.Length);
                if (!validated && !IsCompletePacket(sub)) continue;
                long childStart = profileChildren ? profileClock.ElapsedTicks : 0L;
                if (clientReceiving) DispatchClientWorldPacket(sub, source);
                else HandleClientWorldPacket(sub, source);
                if (profileChildren) ProfileCoalescedChild(slice.Opcode, profileClock.ElapsedTicks - childStart);
            }
        }
    }
}
#endif
