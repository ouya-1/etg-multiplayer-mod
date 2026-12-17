using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo battleStandardRootField = AccessTools.Field(typeof(BattleStandardItem), "m_instanceOverhead");
        private static readonly FieldInfo battleStandardSpriteField = AccessTools.Field(typeof(BattleStandardItem), "m_instanceOverheadSprite");
        private const byte MsgPlayerBattleStandardState = PlayerBattleStandardWire.Message;
        private const float PlayerBattleStandardLeaseSeconds = 0.75f;

        private sealed class BattleStandardState
        {
            internal uint battleStandardSequence;
            internal float battleStandardNextSample;
            internal bool battleStandardWasPresent, battleStandardSent;
            internal int battleStandardAbsentRepeats;
            internal tk2dSprite battleStandardTemplate;
            internal readonly BattleStandardView[] battleStandardViews = new BattleStandardView[MaxPeers + 1];
        }

        private readonly BattleStandardState battleStandardState = new BattleStandardState();

        private sealed class BattleStandardView
        {
            internal uint Binding;
            internal float At;
            internal PlayerBattleStandardWire.Frame Frame;
            internal readonly PlayerBattleStandardVisual Visual = new PlayerBattleStandardVisual();
        }

        private void InstallPlayerBattleStandardHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "LateUpdate"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerBattleStandardLateUpdatePostfix"));
        }

        public static void PlayerBattleStandardLateUpdatePostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance != GameManager.Instance.PrimaryPlayer
                || plugin.ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel) return;
            BattleStandardItem held = plugin.LocalVitalsReady() ? FindHeldBattleStandard(__instance) : null;
            if (held == null && !plugin.battleStandardState.battleStandardSent) return;
            float now = Time.unscaledTime;
            if ((held != null) == plugin.battleStandardState.battleStandardWasPresent && now < plugin.battleStandardState.battleStandardNextSample) return;
            PlayerBattleStandardWire.Frame frame = held != null
                ? CapturePlayerBattleStandard(__instance, held) : new PlayerBattleStandardWire.Frame();
            bool present = (frame.Flags & PlayerBattleStandardWire.Present) != 0;
            if (!present && !plugin.battleStandardState.battleStandardSent) return;
            if (present == plugin.battleStandardState.battleStandardWasPresent && now < plugin.battleStandardState.battleStandardNextSample) return;
            bool wasPresent = plugin.battleStandardState.battleStandardWasPresent;
            plugin.battleStandardState.battleStandardWasPresent = present;
            if (present)
            {
                plugin.battleStandardState.battleStandardSent = true;
                plugin.battleStandardState.battleStandardAbsentRepeats = 0;
                plugin.battleStandardState.battleStandardNextSample = now + ProjectileSnapshotInterval;
            }
            else
            {
                if (wasPresent || plugin.battleStandardState.battleStandardAbsentRepeats <= 0)
                    plugin.battleStandardState.battleStandardAbsentRepeats = 3;
                plugin.battleStandardState.battleStandardAbsentRepeats--;
                plugin.battleStandardState.battleStandardSent = plugin.battleStandardState.battleStandardAbsentRepeats > 0;
                plugin.battleStandardState.battleStandardNextSample = now + GameplayHeartbeatInterval;
            }
            frame.Slot = plugin.IsClient ? plugin.mySlot : (byte)0;
            frame.Sequence = ++plugin.battleStandardState.battleStandardSequence;
            frame.SourceTick = unchecked((uint)Environment.TickCount);
            byte[] packet = PlayerBattleStandardWire.Encode(frame, ProtocolRevision);
            if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer); else plugin.BroadcastWorldPacket(packet);
        }

        private static BattleStandardItem FindHeldBattleStandard(PlayerController owner)
        {
            if (owner == null || owner.passiveItems == null) return null;
            for (int i = 0; i < owner.passiveItems.Count; i++)
            {
                BattleStandardItem item = owner.passiveItems[i] as BattleStandardItem;
                if (item != null && item.PickupObjectId == PlayerBattleStandardWire.ItemId) return item;
            }
            return null;
        }

        private static PlayerBattleStandardWire.Frame CapturePlayerBattleStandard(PlayerController owner, BattleStandardItem item)
        {
            if (item != null)
            {
                GameObject root = (GameObject)battleStandardRootField.GetValue(item);
                tk2dSprite sprite = (tk2dSprite)battleStandardSpriteField.GetValue(item);
                if (root == null || sprite == null) return new PlayerBattleStandardWire.Frame();
                Transform parent = root.transform.parent;
                Vector3 scale = sprite.transform.lossyScale, parentScale = parent == null ? Vector3.one : parent.lossyScale;
                Vector3 bodyDelta = sprite.transform.position - owner.sprite.transform.position;
                return new PlayerBattleStandardWire.Frame {
                    Instance = unchecked((uint)root.GetInstanceID()),
                    Flags = (byte)(PlayerBattleStandardWire.Present
                        | (sprite.gameObject.activeInHierarchy && sprite.renderer.enabled ? PlayerBattleStandardWire.Visible : 0)
                        | (sprite.FlipX ? PlayerBattleStandardWire.FlipX : 0) | (sprite.FlipY ? PlayerBattleStandardWire.FlipY : 0)
                        | (sprite.IsPerpendicular ? PlayerBattleStandardWire.Perpendicular : 0) | (parent != null ? PlayerBattleStandardWire.Attached : 0)),
                    Sprite = (ushort)sprite.spriteId,
                    Position = parent == null ? sprite.transform.position : parent.InverseTransformPoint(sprite.transform.position),
                    Euler = (parent == null ? sprite.transform.rotation : Quaternion.Inverse(parent.rotation) * sprite.transform.rotation).eulerAngles,
                    Scale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z),
                    SpriteScale = sprite.scale, Height = sprite.HeightOffGround, Color = sprite.color,
                    Depth = bodyDelta.z + (owner.sprite.IsPerpendicular ? bodyDelta.y : -bodyDelta.y),
                    Layer = (byte)sprite.gameObject.layer, SortingLayer = sprite.renderer.sortingLayerID,
                    SortingOrder = sprite.renderer.sortingOrder
                };
            }
            return new PlayerBattleStandardWire.Frame();
        }

        private void HandlePlayerBattleStandardUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding
                || !ReceivePlayerBattleStandard(packet)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool ReceivePlayerBattleStandard(byte[] packet)
        {
            PlayerBattleStandardWire.Frame frame = PlayerBattleStandardWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            BattleStandardView view = battleStandardState.battleStandardViews[frame.Slot];
            if (view == null || view.Binding != currentEnvelopeBinding)
            {
                ClearPlayerBattleStandardSlot(frame.Slot);
                view = battleStandardState.battleStandardViews[frame.Slot] = new BattleStandardView { Binding = currentEnvelopeBinding };
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            view.Frame = frame;
            view.At = Time.unscaledTime;
            if ((frame.Flags & PlayerBattleStandardWire.Present) == 0) view.Visual.Clear();
            return true;
        }

        private void TickPlayerBattleStandard()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            {
                ClearPlayerBattleStandard();
                return;
            }
            for (int slot = 0; slot < battleStandardState.battleStandardViews.Length; slot++)
            {
                BattleStandardView view = battleStandardState.battleStandardViews[slot];
                if (view == null) continue;
                Peer owner = PlayerShotPeer(slot);
                GameObject ghost;
                if (owner == null || owner.originBinding != view.Binding || owner.floor != (IsClient ? myFloor : hostFloorCounter))
                {
                    ClearPlayerBattleStandardSlot(slot);
                    continue;
                }
                if ((view.Frame.Flags & PlayerBattleStandardWire.Present) == 0) continue;
                if (Time.unscaledTime - view.At >= PlayerBattleStandardLeaseSeconds)
                {
                    view.Frame.Flags = 0; // Keep the binding and sequence against late duplicates.
                    view.Visual.Clear();
                    continue;
                }
                if (!ghosts.TryGetValue(slot, out ghost) || ghost == null) { view.Visual.Clear(); continue; }
                tk2dBaseSprite body = BodySpriteFor(slot, ghost);
                if (body == null) { view.Visual.Clear(); continue; }
                if (battleStandardState.battleStandardTemplate == null)
                {
                    BattleStandardItem item = PickupObjectDatabase.GetById(PlayerBattleStandardWire.ItemId) as BattleStandardItem;
                    battleStandardState.battleStandardTemplate = item.OverheadVFXSprite.GetComponentInChildren<tk2dSprite>();
                }
                view.Visual.Apply(view.Frame, body, battleStandardState.battleStandardTemplate);
            }
        }

        private void ClearPlayerBattleStandardSlot(int slot)
        {
            BattleStandardView view = battleStandardState.battleStandardViews[slot];
            if (view != null) view.Visual.Clear();
            battleStandardState.battleStandardViews[slot] = null;
        }

        private void ClearPlayerBattleStandard()
        {
            for (int slot = 0; slot < battleStandardState.battleStandardViews.Length; slot++) ClearPlayerBattleStandardSlot(slot);
            battleStandardState.battleStandardNextSample = 0f;
            battleStandardState.battleStandardWasPresent = false; battleStandardState.battleStandardSent = false;
            battleStandardState.battleStandardAbsentRepeats = 0;
        }
    }
}
