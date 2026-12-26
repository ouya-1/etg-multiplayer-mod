using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo PickupBeingEyedByRatField =
            AccessTools.Field(typeof(PickupObject), "m_isBeingEyedByRat");
        private static readonly FieldInfo HealthPickupPlacedInWorldField =
            AccessTools.Field(typeof(HealthPickup), "m_placedInWorld");
        private static readonly FieldInfo HealthPickupPickedUpField =
            AccessTools.Field(typeof(HealthPickup), "m_pickedUp");
        private static readonly FieldInfo AmmoPickupPickedUpField =
            AccessTools.Field(typeof(AmmoPickup), "m_pickedUp");

        private sealed class HostRatTheftEntry
        {
            public int netId;
            public NetPickup entry;
            public GameObject ratInstance;
            public Vector2 position;
            public string targetName;
            public bool usedRing;
            public bool completed;
        }

        private readonly Dictionary<int, HostRatTheftEntry> activeHostRatThefts = new Dictionary<int, HostRatTheftEntry>();

        private sealed class RatTheftTailState
        {
            internal readonly List<int> scratchRatTheftKeys = new List<int>();
            internal readonly List<NetPickup> scratchRatTheftEntries = new List<NetPickup>();
            internal readonly Dictionary<int, GameObject> clientVisualRats = new Dictionary<int, GameObject>();
            internal readonly HashSet<int> clientCompletedRatNotes = new HashSet<int>();
            internal float hostRatTheftSweepTimer;
            internal int ratRingTrackedFloor = -1;
            internal int ratRingUsedOnFloor;
        }

        private readonly RatTheftTailState ratTheftTailState = new RatTheftTailState();
        private bool registeringRatReplacement;

        private void InstallRatTheftHooks(Harmony harmony)
        {
            MethodInfo grabbyOnEnter = AccessTools.Method(typeof(ThievingRatGrabby), "OnEnter", Type.EmptyTypes);
            if (grabbyOnEnter != null)
            {
                harmony.Patch(grabbyOnEnter,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatTheftGrabbyOnEnterPostfix"));
            }
        }

        private void ClearRatTheftState()
        {
            foreach (HostRatTheftEntry theft in activeHostRatThefts.Values)
            {
                if (theft != null && theft.ratInstance != null)
                    UnityEngine.Object.Destroy(theft.ratInstance);
            }
            activeHostRatThefts.Clear();
            ratTheftTailState.scratchRatTheftKeys.Clear();
            ratTheftTailState.scratchRatTheftEntries.Clear();
            foreach (GameObject visual in ratTheftTailState.clientVisualRats.Values)
            {
                if (visual != null) UnityEngine.Object.Destroy(visual);
            }
            ratTheftTailState.clientVisualRats.Clear();
            ratTheftTailState.clientCompletedRatNotes.Clear();
            ratTheftTailState.hostRatTheftSweepTimer = 0f;
            ratTheftTailState.ratRingTrackedFloor = -1;
            ratTheftTailState.ratRingUsedOnFloor = 0;
            registeringRatReplacement = false;
            PickupObject.ItemIsBeingTakenByRat = false;
        }

        private bool ShouldAllowHostRatTheft(NetPickup entry)
        {
            if (entry == null || entry.pickup == null) return false;
            bool hasOwner = entry.owner != Guid.Empty;
            bool isDroppedByPlayer = entry.state != null && (entry.state.flags & 1) != 0;
            bool nativeIgnored = entry.pickup.IgnoredByRat;
            return RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
                !IsClient && hosting,
                sessionStarted,
                entry.pedestalVariant,
                entry.claimed,
                entry.pickup.IsBeingSold,
                entry.rainbowGroup != null,
                hasOwner,
                isDroppedByPlayer,
                nativeIgnored,
                registeringRatReplacement);
        }

        private void EnsureRatRingFloorLedger()
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (ratTheftTailState.ratRingTrackedFloor != floor)
            {
                ratTheftTailState.ratRingTrackedFloor = floor;
                ratTheftTailState.ratRingUsedOnFloor = 0;
            }
        }

        private int CountTeamRatRingsOnHost()
        {
            int total = 0;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null && gm.PrimaryPlayer.passiveItems != null)
            {
                for (int i = 0; i < gm.PrimaryPlayer.passiveItems.Count; i++)
                {
                    if (gm.PrimaryPlayer.passiveItems[i] is RingOfResourcefulRatItem) total++;
                }
            }
            EnsureSharedTeamPassiveFlagIds();
            int[] ids;
            if (!SharedTeamPassiveFlagIds.TryGetValue(typeof(RingOfResourcefulRatItem), out ids) || ids == null || ids.Length == 0)
                return total;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals) || vitals == null || string.IsNullOrEmpty(vitals.equipText))
                    continue;
                for (int k = 0; k < ids.Length; k++)
                {
                    if (MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, ids[k]))
                    {
                        total++;
                        break;
                    }
                }
            }
            return total;
        }

        internal bool HasUnusedRatRingChargeOnFloor()
        {
            if (IsClient || !sessionStarted) return true;
            EnsureRatRingFloorLedger();
            return RatTheftRules.HasUnusedRatRingCharge(CountTeamRatRingsOnHost(), ratTheftTailState.ratRingUsedOnFloor);
        }

        private static string ResolveRatTargetDisplayName(PickupObject target)
        {
            if (target == null) return string.Empty;
            try
            {
                if (target.encounterTrackable != null)
                    return target.encounterTrackable.GetModifiedDisplayName() ?? string.Empty;
                return target.DisplayName ?? string.Empty;
            }
            catch (Exception)
            {
                return target.name ?? string.Empty;
            }
        }

        private void BroadcastRatTheftVisual(byte kind, byte flags, int netId, Vector2 pos, string itemName)
        {
            if (IsClient || !hosting || !sessionStarted || netId <= 0) return;
            byte[] packet = RatTheftVisualWire.Write(ProtocolRevision, kind, flags, netId, pos.x, pos.y, itemName);
            if (packet != null) BroadcastWorldPacket(packet);
        }

        public static void RatTheftGrabbyOnEnterPostfix(ThievingRatGrabby __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null)
                return;
            PickupObject target = __instance.TargetObject;
            if (target == null) return;
            NetPickup entry;
            if (!plugin.netPickupsByObject.TryGetValue(target.GetInstanceID(), out entry) || entry == null)
                return;
            if (plugin.activeHostRatThefts.ContainsKey(entry.netId)) return;
            Vector2 pos = target.sprite != null ? target.sprite.WorldCenter : (Vector2)target.transform.position;
            string itemName = ResolveRatTargetDisplayName(target);
            HostRatTheftEntry theft = new HostRatTheftEntry
            {
                netId = entry.netId,
                entry = entry,
                ratInstance = __instance.Owner,
                position = pos,
                targetName = itemName,
                usedRing = false,
                completed = false
            };
            plugin.activeHostRatThefts[entry.netId] = theft;
            plugin.BroadcastRatTheftVisual(RatTheftVisualWire.KindStart, 0, entry.netId, pos, itemName);
            plugin.LogBoth("RAT-THEFT start net=" + entry.netId + " item=" + entry.pickupObjectId + " at " + pos);
        }

        internal void OnHostRatRingReplacementSpawned(ThievingRatGrabby action, DebrisObject spawned)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            EnsureRatRingFloorLedger();
            ratTheftTailState.ratRingUsedOnFloor++;
            if (action == null || action.TargetObject == null) return;
            NetPickup originalEntry;
            if (!netPickupsByObject.TryGetValue(action.TargetObject.GetInstanceID(), out originalEntry) || originalEntry == null)
                return;
            HostRatTheftEntry theft;
            if (activeHostRatThefts.TryGetValue(originalEntry.netId, out theft) && theft != null)
                theft.usedRing = true;
            PickupObject replacement = spawned != null ? spawned.GetComponentInChildren<PickupObject>() : null;
            if (replacement == null) return;
            replacement.IgnoredByRat = true;
            replacement.ClearIgnoredByRatFlagOnPickup = true;
            bool previous = registeringRatReplacement;
            registeringRatReplacement = true;
            try
            {
                RegisterOwnedHostPickup(replacement.PickupObjectId, replacement, originalEntry.owner);
                LogBoth("RAT-RING replacement net=" + originalEntry.netId + " newItem=" + replacement.PickupObjectId
                    + " owner=" + originalEntry.owner + " usedOnFloor=" + ratTheftTailState.ratRingUsedOnFloor);
            }
            finally
            {
                registeringRatReplacement = previous;
            }
        }

        private void NotifyHostPickupClaimedForRatTheft(NetPickup entry, byte slot)
        {
            if (IsClient || entry == null || slot == 255) return;
            HostRatTheftEntry theft;
            if (!activeHostRatThefts.TryGetValue(entry.netId, out theft) || theft == null || theft.completed)
                return;
            activeHostRatThefts.Remove(entry.netId);
            if (theft.ratInstance != null)
            {
                UnityEngine.Object.Destroy(theft.ratInstance);
                theft.ratInstance = null;
            }
            if (entry.pickup != null && PickupBeingEyedByRatField != null)
            {
                try { PickupBeingEyedByRatField.SetValue(entry.pickup, false); } catch (Exception) { }
            }
            PickupObject.ItemIsBeingTakenByRat = false;
            BroadcastRatTheftVisual(RatTheftVisualWire.KindCancel, 0, entry.netId, theft.position, string.Empty);
            LogBoth("RAT-THEFT cancelled by player claim net=" + entry.netId + " slot=" + slot);
        }

        private void TickRatTheft()
        {
            if (!sessionStarted || IsClient || !hosting) return;
            EnsureRatRingFloorLedger();

            // 1. Reconcile active host rat thefts every frame so completion/scare-away is broadcast immediately.
            if (activeHostRatThefts.Count > 0)
            {
                ratTheftTailState.scratchRatTheftKeys.Clear();
                foreach (int key in activeHostRatThefts.Keys) ratTheftTailState.scratchRatTheftKeys.Add(key);
                for (int i = 0; i < ratTheftTailState.scratchRatTheftKeys.Count; i++)
                {
                    int netId = ratTheftTailState.scratchRatTheftKeys[i];
                    HostRatTheftEntry theft;
                    if (!activeHostRatThefts.TryGetValue(netId, out theft) || theft == null) continue;
                    if (theft.completed)
                    {
                        activeHostRatThefts.Remove(netId);
                        continue;
                    }
                    if (theft.entry == null || theft.entry.claimed || !netPickupsById.ContainsKey(netId))
                    {
                        activeHostRatThefts.Remove(netId);
                        continue;
                    }
                    if (theft.entry.pickup == null)
                    {
                        // Rat finished stealing and destroyed the target object.
                        theft.completed = true;
                        activeHostRatThefts.Remove(netId);
                        CommitHostPickup(theft.entry, 255);
                        byte flags = theft.usedRing ? RatTheftVisualWire.FlagUsedRing : (byte)0;
                        // ThievingRatGrabby places the note at the rat's feet, which can be in the next cell.
                        Vector2 notePosition = theft.ratInstance != null
                            ? (Vector2)theft.ratInstance.transform.position : theft.position;
                        BroadcastRatTheftVisual(RatTheftVisualWire.KindComplete, flags, netId, notePosition, theft.targetName);
                        LogBoth("RAT-THEFT completed net=" + netId + " ring=" + theft.usedRing);
                        continue;
                    }
                    if (theft.ratInstance == null)
                    {
                        // Rat was scared off / despawned without taking the item.
                        activeHostRatThefts.Remove(netId);
                        if (PickupBeingEyedByRatField != null)
                        {
                            try { PickupBeingEyedByRatField.SetValue(theft.entry.pickup, false); } catch (Exception) { }
                        }
                        BroadcastRatTheftVisual(RatTheftVisualWire.KindCancel, 0, netId, theft.position, string.Empty);
                        LogBoth("RAT-THEFT scared-away net=" + netId);
                    }
                }
                ratTheftTailState.scratchRatTheftKeys.Clear();
            }

            // 2. Periodically check paused/hidden client-dropped pickups on the host whose native Update() does not run.
            if (ratTheftTailState.hostRatTheftSweepTimer > 0f)
            {
                ratTheftTailState.hostRatTheftSweepTimer -= Time.unscaledDeltaTime;
                return;
            }
            ratTheftTailState.hostRatTheftSweepTimer = 0.5f;
            if (PickupObject.ItemIsBeingTakenByRat) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel || Dungeon.IsGenerating || gm.Dungeon == null || gm.Dungeon.data == null)
                return;

            ratTheftTailState.scratchRatTheftEntries.Clear();
            foreach (NetPickup candidate in netPickupsById.Values) ratTheftTailState.scratchRatTheftEntries.Add(candidate);
            for (int i = 0; i < ratTheftTailState.scratchRatTheftEntries.Count; i++)
            {
                NetPickup entry = ratTheftTailState.scratchRatTheftEntries[i];
                if (entry == null || entry.pickup == null || entry.claimed || entry.pendingGroundAlignment) continue;
                if (activeHostRatThefts.ContainsKey(entry.netId)) continue;
                // Active enabled pickups already run vanilla Update() -> ShouldBeTakenByRat().
                if (entry.pickup.gameObject.activeInHierarchy && entry.pickup.enabled) continue;
                if (!ShouldAllowHostRatTheft(entry)) continue;
                if (!EvaluateHostRatTheftForHiddenDrop(gm, entry)) continue;
                StartCoroutine(HostDriveHiddenDropRatTheft(entry));
                break;
            }
            ratTheftTailState.scratchRatTheftEntries.Clear();
        }

        private static bool IsVanillaRatStealablePickupType(PickupObject pickup)
        {
            if (pickup == null) return false;
            if (pickup is Gun || pickup is PassiveItem || pickup is PlayerItem) return true;
            AmmoPickup ammo = pickup as AmmoPickup;
            if (ammo != null)
            {
                bool pickedUp = AmmoPickupPickedUpField != null && (bool)AmmoPickupPickedUpField.GetValue(ammo);
                return !pickedUp;
            }
            HealthPickup health = pickup as HealthPickup;
            if (health != null)
            {
                bool pickedUp = HealthPickupPickedUpField != null && (bool)HealthPickupPickedUpField.GetValue(health);
                bool placed = HealthPickupPlacedInWorldField != null && (bool)HealthPickupPlacedInWorldField.GetValue(health);
                return health.armorAmount > 0 && health.healAmount <= 0f && !pickedUp && !placed;
            }
            return false;
        }

        private bool EvaluateHostRatTheftForHiddenDrop(GameManager gm, NetPickup entry)
        {
            PickupObject pickup = entry.pickup;
            if (pickup == null || pickup.sprite == null) return false;
            if (!IsVanillaRatStealablePickupType(pickup)) return false;
            if (pickup.IgnoredByRat) return false;
            if (pickup is NotePassiveItem || pickup is SilencerItem) return false;
            if (PickupBeingEyedByRatField != null && (bool)PickupBeingEyedByRatField.GetValue(pickup)) return false;
            if (PickupObject.ItemIsBeingTakenByRat) return false;
            if (gm.Dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.RATGEON) return false;
            if (PickupObject.RatBeatenAtPunchout && !PassiveItem.IsFlagSetAtAll(typeof(RingOfResourcefulRatItem))) return false;
            if (pickup.transform.position == Vector3.zero) return false;
            if (gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.FOYER
                || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.CHARACTER_PAST
                || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES
                || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.TUTORIAL)
                return false;
            if (pickup.encounterTrackable != null && pickup.encounterTrackable.UsesPurpleNotifications) return false;

            Vector2 point = entry.position;
            IntVector2 itemCell = new IntVector2(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.y));
            RoomHandler itemRoom = gm.Dungeon.data.CheckInBoundsAndValid(itemCell.x, itemCell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(itemCell) : null;
            if (itemRoom == null) return false;
            if (pickup is AmmoPickup && itemRoom.IsSecretRoom) return false;

            int attempts = PickupRatTheftAttemptsField != null ? (int)PickupRatTheftAttemptsField.GetValue(pickup) : 0;
            bool isTv = pickup is RobotUnlockTelevisionItem;

            // Check local host player(s) using vanilla distance/room rules.
            bool anyAlivePlayer = false;
            if (gm.AllPlayers != null)
            {
                for (int i = 0; i < gm.AllPlayers.Length; i++)
                {
                    PlayerController p = gm.AllPlayers[i];
                    if (p == null) continue;
                    if (p.PlayerIsRatTransformed) return false;
                    if (Vector2.Distance(point, p.CenterPosition) < 10f) return false;
                    if (p.healthHaver != null && !p.healthHaver.IsDead)
                    {
                        anyAlivePlayer = true;
                        RoomHandler pRoom = p.CurrentRoom;
                        if (pRoom == itemRoom) return false;
                        if (!isTv && attempts > 0 && pRoom != null && pRoom.connectedRooms != null
                            && pRoom.connectedRooms.Contains(itemRoom))
                            return false;
                    }
                }
            }

            // Check all live remote peers on this floor using the shared co-op rat rule.
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                int slot = kv.Key;
                Peer remote = kv.Value;
                bool aliveOnFloor = remote != null && remote.hasPos && remote.floor == hostFloorCounter
                    && !IsRemoteSlotDownForRatTheft(slot);
                if (!aliveOnFloor) continue;
                anyAlivePlayer = true;
                float sqrDist = ((Vector2)remote.netPos - point).sqrMagnitude;
                RoomHandler peerRoom = RemoteRoomAt(remote, gm.Dungeon);
                bool sameRoom = peerRoom == itemRoom;
                bool connectedRoom = peerRoom != null && peerRoom.connectedRooms != null
                    && peerRoom.connectedRooms.Contains(itemRoom);
                if (MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(
                    sessionStarted, true, true, sqrDist, sameRoom, connectedRoom, attempts, isTv))
                {
                    return false;
                }
            }

            return anyAlivePlayer;
        }

        private IEnumerator HostDriveHiddenDropRatTheft(NetPickup entry)
        {
            if (entry == null || entry.pickup == null) yield break;
            PickupObject target = entry.pickup;
            int floor = hostFloorCounter;
            if (PickupBeingEyedByRatField != null)
            {
                try { PickupBeingEyedByRatField.SetValue(target, true); } catch (Exception) { }
            }
            PickupObject.ItemIsBeingTakenByRat = true;
            if (PickupRatTheftAttemptsField != null)
            {
                try
                {
                    int attempts = (int)PickupRatTheftAttemptsField.GetValue(target);
                    PickupRatTheftAttemptsField.SetValue(target, attempts + 1);
                }
                catch (Exception) { }
            }

            float elapsed = 0f;
            while (elapsed < 2f)
            {
                if (!sessionStarted || IsClient || floor != hostFloorCounter || entry.claimed
                    || target == null || !netPickupsById.ContainsKey(entry.netId))
                {
                    PickupObject.ItemIsBeingTakenByRat = false;
                    if (target != null && PickupBeingEyedByRatField != null)
                    {
                        try { PickupBeingEyedByRatField.SetValue(target, false); } catch (Exception) { }
                    }
                    yield break;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || !sessionStarted || IsClient || floor != hostFloorCounter || entry.claimed
                || target == null || !netPickupsById.ContainsKey(entry.netId)
                || PrefabDatabase.Instance == null || PrefabDatabase.Instance.ResourcefulRatThief == null)
            {
                PickupObject.ItemIsBeingTakenByRat = false;
                if (target != null && PickupBeingEyedByRatField != null)
                {
                    try { PickupBeingEyedByRatField.SetValue(target, false); } catch (Exception) { }
                }
                yield break;
            }

            Vector3 spawnPos = (entry.position + Vector2.right / -2f).ToVector3ZUp();
            GameObject ratInstance = UnityEngine.Object.Instantiate(
                PrefabDatabase.Instance.ResourcefulRatThief, spawnPos, Quaternion.identity);
            ThievingRatGrabby grabby = null;
            PlayMakerFSM fsm = ratInstance != null ? ratInstance.GetComponent<PlayMakerFSM>() : null;
            if (fsm != null && fsm.FsmStates != null)
            {
                for (int i = 0; i < fsm.FsmStates.Length; i++)
                {
                    if (fsm.FsmStates[i].Actions == null) continue;
                    for (int j = 0; j < fsm.FsmStates[i].Actions.Length; j++)
                    {
                        if (fsm.FsmStates[i].Actions[j] is ThievingRatGrabby)
                        {
                            grabby = fsm.FsmStates[i].Actions[j] as ThievingRatGrabby;
                        }
                    }
                }
            }
            if (grabby != null) grabby.TargetObject = target;
            while (ratInstance != null)
            {
                yield return null;
            }
            PickupObject.ItemIsBeingTakenByRat = false;
            if (target != null && PickupBeingEyedByRatField != null)
            {
                try { PickupBeingEyedByRatField.SetValue(target, false); } catch (Exception) { }
            }
        }

        private void HandleRatTheftVisual(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            RatTheftVisualWire.Frame frame;
            if (!RatTheftVisualWire.TryRead(packet, ProtocolRevision, out frame)) return;

            if (frame.Kind == RatTheftVisualWire.KindStart)
            {
                GameObject existing;
                if (ratTheftTailState.clientVisualRats.TryGetValue(frame.NetId, out existing))
                {
                    if (existing != null) UnityEngine.Object.Destroy(existing);
                    ratTheftTailState.clientVisualRats.Remove(frame.NetId);
                }
                if (PrefabDatabase.Instance == null || PrefabDatabase.Instance.ResourcefulRatThief == null) return;
                Vector3 spawnPos = (new Vector2(frame.X, frame.Y) + Vector2.right / -2f).ToVector3ZUp();
                GameObject ratInstance = UnityEngine.Object.Instantiate(
                    PrefabDatabase.Instance.ResourcefulRatThief, spawnPos, Quaternion.identity);
                if (ratInstance == null) return;
                PlayMakerFSM fsm = ratInstance.GetComponent<PlayMakerFSM>();
                if (fsm != null)
                {
                    if (cachedRatTauntNotePrefab == null)
                        cachedRatTauntNotePrefab = ExtractRatTauntNotePrefab(fsm);
                    fsm.enabled = false;
                }
                TalkDoerLite talkDoer = ratInstance.GetComponent<TalkDoerLite>();
                if (talkDoer != null) talkDoer.enabled = false;
                ratTheftTailState.clientVisualRats[frame.NetId] = ratInstance;
                StartCoroutine(DriveClientVisualRatStart(frame.NetId, ratInstance));
            }
            else if (frame.Kind == RatTheftVisualWire.KindCancel)
            {
                GameObject existing;
                if (ratTheftTailState.clientVisualRats.TryGetValue(frame.NetId, out existing))
                {
                    if (existing != null) UnityEngine.Object.Destroy(existing);
                    ratTheftTailState.clientVisualRats.Remove(frame.NetId);
                }
            }
            else if (frame.Kind == RatTheftVisualWire.KindComplete)
            {
                GameObject existing;
                if (ratTheftTailState.clientVisualRats.TryGetValue(frame.NetId, out existing))
                {
                    ratTheftTailState.clientVisualRats.Remove(frame.NetId);
                    if (existing != null) StartCoroutine(FinishClientVisualRat(existing));
                }
                if (ratTheftTailState.clientCompletedRatNotes.Add(frame.NetId))
                {
                    if (GameStatsManager.HasInstance && GameStatsManager.Instance != null)
                        GameStatsManager.Instance.RegisterStatChange(TrackedStats.ITEMS_TAKEN_BY_RAT, 1f);
                    SpawnClientRatTauntNote(new Vector2(frame.X, frame.Y), frame.TargetItemName);
                }
            }
        }

        private IEnumerator DriveClientVisualRatStart(int netId, GameObject ratInstance)
        {
            if (ratInstance == null) yield break;
            AIAnimator anim = ratInstance.GetComponent<AIAnimator>();
            if (anim != null)
            {
                try { anim.PlayUntilFinished("laugh"); } catch (Exception) { }
            }
            float elapsed = 0f;
            while (elapsed < 2f)
            {
                if (ratInstance == null) yield break;
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (ratInstance != null && anim != null)
            {
                try { anim.PlayUntilFinished("grabby", true); } catch (Exception) { }
            }
            // Safety lifetime cap in case a cancel/complete packet was missed across a floor transition.
            elapsed = 0f;
            while (elapsed < 8f)
            {
                if (ratInstance == null) yield break;
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            GameObject current;
            if (ratTheftTailState.clientVisualRats.TryGetValue(netId, out current) && ReferenceEquals(current, ratInstance))
                ratTheftTailState.clientVisualRats.Remove(netId);
            if (ratInstance != null) UnityEngine.Object.Destroy(ratInstance);
        }

        private IEnumerator FinishClientVisualRat(GameObject ratInstance)
        {
            if (ratInstance == null) yield break;
            AIAnimator anim = ratInstance.GetComponent<AIAnimator>();
            if (anim != null)
            {
                try { anim.PlayUntilFinished("grab_laugh", true); } catch (Exception) { }
            }
            float elapsed = 0f;
            while (elapsed < 1f)
            {
                if (ratInstance == null) yield break;
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (ratInstance != null) UnityEngine.Object.Destroy(ratInstance);
        }

        private static NoteDoer cachedRatTauntNotePrefab;

        private static NoteDoer ExtractRatTauntNotePrefab(PlayMakerFSM fsm)
        {
            if (fsm == null || fsm.FsmStates == null) return null;
            for (int i = 0; i < fsm.FsmStates.Length; i++)
            {
                HutongGames.PlayMaker.FsmState state = fsm.FsmStates[i];
                if (state == null) continue;
                if (!state.ActionsLoaded)
                {
                    try { state.LoadActions(); } catch (Exception) { }
                }
                if (state.Actions == null) continue;
                for (int j = 0; j < state.Actions.Length; j++)
                {
                    ThievingRatGrabby grabby = state.Actions[j] as ThievingRatGrabby;
                    if (grabby != null && grabby.notePrefab != null) return grabby.notePrefab;
                }
            }
            return null;
        }

        private static NoteDoer FindRatTauntNotePrefab()
        {
            if (cachedRatTauntNotePrefab != null) return cachedRatTauntNotePrefab;
            if (PrefabDatabase.Instance == null || PrefabDatabase.Instance.ResourcefulRatThief == null) return null;
            PlayMakerFSM fsm = PrefabDatabase.Instance.ResourcefulRatThief.GetComponent<PlayMakerFSM>();
            if (fsm == null) return null;
            if (fsm.Fsm != null && !fsm.Fsm.Initialized)
            {
                try { fsm.Fsm.InitData(); } catch (Exception) { }
            }
            cachedRatTauntNotePrefab = ExtractRatTauntNotePrefab(fsm);
            return cachedRatTauntNotePrefab;
        }

        private void SpawnClientRatTauntNote(Vector2 pos, string targetItemName)
        {
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
                NoteDoer notePrefab = FindRatTauntNotePrefab();
                if (notePrefab == null)
                {
                    LogBoth("RAT-THEFT client note spawn skipped: notePrefab null");
                    return;
                }
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
                if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y))
                {
                    LogBoth("RAT-THEFT client note spawn skipped: out of bounds " + cell);
                    return;
                }
                RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                if (room == null)
                {
                    LogBoth("RAT-THEFT client note spawn skipped: room null at " + cell);
                    return;
                }
                GameObject noteObj = notePrefab.InstantiateObject(room, cell - room.area.basePosition);
                NoteDoer note = noteObj != null ? noteObj.GetComponent<NoteDoer>() : null;
                if (note == null)
                {
                    LogBoth("RAT-THEFT client note spawn skipped: instantiated note null");
                    return;
                }
                string template = StringTableManager.GetLongString("#RESRAT_NOTE_ITEM");
                note.stringKey = string.IsNullOrEmpty(template)
                    ? (targetItemName ?? string.Empty)
                    : template.Replace("%ITEM", targetItemName ?? string.Empty);
                note.alreadyLocalized = true;
                room.RegisterInteractable(note);
                LogBoth("RAT-THEFT client note spawned at " + cell + " active=" + noteObj.activeInHierarchy + " item=" + (targetItemName ?? string.Empty));
            }
            catch (Exception ex)
            {
                LogBoth("RAT-THEFT client note spawn failed: " + ex.Message);
            }
        }
    }
}
