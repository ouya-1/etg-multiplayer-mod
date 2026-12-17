using System;
using System.Collections.Generic;
using System.Net;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPickupShare = 0x58;
        private const byte MsgPickupShareResult = 0x59;
        private const float PickupShareRadius = 2.5f;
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
            NetPickup nearest = null;
            float distance = PickupShareRadius * PickupShareRadius;
            foreach (NetPickup entry in netPickupsById.Values)
            {
                if (entry.owner != participantId || entry.owner == Guid.Empty || entry.claimed
                    || entry.pendingClaim || !PickupPresentationActive(entry)) continue;
                Vector2 ground = entry.position;
                if (!PickupShareRoomMatch(player.CurrentRoom, ground.GetAbsoluteRoom())) continue;
                float squared = (position - ground).sqrMagnitude;
                if (squared > distance || (nearest != null && squared == distance && entry.netId > nearest.netId)) continue;
                distance = squared;
                nearest = entry;
            }
            return nearest;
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
            NetPickup entry;
            if (!CanUsePickupSharing() || !netPickupsById.TryGetValue(id, out entry)
                || entry.owner != participantId || entry.owner == Guid.Empty || entry.claimed || entry.pendingClaim
                || !PickupShareInReach(IsClient ? mySlot : 0, entry)) return false;
            if (IsClient)
            {
                if (!entry.pendingShare)
                {
                    entry.pendingShare = true;
                    SendPickupShare(entry);
                }
            }
            else CommitPickupSharing(entry);
            return true;
        }

        private static bool IsSecretRoom(RoomHandler room)
        {
            if (room == null) return false;
            return room.WasEverSecretRoom
                || room.secretRoomManager != null
                || (room.area != null && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SECRET);
        }

        private static bool IsOpenedSecretRoom(RoomHandler room)
        {
            if (room == null) return false;
            if (room.WasEverSecretRoom)
                return room.secretRoomManager == null || room.secretRoomManager.IsOpen;
            return room.area != null && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.SECRET;
        }

        private static bool PickupShareRoomMatch(RoomHandler playerRoom, RoomHandler pickupRoom)
        {
            if (playerRoom == pickupRoom) return true;
            if (playerRoom == null || pickupRoom == null) return true;
            return IsOpenedSecretRoom(playerRoom) || IsOpenedSecretRoom(pickupRoom);
        }

        private bool PickupShareInReach(int slot, NetPickup entry)
        {
            Vector2 position;
            if ((entry.pedestalVariant == 0 && (entry.pickup == null || entry.pickup.IsBeingSold))
                || IsCoopDown(slot) || !TryCoopPosition(slot, out position)) return false;
            GameManager gm = GameManager.Instance;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            IntVector2 ground = entry.position.ToIntVector2(VectorConversions.Floor);
            DungeonData data = gm.Dungeon.data;
            if ((position - entry.position).sqrMagnitude > PickupShareRadius * PickupShareRadius) return false;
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

        private void CommitPickupSharing(NetPickup entry)
        {
            if (entry.claimed || pickupOutcomes.ContainsKey(entry.netId)) return;
            if (entry.owner != Guid.Empty)
            {
                CommitRainbowChoice(entry);
                ShowPublishedPickup(entry);
                pickupSharesCommitted++;
                LogBoth("Pickup shared explicitly: netId=" + entry.netId + " id=" + entry.pickupObjectId);
            }
            PublishPickupDefinition(entry);
        }

        private void HandlePickupShare(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!hosting || IsClient || !peers.TryGetValue(source, out peer) || peer.assignedSlot <= 0) return;
            int id = BitConverter.ToInt32(packet, 8);
            NetPickup entry;
            bool accepted = false;
            if (netPickupsById.TryGetValue(id, out entry) && !entry.claimed
                && (entry.owner == Guid.Empty || (entry.owner == peer.participantId
                    && !settlementPending && !settlementFinalized && PickupShareInReach(peer.assignedSlot, entry))))
            {
                CommitPickupSharing(entry);
                accepted = true;
            }
            byte[] result = BuildPickupControl(MsgPickupShareResult, id);
            result[12] = accepted ? (byte)1 : (byte)0;
            SendWorldPacket(result, source);
        }

        private void HandlePickupShareResult(byte[] packet)
        {
            NetPickup entry;
            int id = BitConverter.ToInt32(packet, 8);
            if (packet[12] > 1 || !netPickupsById.TryGetValue(id, out entry)) return;
            entry.pendingShare = false;
            if (packet[12] == 1) ShowPublishedPickup(entry);
        }

    }
}
