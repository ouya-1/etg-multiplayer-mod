using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class ActiveItemAnswer
        {
            // Installed with the native item hooks. Preflight returns null on refusal and never
            // touches the world; only the admitted, once-per-ordinal call invokes the returned action.
            public static Func<EtgMultiplayerPlugin, int, PlayerItem, Vector2, Func<byte>> prepareRoomEffect;
            // The exact bytes that went on the wire (null for a recorded unknown outcome, which is
            // answered with the terminal `Indeterminate` rejection instead).
            public byte[] packet;
            public byte result;
            public byte reason;
            public int itemId;
            public byte profile;
            public bool unknown;
            // The result contract's own state: what the *request* said (so a duplicate that contradicts
            // it is recognised instead of being answered with the old result), which world generation the
            // record describes, whether the initiator confirmed it (only confirmed records may be
            // reclaimed), and when the authority may slow-resend it while it is under pressure.
            public byte flags;
            public Vector2 requestPoint;
            public Vector2 appliedPoint;
            public int generation;
            public bool confirmed;
            // Every authenticated slot that has to be able to see this result (captured when the
            // activation was admitted), which of them already confirmed it, and whether the initiator
            // itself confirmed - a result is settled only when all of them have, so a consumer whose
            // first delivery was refused (`WouldBlock`) keeps the record alive for the slow re-send.
            public readonly HashSet<int> consumers = new HashSet<int>();
            public readonly HashSet<int> acked = new HashSet<int>();
            // Who each consumer was when the result was admitted: a slot that changes hands is a different
            // process, and only that provable rebind - never a temporary gap in the peer map - retires a
            // consumer that has not confirmed yet.
            public readonly Dictionary<int, Guid> consumerIncarnations = new Dictionary<int, Guid>();
            public int ownerSlot;
            public bool ownerAcked;
            public bool escapeWorldPending;
            public bool unknownAcked;
            public float nextResendAt;
            public int resumeAtPeer;

            public struct Delivery
            {
                public int attempts, sent;
                public bool complete; // False when the next consumer must wait for another frame.
            }

            // One bounded ledger for the whole host. Key by answer object, not ordinal:
            // different owners and world generations can both have an ordinal 1.
            public sealed class ResendBudget
            {
                private readonly ActiveItemAnswer[] answers = new ActiveItemAnswer[ActiveItemResendQuota];
                private readonly int[] slots = new int[ActiveItemResendQuota];
                private int used;
                private int? updateFrame;
                private float standaloneTime = float.NaN;

                private void Reset()
                {
                    if (used != 0) Array.Clear(answers, 0, used);
                    used = 0;
                }

                public void BeginFrame()
                {
                    if (updateFrame == Time.frameCount) return;
                    updateFrame = Time.frameCount;
                    Reset();
                }

                public bool HasRoom
                {
                    get
                    {
                        // Standalone simulations have no Update. Once the frame driver
                        // is active only BeginFrame can refill, even across world resets.
                        if (!updateFrame.HasValue && standaloneTime != Time.unscaledTime)
                        {
                            standaloneTime = Time.unscaledTime;
                            Reset();
                        }
                        return used < ActiveItemResendQuota;
                    }
                }

                public enum Charge { Spent, Duplicate, Full }

                public Charge Spend(ActiveItemAnswer answer, int slot, bool ownerOnly)
                {
                    bool room = HasRoom;
                    for (int i = 0; i < used; i++)
                        if (ReferenceEquals(answers[i], answer) && slots[i] == slot) return Charge.Duplicate;
                    // Receive runs before the sweep. Leave it a turn even under continuous retries.
                    if (!room || (ownerOnly && used == ActiveItemResendQuota - 1)) return Charge.Full;
                    answers[used] = answer;
                    slots[used++] = slot;
                    return Charge.Spent;
                }
            }
        }

        internal static class AuthorityValues
        {
            internal const byte ActiveProfileRevive = EtgMultiplayerPlugin.ActiveProfileRevive;
            internal const byte ActiveProfileDrill = EtgMultiplayerPlugin.ActiveProfileDrill;
            internal const byte ActiveProfileStrike = EtgMultiplayerPlugin.ActiveProfileStrike;
            internal const byte ActiveProfileGoopCircle = EtgMultiplayerPlugin.ActiveProfileGoopCircle;
            internal const byte ActiveProfileGoopLine = EtgMultiplayerPlugin.ActiveProfileGoopLine;
            internal const byte ActiveProfileRadialControl = EtgMultiplayerPlugin.ActiveProfileRadialControl;
            internal const byte ActiveProfileShield = EtgMultiplayerPlugin.ActiveProfileShield;
            internal const byte ActiveProfileHeal = EtgMultiplayerPlugin.ActiveProfileHeal;
            internal const byte ActiveProfileEscape = EtgMultiplayerPlugin.ActiveProfileEscape;
            internal const byte ActiveProfileSummon = EtgMultiplayerPlugin.ActiveProfileSummon;
            internal const byte ActiveProfileRoomObject = EtgMultiplayerPlugin.ActiveProfileRoomObject;
            internal const byte ActiveProfileCorpseBlast = EtgMultiplayerPlugin.ActiveProfileCorpseBlast;
            internal const byte ActiveProfileEscapeRope = EtgMultiplayerPlugin.ActiveProfileEscapeRope;
            internal const byte ActiveProfileCheeseWheel = EtgMultiplayerPlugin.ActiveProfileCheeseWheel;
            internal const int ActiveItemAnswerCapacityPerSlot = EtgMultiplayerPlugin.ActiveItemAnswerCapacityPerSlot;
            internal const float ActiveItemAnswerResendInterval = EtgMultiplayerPlugin.ActiveItemAnswerResendInterval;
            internal const byte ActiveItemResultRejected = EtgMultiplayerPlugin.ActiveItemResultRejected;
            internal const byte ActiveItemReasonIndeterminate = EtgMultiplayerPlugin.ActiveItemReasonIndeterminate;
            internal const int ActiveItemRequestFlagsOffset = EtgMultiplayerPlugin.ActiveItemRequestFlagsOffset;
            internal const byte ActiveItemResultExecuted = EtgMultiplayerPlugin.ActiveItemResultExecuted;
            internal const byte TeleporterDestinationMask = EtgMultiplayerPlugin.TeleporterDestinationMask;
            internal const byte TeleporterRoom = EtgMultiplayerPlugin.TeleporterRoom;
            internal const byte ActiveItemReasonUnknownItem = EtgMultiplayerPlugin.ActiveItemReasonUnknownItem;
            internal const byte ActiveItemReasonProfile = EtgMultiplayerPlugin.ActiveItemReasonProfile;
            internal const byte ActiveItemReasonDeferred = EtgMultiplayerPlugin.ActiveItemReasonDeferred;
            internal const int ActiveItemUseDatagramSize = EtgMultiplayerPlugin.ActiveItemUseDatagramSize;
            internal const int MaxPeers = EtgMultiplayerPlugin.MaxPeers;
            internal const byte MsgActiveItemUse = EtgMultiplayerPlugin.MsgActiveItemUse;
            internal const byte ProtocolRevision = EtgMultiplayerPlugin.ProtocolRevision;
            internal const int ActiveItemProfileOffset = EtgMultiplayerPlugin.ActiveItemProfileOffset;
            internal const byte ActiveItemRequestFlagsReceipt = EtgMultiplayerPlugin.ActiveItemRequestFlagsReceipt;
            internal const byte ActiveItemReasonBusy = EtgMultiplayerPlugin.ActiveItemReasonBusy;
            internal const byte ActiveItemReasonAbsentUser = EtgMultiplayerPlugin.ActiveItemReasonAbsentUser;
            internal const byte ActiveItemReasonRange = EtgMultiplayerPlugin.ActiveItemReasonRange;
            internal const float ActiveItemMinInterval = EtgMultiplayerPlugin.ActiveItemMinInterval;
            internal const byte ActiveItemReasonNone = EtgMultiplayerPlugin.ActiveItemReasonNone;
            internal const byte TeleporterNextFloor = EtgMultiplayerPlugin.TeleporterNextFloor;
            internal const byte TeleporterSewer = EtgMultiplayerPlugin.TeleporterSewer;
            internal const byte TeleporterCathedral = EtgMultiplayerPlugin.TeleporterCathedral;
            internal const float ActiveItemNoReachCheck = EtgMultiplayerPlugin.ActiveItemNoReachCheck;
        }

        internal EtgMultiplayerActiveEffectsState AuthorityState { get { return activeEffectsState; } }
        internal struct AuthorityPeerView
        {
            private readonly Dictionary<PeerHandle, Peer> peers;
            internal AuthorityPeerView(Dictionary<PeerHandle, Peer> peers) { this.peers = peers; }
            public Dictionary<PeerHandle, Peer>.Enumerator GetEnumerator() { return peers.GetEnumerator(); }
            internal bool TryGetValue(PeerHandle key, out Peer peer) { return peers.TryGetValue(key, out peer); }
        }
        internal AuthorityPeerView AuthorityPeers { get { return new AuthorityPeerView(peers); } }
        internal Dictionary<Guid, Peer>.ValueCollection AuthorityParticipants { get { return participants.Values; } }
        internal void AuthorityClearFlash(int slot)
        {
            for (int index = teleporterFlashApplied.Count - 1; index >= 0; index--)
                if ((int)(teleporterFlashApplied[index] >> 32) == slot) teleporterFlashApplied.RemoveAt(index);
        }
        internal RoomHandler AuthorityDrillRoom(int slot)
        {
            Peer remote;
            return remotePlayers.TryGetValue(slot, out remote) ? ResolveRemoteRoom(remote) : null;
        }
        internal bool AuthorityDrillRunning(RoomHandler room)
        {
            foreach (DrillTransitionContext running in drillHostRooms.Values)
                if (running.Source == room) return true;
            return false;
        }
        internal void AuthorityClearDrillChest() { drillRequest.ClearRequestChest(); }
        internal void AuthoritySelectDrillChest(Chest chest) { drillRequest.SelectChest(chest); }
        internal Chest AuthorityDrillChest { get { return drillRequest.RequestChest; } }
        internal bool AuthorityVerboseLogs { get { return verboseLogs; } }
        internal bool AuthorityIsClient { get { return IsClient; } }
        internal bool AuthorityHosting { get { return hosting; } }
        internal bool AuthoritySessionStarted { get { return sessionStarted; } }
        internal uint AuthoritySessionEpoch { get { return sessionEpoch; } }
        internal byte AuthorityPendingTeleporterResult { get { return pendingTeleporterResult; } }
        internal bool AuthorityIsManagedActiveProfile(PlayerItem item, byte profile) { return IsManagedActiveProfile(item, profile); }
        internal void AuthorityRetireCheeseWheelSlot(int slot) { RetireCheeseWheelSlot(slot); }
        internal void AuthorityLogBoth(string msg) { LogBoth(msg); }
        internal SendResult AuthorityTrySendWorldPacketToPeer(byte[] packet, PeerHandle target) { return TrySendWorldPacketToPeer(packet, target); }
        internal byte[] AuthorityBuildActiveItemUsedPacket(int slot, int itemId, uint ordinal, byte profile, Vector2 point, byte result, byte reason) { return BuildActiveItemUsedPacket(slot, itemId, ordinal, profile, point, result, reason); }
        internal void AuthoritySendActiveItemUsed(Peer recipient, int itemId, uint ordinal, byte profile, Vector2 point, byte result, byte reason) { SendActiveItemUsed(recipient, itemId, ordinal, profile, point, result, reason); }
        internal bool AuthorityIsFinite(float value) { return IsFinite(value); }
        internal PlayerItem AuthorityReadActiveItem(int wireId) { return ReadActiveItem(wireId); }
        internal void AuthorityHandleActiveItemAnswerConfirmation(Peer connection, byte[] packet, int itemId, uint ordinal, Vector2 point, byte profile, byte requestFlags) { HandleActiveItemAnswerConfirmation(connection, packet, itemId, ordinal, point, profile, requestFlags); }
        internal bool AuthorityHandleActiveItemShieldEndRequest(int slot, PeerHandle source, PlayerItem item, uint ordinal, byte profile, byte flags, Vector2 point) { return HandleActiveItemShieldEndRequest(slot, source, item, ordinal, profile, flags, point); }
        internal bool AuthorityHandleActiveItemCheeseEndRequest(int slot, PeerHandle source, PlayerItem item, uint ordinal, byte profile, byte flags, Vector2 point) { return HandleActiveItemCheeseEndRequest(slot, source, item, ordinal, profile, flags, point); }
        internal bool AuthorityTryCoopPosition(int slot, out Vector2 position) { return TryCoopPosition(slot, out position); }
        internal RoomHandler AuthorityPickTeleporterDestination(TeleporterPrototypeItem item, RoomHandler from, byte flags) { return PickTeleporterDestination(item, from, flags); }
        internal GameObject AuthoritySummonEntityPrefab(SpawnObjectPlayerItem spawn) { return SummonEntityPrefab(spawn); }
        internal string AuthorityRopeRefusalReason(RoomHandler from) { return RopeRefusalReason(from); }
        internal RoomHandler AuthorityResolveRopeDestination(GameManager gm, RoomHandler from) { return ResolveRopeDestination(gm, from); }
        internal Vector2 AuthorityExecuteAuthoritativeActiveProfile(int slot, int itemId, PlayerItem item, byte profile, Vector2 point, Vector2 origin, uint ordinal, byte requestFlags, Func<byte> roomEffect, ref byte detail, out bool applied) { return ExecuteAuthoritativeActiveProfile(slot, itemId, item, profile, point, origin, ordinal, requestFlags, roomEffect, ref detail, out applied); }

        private static long ActiveItemRateKey(int slot, int itemId, byte profile)
        {
            return ActiveItemAuthorityFlow.ActiveItemRateKey(slot, itemId, profile);
        }

        private void ClearActiveItemSlotReceipts(int slot)
        {
            ActiveItemAuthorityFlow.ClearActiveItemSlotReceipts(this, slot);
        }

        private bool IsAnyManagedActiveItem(PlayerItem item)
        {
            return ActiveItemAuthorityFlow.IsAnyManagedActiveItem(this, item);
        }

        private void ClearActiveItemNextAllowedForSlot(int slot)
        {
            ActiveItemAuthorityFlow.ClearActiveItemNextAllowedForSlot(this, slot);
        }

        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation)
        {
            ActiveItemAuthorityFlow.RetireActiveItemAnswersForRebind(this, slot, incarnation);
        }

        private Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(int slot, Guid incarnation)
        {
            return ActiveItemAuthorityFlow.ActiveItemAnswerTable(this, slot, incarnation);
        }

        private bool EnsureActiveItemAnswerRoom(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            return ActiveItemAuthorityFlow.EnsureActiveItemAnswerRoom(this, incarnation, table);
        }

        private void PruneActiveItemAnswerOrder(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            ActiveItemAuthorityFlow.PruneActiveItemAnswerOrder(this, incarnation, table);
        }

        private void ResendUnconfirmedActiveItemAnswers(float now)
        {
            ActiveItemAuthorityFlow.ResendUnconfirmedActiveItemAnswers(this, now);
        }

        private bool TryPeerBySlot(int slot, out Peer peer)
        {
            return ActiveItemAuthorityFlow.TryPeerBySlot(this, slot, out peer);
        }

        private ActiveItemAnswer.Delivery SendActiveItemAnswerToConsumers(ActiveItemAnswer entry, uint ordinal,
            bool retry = false, bool ownerOnly = false)
        {
            return ActiveItemAuthorityFlow.SendActiveItemAnswerToConsumers(this, entry, ordinal, retry, ownerOnly);
        }

        private static bool ActiveProfileHasSharedHalf(byte profile)
        {
            return ActiveItemAuthorityFlow.ActiveProfileHasSharedHalf(profile);
        }

        private bool ParticipantStillHoldsSlot(int slot)
        {
            return ActiveItemAuthorityFlow.ParticipantStillHoldsSlot(this, slot);
        }

        private bool IsActiveItemAnswerSettled(ActiveItemAnswer entry)
        {
            return ActiveItemAuthorityFlow.IsActiveItemAnswerSettled(this, entry);
        }

        private void RememberActiveItemAnswer(int slot, Guid incarnation, int itemId, uint ordinal,
            byte profile, byte flags, Vector2 requestPoint, Vector2 answerPoint, byte result, byte reason,
            bool unknown, byte detail = 0)
        {
            ActiveItemAuthorityFlow.RememberActiveItemAnswer(this, slot, incarnation, itemId, ordinal, profile, flags, requestPoint, answerPoint, result, reason, unknown, detail);
        }

        private void AnswerActiveItemUse(int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, Vector2 applied, byte result, byte reason)
        {
            ActiveItemAuthorityFlow.AnswerActiveItemUse(this, slot, incarnation, itemId, ordinal, profile, flags, requestPoint, applied, result, reason);
        }

        private void AnswerActiveItemUse(int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, byte detail, Vector2 applied, byte result, byte reason)
        {
            ActiveItemAuthorityFlow.AnswerActiveItemUse(this, slot, incarnation, itemId, ordinal, profile, flags, requestPoint, detail, applied, result, reason);
        }

        private void AnswerActiveItemDeferred(Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            ActiveItemAuthorityFlow.AnswerActiveItemDeferred(this, connection, itemId, ordinal, profile, requestPoint);
        }

        private void AnswerActiveItemIndeterminate(Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            ActiveItemAuthorityFlow.AnswerActiveItemIndeterminate(this, connection, itemId, ordinal, profile, requestPoint);
        }

        private void HandleActiveItemUse(byte[] packet, PeerHandle source)
        {
            ActiveItemAuthorityFlow.HandleActiveItemUse(this, packet, source);
        }

        private void ReportActiveItemUnknown(Peer connection, int itemId, uint ordinal, byte profile,
            byte requestFlags, Vector2 point, string detail, byte profileDetail)
        {
            ActiveItemAuthorityFlow.ReportActiveItemUnknown(this, connection, itemId, ordinal, profile, requestFlags, point, detail, profileDetail);
        }

        private float ActiveItemReach(PlayerItem item, byte profile)
        {
            return ActiveItemAuthorityFlow.ActiveItemReach(this, item, profile);
        }

        private void RejectActiveItemUse(Peer connection, int itemId, uint ordinal, byte profile, byte flags,
            Vector2 requestPoint, byte reason, string detail, byte profileDetail = 0)
        {
            ActiveItemAuthorityFlow.RejectActiveItemUse(this, connection, itemId, ordinal, profile, flags, requestPoint, reason, detail, profileDetail);
        }

        private static readonly FieldInfo RemoteMineExtantEffectField =
            AccessTools.Field(typeof(RemoteMineItem), "m_extantEffect");

        private const byte ProximityMineSpawnTrapAction = 0xE1;

        private const byte RemoteMineDetonateTrapAction = 0xE0;

        private const byte DecoySpawnTrapAction = 0xDF;

        private const byte RelodestoneStartTrapAction = 0xDA;

        private const byte RelodestoneStopTrapAction = 0xD9;

        private const byte FortuneFavorTrapAction = 0xD8;

        private readonly Dictionary<int, int> hostRelodestoneTokens = new Dictionary<int, int>();

        private readonly Dictionary<int, int> hostFortuneFavorTokens = new Dictionary<int, int>();

        private static bool ClientMineOrDecoyAuthorityPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.IsClient || !plugin.sessionStarted;
        }

        private static bool ClientMineOrDecoyStartPrefix(ref System.Collections.IEnumerator __result)
        {
            if (ClientMineOrDecoyAuthorityPrefix()) return true;
            __result = OnlineItemTimeSlow.EmptyItemRoutine();
            return false;
        }

        private System.Collections.IEnumerator ExpireClientVisualMineRoutine(GameObject spawned, int floorAtSpawn, float timeout)
        {
            float elapsed = 0f;
            while (elapsed < timeout && spawned != null)
            {
                if (!IsClient || !sessionStarted || myFloor != floorAtSpawn) break;
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            if (spawned != null) UnityEngine.Object.Destroy(spawned);
        }

        private static float ClientVisualMineTimeout(ProximityMine mine)
        {
            if (mine == null || mine.explosionStyle != ProximityMine.ExplosiveStyle.TIMED) return 45f;
            float animDelay = mine.usesCustomExplosionDelay ? mine.customExplosionDelay : 0.5f;
            return Mathf.Max(0.5f, mine.explosionDelay + animDelay + 0.5f);
        }

        private System.Collections.IEnumerator SendClientMineWhenLandedRoutine(GameObject spawned, int pickupId)
        {
            int floorAtSpawn = myFloor;
            DebrisObject debris = spawned != null ? spawned.GetComponent<DebrisObject>() : null;
            float elapsed = 0f;
            // Wait for the tossed DebrisObject to finish its arc, bounce, and ground slide
            // so the host spawns the authoritative mine/bomb at the exact landed resting spot.
            while (spawned != null && elapsed < 3f)
            {
                if (!IsClient || !sessionStarted || myFloor != floorAtSpawn)
                {
                    if (spawned != null) UnityEngine.Object.Destroy(spawned);
                    yield break;
                }
                if (debris == null || debris.Static) break;
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            if (spawned == null) yield break;
            if (IsClient && sessionStarted && myFloor == floorAtSpawn)
            {
                SendCustomEnvironmentTrapRequest(pickupId, spawned.transform.position.XY(), ProximityMineSpawnTrapAction);
                ProximityMine mine = spawned.GetComponent<ProximityMine>();
                StartCoroutine(ExpireClientVisualMineRoutine(spawned, floorAtSpawn, ClientVisualMineTimeout(mine)));
                yield break;
            }
            UnityEngine.Object.Destroy(spawned);
        }

        private static void ClientSpawnObjectMineOrDecoyPostfix(SpawnObjectPlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            GameObject spawned = __instance.spawnedPlayerObject;
            if (spawned == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!isLocal) return;
            Decoy spawnedDecoy = spawned.GetComponent<Decoy>();
            if (!plugin.IsClient)
            {
                if (plugin.hosting && spawnedDecoy != null && __instance.PickupObjectId > 0)
                {
                    byte hostVariant = ResolveLocalDecoyVariantFlags(__instance, spawnedDecoy, __0);
                    plugin.RegisterAndBroadcastHostDecoy(spawned, __instance.PickupObjectId, hostVariant, 0);
                }
                return;
            }
            if (__instance.PickupObjectId == 432 && spawned.GetComponent<ThrownGoopItem>() != null
                && spawned.GetComponent<ClientBeeJar>() == null)
                spawned.AddComponent<ClientBeeJar>();
            if (spawned.GetComponent<ProximityMine>() != null)
            {
                if (MasteryHiddenFloorRules.ShouldSendClientProximityMineSpawnRequest(
                    plugin.IsClient, plugin.sessionStarted, true, true, __instance.PickupObjectId))
                {
                    if (__instance.tossForce > 0f)
                        plugin.StartCoroutine(plugin.SendClientMineWhenLandedRoutine(spawned, __instance.PickupObjectId));
                    else
                    {
                        plugin.SendCustomEnvironmentTrapRequest(
                            __instance.PickupObjectId, spawned.transform.position.XY(), ProximityMineSpawnTrapAction);
                        ProximityMine mine = spawned.GetComponent<ProximityMine>();
                        plugin.StartCoroutine(plugin.ExpireClientVisualMineRoutine(
                            spawned, plugin.myFloor, ClientVisualMineTimeout(mine)));
                    }
                }
            }
            else if (spawnedDecoy != null)
            {
                if (MasteryHiddenFloorRules.ShouldSendClientDecoySpawnRequest(
                    plugin.IsClient, plugin.sessionStarted, true, true, __instance.PickupObjectId))
                {
                    byte variantFlags = ResolveLocalDecoyVariantFlags(__instance, spawnedDecoy, __0);
                    Vector2 spawnPos = spawnedDecoy.sprite != null
                        ? spawnedDecoy.sprite.WorldCenter : spawned.transform.position.XY();
                    bool sent = plugin.SendCustomEnvironmentTrapRequest(
                        __instance.PickupObjectId, spawnPos, DecoySpawnTrapAction, variantFlags);
                    if (!sent)
                        plugin.LogBoth("Decoy spawn request could not be queued for item=" + __instance.PickupObjectId);
                    UnityEngine.Object.Destroy(spawned);
                }
            }
        }

        private static bool ApplyProximityMineSpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsProximityMineSpawnTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, ProximityMineSpawnTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            GameObject objPrefab = null;
            if (spawnPrefab != null)
            {
                if (spawnPrefab.objectToSpawn != null && spawnPrefab.objectToSpawn.GetComponent<ProximityMine>() != null)
                    objPrefab = spawnPrefab.objectToSpawn;
                else if (spawnPrefab.SynergyObjectToSpawn != null
                    && spawnPrefab.SynergyObjectToSpawn.GetComponent<ProximityMine>() != null)
                    objPrefab = spawnPrefab.SynergyObjectToSpawn;
            }
            if (objPrefab != null)
            {
                // Both mine send paths report the transform origin after native sprite placement.
                UnityEngine.Object.Instantiate(objPrefab, position.ToVector3ZUp(), Quaternion.identity);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyDecoySpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsDecoySpawnTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, DecoySpawnTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || ((Vector2)remote.netPos - position).sqrMagnitude > 4096f
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            byte variantFlags = (packet != null && packet.Length >= 36)
                ? (byte)(BitConverter.ToUInt32(packet, 32) & 0xFFu) : (byte)0;
            SpawnObjectPlayerItem spawnPrefab = __instance.EnvironmentPickupPrefab(id) as SpawnObjectPlayerItem;
            GameObject decoyPrefab = ResolveDecoyPrefab(spawnPrefab, variantFlags);
            if (decoyPrefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameObject obj = UnityEngine.Object.Instantiate(decoyPrefab, position.ToVector3ZUp(), Quaternion.identity);
            if (obj == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            tk2dBaseSprite sprite = obj.GetComponent<tk2dBaseSprite>();
            if (sprite != null) sprite.PlaceAtPositionByAnchor(position.ToVector3ZUp(sprite.transform.position.z),
                tk2dBaseSprite.Anchor.MiddleCenter);
            obj.transform.position = obj.transform.position.Quantize(0.0625f);
            Decoy decoy = obj.GetComponent<Decoy>();
            if (decoy != null && slot != 0)
                __instance.remoteOwnedDecoyInstanceIds.Add(decoy.GetInstanceID());
            ApplyDecoyVariantSprite(decoy, variantFlags);
            __instance.RegisterAndBroadcastHostDecoy(obj, spawnPrefab.PickupObjectId, variantFlags, slot);
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientRemoteMineDetonatePrefix(RemoteMineItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted) return true;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            RemoteMineController mine = RemoteMineExtantEffectField != null
                ? RemoteMineExtantEffectField.GetValue(__instance) as RemoteMineController : null;
            if (isLocal && mine != null && __instance.PickupObjectId <= 0) return false;
            if (MasteryHiddenFloorRules.ShouldSendClientRemoteMineDetonateRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, mine != null, __instance.PickupObjectId))
            {
                Vector2 pos = mine.sprite != null ? mine.sprite.WorldCenter : mine.transform.position.XY();
                // Do not fall through to the native detonation on refusal: leave the mine armed for retry.
                if (!plugin.SendCustomEnvironmentTrapRequest(__instance.PickupObjectId, pos, RemoteMineDetonateTrapAction))
                    return false;
                UnityEngine.Object.Destroy(mine.gameObject);
                RemoteMineExtantEffectField.SetValue(__instance, null);
            }
            return true;
        }

        private static bool ApplyRemoteMineDetonateTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRemoteMineDetonateTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RemoteMineDetonateTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RemoteMineItem prefab = __instance.EnvironmentPickupPrefab(id) as RemoteMineItem;
            RemoteMineController ctrl = prefab != null && prefab.objectToSpawn != null
                ? prefab.objectToSpawn.GetComponent<RemoteMineController>() : null;
            if (ctrl != null && ctrl.explosionData != null)
            {
                ExplosionData data = new ExplosionData();
                data.CopyFrom(ctrl.explosionData);
                if (data.damageToPlayer > 0f) data.damageToPlayer = 0f;
                int prevSlot = __instance.BeginEffectAttributionScope(slot);
                try
                {
                    Exploder.Explode(position.ToVector3ZUp(), data, Vector2.zero);
                }
                finally
                {
                    __instance.EndEffectAttributionScope(prevSlot);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientRelodestoneDoEffectPostfix(RelodestoneItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !GameManager.HasInstance) return;
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            bool isLocal = __0 != null && __0 == primary;
            bool isEndTimes = GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES;
            if (!MasteryHiddenFloorRules.ShouldSendClientRelodestoneStartRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, isEndTimes, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, __0.CenterPosition, RelodestoneStartTrapAction);
        }

        private static void ClientRelodestoneStopPrefix(RelodestoneItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!MasteryHiddenFloorRules.ShouldSendClientRelodestoneStopRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.IsCurrentlyActive, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                1, __0.CenterPosition, RelodestoneStopTrapAction); // Stops the reporting slot's token; no prefab.
        }

        private System.Collections.IEnumerator HostRelodestonePullRoutine(
            int slot,
            int token,
            float duration,
            float effectRadius,
            float gravitationalForce)
        {
            float elapsed = 0f;
            while (elapsed < duration && hosting && !IsClient && sessionStarted && !IsCoopDown(slot))
            {
                int curToken;
                Peer remote;
                if (!hostRelodestoneTokens.TryGetValue(slot, out curToken) || curToken != token
                    || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || !remote.hasPos || remote.floor != hostFloorCounter)
                {
                    yield break;
                }
                Vector2 center = remote.netPos;
                System.Collections.ObjectModel.ReadOnlyCollection<Projectile> allProjectiles = StaticReferenceManager.AllProjectiles;
                if (allProjectiles != null)
                {
                    for (int i = allProjectiles.Count - 1; i >= 0; i--)
                    {
                        Projectile projectile = allProjectiles[i];
                        if (projectile == null || projectile.specRigidbody == null) continue;
                        if (projectile.Owner is PlayerController) continue;
                        SpeculativeRigidbody other = projectile.specRigidbody;
                        Vector2 offset = other.UnitCenter - center;
                        float sqrDist = Vector2.SqrMagnitude(offset);
                        if (sqrDist >= effectRadius) continue;
                        if (other.GetComponent<BlackHoleDoer>() != null) continue;
                        ChainLightningModifier chain = projectile.GetComponent<ChainLightningModifier>();
                        if (chain != null) UnityEngine.Object.Destroy(chain);
                        projectile.collidesWithPlayer = false;
                        Vector2 vel = other.Velocity;
                        if (vel == Vector2.zero)
                        {
                            if (!projectile.IsBulletScript) continue;
                            Vector2 toCenter = center - other.UnitCenter;
                            if (toCenter == Vector2.zero)
                                toCenter = new Vector2(UnityEngine.Random.value - 0.5f, UnityEngine.Random.value - 0.5f);
                            vel = toCenter.normalized * 3f;
                        }
                        if (sqrDist < 2f)
                        {
                            projectile.DieInAir();
                            continue;
                        }
                        float dist = Mathf.Sqrt(sqrDist);
                        float falloff = Mathf.Clamp01(1f - dist / effectRadius);
                        float g = gravitationalForce * falloff * falloff;
                        Vector2 accel = (center - other.UnitCenter).normalized * g;
                        float dt = Mathf.Clamp(BraveTime.DeltaTime, 0f, 0.02f);
                        Vector2 nextVel = vel + accel * dt;
                        if (BraveTime.DeltaTime > 0.02f && BraveTime.DeltaTime > 0f)
                        {
                            nextVel *= 0.02f / BraveTime.DeltaTime;
                        }
                        other.Velocity = nextVel;
                        if (projectile.IsBulletScript) projectile.RemoveBulletScriptControl();
                        if (nextVel != Vector2.zero)
                        {
                            projectile.Direction = nextVel.normalized;
                            projectile.Speed = Mathf.Max(3f, nextVel.magnitude);
                            other.Velocity = projectile.Direction * projectile.Speed;
                            if (projectile.shouldRotate && (nextVel.x != 0f || nextVel.y != 0f))
                            {
                                float deg = BraveMathCollege.Atan2Degrees(projectile.Direction);
                                if (!float.IsNaN(deg) && !float.IsInfinity(deg))
                                {
                                    Quaternion rot = Quaternion.Euler(0f, 0f, deg);
                                    if (!float.IsNaN(rot.x) && !float.IsNaN(rot.y))
                                    {
                                        projectile.transform.rotation = rot;
                                    }
                                }
                            }
                        }
                    }
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
        }

        private static bool ApplyRelodestoneStartTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRelodestoneStartTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RelodestoneStartTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RelodestoneItem prefab = __instance.EnvironmentPickupPrefab(id) as RelodestoneItem;
            if (prefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float duration = prefab.duration > 0f ? prefab.duration : 3f;
            float effectRadius = prefab.EffectRadius > 0f ? prefab.EffectRadius : 10f;
            float force = prefab.GravitationalForce > 0f ? prefab.GravitationalForce : 500f;
            int prevToken = 0;
            __instance.hostRelodestoneTokens.TryGetValue(slot, out prevToken);
            int nextToken = prevToken + 1;
            __instance.hostRelodestoneTokens[slot] = nextToken;
            __instance.StartCoroutine(__instance.HostRelodestonePullRoutine(
                slot, nextToken, duration, effectRadius, force));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ApplyRelodestoneStopTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsRelodestoneStopTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, RelodestoneStopTrapAction, id))
            {
                return true;
            }
            int prevToken = 0;
            __instance.hostRelodestoneTokens.TryGetValue(slot, out prevToken);
            __instance.hostRelodestoneTokens[slot] = prevToken + 1;
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientFortuneFavorDoEffectPostfix(FortuneFavorItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool isLocal = __0 != null && __0 == primary;
            if (!MasteryHiddenFloorRules.ShouldSendClientFortuneFavorRequest(
                plugin.IsClient, plugin.sessionStarted, isLocal, __instance.PickupObjectId))
            {
                return;
            }
            plugin.SendCustomEnvironmentTrapRequest(
                __instance.PickupObjectId, __0.CenterPosition, FortuneFavorTrapAction);
        }

        private static Vector2 FortuneProjectileWorldCenter(Projectile p)
        {
            if (p.sprite != null) return p.sprite.WorldCenter;
            if (p.specRigidbody != null) return p.specRigidbody.UnitCenter;
            return p.transform.position.XY();
        }

        private System.Collections.IEnumerator HostFortuneFavorRoutine(
            int slot,
            int token,
            float duration,
            float pushRadius,
            float secondRadius,
            float finalRadius,
            float pushStrength)
        {
            float elapsed = 0f;
            float innerSqr = pushRadius * pushRadius;
            float outerSqr = secondRadius * secondRadius;
            float finalSqr = finalRadius * finalRadius;
            float pushRadians = pushStrength * ((float)Math.PI / 180f);
            List<Projectile> ensnared = new List<Projectile>();
            List<Vector2> initialDirs = new List<Vector2>();
            while (elapsed < duration && hosting && !IsClient && sessionStarted && !IsCoopDown(slot))
            {
                int curToken;
                Peer remote;
                if (!hostFortuneFavorTokens.TryGetValue(slot, out curToken) || curToken != token
                    || !remotePlayers.TryGetValue(slot, out remote) || remote == null
                    || !remote.hasPos || remote.floor != hostFloorCounter)
                {
                    yield break;
                }
                Vector2 playerCenter = remote.netPos;
                System.Collections.ObjectModel.ReadOnlyCollection<Projectile> allProjectiles = StaticReferenceManager.AllProjectiles;
                if (allProjectiles != null)
                {
                    for (int i = 0; i < allProjectiles.Count; i++)
                    {
                        Projectile projectile = allProjectiles[i];
                        if (projectile == null || projectile.Owner is PlayerController) continue;
                        Vector2 pCenter = FortuneProjectileWorldCenter(projectile);
                        float sqr = Vector2.SqrMagnitude(pCenter - playerCenter);
                        if (sqr < innerSqr && !ensnared.Contains(projectile))
                        {
                            projectile.RemoveBulletScriptControl();
                            ensnared.Add(projectile);
                            initialDirs.Add(projectile.Direction);
                        }
                    }
                }
                for (int j = 0; j < ensnared.Count; j++)
                {
                    Projectile p2 = ensnared[j];
                    if (p2 == null || !p2.gameObject.activeInHierarchy)
                    {
                        ensnared.RemoveAt(j);
                        initialDirs.RemoveAt(j);
                        j--;
                        continue;
                    }
                    Vector2 p2Center = FortuneProjectileWorldCenter(p2);
                    Vector2 toPlayer = playerCenter - p2Center;
                    float sqrDist = Vector2.SqrMagnitude(toPlayer);
                    if (sqrDist > finalSqr)
                    {
                        ensnared.RemoveAt(j);
                        initialDirs.RemoveAt(j);
                        j--;
                        continue;
                    }
                    if (sqrDist > outerSqr)
                    {
                        Vector3 rotOut = Vector3.RotateTowards(
                            new Vector3(p2.Direction.x, p2.Direction.y, 0f),
                            new Vector3(initialDirs[j].x, initialDirs[j].y, 0f),
                            pushRadians * BraveTime.DeltaTime * 0.5f,
                            0f);
                        p2.Direction = new Vector2(rotOut.x, rotOut.y).normalized;
                        continue;
                    }
                    Vector2 away = toPlayer * -1f;
                    float mult = (innerSqr > 0f && sqrDist / innerSqr < 0.75f) ? 3f : 1f;
                    Vector2 targetDir = ((away.normalized + initialDirs[j].normalized) * 0.5f).normalized;
                    Vector3 rot = Vector3.RotateTowards(
                        new Vector3(p2.Direction.x, p2.Direction.y, 0f),
                        new Vector3(targetDir.x, targetDir.y, 0f),
                        pushRadians * BraveTime.DeltaTime * mult,
                        0f);
                    p2.Direction = new Vector2(rot.x, rot.y).normalized;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
        }

        private static bool ApplyFortuneFavorTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsFortuneFavorTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, FortuneFavorTrapAction, id))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FortuneFavorItem prefab = __instance.EnvironmentPickupPrefab(id) as FortuneFavorItem;
            if (prefab == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            float duration = prefab.duration > 0f ? prefab.duration : 5f;
            float pushRadius = prefab.pushRadius > 0f ? prefab.pushRadius : 4f;
            float secondRadius = prefab.secondRadius > 0f ? prefab.secondRadius : 6f;
            float finalRadius = prefab.finalRadius > 0f ? prefab.finalRadius : 8f;
            float pushStrength = prefab.pushStrength > 0f ? prefab.pushStrength : 10f;
            int prevToken = 0;
            __instance.hostFortuneFavorTokens.TryGetValue(slot, out prevToken);
            int nextToken = prevToken + 1;
            __instance.hostFortuneFavorTokens[slot] = nextToken;
            __instance.StartCoroutine(__instance.HostFortuneFavorRoutine(
                slot, nextToken, duration, pushRadius, secondRadius, finalRadius, pushStrength));
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }
    }
}
