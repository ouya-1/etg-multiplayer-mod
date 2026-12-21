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
        private static readonly MethodInfo MasteryMirrorStartMethod =
            AccessTools.Method(typeof(MirrorController), "Start");

        private static readonly MethodInfo MasteryFlippableCheckPitMethod =
            AccessTools.Method(typeof(FlippableCover), "CheckForPitDeath", new Type[] { typeof(IntVector2) });

        private static readonly FieldInfo MasteryGungeonEggPickedUpField =
            AccessTools.Field(typeof(PlayerItem), "m_pickedUp");

        private static readonly MethodInfo MasteryGungeonEggIsPointOnFireMethod =
            AccessTools.Method(typeof(GungeonEggItem), "IsPointOnFire", new Type[] { typeof(Vector2) });

        private static readonly MethodInfo MasteryGungeonEggCreateRewardMethod =
            AccessTools.Method(typeof(GungeonEggItem), "CreateRewardItem", Type.EmptyTypes);

        private static readonly MethodInfo MasteryGungeonEggDelayedShardsMethod =
            AccessTools.Method(typeof(GungeonEggItem), "HandleDelayedShards", Type.EmptyTypes);

        private static TableFlipItem cachedTableStunPrefab;
        private static TableFlipItem cachedTableHeatPrefab;

        private const byte FireplaceExtinguishTrapAction = 0xFE;

        private readonly Dictionary<int, float> fireplaceExtinguishRequestAt = new Dictionary<int, float>();

        private const byte ChestFuseExtinguishTrapAction = 0xFD;

        private readonly HashSet<int> clientChestFuseTimedOut = new HashSet<int>();

        private const byte GungeonEggHatchTrapAction = 0xFC;

        private const byte GungeonEggShootTrapAction = 0xFB;

        private readonly Dictionary<int, float> gungeonEggRequestAt = new Dictionary<int, float>();

        private const byte TableTechStunTrapAction = 0xF3;

        private const byte TableTechHeatTrapAction = 0xF2;

        private const byte TableTechHeatSynergyTrapAction = 0xF1;

        private const byte SupplyDropTrapAction = 0xBB;

        private const byte MirrorInteractTrapAction = 0xBA;

        private const byte ClientTableFlockingTrapAction = 0xB7;

        private const byte ClientTableRocketTrapAction = 0xB6;

        private static TableFlipItem cachedTableRocketItem;

        private readonly EmergencyCrateClientSendGateCore emergencyCrateSendGate = new EmergencyCrateClientSendGateCore();

        private static bool MirrorStartOncePrefix(MirrorController __instance)
        {
            if (__instance != null && MasteryHiddenFloorRules.ShouldSkipMirrorStart(__instance.ChestSprite != null))
            {
                return false;
            }
            return true;
        }

        private static bool MirrorProjectileCollisionPrefix(CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient)
            {
                return false;
            }
            Projectile proj = (__0 != null && __0.OtherRigidbody != null) ? __0.OtherRigidbody.projectile : null;
            bool isRemote = plugin != null && proj != null && plugin.projectilesState.remoteProjectileIds.ContainsKey(proj);
            if (MasteryHiddenFloorRules.ShouldSuppressRemoteMirrorCollision(
                plugin != null && plugin.sessionStarted, isRemote))
            {
                return false;
            }
            return true;
        }

        private static bool ClientMirrorInteractPrefix(MirrorController __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingEnvironment
                || __instance == null)
            {
                return true;
            }
            Vector2 pos = __instance.transform.position;
            if (IsFinite(pos.x) && IsFinite(pos.y))
            {
                plugin.mirrorShatterCore.RegisterClientRequest(__instance);
                int id = EnvironmentId(EnvironmentChest, __instance.ChestSprite != null ? (Component)__instance.ChestSprite : (Component)__instance);
                plugin.SendCustomEnvironmentTrapRequest(id, pos, MirrorInteractTrapAction);
            }
            return false;
        }

        private static bool ApplyMirrorInteractTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            byte direction, Vector2 position, uint txn, PeerHandle source)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || direction != MirrorInteractTrapAction)
            {
                return true;
            }
            MirrorController best = null;
            float bestDistSq = 16f;
            MirrorController[] mirrors = HiddenFloorCandidates<MirrorController>();
            for (int i = 0; i < mirrors.Length; i++)
            {
                MirrorController candidate = mirrors[i];
                if (candidate == null) continue;
                float distSq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = candidate;
                }
            }
            if (best == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController opener = gm != null ? gm.PrimaryPlayer : null;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(best, gm.Dungeon), best.transform);
            if (best.ChestSprite == null && MasteryMirrorStartMethod != null)
            {
                try { MasteryMirrorStartMethod.Invoke(best, null); }
                catch (Exception e) { __instance.LogBoth("Mirror start wake failed: " + e.Message); }
            }
            RoomHandler mirrorRoom = best.GetAbsoluteParentRoom();
            if (opener != null && best.ChestSprite != null && (mirrorRoom == null || mirrorRoom.IsRegistered(best)))
            {
                __instance.mirrorShatterCore.MarkRemoteInteraction(best);
                try { best.Interact(opener); }
                catch (Exception e)
                {
                    __instance.mirrorShatterCore.RollbackRemoteInteraction(best);
                    __instance.LogBoth("Mirror interact apply failed: " + e.Message);
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static class SupplyDropAdmission
        {
            [ThreadStatic] internal static SupplyDropItem admitted;

            internal static bool Prefix(PlayerItem __instance, PlayerController __0, out SupplyDropItem __state)
            {
                __state = admitted;
                admitted = null;
                SupplyDropItem item = __instance as SupplyDropItem;
                EtgMultiplayerPlugin plugin = Instance;
                if (item == null || plugin == null || !plugin.IsClient || !plugin.sessionStarted
                    || __0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                    || item.IsCurrentlyActive || item.IsOnCooldown || !item.CanBeUsed(__0)) return true;
                if (!plugin.TryAdmitSupplyDrop(item, __0)) return false;
                admitted = item;
                return true;
            }

            internal static void Finalizer(SupplyDropItem __state) { admitted = __state; }
        }

        private bool TryAdmitSupplyDrop(SupplyDropItem item, PlayerController player)
        {
            Vector2 pos = player.CenterPosition;
            int id = item.PickupObjectId;
            if (id <= 0 || id > ushort.MaxValue || !IsFinite(pos.x) || !IsFinite(pos.y)) return false;
            int packed = id | (player.HasActiveBonusSynergy(item.improvementSynergy) ? 0x10000 : 0);
            return SendCustomEnvironmentTrapRequest(packed, pos, SupplyDropTrapAction);
        }

        private static bool ClientSupplyDropDoEffectPrefix(SupplyDropItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null
                || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer) return true;
            // Standalone DoEffect calls have no enclosing Use admission.
            if (SupplyDropAdmission.admitted != __instance && !plugin.TryAdmitSupplyDrop(__instance, __0)) return true;
            AkSoundEngine.PostEvent("Play_OBJ_supplydrop_activate_01", __instance.gameObject);
            return false;
        }

        private const int EmergencyCrateTrapSentinelId = 0x20000;

        private sealed class EmergencyCrateClientSendGateCore
        {
            private float clientEmergencyCrateNextSentAt;

            internal bool TryReserve(float x, float y, float now)
            {
                if (IsFinite(x) && IsFinite(y) && now >= clientEmergencyCrateNextSentAt)
                {
                    clientEmergencyCrateNextSentAt = now + 3f;
                    return true;
                }
                return false;
            }

            internal void Reset()
            {
                clientEmergencyCrateNextSentAt = 0f;
            }
        }

        private static bool ClientSpawnEmergencyCratePrefix(PlayerController __instance, GenericLootTable overrideTable, ref IntVector2 __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null)
            {
                return true;
            }
            Vector2 pos = __instance.CenterPosition;
            float now = Time.unscaledTime;
            if (plugin.emergencyCrateSendGate.TryReserve(pos.x, pos.y, now))
            {
                plugin.SendCustomEnvironmentTrapRequest(EmergencyCrateTrapSentinelId, pos, SupplyDropTrapAction);
            }
            __result = __instance.CenterPosition.ToIntVector2(VectorConversions.Floor);
            return false;
        }

        private static bool ApplySupplyDropTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            byte direction, Vector2 position, uint txn, PeerHandle source)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || direction != SupplyDropTrapAction)
            {
                return true;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null || dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            RoomHandler room = dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor));
            if (room == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            int itemId = id & 0xFFFF;
            bool hasSynergy = (id & 0x10000) != 0;
            SupplyDropItem supplyItem = itemId > 0 ? PickupObjectDatabase.GetById(itemId) as SupplyDropItem : null;
            if (supplyItem != null)
            {
                IntVector2 key = SpawnHostEmergencyCrateInRoom(room, supplyItem.itemTableToUse, position);
                if (hasSynergy)
                {
                    if (dungeon.data.CheckInBoundsAndValid(key)) dungeon.data[key].PreventRewardSpawn = true;
                    IntVector2 key2 = SpawnHostEmergencyCrateInRoom(room, supplyItem.synergyItemTableToUse01, position);
                    if (dungeon.data.CheckInBoundsAndValid(key2)) dungeon.data[key2].PreventRewardSpawn = true;
                    SpawnHostEmergencyCrateInRoom(room, supplyItem.synergyItemTableToUse02, position);
                    if (dungeon.data.CheckInBoundsAndValid(key)) dungeon.data[key].PreventRewardSpawn = false;
                    if (dungeon.data.CheckInBoundsAndValid(key2)) dungeon.data[key2].PreventRewardSpawn = false;
                }
            }
            else if (room.ExtantEmergencyCrate == null && !dungeon.SuppressEmergencyCrates)
            {
                SpawnHostEmergencyCrateInRoom(room, null, position);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static IntVector2 SpawnHostEmergencyCrateInRoom(RoomHandler room, GenericLootTable overrideTable, Vector2 idealPoint)
        {
            IntVector2 best = room.GetBestRewardLocation(new IntVector2(1, 1), idealPoint);
            GameObject original = (GameObject)BraveResources.Load("EmergencyCrate");
            if (original == null) return best;
            GameObject go = UnityEngine.Object.Instantiate(original);
            EmergencyCrateController crate = go != null ? go.GetComponent<EmergencyCrateController>() : null;
            if (crate != null)
            {
                if (overrideTable != null) crate.gunTable = overrideTable;
                crate.Trigger(new Vector3(-5f, -5f, -5f), best.ToVector3() + new Vector3(15f, 15f, 15f), room, overrideTable == null);
                room.ExtantEmergencyCrate = go;
            }
            return best;
        }

        private static void WakeMirrorBeforeShatterReplayPrefix(MinorBreakable __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null || !__0.IsBroken) return;
            MirrorController mirror = __0.GetComponentInParent<MirrorController>();
            if (mirror == null || mirror.gameObject.activeInHierarchy) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(mirror, gm.Dungeon), mirror.transform);
        }

        private static void KickableFireplaceFlagPrefix(ref bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient || !GameStatsManager.HasInstance)
            {
                __state = true;
                return;
            }
            __state = GameStatsManager.Instance.GetFlag(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
        }

        private static void KickableFireplaceFlagPostfix(bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameStatsManager.HasInstance) return;
            bool after = GameStatsManager.Instance.GetFlag(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
            if (MasteryHiddenFloorRules.ShouldPublishBarrelFireplaceFlag(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __state, after))
            {
                PublishSharedBossProgress(GungeonFlags.FLAG_ROLLED_BARREL_INTO_FIREPLACE);
            }
        }

        private static bool ClientFireplaceExtinguishRequestPrefix(FireplaceController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool fireLit = __instance != null && __instance.FireObject != null && __instance.FireObject.activeSelf;
            if (plugin != null && MasteryHiddenFloorRules.ShouldSendClientFireplaceExtinguishRequest(
                plugin.IsClient, plugin.sessionStarted, plugin.replayingFireplace, fireLit))
            {
                int key = __instance.GetInstanceID();
                float now = Time.unscaledTime;
                float lastAt;
                if (!plugin.fireplaceExtinguishRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.25f)
                {
                    plugin.fireplaceExtinguishRequestAt[key] = now;
                    plugin.SendEnvironmentTrapRequest(__instance, FireplaceExtinguishTrapAction);
                }
            }
            return true;
        }

        private static bool ApplyFireplaceExtinguishTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, FireplaceExtinguishTrapAction)) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FireplaceController[] fps = HiddenFloorCandidates<FireplaceController>();
            FireplaceController fp = null;
            FireplaceController nearest = null;
            float best = 4f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < fps.Length; i++)
            {
                FireplaceController candidate = fps[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, candidate) == id)
                {
                    fp = candidate;
                    break;
                }
                if (finitePos)
                {
                    float sq = ((Vector2)candidate.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = candidate;
                    }
                }
            }
            if (fp == null) fp = nearest;
            if (fp == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)fp.transform.position).sqrMagnitude > 1600f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(fp, gm.Dungeon), fp.transform);
            if (fp.FireObject != null && fp.FireObject.activeSelf && fireplaceExtinguishMethod != null)
            {
                try { fireplaceExtinguishMethod.Invoke(fp, null); }
                catch (Exception e) { __instance.EnvironmentLogThrottled("fireplace-extinguish", "Fireplace extinguish failed: " + e.Message); }
                RegisterFireplaceBinding(fp, gm.Dungeon);
                FireplaceBinding binding = FindFireplaceBinding(fp);
                if (binding != null) __instance.PublishFireplace(binding);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientChestFuseTimeoutPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient && !plugin.environmentState.replayingChestFuse
                && __instance != null && !IsNpcPersonalReward(__instance))
            {
                plugin.clientChestFuseTimedOut.Add(__instance.GetInstanceID());
            }
            return true;
        }

        private static void ClientObserveChestFusePostfix(Chest __instance, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __result == null || IsNpcPersonalReward(__instance))
            {
                return;
            }
            plugin.clientChestFuseTimedOut.Remove(__instance.GetInstanceID());
            __result = plugin.ObserveClientChestFuse(__instance, __result);
        }

        private System.Collections.IEnumerator ObserveClientChestFuse(Chest chest, System.Collections.IEnumerator inner)
        {
            while (inner != null && inner.MoveNext())
            {
                yield return inner.Current;
            }
            if (chest == null) yield break;
            int instanceId = chest.GetInstanceID();
            bool timedOut = clientChestFuseTimedOut.Remove(instanceId);
            bool hasFuse = ChestExtantFuseField != null && ChestExtantFuseField.GetValue(chest) != null;
            if (MasteryHiddenFloorRules.ShouldSendClientChestFuseExtinguishRequest(
                IsClient, sessionStarted, chest.IsBroken, chest.IsOpen, chest.PreventFuse, hasFuse, timedOut))
            {
                SendEnvironmentTrapRequest(chest, ChestFuseExtinguishTrapAction);
            }
        }

        private static bool ApplyChestFuseExtinguishTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, ChestFuseExtinguishTrapAction)) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            Chest chest = FindChestByTrapIdOrPosition(id, position);
            if (chest == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)chest.transform.position).sqrMagnitude > 1600f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
            if (!chest.IsOpen && !chest.IsBroken && ChestExtantFuseField != null
                && ChestExtantFuseField.GetValue(chest) != null)
            {
                chest.ForceKillFuse();
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void MineCartKillProgressPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __state)
        {
            __state = false;
            if (__instance == null || !__instance.IsClient || !__instance.sessionStarted
                || packet == null || packet.Length < 20)
            {
                return;
            }
            if (BitConverter.ToUInt32(packet, 12) != __instance.localOriginBinding) return;
            if ((TrackedStats)BitConverter.ToInt32(packet, 16) != TrackedStats.ENEMIES_KILLED) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            __state = !__instance.appliedEnemyKillProgress.Contains(eventId);
        }

        private static void MineCartKillProgressPostfix(EtgMultiplayerPlugin __instance, byte[] packet, bool __state)
        {
            if (!__state || __instance == null || packet == null || packet.Length < 20) return;
            uint eventId = BitConverter.ToUInt32(packet, 8);
            bool newlyApplied = __instance.appliedEnemyKillProgress.Contains(eventId);
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            bool alive = local != null && local.healthHaver != null && local.healthHaver.IsAlive && !local.IsGhost;
            if (GameStatsManager.HasInstance && MasteryHiddenFloorRules.ShouldCreditClientMineCartKill(
                __instance.IsClient, __instance.sessionStarted, true, newlyApplied, alive,
                local != null && local.IsInMinecart, __instance.LocalCartKey()))
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.ENEMIES_KILLED_WHILE_IN_CARTS, 1f);
            }
        }

        private static void HostPassengerMineCartKillPostfix(TrackedStats stat)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !GameStatsManager.HasInstance) return;
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            bool alive = local != null && local.healthHaver != null && local.healthHaver.IsAlive && !local.IsGhost;
            if (MasteryHiddenFloorRules.ShouldCreditHostPassengerMineCartKill(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, stat == TrackedStats.ENEMIES_KILLED,
                alive, local != null && local.IsInMinecart, plugin.LocalCartKey()))
            {
                GameStatsManager.Instance.RegisterStatChange(TrackedStats.ENEMIES_KILLED_WHILE_IN_CARTS, 1f);
            }
        }

        private static void TablePitFallPrefix(FlippableCover __instance, bool fellInPit)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !MasteryHiddenFloorRules.ShouldForwardTablePitFallPose(
                plugin.sessionStarted, fellInPit, __instance.IsFlipped, plugin.environmentState.replayingTableFlip))
            {
                return;
            }
            if (!plugin.IsClient)
            {
                plugin.PublishTableFlip(__instance);
                return;
            }
            int id = TableId(__instance);
            byte direction;
            uint revision;
            if (id > 0 && plugin.environmentState.tableDirections.TryGetValue(id, out direction)
                && plugin.environmentState.tableRevisions.TryGetValue(id, out revision))
            {
                plugin.SendTablePushReport(id, direction, revision, TableWorldPosition(__instance));
            }
        }

        private static void TryCheckTablePitFall(EtgMultiplayerPlugin plugin, byte[] packet)
        {
            if (plugin == null || !plugin.sessionStarted || packet == null
                || packet.Length < TableFlipPacketSize || MasteryFlippableCheckPitMethod == null)
            {
                return;
            }
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (id <= 0 || !IsFinite(position.x) || !IsFinite(position.y)) return;
            FlippableCover table = plugin.FindTable(id, position,
                plugin.IsClient ? EnvironmentSourceState : EnvironmentSourceHostPush);
            if (table == null || !table.IsFlipped || table.IsBroken || table.PreventPitFalls
                || table.specRigidbody == null || !table.specRigidbody.enabled)
            {
                return;
            }
            bool prev = plugin.environmentState.replayingTableFlip;
            plugin.environmentState.replayQueue.BeginTableReplay();
            try
            {
                MasteryFlippableCheckPitMethod.Invoke(table, new object[] { IntVector2.Zero });
            }
            catch { }
            finally
            {
                plugin.environmentState.replayQueue.EndTableReplay(prev);
            }
        }

        private static void CheckHostTablePitFallPostfix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            TryCheckTablePitFall(__instance, packet);
        }

        private static void CheckClientTablePitFallPostfix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            TryCheckTablePitFall(__instance, packet);
        }

        private static bool ClientGungeonEggHatchRequestPrefix(GungeonEggItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(__instance);
            bool pickedUp = MasteryGungeonEggPickedUpField != null && (bool)MasteryGungeonEggPickedUpField.GetValue(__instance);
            if (!MasteryHiddenFloorRules.ShouldSendClientGungeonEggHatchRequest(
                plugin.IsClient, plugin.sessionStarted, plugin.environmentState.replayingTrap, broken, pickedUp))
            {
                return true;
            }
            int key = __instance.GetInstanceID();
            float lastAt;
            float now = Time.unscaledTime;
            if (!plugin.gungeonEggRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
            {
                plugin.gungeonEggRequestAt[key] = now;
                plugin.SendEnvironmentTrapRequest(__instance, GungeonEggHatchTrapAction);
            }
            return true;
        }

        private static bool ClientGungeonEggTriggerRequestPrefix(GungeonEggItem __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !plugin.IsClient || !plugin.sessionStarted || plugin.environmentState.replayingTrap)
            {
                return true;
            }
            bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(__instance);
            bool pickedUp = MasteryGungeonEggPickedUpField != null && (bool)MasteryGungeonEggPickedUpField.GetValue(__instance);
            bool pointOnFire = false;
            if (__0 != null && MasteryGungeonEggIsPointOnFireMethod != null)
            {
                object fireResult = MasteryGungeonEggIsPointOnFireMethod.Invoke(__instance, new object[] { __0.UnitCenter });
                pointOnFire = fireResult is bool && (bool)fireResult;
            }
            Projectile proj = __0 != null ? __0.projectile : null;
            PlayerController owner = proj != null ? proj.Owner as PlayerController : null;
            bool isLocalPlayerProjectile = proj != null && !plugin.projectilesState.remoteProjectileIds.ContainsKey(proj)
                && owner != null && !IsNetworkGhost(owner);
            byte action = MasteryHiddenFloorRules.ClassifyClientGungeonEggTrigger(
                plugin.IsClient, plugin.sessionStarted, plugin.environmentState.replayingTrap,
                __instance.enabled, broken, pickedUp, pointOnFire, isLocalPlayerProjectile,
                GungeonEggHatchTrapAction, GungeonEggShootTrapAction);
            if (action == 0) return true;
            int key = __instance.GetInstanceID();
            float lastAt;
            float now = Time.unscaledTime;
            if (!plugin.gungeonEggRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
            {
                plugin.gungeonEggRequestAt[key] = now;
                plugin.SendEnvironmentTrapRequest(__instance, action);
            }
            return true;
        }

        private static bool ApplyGungeonEggTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            int action = __instance != null
                ? MasteryHiddenFloorRules.ClassifyHostGungeonEggTrapAction(
                    !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                    direction, GungeonEggHatchTrapAction, GungeonEggShootTrapAction)
                : 0;
            if (action == 0) return true;
            GungeonEggItem egg = FindGungeonEgg(id, position);
            if (egg == null)
            {
                __instance.ReplyEnvironmentTerminalState(id, txn, source);
                return false;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot)
                || !__instance.remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)egg.transform.position).sqrMagnitude > 1600f)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(egg, gm.Dungeon), egg.transform);
            }
            bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(egg);
            bool pickedUp = MasteryGungeonEggPickedUpField != null && (bool)MasteryGungeonEggPickedUpField.GetValue(egg);
            if (!broken && !pickedUp && egg.enabled)
            {
                egg.CanBeSold = false;
                egg.IsBeingSold = true;
                if (action == 1)
                {
                    if (GungeonEggHatchMethod != null) GungeonEggHatchMethod.Invoke(egg, null);
                }
                else if (action == 2)
                {
                    if (GungeonEggBrokenField != null) GungeonEggBrokenField.SetValue(egg, true);
                    if (MasteryGungeonEggPickedUpField != null) MasteryGungeonEggPickedUpField.SetValue(egg, true);
                    if (egg.m_numberElapsedFloors > 0)
                    {
                        if (MasteryGungeonEggCreateRewardMethod != null)
                        {
                            MasteryGungeonEggCreateRewardMethod.Invoke(egg, null);
                        }
                    }
                    else
                    {
                        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(egg.GudetamaGuid);
                        if (prefab != null)
                        {
                            AIActor spawned = AIActor.Spawn(prefab, egg.transform.position.XY().ToIntVector2(),
                                egg.transform.position.GetAbsoluteRoom());
                            if (spawned != null)
                            {
                                if (spawned.healthHaver != null) spawned.healthHaver.TriggerInvulnerabilityPeriod(0.5f);
                                spawned.PreventAutoKillOnBossDeath = true;
                            }
                        }
                    }
                    if (egg.spriteAnimator != null) egg.spriteAnimator.PlayAndDestroyObject("gungeon_egg_hatch");
                    if (MasteryGungeonEggDelayedShardsMethod != null)
                    {
                        System.Collections.IEnumerator shards = MasteryGungeonEggDelayedShardsMethod.Invoke(egg, null)
                            as System.Collections.IEnumerator;
                        if (shards != null) egg.StartCoroutine(shards);
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        static partial void IncludeMasteryAchievement(int payload, ref bool allowed)
        {
            allowed |= MasteryHiddenFloorRules.IsAdditionalSharedBossAchievement(payload, (int)Achievement.PREFIRE_ON_MIMIC);
        }

        private static TableFlipItem ResolveTableFlipPrefab(bool needStun, bool needHeat)
        {
            if (needStun && cachedTableStunPrefab != null) return cachedTableStunPrefab;
            if (needHeat && cachedTableHeatPrefab != null) return cachedTableHeatPrefab;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null && db.Objects != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    TableFlipItem item = db.Objects[i] as TableFlipItem;
                    if (item == null) continue;
                    if (item.TableStunsEnemies && cachedTableStunPrefab == null) cachedTableStunPrefab = item;
                    if (item.TableHeat && cachedTableHeatPrefab == null) cachedTableHeatPrefab = item;
                }
            }
            if ((needStun && cachedTableStunPrefab == null) || (needHeat && cachedTableHeatPrefab == null))
            {
                TableFlipItem[] loaded = Resources.FindObjectsOfTypeAll<TableFlipItem>();
                for (int i = 0; i < loaded.Length; i++)
                {
                    TableFlipItem item = loaded[i];
                    if (item == null) continue;
                    if (item.TableStunsEnemies && cachedTableStunPrefab == null) cachedTableStunPrefab = item;
                    if (item.TableHeat && cachedTableHeatPrefab == null) cachedTableHeatPrefab = item;
                }
            }
            return needStun ? cachedTableStunPrefab : (needHeat ? cachedTableHeatPrefab : null);
        }

        private static void ClientTableTechStunPostfix(TableFlipItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            bool hasRoom = owner != null && owner == primary && owner.CurrentRoom != null;
            if (!MasteryHiddenFloorRules.ShouldSendClientTableTechStunRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.TableStunsEnemies, hasRoom))
            {
                return;
            }
            plugin.SendEnvironmentTrapRequest(owner.transform, TableTechStunTrapAction);
        }

        private static bool ApplyTableTechStunTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (!MatchesHostTrapAction(__instance, direction, TableTechStunTrapAction)) return true;
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            TableFlipItem prefab = ResolveTableFlipPrefab(true, false);
            float chance = prefab != null ? prefab.ChanceToStun : 1f;
            float duration = prefab != null ? prefab.StunDuration : 4f;
            float radius = prefab != null ? prefab.StunRadius : 10f;
            bool allInRoom = prefab == null || prefab.StunsAllEnemiesInRoom;
            RoomHandler room = RemoteRoomAt(remote, gm.Dungeon);
            if (room != null)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        AIActor actor = enemies[i];
                        if (actor == null || actor.healthHaver == null || actor.healthHaver.IsBoss
                            || actor.behaviorSpeculator == null)
                        {
                            continue;
                        }
                        if (UnityEngine.Random.value >= chance) continue;
                        if (allInRoom || Vector2.Distance(actor.CenterPosition, remote.netPos) < radius)
                        {
                            actor.ClearPath();
                            actor.behaviorSpeculator.Interrupt();
                            actor.behaviorSpeculator.Stun(duration);
                        }
                    }
                }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientTableTechHeatPostfix(TableFlipItem __instance, FlippableCover __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            PlayerController owner = __instance.Owner;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (!MasteryHiddenFloorRules.ShouldSendClientTableTechHeatRequest(
                plugin.IsClient, plugin.sessionStarted, __instance.TableHeat,
                __0 != null && __0.transform != null, owner != null && owner == primary))
            {
                return;
            }
            int count;
            bool hasSynergy = !plugin.IsCoopDown(plugin.mySlot)
                && PlayerController.AnyoneHasActiveBonusSynergy(CustomSynergyType.HIDDEN_TECH_FLARE, out count);
            plugin.SendEnvironmentTrapRequest(__0.transform,
                hasSynergy ? TableTechHeatSynergyTrapAction : TableTechHeatTrapAction);
        }

        private static bool ApplyTableTechHeatTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            bool hasSynergy;
            if (__instance == null || !MasteryHiddenFloorRules.IsTableTechHeatTrapRequest(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted,
                direction, TableTechHeatTrapAction, TableTechHeatSynergyTrapAction, out hasSynergy))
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
            hasSynergy |= __instance.TeamHasTableHeatSynergy(slot, gm);
            TableFlipItem prefab = ResolveTableFlipPrefab(false, true);
            if (prefab != null && (prefab.TableHeatEffect != null || prefab.TableHeatSynergyEffect != null))
            {
                gm.Dungeon.StartCoroutine(__instance.HostTableTechHeatRoutine(
                    gm.Dungeon, position, prefab, hasSynergy, slot));
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private bool TeamHasTableHeatSynergy(int sender, GameManager gm)
        {
            int count;
            if (!IsCoopDown(0) && PlayerController.AnyoneHasActiveBonusSynergy(CustomSynergyType.HIDDEN_TECH_FLARE, out count)) return true;
            if (gm.SynergyManager == null || gm.SynergyManager.synergies == null) return false;
            // Only combine ingredients within one living seat, never across inventories.
            foreach (Peer peer in peers.Values)
            {
                int slot = peer.assignedSlot;
                PlayerVitals vitals;
                Peer body;
                if (slot <= 0 || slot == sender || peer.lastRx >= PeerTimeout || peer.recoveryRequired
                    || peer.hostResumeRequired || peer.transportRecoveryPending || IsSlotDownOrDeadForMastery(slot)
                    || !remotePlayers.TryGetValue(slot, out body) || !playerVitals.TryGetValue(slot, out vitals)
                    || vitals == null || Time.unscaledTime - vitals.lastPacket > 3f || string.IsNullOrEmpty(vitals.equipText)) continue;
                HashSet<int> items = new HashSet<int>();
                PersonalLootDedupRules.ParseEquipmentIds(vitals.equipText, items);
                foreach (AdvancedSynergyEntry entry in gm.SynergyManager.synergies)
                {
                    if (entry == null || entry.bonusSynergies == null || !entry.bonusSynergies.Contains(CustomSynergyType.HIDDEN_TECH_FLARE)
                        || entry.ActivationStatus == SynergyEntry.SynergyActivation.INACTIVE
                        || entry.ActivationStatus == SynergyEntry.SynergyActivation.DEMO) continue;
                    bool gunGate = entry.MandatoryGunIDs.Count > 0 || (entry.RequiresAtLeastOneGunAndOneItem && entry.OptionalGunIDs.Count > 0);
                    if (gunGate && !entry.ActiveWhenGunUnequipped && !entry.MandatoryGunIDs.Contains(body.remoteGunId)
                        && !entry.OptionalGunIDs.Contains(body.remoteGunId)) continue;
                    int mg = System.Linq.Enumerable.Count(entry.MandatoryGunIDs, items.Contains), mi = System.Linq.Enumerable.Count(entry.MandatoryItemIDs, items.Contains);
                    int og = System.Linq.Enumerable.Count(entry.OptionalGunIDs, items.Contains), oi = System.Linq.Enumerable.Count(entry.OptionalItemIDs, items.Contains);
                    bool complete = !entry.IgnoreLichEyeBullets && System.Linq.Enumerable.Any(items, id => PickupObjectDatabase.GetById(id) is SynergyCompletionItem);
                    bool mixed = entry.MandatoryItemIDs.Count > 0 && entry.MandatoryGunIDs.Count == 0 && entry.OptionalGunIDs.Count > 0 && entry.OptionalItemIDs.Count == 0;
                    if (complete && ((entry.MandatoryGunIDs.Count > 0 && mg > 0) || (mixed && og > 0))) { mg++; mi++; }
                    if (mg < entry.MandatoryGunIDs.Count || mi < entry.MandatoryItemIDs.Count) continue;
                    int guns = entry.MandatoryGunIDs.Count + og, heldItems = entry.MandatoryItemIDs.Count + oi;
                    if (complete && guns > 0 && (entry.MandatoryGunIDs.Count > 0 || mixed || entry.RequiresAtLeastOneGunAndOneItem))
                    { guns++; heldItems++; }
                    if (entry.RequiresAtLeastOneGunAndOneItem && entry.MandatoryGunIDs.Count + entry.OptionalGunIDs.Count > 0
                        && entry.MandatoryItemIDs.Count + entry.OptionalItemIDs.Count > 0 && (guns == 0 || heldItems == 0)) continue;
                    if (guns + heldItems >= Mathf.Max(2, entry.NumberObjectsRequired)) return true;
                }
            }
            return false;
        }

        private System.Collections.IEnumerator HostTableTechHeatRoutine(
            Dungeon dungeon, Vector2 position, TableFlipItem prefab, bool hasSynergy, int slot)
        {
            if (dungeon == null || dungeon.data == null || prefab == null) yield break;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            if (!dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) yield break;
            RoomHandler room = dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (room == null) yield break;
            float modRadius = hasSynergy ? prefab.TableHeatSynergyRadius : prefab.TableHeatRadius;
            float duration = prefab.TableHeatDuration;
            GameActorFireEffect effect = (hasSynergy && prefab.TableHeatSynergyEffect != null)
                ? prefab.TableHeatSynergyEffect : prefab.TableHeatEffect;
            HeatIndicatorController indicator = null;
            GameObject indicatorRes = ResourceCache.Acquire("Global VFX/HeatIndicator") as GameObject;
            if (indicatorRes != null)
            {
                GameObject indObj = UnityEngine.Object.Instantiate(indicatorRes, position.ToVector3ZisY(), Quaternion.identity);
                indicator = indObj != null ? indObj.GetComponent<HeatIndicatorController>() : null;
                if (indicator != null) indicator.CurrentRadius = modRadius;
            }
            Action<AIActor, float> auraAction = delegate(AIActor actor, float dist)
            {
                if (actor != null && effect != null) actor.ApplyEffect(effect);
            };
            float elapsed = 0f;
            while (elapsed < duration && dungeon != null && GameManager.HasInstance && GameManager.Instance.Dungeon == dungeon)
            {
                elapsed += BraveTime.DeltaTime;
                int prevSlot = BeginEffectAttributionScope(slot);
                try
                {
                    room.ApplyActionToNearbyEnemies(position, modRadius, auraAction);
                }
                finally
                {
                    EndEffectAttributionScope(prevSlot);
                }
                yield return null;
            }
            if (indicator != null) indicator.EndEffect();
        }

        public static bool TableRocketPrefix(TableFlipItem __instance, FlippableCover table)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (__instance == null || !__instance.TableBecomesProjectile || table == null) return false;
            int tableId = TableId(table);
            if (tableId > 0)
            {
                Vector2 pos = table.transform != null ? (Vector2)table.transform.position : Vector2.zero;
                plugin.SendCustomEnvironmentTrapRequest(tableId, pos, ClientTableRocketTrapAction);
            }
            return false;
        }

        private static TableFlipItem ResolveTableRocketItem()
        {
            if (cachedTableRocketItem != null) return cachedTableRocketItem;
            PickupObjectDatabase db = PickupObjectDatabase.Instance;
            if (db != null)
            {
                for (int i = 0; i < db.Objects.Count; i++)
                {
                    TableFlipItem item = db.Objects[i] as TableFlipItem;
                    if (item != null && item.TableBecomesProjectile)
                    {
                        cachedTableRocketItem = item;
                        return cachedTableRocketItem;
                    }
                }
            }
            return null;
        }

        private static bool ApplyClientTableTechTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,
            uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted
                || (direction != ClientTableFlockingTrapAction && direction != ClientTableRocketTrapAction)
                || id <= 0)
            {
                return true;
            }
            Peer remote;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || remote.floor != __instance.hostFloorCounter)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            FlippableCover cover = __instance.FindEnvironmentObject(id, EnvironmentTableSpawn, position, EnvironmentSourceHostRequest) as FlippableCover;
            TableFlipOrigin origin;
            if (cover == null || !__instance.tableFlipOrigins.TryGetValue(id, out origin) || origin.slot != slot)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            if (direction == ClientTableFlockingTrapAction)
            {
                RoomHandler room = cover.transform.position.GetAbsoluteRoom();
                if (room != null)
                {
                    TableFlipOrigin? prevChain = __instance.tableEffectSources.EnterChain(origin);
                    try
                    {
                        System.Collections.ObjectModel.ReadOnlyCollection<IPlayerInteractable> interactables = room.GetRoomInteractables();
                        if (interactables != null)
                        {
                            for (int i = 0; i < interactables.Count; i++)
                            {
                                if (!room.IsRegistered(interactables[i])) continue;
                                FlippableCover other = interactables[i] as FlippableCover;
                                if (other == null || other == cover || other.IsFlipped || other.IsBroken
                                    || other.IsGilded || other.flipStyle == FlippableCover.FlipStyle.NO_FLIPS)
                                    continue;
                                DungeonData.Direction flipDir = cover.DirectionFlipped;
                                if (other.flipStyle == FlippableCover.FlipStyle.ONLY_FLIPS_LEFT_RIGHT)
                                {
                                    if (flipDir == DungeonData.Direction.NORTH || flipDir == DungeonData.Direction.SOUTH)
                                        flipDir = UnityEngine.Random.value > 0.5f ? DungeonData.Direction.EAST : DungeonData.Direction.WEST;
                                }
                                else if (other.flipStyle == FlippableCover.FlipStyle.ONLY_FLIPS_UP_DOWN)
                                {
                                    if (flipDir == DungeonData.Direction.EAST || flipDir == DungeonData.Direction.WEST)
                                        flipDir = UnityEngine.Random.value > 0.5f ? DungeonData.Direction.NORTH : DungeonData.Direction.SOUTH;
                                }
                                other.Flip(flipDir);
                            }
                        }
                    }
                    finally { __instance.tableEffectSources.LeaveChain(prevChain); }
                }
                __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return false;
            }
            TableFlipItem rocket = ResolveTableRocketItem();
            PlayerController hostPlayer = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (rocket != null && hostPlayer != null && cover.specRigidbody != null
                && cover.specRigidbody.GetComponent<Projectile>() == null)
            {
                PlayerController prevOwner = rocket.m_owner;
                rocket.m_owner = hostPlayer;
                try { rocket.HandleProjectileEffect(cover); }
                finally { rocket.m_owner = prevOwner; }
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }
    }
}
