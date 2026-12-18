using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo quarantineBlockerCells =
            AccessTools.Field(typeof(PlacedBlockerConfigurable), "m_allOccupiedCells");
        private static readonly FieldInfo quarantineCellRoom =
            AccessTools.Field(typeof(OccupiedCells), "m_cachedRoom");
        private static readonly List<PlacedBlockerConfigurable> quarantineBlockers = new List<PlacedBlockerConfigurable>();

        private void InstallNativeEnemyObstacleHooks(Harmony harmony)
        {
            if (quarantineBlockerCells == null || quarantineCellRoom == null)
                throw new MissingFieldException("Native quarantine obstacle fields unavailable");
            harmony.Patch(AccessTools.Method(typeof(PlacedBlockerConfigurable), "ConfigureOnPlacement"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeQuarantineBlockerPrefix"));
        }

        public static bool NativeQuarantineBlockerPrefix(PlacedBlockerConfigurable __instance)
        {
            if (__instance == null) return true;
            // Placement invokes disabled behaviours directly, after the actor's OnEnable.
            for (Transform owner = __instance.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NativeEnemyQuarantine>() != null) return false;
            return true;
        }

        internal static void ReleaseNativeQuarantineObstacles(NativeEnemyQuarantine quarantine)
        {
            if (quarantine == null) return;
            NativeQuarantineObstacleRelease.Release(quarantine, quarantineBlockers, quarantineBlockerCells, quarantineCellRoom);
        }
    }

    internal static class NativeQuarantineObstacleRelease
    {
        internal static void Release(NativeEnemyQuarantine quarantine, List<PlacedBlockerConfigurable> quarantineBlockers,
            FieldInfo quarantineBlockerCells, FieldInfo quarantineCellRoom)
        {
            quarantine.GetComponentsInChildren<PlacedBlockerConfigurable>(true, quarantineBlockers);
            for (int i = 0; i < quarantineBlockers.Count; i++)
            {
                PlacedBlockerConfigurable blocker = quarantineBlockers[i];
                if (blocker == null) continue;
                List<OccupiedCells> cells = (List<OccupiedCells>)quarantineBlockerCells.GetValue(blocker);
                if (cells == null) continue;
                for (int j = 0; j < cells.Count; j++)
                {
                    if (cells[j] == null) continue;
                    RoomHandler room = (RoomHandler)quarantineCellRoom.GetValue(cells[j]);
                    // Clear() resolves the moved body's room; only the registration room owns this entry.
                    if (Pathfinder.HasInstance && room != null)
                        Pathfinder.Instance.DeregisterObstacle(cells[j], room);
                }
                cells.Clear();
                quarantineBlockerCells.SetValue(blocker, null);
            }
            quarantineBlockers.Clear();
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Keep the census root and the real-play diagnostic fields on the plugin.
        internal sealed class EnemySubPartsState
        {
            internal readonly System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.SubPartView> enemySubPartViews = new System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.SubPartView>();
            internal readonly System.Collections.Generic.Dictionary<long, global::EtgMultiplayer.EnemySubParts.PendingSubPart> enemySubPartsPending = new System.Collections.Generic.Dictionary<long, global::EtgMultiplayer.EnemySubParts.PendingSubPart>();
            internal readonly System.Collections.Generic.Dictionary<long, uint> enemySubPartsAppliedSeq = new System.Collections.Generic.Dictionary<long, uint>();
            // #77 part 2 的三张独立表：**绝不**复用 (id<<1)|part 的既有键（part=2 会与 id+1 的 part=0 撞键）。
            internal readonly System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.ToadieScepterView> toadieScepterViews =
                new System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.ToadieScepterView>();
            internal readonly System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.PendingSubPart> toadieScepterPending =
                new System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EnemySubParts.PendingSubPart>();
            internal readonly System.Collections.Generic.Dictionary<int, uint> toadieScepterAppliedSeq = new System.Collections.Generic.Dictionary<int, uint>();
            internal readonly System.Collections.Generic.List<EnemySubPartsWire.Record> enemySubPartsBatch = new System.Collections.Generic.List<EnemySubPartsWire.Record>();
            internal readonly EnemySubPartsWire.Record enemySubPartsScratch = new EnemySubPartsWire.Record();
            internal readonly System.Collections.Generic.List<int> enemySubPartsScratchIds = new System.Collections.Generic.List<int>();
            internal readonly System.Collections.Generic.List<long> enemySubPartsScratchKeys = new System.Collections.Generic.List<long>();
            internal readonly System.Collections.Generic.List<int> enemySubPartsScratchKeysToadie = new System.Collections.Generic.List<int>();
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
                foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> kv in owner.enemyStates)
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

        private readonly global::EtgMultiplayer.ProtocolIngressRoutes ingressRoutes =
            new global::EtgMultiplayer.ProtocolIngressRoutes();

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
            ingressRoutes.HandleWorldPacket(new global::EtgMultiplayer.EtgMultiplayerPlugin.ProtocolIngressPort(this), data, from);
        }

        private void HandleStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving)
        {
            ingressRoutes.HandleStateCoalescedBatch(new global::EtgMultiplayer.EtgMultiplayerPlugin.ProtocolIngressPort(this), data, source, clientReceiving);
        }

        // Envelope admission may already have populated this instance's unpack scratch.
        private void DispatchStateCoalescedBatch(byte[] data, PeerHandle source, bool clientReceiving, int count)
        {
            ingressRoutes.DispatchStateCoalescedBatch(new global::EtgMultiplayer.EtgMultiplayerPlugin.ProtocolIngressPort(this), data, source, clientReceiving, count);
        }

        // A value port carries the originating plugin, never a process-wide instance.
        // Each downstream family receives only its own game callbacks; none owns ingress state.
        internal struct ProtocolIngressPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ProtocolIngressPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal void CountChunkEntry() { owner.hwpChunkEntered++; }
            internal void CountStatsEntry() { owner.hwpStatsEntered++; }
            internal void AcceptFloorDescriptor(byte[] data) { owner.AcceptFloorDescriptor(data); }
            internal void RejectBatch()
            {
                owner.sessionAdmission.RecordEnvelopeReject();
                owner.ProfileInvalidPacket(global::EtgMultiplayer.StateFrameCoalesceWire.Message);
            }

            internal static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
            { return global::EtgMultiplayer.EtgMultiplayerPlugin.TryValidatePacketShape(data, offset, length, opcode, out valid); }
            internal static bool CanBorrowEnvelopeInner(byte opcode)
            { return global::EtgMultiplayer.EtgMultiplayerPlugin.CanBorrowEnvelopeInner(opcode); }
            internal static bool IsCompletePacket(byte[] data)
            { return global::EtgMultiplayer.EtgMultiplayerPlugin.IsCompletePacket(data); }

            internal bool ProfileEnabled { get { return owner.profileEnabled; } }
            internal long ElapsedTicks { get { return owner.profileClock.ElapsedTicks; } }
            internal void DispatchClientWorldPacket(byte[] data, PeerHandle source) { owner.DispatchClientWorldPacket(data, source); }
            internal void HandleClientWorldPacket(byte[] data, PeerHandle source) { owner.HandleClientWorldPacket(data, source); }
            internal void ProfileCoalescedChild(byte opcode, long ticks) { owner.ProfileCoalescedChild(opcode, ticks); }
            internal ProgressAndActorsPort ProgressAndActors { get { return new ProgressAndActorsPort(owner); } }
            internal ProjectilesAndEconomyPort ProjectilesAndEconomy { get { return new ProjectilesAndEconomyPort(owner); } }
            internal BossEffectsPort BossEffects { get { return new BossEffectsPort(owner); } }
            internal PlayerPresentationPort PlayerPresentation { get { return new PlayerPresentationPort(owner); } }
            internal SceneAndRoomPort SceneAndRoom { get { return new SceneAndRoomPort(owner); } }
            internal ActionsAndCorpsesPort ActionsAndCorpses { get { return new ActionsAndCorpsesPort(owner); } }
            internal EnemyAndChallengePort EnemyAndChallenge { get { return new EnemyAndChallengePort(owner); } }
            internal RunAndEquipmentPort RunAndEquipment { get { return new RunAndEquipmentPort(owner); } }

            internal struct ProgressAndActorsPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal ProgressAndActorsPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal int EnemyRemoveArrivals { get { return owner.enemyRemoveArrivals; } }
                internal void CountEnemyRemoveArrival() { owner.enemyRemoveArrivals++; }
                internal void CountStatsDispatch() { owner.runStatsDispatchReached++; }
                internal void Log(string value) { owner.LogBoth(value); }
                internal void SpawnEnemy(byte[] data)
                {
                    // Before Awake binds the domains, stay on this plugin instance.
                    global::EtgMultiplayer.EtgDomainRouteBinding routes = owner.domainRoutes;
                    if (routes == null) ((global::EtgMultiplayer.IEtgEnemyLifecycleRoute)owner).SpawnEnemy(data);
                    else routes.SpawnEnemy(data);
                }
                internal void HandleHuntProgress(byte[] data) { owner.HandleHuntProgress(data); }
                internal void HandleEnemyKillProgress(byte[] data) { owner.HandleEnemyKillProgress(data); }
                internal void DispatchBossFlagProgress(byte[] data) { owner.DispatchBossFlagProgress(data); }
                internal void HandleEnemySnap(byte[] data) { owner.HandleEnemySnap(data); }
                internal void HandleEnemyRemove(byte[] data) { owner.HandleEnemyRemove(data); }
                internal void HandleEnemyDeath(byte[] data) { owner.HandleEnemyDeath(data); }
                internal void HandleRoomSeal(byte[] data) { owner.HandleRoomSeal(data); }
                internal void HandleEnemyTerminalDefinition(byte[] data) { owner.HandleEnemyTerminalDefinition(data); }
                internal void HandleTemplateCatalogChunk(byte[] data) { owner.HandleTemplateCatalogChunk(data); }
                internal void HandleEnemyHitAck(byte[] data) { owner.HandleEnemyHitAck(data); }
                internal void HandleEnemyHitBatchAck(byte[] data) { owner.HandleEnemyHitBatchAck(data); }
                internal void HandlePlayerPoseBatch(byte[] data, PeerHandle from) { owner.HandlePlayerPoseBatch(data, from); }
                internal void HandleRunStats(byte[] data) { owner.HandleRunStats(data); }
            }

            internal struct ProjectilesAndEconomyPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal ProjectilesAndEconomyPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal bool Hosting { get { return owner.hosting; } }
                internal void RemoveProjectileContact(uint id) { owner.pendingProjectileContacts.Remove(id); }
                internal void CountChunkDispatch() { owner.goopIngressCounters.NoteChunkDispatch(); }
                internal void HandlePersonalCredit(byte[] data) { owner.HandleCoinPersonalCredit(data, null); }
                internal void HandleOwnGunSoulAck(byte[] data) { owner.HandleGunSoulAck(data, owner.mySlot); }
                internal void HandleProjectileSnapshot(byte[] data) { owner.HandleProjectileSnapshot(data); }
                internal void HandleProjectileRemove(byte[] data) { owner.HandleProjectileRemove(data); }
                internal void HandleProjectileDestroyAudio(byte[] data) { owner.HandleProjectileDestroyAudio(data); }
                internal void HandleProjectileReflectionTransport(byte[] data, PeerHandle from) { owner.HandleProjectileReflectionTransport(data, from); }
                internal void HandleVitalsSnapshot(byte[] data) { owner.HandleVitalsSnapshot(data); }
                internal void HandleSpiceState(byte[] data) { owner.HandleSpiceState(data); }
                internal void HandlePickupSpawn(byte[] data) { owner.HandlePickupSpawn(data); }
                internal void HandleSellPickup(byte[] data) { owner.HandleSellPickup(data); }
                internal void HandleSellControl(byte[] data, PeerHandle from) { owner.HandleSellControl(data, from); }
                internal void HandleRatTheftVisual(byte[] data) { owner.HandleRatTheftVisual(data); }
                internal void HandleGoopOps(byte[] data) { owner.HandleGoopOps(data); }
                internal void HandleGoopWatermark(byte[] data) { owner.HandleGoopWatermark(data); }
                internal void HandleGoopDefinitions(byte[] data) { owner.HandleGoopDefinitions(data); }
                internal void HandleGoopBaselineBegin(byte[] data) { owner.HandleGoopBaselineBegin(data); }
                internal void HandleGoopChunk(byte[] data) { owner.HandleGoopChunk(data); }
                internal void HandleGoopBaselineEnd(byte[] data) { owner.HandleGoopBaselineEnd(data); }
                internal void HandleGoopBaselineApplied(byte[] data, PeerHandle from) { owner.HandleGoopBaselineApplied(data, from); }
                internal void HandleCoinSpawn(byte[] data) { owner.HandleCoinSpawn(data); }
                internal void HandleCoinRemove(byte[] data) { owner.HandleCoinRemove(data); }
                internal void HandleCoinGrant(byte[] data) { owner.HandleCoinGrant(data); }
                internal void HandleCoinAdopt(byte[] data) { owner.HandleCoinAdopt(data); }
                internal void HandleCoinLedger(byte[] data) { owner.HandleCoinLedger(data); }
                internal void HandleCoinResult(byte[] data) { owner.HandleCoinResult(data); }
                internal void HandleCoinBaselineChunk(byte[] data) { owner.HandleCoinBaselineChunk(data); }
                internal void HandlePickupRemove(byte[] data) { owner.HandlePickupRemove(data); }
                internal void HandlePickupDropAck(byte[] data) { owner.HandlePickupDropAck(data); }
                internal void HandleNpcTradeReply(byte[] data) { owner.HandleNpcTradeReply(data); }
                internal void HandlePickupReject(byte[] data) { owner.HandlePickupReject(data); }
                internal void HandleSettlement(byte[] data) { owner.HandleSettlement(data); }
                internal void HandleCoopLife(byte[] data) { owner.HandleCoopLife(data); }
                internal void HandleGunSoulReset(byte[] data) { owner.HandleGunSoulReset(data); }
            }

            internal struct BossEffectsPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal BossEffectsPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal const byte MsgMinigameAuthority = global::EtgMultiplayer.EtgMultiplayerPlugin.MsgMinigameAuthority;
                internal void HandleMeduziCorpseTerminal(ushort id) { owner.HandleMeduziCorpseTerminal(id); }
                internal void HandleBossState(byte[] data) { owner.HandleBossState(data); }
                internal void HandleBossDialogue(byte[] data) { owner.HandleBossDialogue(data); }
                internal void HandleBossParts(byte[] data) { owner.HandleBossParts(data); }
                internal void HandleBossChildren(byte[] data) { owner.HandleBossChildren(data); }
                internal void HandleMinigameAuthority(byte[] data) { owner.HandleMinigameAuthority(data); }
                internal void HandleMeduziVisual(byte[] data) { owner.HandleMeduziVisual(data); }
                internal void HandleMeduziProjectileVisual(byte[] data) { owner.HandleMeduziProjectileVisual(data); }
                internal void HandleMeduziAnimation(byte[] data) { owner.HandleMeduziAnimation(data); }
                internal void HandleMeduziEvent(byte[] data) { owner.HandleMeduziEvent(data); }
                internal void HandleEnemyLaser(byte[] data) { owner.HandleEnemyLaser(data); }
                internal void HandleDaggerReticles(byte[] data) { owner.HandleDaggerReticles(data); }
                internal void HandleStatueEye(byte[] data) { owner.HandleStatueEye(data); }
                internal void HandleGullOutro(byte[] data) { owner.HandleGullOutro(data); }
                internal void HandleRoomLighting(byte[] data) { owner.HandleRoomLighting(data); }
                internal void HandleBashelliskDeath(byte[] data) { owner.HandleBashelliskDeath(data); }
                internal void HandleMimicBeam(byte[] data) { owner.HandleMimicBeam(data); }
                internal void HandleDragunIntro(byte[] data) { owner.HandleDragunIntro(data); }
                internal void HandleMineFlayerTrail(byte[] data) { owner.HandleMineFlayerTrail(data); }
                internal void HandleCannonbalrogSmoke(byte[] data) { owner.HandleCannonbalrogSmoke(data); }
                internal void HandleDemonWallDeath(byte[] data) { owner.HandleDemonWallDeath(data); }
                internal void ApplyHelicopterDeath(byte[] data) { owner.ApplyHelicopterDeath(data); }
                internal void HandleEnemyExplosionVisual(byte[] data) { owner.HandleEnemyExplosionVisual(data); }
                internal void HandleCompatExploderVfx(byte[] data) { owner.HandleCompatExploderVfx(data); }
                internal void HandleFuselierTraps(byte[] data) { owner.HandleFuselierTraps(data); }
                internal void HandleReinforcementVfx(byte[] data) { owner.HandleReinforcementVfx(data); }
            }

            internal struct PlayerPresentationPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal PlayerPresentationPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal void AcceptPlayerCheese(global::EtgMultiplayer.PlayerCheeseWire.Frame frame) { owner.AcceptPlayerCheese(frame); }
                internal void AcceptPlayerCardboard(global::EtgMultiplayer.PlayerCardboardWire.Frame frame) { owner.AcceptPlayerCardboard(frame); }
                internal void HandleAuthoredAudioDelivery(byte[] data) { owner.HandleAuthoredAudioDelivery(data); }
                internal void HandlePlayerImpactAudio(byte[] data) { owner.HandlePlayerImpactAudio(data); }
                internal void HandlePlayerBurnBurst(byte[] data) { owner.HandlePlayerBurnBurst(data); }
                internal void HandleCoopSignal(byte[] data) { owner.HandleCoopSignal(data); }
                internal void HandlePlayerItemPoof(byte[] data) { owner.HandlePlayerItemPoof(data); }
                internal void HandleCompatAttachedVfx(byte[] data) { owner.HandleCompatAttachedVfx(data); }
                internal void HandleCompatWorldPointVfx(byte[] data) { owner.HandleCompatWorldPointVfx(data); }
                internal void HandlePlayerDust(byte[] data) { owner.HandlePlayerDust(data); }
                internal void HandleConsumablePickupVfx(byte[] data) { owner.HandleConsumablePickupVfx(data); }
                internal void HandleKickableKickAudio(byte[] data) { owner.HandleKickableKickAudio(data); }
                internal void HandleScarfMesh(byte[] data) { owner.HandleScarfMesh(data); }
                internal void ReceivePlayerCigarette(byte[] data) { owner.ReceivePlayerCigarette(data); }
                internal void ReceivePlayerDownwellAfterImage(byte[] data) { owner.ReceivePlayerDownwellAfterImage(data); }
                internal void ReceivePlayerCosmic(byte[] data) { owner.ReceivePlayerCosmic(data); }
                internal void ReceiveCompatPersistentVisual(byte[] data) { owner.ReceiveCompatPersistentVisual(data); }
                internal void ReceivePlayerBattleStandard(byte[] data) { owner.ReceivePlayerBattleStandard(data); }
                internal void ReceivePlayerRageFace(byte[] data) { owner.ReceivePlayerRageFace(data); }
                internal void ReceivePlayerJetpack(byte[] data) { owner.ReceivePlayerJetpack(data); }
                internal void ReceiveGunLight(byte[] data) { owner.ReceiveGunLight(data); }
                internal void ReceiveTalkingGun(byte[] data) { owner.ReceiveTalkingGun(data); }
                internal void ReceiveBlackHole(byte[] data) { owner.ReceiveBlackHole(data); }
                internal void ReceiveInstantSingleVisual(byte[] data) { owner.ReceiveInstantSingleVisual(data); }
                internal void ReceiveCompatProjectileImpactVfx(byte[] data) { owner.ReceiveCompatProjectileImpactVfx(data); }
                internal void HandlePlayerArmorDrop(byte[] data) { owner.HandlePlayerArmorDrop(data); }
                internal void HandleMovingHazards(byte[] data) { owner.HandleMovingHazards(data); }
                internal void HandleAuthoredAudioUplinkAck(byte[] data) { owner.HandleAuthoredAudioUplinkAck(data); }
            }

            internal struct SceneAndRoomPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal SceneAndRoomPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal void HandleTreadnaughtPresentation(byte[] data) { owner.HandleTreadnaughtPresentation(data); }
                internal void HandleBeholsterCharge(byte[] data) { owner.HandleBeholsterCharge(data); }
                internal void HandleBabyDragun(byte[] data) { owner.HandleBabyDragun(data); }
                internal void HandleBossDeathView(byte[] data) { owner.HandleBossDeathView(data); }
                internal void HandlePastScene(byte[] data) { owner.HandlePastScene(data); }
                internal void HandleBossMusic(byte[] data) { owner.HandleBossMusic(data); }
                internal void HandleBossActorVisual(byte[] data) { owner.HandleBossActorVisual(data); }
                internal void HandleLichCosmic(byte[] data) { owner.HandleLichCosmic(data); }
                internal void HandleEnemyVfx(byte[] data) { owner.HandleEnemyVfx(data); }
                internal void HandleEnemyChildAnimator(byte[] data) { owner.HandleEnemyChildAnimator(data); }
                internal void HandleSuperhotState(byte[] data) { owner.HandleSuperhotState(data); }
                internal void HandleRocketState(byte[] data) { owner.HandleRocketState(data); }
                internal void HandleRocketEnd(byte[] data) { owner.HandleRocketEnd(data); }
                internal void HandleRoomState(byte[] data) { owner.HandleRoomState(data); }
                internal void HandleDrillRoomEvent(byte[] data) { owner.HandleDrillRoomEvent(data); }
                internal void HandleTableFlip(byte[] data) { owner.HandleTableFlip(data); }
                internal void HandleEnvironmentState(byte[] data) { owner.HandleEnvironmentState(data); }
                internal void HandleCrestOfferingPacket(byte[] data, PeerHandle from) { owner.HandleCrestOfferingPacket(data, from); }
                internal void HandleGenAuthorityChunk(byte[] data) { owner.HandleGenAuthorityChunk(data); }
            }

            internal struct ActionsAndCorpsesPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal ActionsAndCorpsesPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal bool Hosting { get { return owner.hosting; } }
                internal bool CurrentConsumableHost(PeerHandle from) { return owner.CurrentConsumableHost(from); }
                internal void TryHandleBlankBossCapPacketFromHost(byte[] data, int offset, int length) { owner.TryHandleBlankBossCapPacketFromHost(data, offset, length); }
                internal void HandleBlankRelay(byte[] data) { owner.HandleBlankRelay(data); }
                internal void HandleActiveItemUsed(byte[] data) { owner.HandleActiveItemUsed(data); }
                internal void HandleDamageCredit(byte[] data) { owner.HandleDamageCredit(data); }
                internal void HandleBlankAck(byte[] data) { owner.HandleBlankAck(data); }
                internal void HandleEnvironmentAck(byte[] data) { owner.HandleEnvironmentAck(data); }
                internal void HandleMineCartState(byte[] data) { owner.HandleMineCartState(data); }
                internal void HandleSpectrePhase(byte[] data) { owner.HandleSpectrePhase(data); }
                internal void HandlePlayerNamePacket(byte[] data) { owner.HandlePlayerNamePacket(data); }
                internal void HandleRemoteLeave() { owner.HandleRemoteLeave(); }
                internal void HandleBossAssembly(byte[] data) { owner.HandleBossAssembly(data); }
                internal void HandleDoorLordScene(byte[] data) { owner.HandleDoorLordScene(data); }
                internal void HandlePickupShareResult(byte[] data) { owner.HandlePickupShareResult(data); }
                internal void HandlePlayerShots(byte[] data) { owner.HandlePlayerShots(data); }
                internal void HandlePlayerShotEnds(byte[] data) { owner.HandlePlayerShotEnds(data); }
                internal void HandleBigShotgunVisual(byte[] data) { owner.HandleBigShotgunVisual(data); }
                internal void HandleInstantSlow(byte[] data, PeerHandle from) { owner.HandleInstantSlow(data, from); }
                internal void HandleCoopPastDuel(byte[] data) { owner.HandleCoopPastDuel(data); }
                internal void HandleCorpseState(byte[] data) { owner.HandleCorpseState(data); }
                internal void HandleCorpseRemove(byte[] data) { owner.HandleCorpseRemove(data); }
                internal void HandleCorpseKick(byte[] data) { owner.HandleCorpseKick(data); }
                internal void HandleCorpseBlastFx(byte[] data) { owner.HandleCorpseBlastFx(data); }
            }

            internal struct EnemyAndChallengePort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal EnemyAndChallengePort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal void HandleGripMasterBanish(global::EtgMultiplayer.GripMasterBanishEvent message, int slot) { owner.HandleGripMasterBanish(message, slot); }
                internal void HandleEnemyStatus(byte[] data) { owner.HandleEnemyStatus(data); }
                internal void HandleEnemyHealth(byte[] data) { owner.HandleEnemyHealth(data); }
                internal void HandleEnemyChildAnim(byte[] data) { owner.HandleEnemyChildAnim(data); }
                internal void HandleEnemySubParts(byte[] data) { owner.HandleEnemySubParts(data); }
                internal void HandleBulletKingToadieEvents(byte[] data) { owner.HandleBulletKingToadieEvents(data); }
                internal void HandleEnemyChildPose(byte[] data) { owner.HandleEnemyChildPose(data); }
                internal void HandleEnemyChildAnimation(byte[] data) { owner.HandleEnemyChildAnimation(data); }
                internal void HandleEnemyShardBurst(byte[] data) { owner.HandleEnemyShardBurst(data); }
                internal void HandleEnemyTransmogrify(byte[] data) { owner.HandleEnemyTransmogrify(data); }
                internal void HandleEnemyDeathDrop(byte[] data) { owner.HandleEnemyDeathDrop(data); }
                internal void HandleEnemyForm(byte[] data) { owner.HandleEnemyForm(data); }
                internal void HandleStatusCrystals(byte[] data) { owner.HandleStatusCrystals(data); }
                internal void HandleRoomChallengePacket(byte[] data) { owner.HandleRoomChallengePacket(data); }
                internal void HandleNpcOxSource(byte[] data) { owner.HandleNpcOxSource(data); }
                internal void HandleAdrenalinePacket(byte[] data) { owner.HandleAdrenalinePacket(data); }
                internal void HandleCircleBurstChallengePacket(byte[] data) { owner.HandleCircleBurstChallengePacket(data); }
                internal void HandleChallengeFriendlyFirePacket(byte[] data) { owner.HandleChallengeFriendlyFirePacket(data); }
                internal void HandleForgeHammer(byte[] data) { owner.HandleForgeHammer(data); }
                internal void HandleBelloReaction(byte[] data) { owner.HandleBelloReaction(data); }
                internal void HandleDoctorFrame(byte[] data) { owner.HandleDoctorFrame(data); }
                internal void HandleNpcTutorialKill(byte[] data) { owner.HandleNpcTutorialKill(data); }
                internal void HandleGhostShotState(byte[] data) { owner.HandleGhostShotState(data); }
                internal void HandleGhostShotEnd(byte[] data) { owner.HandleGhostShotEnd(data); }
            }

            internal struct RunAndEquipmentPort
            {
                private readonly EtgMultiplayerPlugin owner;
                internal RunAndEquipmentPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

                internal bool IsClient { get { return owner.IsClient; } }
                internal bool Hosting { get { return owner.hosting; } }
                internal bool CurrentConsumableHost(PeerHandle from) { return owner.CurrentConsumableHost(from); }
                internal void TryHandleSharedKeyPacketFromHost(byte[] data, int offset, int length) { owner.TryHandleSharedKeyPacketFromHost(data, offset, length); }
                internal void HandlePlayerMesh(byte[] data)
                {
                    global::EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease lease;
                    owner.HandlePlayerMesh(data, out lease);
                }
                internal void HandlePlayerMeshEnds(byte[] data)
                {
                    global::EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease lease;
                    owner.HandlePlayerMeshEnds(data, out lease);
                }
                internal void AcceptMagnificenceState(byte[] data) { owner.AcceptMagnificenceState(data); }
                internal void HandleJammedAssign(byte[] data) { owner.HandleJammedAssign(data); }
                internal void HandleJammedState(byte[] data) { owner.HandleJammedState(data); }
                internal void AcceptLordOfTheJammedState(byte[] data) { owner.AcceptLordOfTheJammedState(data); }
                internal void HandlePlayerStatsSnapshot(byte[] data) { owner.HandlePlayerStatsSnapshot(data); }
                internal void HandleCompanionState(byte[] data) { owner.HandleCompanionState(data); }
                internal void HandleCompanionEnds(byte[] data) { owner.HandleCompanionEnds(data); }
                internal void HandleCompanionPet(byte[] data) { owner.HandleCompanionPet(data); }
                internal void HandleDoorLockState(byte[] data) { owner.HandleDoorLockState(data); }
                internal void HandleChestCarryAck(byte[] data) { owner.HandleChestCarryAck(data); }
                internal void HandleChestCarryRemove(byte[] data) { owner.HandleChestCarryRemove(data); }
                internal void HandleMapTeleportVerdict(byte[] data) { owner.HandleMapTeleportVerdict(data); }
                internal void HandleShrineUseRelayPacket(byte[] data) { owner.HandleShrineUseRelayPacket(data); }
                internal void HandleShrineStatePacket(byte[] data) { owner.HandleShrineStatePacket(data); }
                internal void HandleHeartStoragePacket(byte[] data) { owner.HandleHeartStoragePacket(data); }
                internal void AcceptWeaponDescriptorPacket(byte[] data) { owner.AcceptWeaponDescriptorPacket(data); }
                internal void HandleWeaponDescriptorRequestFromHost(byte[] data) { owner.HandleWeaponDescriptorRequestFromHost(data); }
            }
        }
    }
}
#endif
