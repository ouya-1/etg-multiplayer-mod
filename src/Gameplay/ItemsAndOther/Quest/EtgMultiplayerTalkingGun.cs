using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgTalkingGunState = TalkingGunWire.StateMessage;
        private static readonly FieldInfo talkingGunBoxesField = AccessTools.Field(typeof(TextBoxManager), "extantTextBoxMap");
        private static TalkingGunModifier talkingGunSpeaker;

        private sealed class TalkingGunSource
        {
            internal TalkingGunModifier Modifier;
            internal GameObject Box;
            internal uint Instance;
            internal string Text;
            internal Vector3 BoxOffset;
        }

        private sealed class TalkingGunView
        {
            internal uint Binding;
            internal TalkingGunWire.Frame Frame;
            internal readonly TalkingGunVisual Visual = new TalkingGunVisual();
        }

        private sealed class TalkingGunTailState
        {
            internal readonly Dictionary<Gun, TalkingGunSource> talkingGunSources = new Dictionary<Gun, TalkingGunSource>();
            internal readonly TalkingGunView[,] talkingGunViews = new TalkingGunView[MaxPeers + 1, 2];
            internal readonly TalkingGunWire.Frame[] talkingGunLastSent = new TalkingGunWire.Frame[2];
            internal readonly float[] talkingGunNextSample = new float[2];
            internal readonly bool[] talkingGunSent = new bool[2];
            internal uint talkingGunInstance, talkingGunSequence;
        }

        private readonly TalkingGunTailState talkingGunTailState = new TalkingGunTailState();

        private void InstallTalkingGunHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TalkingGunModifier), "DoAmbientTalk"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TalkingGunAmbientPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TalkingGunAmbientFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(TextBoxManager), "ShowTextBox"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TalkingGunTextPostfix"));
            foreach (string method in new[] { "OnDisable", "HandleDropped", "OnDestroy" })
                harmony.Patch(AccessTools.Method(typeof(TalkingGunModifier), method),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TalkingGunStoppedPostfix"));
        }

        public static void TalkingGunAmbientPrefix(TalkingGunModifier __instance)
        { talkingGunSpeaker = __instance; }

        public static Exception TalkingGunAmbientFinalizer(Exception __exception)
        {
            talkingGunSpeaker = null;
            return __exception;
        }

        public static void TalkingGunTextPostfix(Vector3 worldPosition, Transform parent, string text)
        {
            EtgMultiplayerPlugin plugin = Instance;
            TalkingGunModifier modifier = talkingGunSpeaker;
            if (plugin == null || !plugin.sessionStarted || modifier == null || parent != modifier.talkPoint
                || !plugin.LocalVitalsReady()) return;
            Gun gun = modifier.GetComponent<Gun>();
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            if (gun.PickupObjectId != TalkingGunWire.GunId || gun.CurrentOwner != owner
                || (owner.CurrentGun != gun && owner.CurrentSecondaryGun != gun) || !TextBoxManager.HasTextBox(parent)) return;
            GameObject box = ((Dictionary<Transform, GameObject>)talkingGunBoxesField.GetValue(null))[parent];
            plugin.talkingGunTailState.talkingGunSources[gun] = new TalkingGunSource { Modifier = modifier, Box = box,
                Instance = ++plugin.talkingGunTailState.talkingGunInstance, Text = text, BoxOffset = parent.InverseTransformPoint(worldPosition) };
        }

        public static void TalkingGunStoppedPostfix(TalkingGunModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.talkingGunTailState.talkingGunSources.Remove(__instance.GetComponent<Gun>());
        }

        private void SampleTalkingGunHand(PlayerController owner, int hand)
        {
            Gun gun = owner == null ? null : (hand == 0 ? owner.CurrentGun : owner.CurrentSecondaryGun);
            TalkingGunWire.Frame frame = new TalkingGunWire.Frame { Slot = IsClient ? mySlot : (byte)0,
                Flags = hand == 0 ? (byte)0 : TalkingGunWire.Secondary, EquipmentRevision = weaponsState.localEquipmentRevision };
            TalkingGunSource source;
            if (gun != null && talkingGunTailState.talkingGunSources.TryGetValue(gun, out source) && source.Box != null
                && source.Modifier.talkPoint.gameObject.activeInHierarchy)
            {
                frame.Flags |= TalkingGunWire.Present;
                if (TextBoxManager.HasTextBox(source.Modifier.talkPoint)) frame.Flags |= TalkingGunWire.Registered;
                frame.Instance = source.Instance; frame.Text = source.Text; frame.BoxOffset = source.BoxOffset;
                frame.Position = gun.transform.InverseTransformPoint(source.Modifier.talkPoint.position);
            }
            if (!talkingGunTailState.talkingGunSent[hand] && (frame.Flags & TalkingGunWire.Present) == 0) return;
            TalkingGunWire.Frame previous = talkingGunTailState.talkingGunLastSent[hand];
            if (talkingGunTailState.talkingGunSent[hand] && previous.Flags == frame.Flags && previous.Instance == frame.Instance
                && previous.EquipmentRevision == frame.EquipmentRevision && Time.unscaledTime < talkingGunTailState.talkingGunNextSample[hand]) return;
            frame.Sequence = ++talkingGunTailState.talkingGunSequence;
            byte[] packet = TalkingGunWire.Encode(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
            talkingGunTailState.talkingGunLastSent[hand] = frame; talkingGunTailState.talkingGunSent[hand] = true;
            talkingGunTailState.talkingGunNextSample[hand] = Time.unscaledTime + ((frame.Flags & TalkingGunWire.Present) != 0
                ? ProjectileSnapshotInterval : GameplayHeartbeatInterval);
        }

        private void TickTalkingGun()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            {
                ClearTalkingGun();
                return;
            }
            PlayerController owner = LocalVitalsReady() ? GameManager.Instance.PrimaryPlayer : null;
            for (int hand = 0; hand < 2; hand++) SampleTalkingGunHand(owner, hand);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                for (int hand = 0; hand < 2; hand++)
                {
                    TalkingGunView view = talkingGunTailState.talkingGunViews[slot, hand];
                    if (view == null) continue;
                    Peer peer = PlayerShotPeer(slot);
                    if (peer == null || peer.originBinding != view.Binding || peer.floor != (IsClient ? myFloor : hostFloorCounter))
                    {
                        ClearTalkingGunSlot(slot);
                        break;
                    }
                    Transform anchor;
                    bool visible;
                    if ((view.Frame.Flags & TalkingGunWire.Present) == 0)
                    {
                        view.Visual.Clear();
                        continue;
                    }
                    bool ready = TryResolveRemoteGunEffectAnchor(slot, hand != 0, TalkingGunWire.GunId,
                        view.Frame.EquipmentRevision, out anchor, out visible);
                    view.Visual.Apply(view.Frame, anchor, ready);
                }
            }
        }

        private bool ReceiveTalkingGun(byte[] packet)
        {
            TalkingGunWire.Frame frame = TalkingGunWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            int hand = (frame.Flags & TalkingGunWire.Secondary) == 0 ? 0 : 1;
            TalkingGunView view = talkingGunTailState.talkingGunViews[frame.Slot, hand];
            if (view == null || view.Binding != currentEnvelopeBinding)
            {
                if (view != null) view.Visual.Clear();
                view = talkingGunTailState.talkingGunViews[frame.Slot, hand] = new TalkingGunView { Binding = currentEnvelopeBinding };
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            view.Frame = frame;
            if ((frame.Flags & TalkingGunWire.Present) == 0) view.Visual.Clear();
            return true;
        }

        private void HandleTalkingGunUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding
                || !ReceiveTalkingGun(packet)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private void ClearTalkingGunSlot(int slot)
        {
            for (int hand = 0; hand < 2; hand++)
            {
                TalkingGunView view = talkingGunTailState.talkingGunViews[slot, hand];
                if (view != null) view.Visual.Clear();
                talkingGunTailState.talkingGunViews[slot, hand] = null;
            }
        }

        private void ClearTalkingGun()
        {
            for (int slot = 0; slot <= MaxPeers; slot++) ClearTalkingGunSlot(slot);
            talkingGunTailState.talkingGunSources.Clear();
            Array.Clear(talkingGunTailState.talkingGunSent, 0, talkingGunTailState.talkingGunSent.Length);
            Array.Clear(talkingGunTailState.talkingGunNextSample, 0, talkingGunTailState.talkingGunNextSample.Length);
        }
    }
}
