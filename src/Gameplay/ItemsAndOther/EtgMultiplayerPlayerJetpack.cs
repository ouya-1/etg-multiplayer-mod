using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo jetpackInstanceField = AccessTools.Field(typeof(JetpackItem), "instanceJetpack");
        private const byte MsgPlayerJetpackState = PlayerJetpackWire.Message;
        private const float PlayerJetpackLeaseSeconds = 0.75f;
        private uint jetpackSequence, jetpackLastInstance;
        private float jetpackNextSample;
        private bool jetpackSent;
        private int jetpackAbsentRepeats;
        private GameObject jetpackSourceRoot, jetpackTemplate;
        private tk2dSprite[] jetpackSourceSprites;
        private tk2dSpriteAnimator[] jetpackSourceAnimators;

        private sealed class JetpackView
        {
            internal uint Binding;
            internal float At;
            internal PlayerJetpackWire.Frame Frame;
            internal readonly PlayerJetpackVisual Visual = new PlayerJetpackVisual();
        }

        private readonly JetpackView[] jetpackViews = new JetpackView[MaxPeers + 1];

        private void InstallPlayerJetpackHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(JetpackItem), "DoActiveEffect"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerJetpackStoppedPostfix"));
            StartCoroutine(CapturePlayerJetpackFrames());
        }

        private IEnumerator CapturePlayerJetpackFrames()
        {
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                if (sessionStarted && !ClientRecoveryBlocked && GameManager.HasInstance && GameManager.Instance != null
                    && !GameManager.Instance.IsLoadingLevel)
                    SamplePlayerJetpack(LocalVitalsReady() ? GameManager.Instance.PrimaryPlayer : null);
            }
        }

        public static void PlayerJetpackStoppedPostfix(JetpackItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance.PickupObjectId == PlayerJetpackWire.ItemId
                && GameManager.HasInstance && GameManager.Instance != null
                && user == GameManager.Instance.PrimaryPlayer && plugin.LocalVitalsReady()) plugin.SamplePlayerJetpack(user);
        }

        private void SamplePlayerJetpack(PlayerController owner)
        {
            JetpackItem activeJetpack = owner != null ? FindActiveJetpack(owner) : null;
            if (activeJetpack == null && !jetpackSent) return;
            float now = Time.unscaledTime;
            if ((activeJetpack != null) == (jetpackLastInstance != 0) && now < jetpackNextSample) return;
            PlayerJetpackWire.Frame frame = activeJetpack != null
                ? CapturePlayerJetpack(owner, activeJetpack) : new PlayerJetpackWire.Frame();
            if (frame.Instance == 0 && !jetpackSent) return;
            if (frame.Instance == jetpackLastInstance && now < jetpackNextSample) return;
            bool wasPresent = jetpackLastInstance != 0;
            jetpackLastInstance = frame.Instance;
            if (frame.Instance != 0)
            {
                jetpackSent = true;
                jetpackAbsentRepeats = 0;
                jetpackNextSample = now + ProjectileSnapshotInterval;
            }
            else
            {
                if (wasPresent || jetpackAbsentRepeats <= 0)
                    jetpackAbsentRepeats = 3;
                jetpackAbsentRepeats--;
                jetpackSent = jetpackAbsentRepeats > 0;
                jetpackNextSample = now + GameplayHeartbeatInterval;
            }
            frame.Slot = IsClient ? mySlot : (byte)0;
            frame.Sequence = ++jetpackSequence;
            frame.SourceTick = unchecked((uint)Environment.TickCount);
            byte[] packet = PlayerJetpackWire.Encode(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
        }

        private static JetpackItem FindActiveJetpack(PlayerController owner)
        {
            if (owner == null || owner.activeItems == null) return null;
            for (int i = 0; i < owner.activeItems.Count; i++)
            {
                JetpackItem item = owner.activeItems[i] as JetpackItem;
                if (item != null && item.PickupObjectId == PlayerJetpackWire.ItemId && item.IsCurrentlyActive)
                    return item;
            }
            return null;
        }

        private PlayerJetpackWire.Frame CapturePlayerJetpack(PlayerController owner, JetpackItem item)
        {
            GameObject root = item != null ? (GameObject)jetpackInstanceField.GetValue(item) : null;
            if (root == null)
            {
                jetpackSourceRoot = null;
                jetpackSourceSprites = null;
                jetpackSourceAnimators = null;
                return new PlayerJetpackWire.Frame();
            }
            if (jetpackSourceRoot != root)
            {
                jetpackSourceRoot = root;
                jetpackSourceSprites = new[] { root.GetComponent<tk2dSprite>(),
                    root.transform.Find("exhaust").GetComponent<tk2dSprite>(), root.transform.Find("floor").GetComponent<tk2dSprite>() };
                jetpackSourceAnimators = new tk2dSpriteAnimator[3];
                for (int index = 0; index < 3; index++) jetpackSourceAnimators[index] = jetpackSourceSprites[index].GetComponent<tk2dSpriteAnimator>();
            }
            return new PlayerJetpackWire.Frame {
                Instance = unchecked((uint)root.GetInstanceID()),
                Flags = (byte)(PlayerJetpackWire.Present | (root.transform.parent != null ? PlayerJetpackWire.Attached : 0)),
                Root = CaptureJetpackPart(jetpackSourceSprites[0], jetpackSourceAnimators[0], owner.sprite,
                    root.transform.parent),
                Exhaust = CaptureJetpackPart(jetpackSourceSprites[1], jetpackSourceAnimators[1], owner.sprite,
                    root.transform),
                Floor = CaptureJetpackPart(jetpackSourceSprites[2], jetpackSourceAnimators[2], owner.sprite,
                    root.transform)
            };
        }

        private static PlayerJetpackWire.Part CaptureJetpackPart(tk2dSprite sprite, tk2dSpriteAnimator animator,
            tk2dBaseSprite body, Transform reference)
        {
            Vector3 delta = sprite.transform.position - body.transform.position;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            Vector3 position = reference == null ? sprite.transform.position : reference.InverseTransformPoint(sprite.transform.position);
            Vector3 euler = (reference == null ? sprite.transform.rotation : Quaternion.Inverse(reference.rotation) * sprite.transform.rotation).eulerAngles;
            return new PlayerJetpackWire.Part {
                Sprite = (ushort)sprite.spriteId,
                Clip = clip == null ? (short)-1 : (short)Array.IndexOf(animator.Library.clips, clip),
                Frame = clip == null ? (short)-1 : (short)animator.CurrentFrame,
                Layer = (byte)sprite.gameObject.layer,
                Flags = (byte)((sprite.gameObject.activeInHierarchy && sprite.renderer.enabled ? PlayerJetpackWire.Visible : 0)
                    | (sprite.FlipX ? PlayerJetpackWire.FlipX : 0) | (sprite.FlipY ? PlayerJetpackWire.FlipY : 0)
                    | (sprite.IsPerpendicular ? PlayerJetpackWire.Perpendicular : 0)),
                SortingLayer = sprite.renderer.sortingLayerID, SortingOrder = sprite.renderer.sortingOrder,
                Position = position, Euler = euler, Scale = sprite.transform.localScale,
                SpriteScale = sprite.scale, Height = sprite.HeightOffGround, Color = sprite.color,
                Depth = delta.z + (body.IsPerpendicular ? delta.y : -delta.y)
            };
        }

        private void HandlePlayerJetpackUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding
                || !ReceivePlayerJetpack(packet)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool ReceivePlayerJetpack(byte[] packet)
        {
            PlayerJetpackWire.Frame frame = PlayerJetpackWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            JetpackView view = jetpackViews[frame.Slot];
            if (view == null || view.Binding != currentEnvelopeBinding)
            {
                ClearPlayerJetpackSlot(frame.Slot);
                view = jetpackViews[frame.Slot] = new JetpackView { Binding = currentEnvelopeBinding };
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            view.Frame = frame;
            view.At = Time.unscaledTime;
            if ((frame.Flags & PlayerJetpackWire.Present) == 0) view.Visual.Clear();
            return true;
        }

        private void TickPlayerJetpack()
        {
            if (!sessionStarted || ClientRecoveryBlocked || GameManager.Instance.IsLoadingLevel)
            {
                ClearPlayerJetpack();
                return;
            }
            for (int slot = 0; slot < jetpackViews.Length; slot++)
            {
                JetpackView view = jetpackViews[slot];
                if (view == null) continue;
                Peer owner = PlayerShotPeer(slot);
                GameObject ghost;
                if (owner == null || owner.originBinding != view.Binding || owner.floor != (IsClient ? myFloor : hostFloorCounter))
                {
                    ClearPlayerJetpackSlot(slot);
                    continue;
                }
                if ((view.Frame.Flags & PlayerJetpackWire.Present) == 0) continue;
                if (Time.unscaledTime - view.At >= PlayerJetpackLeaseSeconds)
                {
                    view.Frame.Flags = 0; // Keep the binding and sequence against late duplicates.
                    view.Visual.Clear();
                    continue;
                }
                if (!ghosts.TryGetValue(slot, out ghost) || ghost == null) { view.Visual.Clear(); continue; }
                tk2dBaseSprite body = BodySpriteFor(slot, ghost);
                if (body == null) { view.Visual.Clear(); continue; }
                if (jetpackTemplate == null)
                    jetpackTemplate = ((JetpackItem)PickupObjectDatabase.GetById(PlayerJetpackWire.ItemId)).prefabToAttachToPlayer;
                view.Visual.Apply(view.Frame, body, jetpackTemplate);
            }
        }

        private void ClearPlayerJetpackSlot(int slot)
        {
            JetpackView view = jetpackViews[slot];
            if (view != null) view.Visual.Clear();
            jetpackViews[slot] = null;
        }

        private void ClearPlayerJetpack()
        {
            for (int slot = 0; slot < jetpackViews.Length; slot++) ClearPlayerJetpackSlot(slot);
            jetpackSourceRoot = null; jetpackSourceSprites = null; jetpackSourceAnimators = null;
            jetpackNextSample = 0f; jetpackLastInstance = 0; jetpackSent = false;
            jetpackAbsentRepeats = 0;
        }
    }
}
