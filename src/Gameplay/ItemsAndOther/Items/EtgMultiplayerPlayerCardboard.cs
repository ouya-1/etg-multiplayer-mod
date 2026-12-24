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
        private const float PlayerCardboardLeaseSeconds = 0.75f;

        private sealed class CardboardSource
        {
            internal uint Instance;
            internal PlayerController Owner;
            internal GameObject Object;
            internal tk2dSprite Sprite;
            internal tk2dSpriteAnimator Animator;
        }

        private sealed class CardboardView
        {
            internal Peer Owner;
            internal uint Binding, Epoch;
            internal Guid Session;
            internal int Floor;
            internal float At;
            internal PlayerCardboardWire.Frame Frame;
            internal readonly Dictionary<uint, tk2dSprite> Sprites = new Dictionary<uint, tk2dSprite>();
            internal GameObject Ghost;
        }

        private sealed class PlayerCardboardDisplayState
        {
            internal readonly List<CardboardSource> cardboardSources = new List<CardboardSource>();
            internal readonly CardboardView[] cardboardViews = new CardboardView[MaxPeers + 1];
            internal uint cardboardInstance, cardboardSequence;
            internal float cardboardNextSample, cardboardEndUntil;
            internal tk2dSpriteAnimator cardboardTemplate;
        }

        private readonly PlayerCardboardDisplayState playerCardboardDisplayState = new PlayerCardboardDisplayState();

        private void InstallPlayerCardboardHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(CardboardBoxItem), "DoEffect"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerCardboardSpawnTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PlayerCardboardSpawnTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo register = AccessTools.Method(typeof(PlayerController), "RegisterAttachedObject",
                new[] { typeof(GameObject), typeof(string), typeof(float) });
            MethodInfo capture = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpawnPlayerCardboardSource");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(register))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = capture;
                }
                yield return instruction;
            }
        }

        public static GameObject SpawnPlayerCardboardSource(PlayerController owner, GameObject prefab, string attachPoint, float depth)
        {
            GameObject source = owner.RegisterAttachedObject(prefab, attachPoint, depth);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && source != null && owner == GameManager.Instance.PrimaryPlayer)
            {
                plugin.playerCardboardDisplayState.cardboardSources.Add(new CardboardSource { Instance = ++plugin.playerCardboardDisplayState.cardboardInstance,
                    Owner = owner, Object = source, Sprite = source.GetComponent<tk2dSprite>(),
                    Animator = source.GetComponent<tk2dSpriteAnimator>() });
                plugin.playerCardboardDisplayState.cardboardNextSample = 0f;
            }
            return source;
        }

        private void TickPlayerCardboard()
        {
            float now = Time.unscaledTime;
            if (sessionStarted && !ClientRecoveryBlocked)
            {
                for (int slot = 0; slot < playerCardboardDisplayState.cardboardViews.Length; slot++)
                {
                    CardboardView view = playerCardboardDisplayState.cardboardViews[slot];
                    if (view == null || view.Frame.Boxes == null) continue;
                    if (now - view.At >= PlayerCardboardLeaseSeconds
                        || view.Session != wireSessionId || view.Epoch != sessionEpoch
                        || view.Floor != (IsClient ? myFloor : hostFloorCounter)
                        || !ReferenceEquals(view.Owner, PlayerShotPeer(slot)) || view.Owner.originBinding != view.Binding
                        || !PlayerShotPeerOnFloor(view.Owner))
                        RetirePlayerCardboardGhost(slot);
                    else ApplyPlayerCardboard(view);
                }
            }
            else ClearPlayerCardboardGhosts();

            for (int index = playerCardboardDisplayState.cardboardSources.Count - 1; index >= 0; index--)
            {
                CardboardSource source = playerCardboardDisplayState.cardboardSources[index];
                if (source.Object == null || !source.Object.activeInHierarchy || source.Owner == null
                    || source.Owner != GameManager.Instance.PrimaryPlayer)
                {
                    playerCardboardDisplayState.cardboardSources.RemoveAt(index);
                    playerCardboardDisplayState.cardboardEndUntil = now + PlayerCardboardLeaseSeconds;
                    playerCardboardDisplayState.cardboardNextSample = 0f;
                }
            }
            if ((playerCardboardDisplayState.cardboardSources.Count == 0 && now >= playerCardboardDisplayState.cardboardEndUntil) || now < playerCardboardDisplayState.cardboardNextSample || !LocalVitalsReady()) return;
            playerCardboardDisplayState.cardboardNextSample = now + ProjectileSnapshotInterval;
            PlayerCardboardWire.State[] boxes = new PlayerCardboardWire.State[playerCardboardDisplayState.cardboardSources.Count];
            for (int index = 0; index < playerCardboardDisplayState.cardboardSources.Count; index++)
            {
                CardboardSource source = playerCardboardDisplayState.cardboardSources[index];
                tk2dSprite sprite = source.Sprite;
                tk2dSpriteAnimator animator = source.Animator;
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                Transform transform = source.Object.transform;
                bool attached = transform.parent == source.Owner.sprite.transform;
                Vector3 position = attached ? transform.localPosition : transform.position;
                Vector3 angles = attached ? transform.localEulerAngles : transform.eulerAngles;
                Vector3 scale = transform.localScale, spriteScale = sprite.scale;
                Renderer renderer = sprite.renderer;
                Color32 color = sprite.color;
                boxes[index] = new PlayerCardboardWire.State {
                    Instance = source.Instance,
                    Clip = clip == null ? PlayerCardboardWire.NoClip : (ushort)animator.GetClipIdByName(clip.name),
                    AnimationFrame = clip == null ? (ushort)0 : (ushort)Mathf.Min(animator.CurrentFrame, clip.frames.Length - 1),
                    Sprite = (ushort)sprite.spriteId,
                    Flags = (byte)((renderer.enabled ? PlayerCardboardWire.Visible : 0)
                        | (sprite.FlipX ? PlayerCardboardWire.FlipX : 0) | (sprite.FlipY ? PlayerCardboardWire.FlipY : 0)
                        | (sprite.IsPerpendicular ? PlayerCardboardWire.Perpendicular : 0) | (attached ? PlayerCardboardWire.Attached : 0)),
                    Color = (uint)(color.r | color.g << 8 | color.b << 16 | color.a << 24),
                    Layer = (byte)source.Object.layer, SortingLayer = renderer.sortingLayerID, SortingOrder = renderer.sortingOrder,
                    X = position.x, Y = position.y, Z = transform.position.z, Rotation = angles.z,
                    ScaleX = scale.x, ScaleY = scale.y, ScaleZ = scale.z, Height = sprite.HeightOffGround,
                    SpriteScaleX = spriteScale.x, SpriteScaleY = spriteScale.y, SpriteScaleZ = spriteScale.z,
                    Material = (ushort)Array.IndexOf(sprite.Collection.inst.materialInsts, renderer.sharedMaterial)
                };
            }
            PlayerCardboardWire.Frame frame = new PlayerCardboardWire.Frame { Slot = IsClient ? mySlot : (byte)0,
                Sequence = ++playerCardboardDisplayState.cardboardSequence, SourceTick = unchecked((uint)Environment.TickCount), Boxes = boxes };
            byte[] packet = PlayerCardboardWire.Encode(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else BroadcastWorldPacket(packet);
        }

        private void HandlePlayerCardboardUplink(byte[] packet, Peer connection)
        {
            PlayerCardboardWire.Frame frame = PlayerCardboardWire.ReadValidated(packet);
            if (frame.Slot != connection.assignedSlot || !AcceptPlayerCardboard(frame)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool AcceptPlayerCardboard(PlayerCardboardWire.Frame frame)
        {
            if (frame.Slot == (IsClient ? mySlot : 0)) return false;
            Peer owner = PlayerShotPeer(frame.Slot);
            if (owner == null || owner.originBinding != currentEnvelopeBinding || currentEnvelopeBinding == 0) return false;
            int floor = IsClient ? myFloor : hostFloorCounter;
            CardboardView view = playerCardboardDisplayState.cardboardViews[frame.Slot];
            if (view == null || !ReferenceEquals(view.Owner, owner) || view.Binding != currentEnvelopeBinding
                || view.Session != wireSessionId || view.Epoch != sessionEpoch || view.Floor != floor)
            {
                RetirePlayerCardboardGhost(frame.Slot);
                view = new CardboardView { Owner = owner, Binding = currentEnvelopeBinding,
                    Session = wireSessionId, Epoch = sessionEpoch, Floor = floor };
                playerCardboardDisplayState.cardboardViews[frame.Slot] = view;
            }
            else if (unchecked((int)(frame.Sequence - view.Frame.Sequence)) <= 0) return false;
            var ended = new List<uint>();
            foreach (uint instance in view.Sprites.Keys)
            {
                bool present = false;
                foreach (PlayerCardboardWire.State box in frame.Boxes)
                    if (box.Instance == instance) { present = true; break; }
                if (!present) ended.Add(instance);
            }
            foreach (uint instance in ended)
            {
                tk2dSprite sprite = view.Sprites[instance];
                if (sprite != null) { sprite.renderer.enabled = false; SpawnManager.Despawn(sprite.gameObject); }
                view.Sprites.Remove(instance);
            }
            view.Frame = frame;
            view.At = Time.unscaledTime;
            return true;
        }

        private void ApplyPlayerCardboard(CardboardView view)
        {
            GameObject ghost;
            if (!ghosts.TryGetValue(view.Frame.Slot, out ghost) || ghost == null) return;
            tk2dBaseSprite body = BodySpriteFor(view.Frame.Slot, ghost);
            if (body == null) return;
            if (playerCardboardDisplayState.cardboardTemplate == null)
            {
                CardboardBoxItem item = PickupObjectDatabase.GetById(PlayerCardboardWire.ItemId) as CardboardBoxItem;
                if (item == null || item.prefabToAttachToPlayer == null) return;
                playerCardboardDisplayState.cardboardTemplate = item.prefabToAttachToPlayer.GetComponent<tk2dSpriteAnimator>();
                if (playerCardboardDisplayState.cardboardTemplate == null) return;
            }
            if (view.Ghost != ghost)
            {
                foreach (tk2dSprite old in view.Sprites.Values)
                    if (old != null) { old.renderer.enabled = false; SpawnManager.Despawn(old.gameObject); }
                view.Sprites.Clear();
                view.Ghost = ghost;
            }
            foreach (PlayerCardboardWire.State box in view.Frame.Boxes)
            {
                tk2dSpriteCollectionData collection = playerCardboardDisplayState.cardboardTemplate.Sprite.Collection.inst;
                if (box.Clip != PlayerCardboardWire.NoClip)
                {
                    tk2dSpriteAnimationClip[] clips = playerCardboardDisplayState.cardboardTemplate.Library.clips;
                    if (box.Clip >= clips.Length || box.AnimationFrame >= clips[box.Clip].frames.Length) continue;
                    collection = clips[box.Clip].frames[box.AnimationFrame].spriteCollection.inst;
                }
                if (box.Sprite >= collection.spriteDefinitions.Length || box.Material >= collection.materialInsts.Length) continue;
                tk2dSprite sprite;
                if (!view.Sprites.TryGetValue(box.Instance, out sprite) || sprite == null)
                {
                    GameObject visual = new GameObject("EtgmCardboard_" + view.Frame.Slot + "_" + box.Instance);
                    sprite = visual.AddComponent<tk2dSprite>();
                    sprite.ignoresTiltworldDepth = true;
                    view.Sprites[box.Instance] = sprite;
                }
                Transform parent = (box.Flags & PlayerCardboardWire.Attached) != 0 ? body.transform : null;
                if (sprite.transform.parent != parent) sprite.transform.SetParent(parent, false);
                if (sprite.Collection != collection || sprite.spriteId != box.Sprite) sprite.SetSprite(collection, box.Sprite);
                sprite.transform.localPosition = new Vector3(box.X, box.Y, 0f);
                Vector3 position = sprite.transform.position;
                position.z = box.Z - 0.5f;
                sprite.transform.position = position;
                sprite.transform.localRotation = Quaternion.Euler(0f, 0f, box.Rotation);
                sprite.transform.localScale = new Vector3(box.ScaleX, box.ScaleY, box.ScaleZ);
                sprite.HeightOffGround = box.Height;
                sprite.scale = new Vector3(box.SpriteScaleX, box.SpriteScaleY, box.SpriteScaleZ);
                bool perpendicular = (box.Flags & PlayerCardboardWire.Perpendicular) != 0;
                if (sprite.IsPerpendicular != perpendicular) sprite.IsPerpendicular = perpendicular;
                sprite.FlipX = (box.Flags & PlayerCardboardWire.FlipX) != 0;
                sprite.FlipY = (box.Flags & PlayerCardboardWire.FlipY) != 0;
                Color32 color = new Color32((byte)box.Color, (byte)(box.Color >> 8),
                    (byte)(box.Color >> 16), (byte)(box.Color >> 24));
                if (sprite.color != (Color)color) sprite.color = color;
                sprite.gameObject.layer = box.Layer;
                sprite.renderer.sortingLayerID = box.SortingLayer;
                sprite.renderer.sortingOrder = box.SortingOrder;
                sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
                sprite.renderer.sharedMaterial = collection.materialInsts[box.Material];
                sprite.renderer.enabled = (box.Flags & PlayerCardboardWire.Visible) != 0;
                sprite.ForceRotationRebuild();
            }
        }

        private void RetirePlayerCardboardGhost(int slot)
        {
            if (slot < 0) return;
            CardboardView view = playerCardboardDisplayState.cardboardViews[slot];
            if (view == null) return;
            foreach (tk2dSprite sprite in view.Sprites.Values)
                if (sprite != null) { sprite.renderer.enabled = false; SpawnManager.Despawn(sprite.gameObject); }
            view.Sprites.Clear();
            view.Ghost = null;
            view.Frame.Boxes = null;
        }

        private void ClearPlayerCardboardGhosts()
        {
            for (int slot = 0; slot < playerCardboardDisplayState.cardboardViews.Length; slot++) RetirePlayerCardboardGhost(slot);
        }
    }
}
