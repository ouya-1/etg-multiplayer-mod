using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentChestPreview = 26;
        private static readonly FieldInfo OrbitalPreviewTarget = AccessTools.Field(typeof(PlayerOrbitalFollower), "m_lastPredictedChest");
        private static readonly FieldInfo CompanionPreviewTarget = AccessTools.Field(typeof(CompanionController), "m_lastPredictedChest");

        private sealed class ClientChestPreview
        {
            public Chest chest;
            public PlayerController owner;
            public uint binding;
            public uint txn;
            public byte[] request;
            public readonly List<PickupObject> contents = new List<PickupObject>();
        }

        private ClientChestPreview clientChestPreview;

        private static bool UsesPersonalChestLoot(Chest chest)
        {
            return !chest.IsMimic && !chest.IsGlitched && !IsNpcPersonalReward(chest)
                && FixedRatChestPiece(chest) == 0 && !GameStatsManager.Instance.IsRainbowRun;
        }

        // Both native followers only read the first entry. Never replace Chest.contents with
        // a personal item, or let a client-side draw populate it before the host replies.
        private static bool ChestPreviewPrefix(Chest __instance, PlayerController __0, ref List<PickupObject> __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || !UsesPersonalChestLoot(__instance)) return true;
            ClientChestPreview preview = plugin.clientChestPreview;
            if (preview != null && preview.chest == __instance && preview.owner == __0 && preview.binding == plugin.LocalOriginBinding()
                && (preview.contents.Count != 0 || plugin.environmentState.pendingEnvironmentRequests.ContainsKey(preview.txn)
                    || plugin.environmentState.pendingEnvironmentSends.Contains(preview.request)))
            {
                __result = preview.contents;
                return false;
            }

            preview = new ClientChestPreview { chest = __instance, owner = __0, binding = plugin.LocalOriginBinding() };
            __result = preview.contents;
            int id = EnvironmentId(EnvironmentChest, __instance);
            if (!plugin.ChestRequestConnectionReady || id <= 0) return false;
            preview.txn = plugin.ResolveEnvironmentTransaction();
            preview.request = plugin.BuildEnvironmentRequestPacket(id, EnvironmentChestPreview, 0f,
                __instance.transform.position, preview.txn);
            preview.request[24] = 0;
            plugin.clientChestPreview = preview;
            plugin.DispatchEnvironmentRequest(preview.request, id, preview.txn);
            return false;
        }

        private void HandleChestPreviewRequest(byte[] packet, Peer peer)
        {
            int id = BitConverter.ToInt32(packet, 8);
            uint txn = BitConverter.ToUInt32(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!sessionStarted || packet[5] != peer.assignedSlot || packet[24] != 0 || txn == 0 || id <= 0
                || currentEnvelopeBinding == 0 || currentEnvelopeBinding != peer.originBinding
                || !IsFinite(position.x) || !IsFinite(position.y)) return;

            int wireId = -1;
            Chest chest = FindChestCarrySource(id, position);
            Peer remote;
            if (chest != null && !chest.IsOpen && !chest.IsBroken && !chest.IsSealed && !IsChestCarrySourceTerminal(id)
                && remotePlayers.TryGetValue(peer.assignedSlot, out remote) && remote != null && remote.hasPos
                && ((Vector2)remote.netPos - (Vector2)chest.transform.position).sqrMagnitude <= 64f
                && UsesPersonalChestLoot(chest))
                wireId = PreviewChestItem(chest, id, peer.assignedSlot);

            byte[] reply = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(reply, 0, Magic);
            reply[4] = MsgEnvironmentAck;
            reply[5] = (byte)peer.assignedSlot;
            reply[6] = wireId < 0 ? EnvironmentAckUnknown : EnvironmentAckApplied;
            reply[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(reply, 8, txn);
            ProjectileWire.WriteUInt32(reply, 12, (uint)id);
            reply[25] = EnvironmentChestPreview;
            if (wireId >= 0) ProjectileWire.WriteUInt16(reply, 26, (ushort)wireId);
            ProjectileWire.WriteUInt32(reply, 28, peer.originBinding);
            SendWorldPacket(reply, peer.handle);
        }

        private int PreviewChestItem(Chest chest, int id, int slot)
        {
            PersonalLootTemplate preview;
            if (!previewedChests.TryGetValue(chest, out preview))
            {
                // Native prediction commits the base contents to this chest. Keep its own draw,
                // but don't advance the global random stream for a remote viewer or a retry.
                List<PickupObject> contents = chest.contents;
                if (contents == null || contents.Count == 0)
                {
                    UnityEngine.Random.State saved = UnityEngine.Random.state;
                    try { contents = chest.PredictContents(GameManager.Instance.PrimaryPlayer); }
                    finally { UnityEngine.Random.state = saved; }
                }
                if (contents == null || contents.Count == 0 || contents[0] == null) return -1;
                PickupState state = CapturePickupState(contents[0]);
                if (state == null) return -1;
                // The same half-cell can receive another chest later on this floor.
                preview = new PersonalLootTemplate { state = state,
                    token = "chest:" + hostFloorCounter + ":" + id + ":" + chest.GetInstanceID(),
                    rewardQualityOverride = ChestFinishedGunQualityOverride(chest, state.pickupId) };
                previewedChests.Add(chest, preview);
            }
            PickupState personal = ResolvePersonalRewardState(preview.state, slot, preview.token,
                recordSeen: false, qualityOverride: preview.rewardQualityOverride);
            return pickupWireMap.ToWirePickupId(personal.pickupId);
        }

        private void HandleChestPreviewAck(byte[] packet, uint txn)
        {
            ClientEnvironmentRequest pending;
            if (packet[5] != mySlot || BitConverter.ToUInt32(packet, 28) != LocalOriginBinding()
                || !environmentState.pendingEnvironmentRequests.TryGetValue(txn, out pending)
                || pending.packet[25] != EnvironmentChestPreview || pending.id != BitConverter.ToInt32(packet, 12)) return;
            environmentState.pendingEnvironmentRequests.Remove(txn);
            ClientChestPreview preview = clientChestPreview;
            if (preview == null || preview.txn != txn) return;
            clientChestPreview = null;
            if (packet[6] != EnvironmentAckApplied || preview.chest == null || preview.owner == null
                || preview.chest.IsOpen || preview.chest.IsBroken) return;
            int pickupId = pickupWireMap.FromWirePickupId(BitConverter.ToUInt16(packet, 26));
            if (pickupId < 0) return;
            PickupObject item = PickupObjectDatabase.GetById(pickupId);
            if (item == null) return;
            preview.contents.Add(item);
            clientChestPreview = preview;

            // Update only predicts on target change. Let the native owner render the icon on
            // its next Update if it is still looking at this chest when the reply arrives.
            foreach (PlayerOrbitalFollower follower in preview.owner.trailOrbitals)
                if (follower != null && (Chest)OrbitalPreviewTarget.GetValue(follower) == preview.chest)
                    OrbitalPreviewTarget.SetValue(follower, null);
            foreach (AIActor actor in preview.owner.companions)
            {
                CompanionController companion = actor == null ? null : actor.GetComponent<CompanionController>();
                if (companion != null && (Chest)CompanionPreviewTarget.GetValue(companion) == preview.chest)
                    CompanionPreviewTarget.SetValue(companion, null);
            }
        }
    }
}
