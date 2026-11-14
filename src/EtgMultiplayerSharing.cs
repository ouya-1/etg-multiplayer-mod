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
        private bool shareKeyConsumed;
        private long pickupSharesCommitted;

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
                if (ground.GetAbsoluteRoom() != player.CurrentRoom) continue;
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
                    NetPickup entry;
                    if (netPickupsByObject.TryGetValue(selected.pickup.GetInstanceID(), out entry)
                        && entry != null && entry.owner == participantId && entry.owner != Guid.Empty
                        && !entry.claimed && !entry.pendingClaim && PickupPresentationActive(entry)
                        && entry.position.GetAbsoluteRoom() == GameManager.Instance.PrimaryPlayer.CurrentRoom)
                        return entry;
                }
                return null;
            }
            return NearestPrivatePickup();
        }

        private void TickPickupSharingInput()
        {
            if (!ReadShareKey(false)) shareKeyConsumed = false;
            if (!ReadShareKey(true) || !CanUsePickupSharing()) return;
            NetPickup entry = PrivatePickupToShare();
            if (entry == null) return;
            shareKeyConsumed = true;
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

        private bool PickupShareInReach(int slot, NetPickup entry)
        {
            Vector2 position;
            if ((entry.pedestalVariant == 0 && (entry.pickup == null || entry.pickup.IsBeingSold))
                || IsCoopDown(slot) || !TryCoopPosition(slot, out position)) return false;
            GameManager gm = GameManager.Instance;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            IntVector2 ground = entry.position.ToIntVector2(VectorConversions.Floor);
            DungeonData data = gm.Dungeon.data;
            return (position - entry.position).sqrMagnitude <= PickupShareRadius * PickupShareRadius
                && data.CheckInBoundsAndValid(cell) && data.CheckInBoundsAndValid(ground)
                && data.GetAbsoluteRoomFromPosition(cell) == data.GetAbsoluteRoomFromPosition(ground);
        }

        private void SendPickupShare(NetPickup entry)
        {
            entry.shareSentAt = Time.unscaledTime;
            SendWorldPacket(BuildPickupControl(MsgPickupShare, entry.netId), manualPeer);
        }

        private void PublishPickupDefinition(NetPickup entry)
        {
            byte[] packet = BuildPickupMessage(MsgPickupSpawn, entry.netId, entry.state, entry.position, entry.owner, 0);
            packet[23] = entry.pedestalVariant;
            // V-3b 诊断：Master Round 的个人定义到底发出去了没有、发给了谁。
            bool masteryPublish = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && entry.pickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId;
            int publishPeers = 0, publishSkipped = 0;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout
                    && (entry.owner == Guid.Empty || peer.participantId == entry.owner))
                {
                    SendWorldPacket(packet, peer.handle);
                    publishPeers++;
                }
                else if (masteryPublish) publishSkipped++;
            if (masteryPublish)
                LogBoth("V3B-PUB netId=" + entry.netId + " id=" + entry.pickupObjectId + " owner=" + entry.owner
                    + " sent=" + publishPeers + " skipped=" + publishSkipped + " peers=" + peers.Count);
        }

        private void ShowPublishedPickup(NetPickup entry)
        {
            entry.owner = Guid.Empty;
            entry.pendingShare = false;
            publishedPickupIds.Add(entry.netId);
            if (entry.pedestalVariant != 0) { EnsurePedestalView(entry); return; }
            if (entry.pickup == null) return;
            GameObject root = entry.debris != null ? entry.debris.gameObject : entry.pickup.gameObject;
            root.SetActive(true);
            AlignSharedPickup(entry);
            IPlayerInteractable interactable = entry.pickup as IPlayerInteractable;
            if (interactable != null && !RoomHandler.unassignedInteractableObjects.Contains(interactable))
            {
                RoomHandler room = entry.position.GetAbsoluteRoom();
                if (room != null && !room.IsRegistered(interactable)) room.RegisterInteractable(interactable);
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

        // 用户 2026-09-21：共享提示**不再浮在物品上方**，改成贴在掉落物信息卡**下方的第二个方框**
        //（两个方框上下排列）——绘制在 `src/EtgMultiplayerDropInfoPanel.cs` 的 `DropInfoShareHintText()` 那一支。
        // 这里保留空实现（调用点不动），避免"两处都画"或"谁都没画"。
        private void DrawPickupSharingHint()
        {
        }
    }
}
