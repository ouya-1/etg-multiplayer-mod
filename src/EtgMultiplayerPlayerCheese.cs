using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float PlayerCheeseLeaseSeconds = 0.75f;
        private sealed class CheeseView
        {
            internal Peer Owner;
            internal uint Binding, Epoch;
            internal Guid Session;
            internal int Floor;
            internal float At;
            internal PlayerCheeseWire.Frame Frame;
            internal tk2dSprite Sprite;
            internal GameObject Ghost;
        }

        private readonly CheeseView[] cheeseViews = new CheeseView[MaxPeers + 1];
        private PlayerController cheeseOwner;
        private GameObject cheeseSource;
        private tk2dSprite cheeseSourceSprite;
        private tk2dSpriteAnimator cheeseSourceAnimator;
        private uint cheeseInstance, cheeseSequence;
        private float cheeseNextSample, cheeseEndUntil;
        private tk2dSpriteAnimator cheeseTemplate;

        private void InstallPlayerCheeseHooks(Harmony harmony)
        {
            MethodInfo duration = AccessTools.Method(typeof(CheeseWheelItem), "HandleDuration");
            harmony.Patch(AccessTools.EnumeratorMoveNext(duration),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerCheeseDurationTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PlayerCheeseDurationTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo spawn = AccessTools.Method(typeof(GameActor), "PlayEffectOnActor",
                new[] { typeof(GameObject), typeof(Vector3), typeof(bool), typeof(bool), typeof(bool) });
            MethodInfo despawn = AccessTools.Method(typeof(SpawnManager), "Despawn", new[] { typeof(GameObject) });
            MethodInfo capture = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpawnPlayerCheeseSource");
            MethodInfo retire = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DespawnPlayerCheeseSource");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(spawn) || instruction.Calls(despawn))
                {
                    instruction.operand = instruction.Calls(spawn) ? capture : retire;
                    instruction.opcode = OpCodes.Call;
                }
                yield return instruction;
            }
        }

        public static GameObject SpawnPlayerCheeseSource(GameActor owner, GameObject prefab, Vector3 offset,
            bool attached, bool alreadyMiddleCenter, bool useHitbox)
        {
            GameObject source = owner.PlayEffectOnActor(prefab, offset, attached, alreadyMiddleCenter, useHitbox);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && source != null && owner == GameManager.Instance.PrimaryPlayer)
            {
                plugin.cheeseOwner = (PlayerController)owner;
                plugin.cheeseSource = source;
                plugin.cheeseSourceSprite = source.GetComponent<tk2dSprite>();
                plugin.cheeseSourceAnimator = source.GetComponent<tk2dSpriteAnimator>();
                if (++plugin.cheeseInstance == 0) ++plugin.cheeseInstance;
                plugin.cheeseNextSample = 0f;
                plugin.cheeseEndUntil = 0f;
            }
            return source;
        }

        public static bool DespawnPlayerCheeseSource(GameObject source)
        {
            bool pooled = SpawnManager.Despawn(source);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && ReferenceEquals(plugin.cheeseSource, source)) plugin.EndPlayerCheeseSource();
            return pooled;
        }

        private void EndPlayerCheeseSource()
        {
            cheeseSource = null;
            cheeseOwner = null;
            cheeseSourceSprite = null;
            cheeseSourceAnimator = null;
            cheeseEndUntil = Time.unscaledTime + PlayerCheeseLeaseSeconds;
            cheeseNextSample = 0f;
        }

        private void TickPlayerCheese()
        {
            float now = Time.unscaledTime;
            if (!ReferenceEquals(cheeseSource, null) && (cheeseSource == null || cheeseOwner == null))
                EndPlayerCheeseSource();
            if (sessionStarted && !ClientRecoveryBlocked)
            {
                for (int slot = 0; slot < cheeseViews.Length; slot++)
                {
                    CheeseView view = cheeseViews[slot];
                    if (view == null || view.Frame.Instance == 0) continue;
                    if (now - view.At >= PlayerCheeseLeaseSeconds
                        || view.Session != wireSessionId || view.Epoch != sessionEpoch
                        || view.Floor != (IsClient ? myFloor : hostFloorCounter)
                        || !ReferenceEquals(view.Owner, PlayerShotPeer(slot)) || view.Owner.originBinding != view.Binding)
                    {
                        RetirePlayerCheeseGhost(slot);
                        continue;
                    }
                    ApplyPlayerCheese(view);
                }
            }
            else ClearPlayerCheeseGhosts();

            if ((cheeseSource == null && now >= cheeseEndUntil) || now < cheeseNextSample || !LocalVitalsReady()) return;
            if (cheeseSource != null && cheeseOwner != GameManager.Instance.PrimaryPlayer) EndPlayerCheeseSource();
            cheeseNextSample = now + ProjectileSnapshotInterval;
            if (++cheeseSequence == 0) ++cheeseSequence;
            PlayerCheeseWire.Frame frame = new PlayerCheeseWire.Frame {
                Slot = IsClient ? mySlot : (byte)0, Sequence = cheeseSequence,
                SourceTick = unchecked((uint)Environment.TickCount)
            };
            if (cheeseSource != null)
            {
                tk2dSprite sprite = cheeseSourceSprite;
                tk2dSpriteCollectionData collection = sprite.Collection.inst;
                tk2dSpriteAnimator animator = cheeseSourceAnimator;
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                Transform transform = cheeseSource.transform;
                Vector3 position = transform.localPosition, scale = transform.localScale, spriteScale = sprite.scale;
                Renderer renderer = sprite.renderer;
                Color32 color = sprite.color;
                frame.Instance = cheeseInstance;
                frame.Clip = clip == null ? PlayerCheeseWire.NoClip : (ushort)animator.GetClipIdByName(clip.name);
                frame.AnimationFrame = clip == null ? (ushort)0 : (ushort)Mathf.Min(animator.CurrentFrame, clip.frames.Length - 1);
                frame.Sprite = (ushort)sprite.spriteId;
                frame.Flags = (byte)((renderer.enabled && cheeseSource.activeInHierarchy ? PlayerCheeseWire.Visible : 0)
                    | (sprite.FlipX ? PlayerCheeseWire.FlipX : 0) | (sprite.FlipY ? PlayerCheeseWire.FlipY : 0)
                    | (sprite.IsPerpendicular ? PlayerCheeseWire.Perpendicular : 0));
                frame.Color = (uint)(color.r | color.g << 8 | color.b << 16 | color.a << 24);
                frame.Layer = (byte)cheeseSource.layer;
                frame.SortingLayer = renderer.sortingLayerID;
                frame.SortingOrder = renderer.sortingOrder;
                frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                frame.Rotation = transform.localEulerAngles.z;
                frame.ScaleX = scale.x; frame.ScaleY = scale.y; frame.ScaleZ = scale.z;
                frame.Height = sprite.HeightOffGround;
                frame.SpriteScaleX = spriteScale.x; frame.SpriteScaleY = spriteScale.y; frame.SpriteScaleZ = spriteScale.z;
                frame.Material = (ushort)Array.IndexOf(collection.materialInsts, renderer.sharedMaterial);
            }
            byte[] packet = PlayerCheeseWire.Encode(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
        }

        private void HandlePlayerCheeseUplink(byte[] packet, Peer connection)
        {
            PlayerCheeseWire.Frame frame = PlayerCheeseWire.ReadValidated(packet);
            if (frame.Slot != connection.assignedSlot || !AcceptPlayerCheese(frame)) return;
            byte[] wrapped = WrapPoseForOrigin(packet, (ushort)hostFloorCounter, connection.originBinding);
            foreach (Peer recipient in peers.Values)
                if (recipient != connection && recipient.assignedSlot > 0) SendTo(wrapped, recipient.handle);
        }

        private bool AcceptPlayerCheese(PlayerCheeseWire.Frame frame)
        {
            if (frame.Slot == (IsClient ? mySlot : 0)) return false;
            Peer owner = PlayerShotPeer(frame.Slot);
            if (owner == null || owner.originBinding != currentEnvelopeBinding || currentEnvelopeBinding == 0) return false;
            int floor = IsClient ? myFloor : hostFloorCounter;
            CheeseView view = cheeseViews[frame.Slot];
            if (view == null || !ReferenceEquals(view.Owner, owner) || view.Binding != currentEnvelopeBinding
                || view.Session != wireSessionId || view.Epoch != sessionEpoch || view.Floor != floor)
            {
                RetirePlayerCheeseGhost(frame.Slot);
                view = new CheeseView { Owner = owner, Binding = currentEnvelopeBinding,
                    Session = wireSessionId, Epoch = sessionEpoch, Floor = floor };
                cheeseViews[frame.Slot] = view;
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            if (view.Frame.Instance != frame.Instance) RetirePlayerCheeseGhost(frame.Slot);
            view.Frame = frame;
            view.At = Time.unscaledTime;
            return true;
        }

        private void ApplyPlayerCheese(CheeseView view)
        {
            PlayerCheeseWire.Frame frame = view.Frame;
            GameObject ghost;
            if (!ghosts.TryGetValue(frame.Slot, out ghost) || ghost == null || view.Owner.floor != view.Floor) return;
            if (cheeseTemplate == null)
            {
                CheeseWheelItem item = PickupObjectDatabase.GetById(PlayerCheeseWire.ItemId) as CheeseWheelItem;
                if (item == null || item.TransformationVFX == null) return;
                cheeseTemplate = item.TransformationVFX.GetComponent<tk2dSpriteAnimator>();
                if (cheeseTemplate == null) return;
            }
            tk2dSpriteCollectionData collection = cheeseTemplate.Sprite.Collection.inst;
            if (frame.Clip != PlayerCheeseWire.NoClip)
            {
                tk2dSpriteAnimationClip[] clips = cheeseTemplate.Library.clips;
                if (frame.Clip >= clips.Length || frame.AnimationFrame >= clips[frame.Clip].frames.Length) return;
                collection = clips[frame.Clip].frames[frame.AnimationFrame].spriteCollection.inst;
            }
            if (frame.Sprite >= collection.spriteDefinitions.Length || frame.Material >= collection.materialInsts.Length) return;
            if (view.Ghost != ghost && view.Sprite != null) SpawnManager.Despawn(view.Sprite.gameObject);
            if (view.Sprite == null || view.Ghost != ghost)
            {
                GameObject visual = new GameObject("EtgmCheeseWheel_" + frame.Slot);
                visual.transform.SetParent(ghost.transform, false);
                view.Sprite = visual.AddComponent<tk2dSprite>();
                view.Sprite.SetSprite(collection, frame.Sprite);
                view.Sprite.ignoresTiltworldDepth = true;
                view.Ghost = ghost;
            }
            tk2dSprite sprite = view.Sprite;
            if (sprite.Collection != collection || sprite.spriteId != frame.Sprite) sprite.SetSprite(collection, frame.Sprite);
            sprite.transform.localPosition = new Vector3(frame.X, frame.Y, frame.Z);
            sprite.transform.localRotation = Quaternion.Euler(0f, 0f, frame.Rotation);
            sprite.transform.localScale = new Vector3(frame.ScaleX, frame.ScaleY, frame.ScaleZ);
            sprite.HeightOffGround = frame.Height;
            sprite.scale = new Vector3(frame.SpriteScaleX, frame.SpriteScaleY, frame.SpriteScaleZ);
            bool perpendicular = (frame.Flags & PlayerCheeseWire.Perpendicular) != 0;
            if (sprite.IsPerpendicular != perpendicular) sprite.IsPerpendicular = perpendicular;
            sprite.FlipX = (frame.Flags & PlayerCheeseWire.FlipX) != 0;
            sprite.FlipY = (frame.Flags & PlayerCheeseWire.FlipY) != 0;
            Color32 color = new Color32((byte)frame.Color, (byte)(frame.Color >> 8),
                (byte)(frame.Color >> 16), (byte)(frame.Color >> 24));
            if (sprite.color != (Color)color) sprite.color = color;
            sprite.gameObject.layer = frame.Layer;
            sprite.renderer.sortingLayerID = frame.SortingLayer;
            sprite.renderer.sortingOrder = frame.SortingOrder;
            sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
            sprite.renderer.sharedMaterial = collection.materialInsts[frame.Material];
            sprite.renderer.enabled = (frame.Flags & PlayerCheeseWire.Visible) != 0;
            sprite.ForceRotationRebuild();
        }

        private void RetirePlayerCheeseGhost(int slot)
        {
            if (slot < 0) return;
            CheeseView view = cheeseViews[slot];
            if (view == null) return;
            if (view.Sprite != null)
            {
                view.Sprite.renderer.enabled = false;
                SpawnManager.Despawn(view.Sprite.gameObject);
            }
            view.Sprite = null;
            view.Ghost = null;
            view.Frame.Instance = 0;
        }

        private void ClearPlayerCheeseGhosts()
        {
            for (int slot = 0; slot < cheeseViews.Length; slot++) RetirePlayerCheeseGhost(slot);
        }
    }
}
