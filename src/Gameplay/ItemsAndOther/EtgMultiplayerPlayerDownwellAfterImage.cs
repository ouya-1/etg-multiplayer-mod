using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerDownwellAfterImageState = PlayerDownwellAfterImageWire.StateMessage;
        private const byte MsgPlayerDownwellAfterImageEvent = PlayerDownwellAfterImageWire.EventMessage;
        private const float DownwellStateSendInterval = 0.05f;
        private static readonly FieldInfo downwellControllerField = AccessTools.Field(typeof(DownwellBootsItem), "downwellAfterimage");
        private static readonly FieldInfo downwellActiveField = AccessTools.Field(typeof(AfterImageTrailController), "m_activeShadows");
        private static readonly FieldInfo downwellInactiveField = AccessTools.Field(typeof(AfterImageTrailController), "m_inactiveShadows");
        private static readonly Type downwellShadowType = typeof(AfterImageTrailController).GetNestedType("Shadow", BindingFlags.NonPublic);
        private static readonly FieldInfo downwellSpriteField = AccessTools.Field(downwellShadowType, "sprite");
        private static readonly FieldInfo downwellTimerField = AccessTools.Field(downwellShadowType, "timer");
        private static readonly Type downwellLinkedListType = downwellActiveField != null ? downwellActiveField.FieldType : null;
        private static readonly PropertyInfo downwellListFirstProp = downwellLinkedListType != null ? downwellLinkedListType.GetProperty("First") : null;
        private static readonly PropertyInfo downwellListLastProp = downwellLinkedListType != null ? downwellLinkedListType.GetProperty("Last") : null;
        private static readonly PropertyInfo downwellNodeNextProp = downwellListFirstProp != null ? downwellListFirstProp.PropertyType.GetProperty("Next") : null;
        private static readonly PropertyInfo downwellNodeValueProp = downwellListFirstProp != null ? downwellListFirstProp.PropertyType.GetProperty("Value") : null;
        private readonly List<object> downwellDestroyedScratch = new List<object>(8);

        private sealed class PlayerDownwellAfterImageDisplayState
        {
            internal readonly List<PlayerDownwellAfterImageWire.Frame> downwellDue = new List<PlayerDownwellAfterImageWire.Frame>(8);
            internal readonly List<DownwellShadow> downwellDueShadows = new List<DownwellShadow>(8);
            internal readonly List<PlayerDownwellAfterImageWire.Frame> downwellIncoming = new List<PlayerDownwellAfterImageWire.Frame>(8);
            internal tk2dSpriteAnimation downwellMaskLibrary, downwellKnightLibrary, downwellRatLibrary;
            internal PlayerController downwellObservedPlayer;
            internal uint downwellSourceInstance, downwellShadowInstance, downwellSequence;
        }

        private readonly PlayerDownwellAfterImageDisplayState playerDownwellAfterImageDisplayState = new PlayerDownwellAfterImageDisplayState();

        private sealed class DownwellSource
        {
            internal uint Instance;
            internal PlayerController Owner;
            internal AfterImageTrailController Controller;
            internal bool Ended;
            internal float Lifetime;
            internal readonly Dictionary<object, DownwellShadow> Shadows = new Dictionary<object, DownwellShadow>();
        }

        private sealed class DownwellShadow
        {
            internal uint Instance, Generation, SentGeneration;
            internal ushort SentFlags;
            internal byte Character, Ship;
            internal bool Active, Sent;
            internal object Native;
            internal tk2dSprite Sprite;
            internal PlayerDownwellAfterImageWire.Frame Last;
            internal float NextRestatement, NextStateSendAt, TailUntil;
        }

        private sealed class DownwellView
        {
            internal Peer Owner;
            internal uint Binding, Applied;
            internal float TailUntil;
            internal readonly PlayerDownwellAfterImageVisual Visual = new PlayerDownwellAfterImageVisual();
        }

        private readonly Dictionary<AfterImageTrailController, DownwellSource> downwellSources
            = new Dictionary<AfterImageTrailController, DownwellSource>();
        private readonly List<AfterImageTrailController> downwellRetiredSources = new List<AfterImageTrailController>();
        private readonly Dictionary<ulong, DownwellView> downwellViews = new Dictionary<ulong, DownwellView>();
        private readonly List<DownwellView> downwellVisibleTails = new List<DownwellView>();
        private readonly Dictionary<string, tk2dSpriteCollectionData> downwellCollections = new Dictionary<string, tk2dSpriteCollectionData>();

        private void InstallPlayerDownwellAfterImageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DownwellBootsItem), "Pickup"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerDownwellAfterImagePickupPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AfterImageTrailController), "SpawnNewShadow"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerDownwellAfterImageSpawnPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerDownwellAfterImageSpawnPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AfterImageTrailController), "LateUpdate"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerDownwellAfterImageLatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(AfterImageTrailController), "OnDestroy"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerDownwellAfterImageDestroyPostfix"));
        }

        public static void PlayerDownwellAfterImagePickupPostfix(DownwellBootsItem __instance, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && player == GameManager.Instance.PrimaryPlayer)
                plugin.BindPlayerDownwellAfterImage(__instance, player);
        }

        private void BindPlayerDownwellAfterImage(DownwellBootsItem item, PlayerController player)
        {
            AfterImageTrailController controller = (AfterImageTrailController)downwellControllerField.GetValue(item);
            if (controller == null || downwellSources.ContainsKey(controller)) return;
            downwellSources.Add(controller, new DownwellSource { Instance = ++playerDownwellAfterImageDisplayState.downwellSourceInstance,
                Owner = player, Controller = controller, Lifetime = controller.shadowLifetime });
        }

        private static object GetLastLinkedListShadow(object list)
        {
            if (list == null) return null;
            if (downwellListLastProp != null && downwellNodeValueProp != null)
            {
                object lastNode = downwellListLastProp.GetValue(list, null);
                return lastNode != null ? downwellNodeValueProp.GetValue(lastNode, null) : null;
            }
            object last = null;
            foreach (object shadow in (IEnumerable)list) last = shadow;
            return last;
        }

        private void MarkDownwellLinkedListShadows(DownwellSource source, object list, bool active)
        {
            if (list == null) return;
            if (downwellListFirstProp != null && downwellNodeNextProp != null && downwellNodeValueProp != null)
            {
                object node = downwellListFirstProp.GetValue(list, null);
                while (node != null)
                {
                    object native = downwellNodeValueProp.GetValue(node, null);
                    if (native != null) TrackPlayerDownwellShadow(source, native).Active = active;
                    node = downwellNodeNextProp.GetValue(node, null);
                }
                return;
            }
            foreach (object native in (IEnumerable)list)
                TrackPlayerDownwellShadow(source, native).Active = active;
        }

        public static void PlayerDownwellAfterImageSpawnPrefix(AfterImageTrailController __instance, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.downwellSources.Count == 0 || !plugin.downwellSources.ContainsKey(__instance)) return;
            __state = GetLastLinkedListShadow(downwellActiveField.GetValue(__instance));
        }

        public static void PlayerDownwellAfterImageSpawnPostfix(AfterImageTrailController __instance, object __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.downwellSources.Count == 0) return;
            DownwellSource source;
            if (!plugin.downwellSources.TryGetValue(__instance, out source)) return;
            object last = GetLastLinkedListShadow(downwellActiveField.GetValue(__instance));
            if (last == null || ReferenceEquals(last, __state)) return;
            DownwellShadow captured;
            if (source.Shadows.TryGetValue(last, out captured)) captured.Generation++;
            else captured = plugin.TrackPlayerDownwellShadow(source, last);
            captured.Character = (byte)source.Owner.characterIdentity;
            captured.Ship = (byte)(source.Owner is PlayerSpaceshipController ? 1 : 0);
            captured.Active = true;
        }

        private DownwellShadow TrackPlayerDownwellShadow(DownwellSource source, object native)
        {
            DownwellShadow shadow;
            if (!source.Shadows.TryGetValue(native, out shadow))
            {
                shadow = new DownwellShadow { Instance = ++playerDownwellAfterImageDisplayState.downwellShadowInstance, Generation = 1,
                    Character = (byte)source.Owner.characterIdentity, Ship = (byte)(source.Owner is PlayerSpaceshipController ? 1 : 0),
                    Native = native, Sprite = (tk2dSprite)downwellSpriteField.GetValue(native) };
                source.Shadows.Add(native, shadow);
            }
            return shadow;
        }

        public static void PlayerDownwellAfterImageLatePostfix(AfterImageTrailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.downwellSources.Count == 0) return;
            DownwellSource source;
            if (plugin.downwellSources.TryGetValue(__instance, out source)) plugin.SamplePlayerDownwellAfterImage(source);
        }

        public static void PlayerDownwellAfterImageDestroyPostfix(AfterImageTrailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.downwellSources.Count == 0) return;
            DownwellSource source;
            if (!plugin.downwellSources.TryGetValue(__instance, out source)) return;
            source.Ended = true;
            plugin.SamplePlayerDownwellAfterImage(source);
        }

        private void SamplePlayerDownwellAfterImage(DownwellSource source, bool nativeFrame = true)
        {
            bool controllerAlive = !source.Ended && source.Controller != null;
            if (controllerAlive)
            {
                source.Lifetime = source.Controller.shadowLifetime;
                foreach (DownwellShadow shadow in source.Shadows.Values) shadow.Active = false;
                MarkDownwellLinkedListShadows(source, downwellActiveField.GetValue(source.Controller), true);
                MarkDownwellLinkedListShadows(source, downwellInactiveField.GetValue(source.Controller), false);
            }
            bool ready = sessionStarted && LocalVitalsReady();
            if (controllerAlive && !ready) return;
            float gameTime = controllerAlive ? 0f : BraveTime.ScaledTimeSinceStartup;
            downwellDestroyedScratch.Clear();
            playerDownwellAfterImageDisplayState.downwellDue.Clear();
            playerDownwellAfterImageDisplayState.downwellDueShadows.Clear();
            foreach (var pair in source.Shadows)
            {
                DownwellShadow shadow = pair.Value;
                bool destroyed = shadow.Sprite == null;
                if (!controllerAlive && !destroyed && shadow.Sprite.renderer.enabled && shadow.Sprite.gameObject.activeInHierarchy)
                {
                    // The VFX sprite can outlive the controller. Its native timer no longer ticks.
                    if (shadow.TailUntil == 0f)
                        shadow.TailUntil = gameTime + Math.Min(source.Lifetime, (float)downwellTimerField.GetValue(shadow.Native));
                    if (gameTime < shadow.TailUntil)
                    {
                        if (ready && (!shadow.Sent || shadow.SentGeneration != shadow.Generation
                            || (shadow.SentFlags & PlayerDownwellAfterImageWire.ControllerAlive) != 0))
                            SendPlayerDownwellAfterImage(source, shadow, CurrentDownwellFlags(source, shadow), true);
                        continue;
                    }
                }
                if (!controllerAlive || destroyed)
                {
                    if (ready && shadow.Sent && (shadow.SentFlags & PlayerDownwellAfterImageWire.NativeDestroyed) == 0)
                    {
                        PlayerDownwellAfterImageWire.Frame terminal = shadow.Last;
                        terminal.Flags = destroyed ? PlayerDownwellAfterImageWire.NativeDestroyed : PlayerDownwellAfterImageWire.Alive;
                        terminal.Remaining = 0f;
                        SendPlayerDownwellAfterImage(source, shadow, terminal.Flags, true, terminal);
                    }
                    if (!controllerAlive) downwellDestroyedScratch.Add(pair.Key);
                    continue;
                }
                ushort flags = CurrentDownwellFlags(source, shadow);
                bool lifecycle = !shadow.Sent || shadow.SentGeneration != shadow.Generation || shadow.SentFlags != flags;
                float now = Time.unscaledTime;
                bool activeDue = nativeFrame && shadow.Active && now >= shadow.NextStateSendAt;
                if (lifecycle || activeDue || now >= shadow.NextRestatement)
                    SendPlayerDownwellAfterImage(source, shadow, flags, lifecycle);
            }
            try
            {
                for (int start = 0; start < playerDownwellAfterImageDisplayState.downwellDue.Count; )
                {
                    int count;
                    byte[] packet = PlayerDownwellAfterImageWire.EncodeBatch(playerDownwellAfterImageDisplayState.downwellDue, start, ProtocolRevision, out count);
                    if (packet != null)
                    {
                        if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                        float sentAt = Time.unscaledTime;
                        for (int i = start; i < start + count; i++)
                        {
                            DownwellShadow sentShadow = playerDownwellAfterImageDisplayState.downwellDueShadows[i];
                            PlayerDownwellAfterImageWire.Frame sentFrame = playerDownwellAfterImageDisplayState.downwellDue[i];
                            sentShadow.Last = sentFrame;
                            sentShadow.Sent = true;
                            sentShadow.SentFlags = sentFrame.Flags;
                            sentShadow.SentGeneration = sentFrame.Generation;
                            sentShadow.NextRestatement = sentAt + GameplayHeartbeatInterval;
                            sentShadow.NextStateSendAt = sentAt + DownwellStateSendInterval;
                        }
                    }
                    start += count;
                }
            }
            finally
            {
                playerDownwellAfterImageDisplayState.downwellDue.Clear();
                playerDownwellAfterImageDisplayState.downwellDueShadows.Clear();
            }
            for (int i = 0; i < downwellDestroyedScratch.Count; i++)
                source.Shadows.Remove(downwellDestroyedScratch[i]);
            downwellDestroyedScratch.Clear();
        }

        private static ushort CurrentDownwellFlags(DownwellSource source, DownwellShadow shadow)
        {
            tk2dSprite sprite = shadow.Sprite;
            bool controllerAlive = !source.Ended && source.Controller != null;
            return (ushort)(PlayerDownwellAfterImageWire.Alive
                | (sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? PlayerDownwellAfterImageWire.Visible : 0)
                | (shadow.Active ? PlayerDownwellAfterImageWire.Active : 0)
                | (controllerAlive ? PlayerDownwellAfterImageWire.ControllerAlive : 0)
                | (controllerAlive && source.Controller.spawnShadows ? PlayerDownwellAfterImageWire.Emitting : 0)
                | (sprite.FlipX ? PlayerDownwellAfterImageWire.FlipX : 0)
                | (sprite.FlipY ? PlayerDownwellAfterImageWire.FlipY : 0)
                | (sprite.IsPerpendicular ? PlayerDownwellAfterImageWire.Perpendicular : 0));
        }

        private void SendPlayerDownwellAfterImage(DownwellSource source, DownwellShadow shadow, ushort flags, bool lifecycle,
            PlayerDownwellAfterImageWire.Frame terminal = null)
        {
            PlayerDownwellAfterImageWire.Frame frame = terminal;
            if (frame == null)
            {
                tk2dSprite sprite = shadow.Sprite;
                Material material = sprite.renderer.sharedMaterial;
                tk2dSpriteCollectionData collection = sprite.Collection.inst;
                int materialIndex = collection.spriteDefinitions[sprite.spriteId].materialId;
                if (collection.materialInsts[materialIndex].mainTexture != material.mainTexture)
                {
                    materialIndex = -1;
                    Texture targetTexture = material.mainTexture;
                    for (int i = 0; i < collection.materialInsts.Length; i++)
                    {
                        if (collection.materialInsts[i] != null && collection.materialInsts[i].mainTexture == targetTexture)
                        {
                            materialIndex = i;
                            break;
                        }
                    }
                }
                if (materialIndex < 0) return;
                frame = shadow.Last ?? new PlayerDownwellAfterImageWire.Frame();
                frame.Source = source.Instance;
                frame.Instance = shadow.Instance;
                frame.Generation = shadow.Generation;
                frame.Character = shadow.Character;
                frame.Ship = shadow.Ship;
                frame.CollectionGuid = collection.spriteCollectionGUID;
                frame.Shader = material.shader.name;
                frame.Sprite = (ushort)sprite.spriteId;
                frame.Material = (ushort)materialIndex;
                frame.Flags = flags;
                frame.Position = sprite.transform.position;
                frame.Euler = sprite.transform.eulerAngles;
                frame.TransformScale = sprite.transform.lossyScale;
                frame.SpriteScale = sprite.scale;
                frame.Height = sprite.HeightOffGround;
                frame.Color = sprite.color;
                frame.DashColor = material.GetColor("_DashColor");
                frame.OverrideColor = material.GetColor("_OverrideColor");
                frame.Opacity = material.GetFloat("_Opacity");
                frame.Emission = material.GetFloat("_EmissivePower");
                frame.EmissiveColorPower = material.GetFloat("_EmissiveColorPower");
                frame.PerpendicularValue = material.GetFloat("_Perpendicular");
                frame.TextureScale = material.mainTextureScale;
                frame.TextureOffset = material.mainTextureOffset;
                frame.RenderQueue = material.renderQueue;
                frame.Layer = (byte)sprite.gameObject.layer;
                frame.SortingLayer = sprite.renderer.sortingLayerID;
                frame.SortingOrder = sprite.renderer.sortingOrder;
                frame.Remaining = shadow.TailUntil != 0f ? shadow.TailUntil - BraveTime.ScaledTimeSinceStartup
                    : (float)downwellTimerField.GetValue(shadow.Native);
                frame.Lifetime = source.Lifetime;
            }
            frame.Slot = IsClient ? mySlot : (byte)0;
            frame.Sequence = ++playerDownwellAfterImageDisplayState.downwellSequence;
            frame.SourceTick = unchecked((uint)Environment.TickCount);
            if (lifecycle)
            {
                byte[] packet = PlayerDownwellAfterImageWire.Encode(frame, ProtocolRevision, true);
                if (packet == null) return;
                if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                shadow.Last = frame;
                shadow.Sent = true;
                shadow.SentFlags = frame.Flags;
                shadow.SentGeneration = frame.Generation;
                float sentAt = Time.unscaledTime;
                shadow.NextRestatement = sentAt + GameplayHeartbeatInterval;
                shadow.NextStateSendAt = 0f;
            }
            else
            {
                playerDownwellAfterImageDisplayState.downwellDue.Add(frame);
                playerDownwellAfterImageDisplayState.downwellDueShadows.Add(shadow);
            }
        }

        private void TickPlayerDownwellAfterImage()
        {
            if (!sessionStarted || GameManager.Instance.IsLoadingLevel) { ClearPlayerDownwellAfterImage(); return; }
            // UDP may lose the final hide. Only still-visible tails need a local deadline.
            for (int i = downwellVisibleTails.Count - 1; i >= 0; i--)
            {
                DownwellView tail = downwellVisibleTails[i];
                if (BraveTime.ScaledTimeSinceStartup < tail.TailUntil) continue;
                tail.Visual.Clear();
                tail.TailUntil = 0f;
                downwellVisibleTails.RemoveAt(i);
            }
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player != playerDownwellAfterImageDisplayState.downwellObservedPlayer)
            {
                playerDownwellAfterImageDisplayState.downwellObservedPlayer = player;
                if (player != null)
                    foreach (PassiveItem item in player.passiveItems)
                    {
                        DownwellBootsItem boots = item as DownwellBootsItem;
                        if (boots != null) BindPlayerDownwellAfterImage(boots, player);
                    }
            }
            try
            {
                foreach (var pair in downwellSources)
                {
                    DownwellSource source = pair.Value;
                    bool ended = source.Ended || source.Controller == null;
                    if (ended || !source.Controller.isActiveAndEnabled) SamplePlayerDownwellAfterImage(source, false);
                    if (ended && source.Shadows.Count == 0) downwellRetiredSources.Add(pair.Key);
                }
                foreach (AfterImageTrailController controller in downwellRetiredSources) downwellSources.Remove(controller);
            }
            finally { downwellRetiredSources.Clear(); }
        }

        private tk2dSpriteCollectionData ResolvePlayerDownwellCollection(PlayerDownwellAfterImageWire.Frame frame)
        {
            string collectionKey = frame.Character + ":" + frame.Ship + ":" + frame.CollectionGuid;
            tk2dSpriteCollectionData collection;
            if (downwellCollections.TryGetValue(collectionKey, out collection)) return collection;
            string path = frame.Ship != 0 ? (frame.Character == (byte)PlayableCharacters.CoopCultist ? "PlayerCoopShip" : "PlayerRogueShip")
                : CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)frame.Character);
            GameObject prefab = BraveResources.Load(path) as GameObject;
            if (prefab != null)
            {
                PlayerController player = prefab.GetComponent<PlayerController>();
                tk2dSpriteAnimator animator = PrefabBodyAnimator(prefab);
                PlayerSpaceshipController ship = player as PlayerSpaceshipController;
                if (animator != null) collection = FindPlayerDownwellCollection(animator.Library, frame.CollectionGuid);
                if (collection == null && player != null) collection = FindPlayerDownwellCollection(player.AlternateCostumeLibrary, frame.CollectionGuid);
                if (collection == null && ship != null) collection = FindPlayerDownwellCollection(ship.TimefallCorpseLibrary, frame.CollectionGuid);
                CharacterAnimationRandomizer randomizer = prefab.GetComponent<CharacterAnimationRandomizer>();
                if (collection == null && randomizer != null)
                    foreach (tk2dSpriteAnimation library in randomizer.AnimationLibraries)
                    {
                        collection = FindPlayerDownwellCollection(library, frame.CollectionGuid);
                        if (collection != null) break;
                    }
            }
            if (collection == null)
            {
                if (playerDownwellAfterImageDisplayState.downwellMaskLibrary == null) playerDownwellAfterImageDisplayState.downwellMaskLibrary = ((BankMaskItem)PickupObjectDatabase.GetById(607)).OverrideAnimLib;
                if (playerDownwellAfterImageDisplayState.downwellKnightLibrary == null) playerDownwellAfterImageDisplayState.downwellKnightLibrary = ((BulletArmorItem)PickupObjectDatabase.GetById(160)).knightLibrary;
                if (playerDownwellAfterImageDisplayState.downwellRatLibrary == null) playerDownwellAfterImageDisplayState.downwellRatLibrary = ((RatBootsItem)PickupObjectDatabase.GetById(667)).RatAnimationLibrary;
                collection = FindPlayerDownwellCollection(playerDownwellAfterImageDisplayState.downwellMaskLibrary, frame.CollectionGuid)
                    ?? FindPlayerDownwellCollection(playerDownwellAfterImageDisplayState.downwellKnightLibrary, frame.CollectionGuid)
                    ?? FindPlayerDownwellCollection(playerDownwellAfterImageDisplayState.downwellRatLibrary, frame.CollectionGuid);
            }
            if (collection != null) downwellCollections.Add(collectionKey, collection);
            return collection;
        }

        private static tk2dSpriteCollectionData FindPlayerDownwellCollection(tk2dSpriteAnimation library, string guid)
        {
            if (library == null || library.clips == null) return null;
            foreach (tk2dSpriteAnimationClip clip in library.clips)
                foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                    if (frame.spriteCollection != null && frame.spriteCollection.inst.spriteCollectionGUID == guid)
                        return frame.spriteCollection.inst;
            return null;
        }

        private void HandlePlayerDownwellAfterImageUplink(byte[] packet, Peer connection)
        {
            if (!PlayerDownwellAfterImageWire.Valid(packet, ProtocolRevision)
                || packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            ApplyPlayerDownwellPacket(packet);
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private void ReceivePlayerDownwellAfterImage(byte[] packet)
        {
            if (PlayerDownwellAfterImageWire.Valid(packet, ProtocolRevision)) ApplyPlayerDownwellPacket(packet);
        }

        private void ApplyPlayerDownwellPacket(byte[] packet)
        {
            PlayerDownwellAfterImageWire.ReadValidated(packet, playerDownwellAfterImageDisplayState.downwellIncoming);
            for (int i = 0; i < playerDownwellAfterImageDisplayState.downwellIncoming.Count; i++) ApplyPlayerDownwellFrame(playerDownwellAfterImageDisplayState.downwellIncoming[i]);
            playerDownwellAfterImageDisplayState.downwellIncoming.Clear();
        }

        private void ApplyPlayerDownwellFrame(PlayerDownwellAfterImageWire.Frame frame)
        {
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return;
            ulong key = ((ulong)frame.Slot << 32) | frame.Instance;
            DownwellView view;
            if (!downwellViews.TryGetValue(key, out view) || view.Owner != owner || view.Binding != currentEnvelopeBinding)
            {
                if (view != null) ClearPlayerDownwellView(view);
                view = new DownwellView { Owner = owner, Binding = currentEnvelopeBinding };
                downwellViews[key] = view;
            }
            if (view.Applied != 0 && unchecked((int)(frame.Sequence - view.Applied)) <= 0) return;
            // A hidden shadow without a controller cannot be reused. Keep only its sequence watermark.
            if ((frame.Flags & (PlayerDownwellAfterImageWire.ControllerAlive | PlayerDownwellAfterImageWire.Visible)) == 0)
            {
                ClearPlayerDownwellView(view);
                view.Applied = frame.Sequence;
                return;
            }
            if (!view.Visual.Apply(frame, ResolvePlayerDownwellCollection(frame))) return;
            view.Applied = frame.Sequence;
            if ((frame.Flags & PlayerDownwellAfterImageWire.ControllerAlive) == 0 && view.TailUntil == 0f)
            {
                view.TailUntil = BraveTime.ScaledTimeSinceStartup + Math.Min(frame.Remaining, frame.Lifetime);
                downwellVisibleTails.Add(view);
            }
        }

        private void ClearPlayerDownwellView(DownwellView view)
        {
            if (view.TailUntil != 0f) downwellVisibleTails.Remove(view);
            view.TailUntil = 0f;
            view.Visual.Clear();
        }

        private void ClearPlayerDownwellAfterImageSlot(int slot)
        {
            var remove = new List<ulong>();
            foreach (var pair in downwellViews)
                if ((int)(pair.Key >> 32) == slot) { ClearPlayerDownwellView(pair.Value); remove.Add(pair.Key); }
            foreach (ulong key in remove) downwellViews.Remove(key);
        }

        private void ClearPlayerDownwellAfterImage()
        {
            foreach (DownwellView view in downwellViews.Values) view.Visual.Clear();
            downwellVisibleTails.Clear();
            downwellViews.Clear(); downwellSources.Clear(); downwellCollections.Clear(); playerDownwellAfterImageDisplayState.downwellObservedPlayer = null;
        }
    }
}
