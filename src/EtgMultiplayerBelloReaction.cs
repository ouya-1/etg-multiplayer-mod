using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BelloBinding
        {
            public int Id;
            public BaseShopController Shop;
            public RoomHandler Room;
            public TalkDoerLite Keeper;
            public bool AnimatorEnabled, SpriteAnimatorEnabled, PresentationOwned, TeleportCompleted, TeleportApplied;
            public SpeculativeRigidbody Target;
            public int PublishedHitCount = -1;
            public BelloShopState PublishedState;
            public float PublishAt;
            public uint AppliedSequence;
        }

        private sealed class BelloRemoteFiring
        {
            public BelloFiringFact Fact;
            public float At;
        }

        private static readonly FieldInfo belloRoomField = AccessTools.Field(typeof(BaseShopController), "m_room");
        private static readonly FieldInfo belloKeeperField = AccessTools.Field(typeof(BaseShopController), "m_shopkeep");
        private static readonly FieldInfo belloStateField = AccessTools.Field(typeof(BaseShopController), "m_state");
        private static readonly FieldInfo belloHitCountField = AccessTools.Field(typeof(BaseShopController), "m_hitCount");
        private static readonly FieldInfo belloItemsField = AccessTools.Field(typeof(BaseShopController), "m_itemControllers");
        private static readonly FieldInfo belloEmptyField = AccessTools.Field(typeof(BaseShopController), "s_emptyFutureShops");
        private static readonly FieldInfo belloPreventTeleportField = AccessTools.Field(typeof(BaseShopController), "PreventTeleportingPlayerAway");
        private static readonly MethodInfo belloStateSetter = AccessTools.PropertySetter(typeof(BaseShopController), "State");
        private static readonly MethodInfo belloPlayerFiredMethod = AccessTools.Method(typeof(BaseShopController), "PlayerFired");
        private static readonly MethodInfo belloLockItemsMethod = AccessTools.Method(typeof(BaseShopController), "LockItems");
        private static readonly List<ShopItemController> belloNoItems = new List<ShopItemController>();
        private readonly Dictionary<BaseShopController, BelloBinding> belloBindings =
            new Dictionary<BaseShopController, BelloBinding>();
        private readonly Dictionary<int, BelloRemoteFiring> belloRemoteFiring = new Dictionary<int, BelloRemoteFiring>();
        private readonly Dictionary<int, BelloReactionFrame> belloReactions = new Dictionary<int, BelloReactionFrame>();
        private readonly HashSet<uint> belloBulletResources = new HashSet<uint>();
        private BelloFiringFact belloLastLocalFact;
        private float belloLocalPublishAt;
        private uint belloFiringSequence, belloReactionSequence;
        private BaseShopController belloGoneReplay;

        private static BelloShopState ReadBelloState(BaseShopController shop)
        {
            return (BelloShopState)Convert.ToByte(belloStateField.GetValue(shop));
        }

        private void InstallBelloReactionHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloPlayerUpdatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloShopUpdatePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloShopUpdatePostfix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloShopUpdateTranspiler"));
            harmony.Patch(belloPlayerFiredMethod,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloPlayerFiredPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloPlayerFiredPostfix"));
            harmony.Patch(belloStateSetter,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloPlayerFiredPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "NotifyStealFailed"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloStealFailedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BaseShopController), "BeginState"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloGoneItemsTranspiler"));
            harmony.Patch(AccessTools.PropertyGetter(typeof(BehaviorSpeculator), "TargetRigidbody"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloTargetRigidbodyPrefix"));
            harmony.Patch(AccessTools.PropertyGetter(typeof(BehaviorSpeculator), "TargetVelocity"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloTargetVelocityPrefix"));
            harmony.Patch(AccessTools.Method(typeof(AIBulletBank), "CreateProjectileFromBank", new Type[] {
                typeof(Vector2), typeof(float), typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloBankProjectilePostfix"));
            harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnsureTrapBulletIndex"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BelloBulletIndexPostfix"));
        }

        private BelloBinding BindBello(BaseShopController shop)
        {
            BelloBinding binding;
            if (belloBindings.TryGetValue(shop, out binding)) return binding;
            if (shop.cat == null || shop.baseShopType != BaseShopController.AdditionalShopType.NONE) return null;
            RoomHandler room = (RoomHandler)belloRoomField.GetValue(shop);
            TalkDoerLite keeper = (TalkDoerLite)belloKeeperField.GetValue(shop);
            if (room == null || keeper == null) return null;
            binding = new BelloBinding { Id = EnvironmentId(0, shop), Shop = shop, Room = room, Keeper = keeper,
                AnimatorEnabled = keeper.aiAnimator.enabled, SpriteAnimatorEnabled = keeper.spriteAnimator.enabled };
            belloBindings.Add(shop, binding);
            return binding;
        }

        private static void BelloPlayerUpdatePostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || __instance != GameManager.Instance.PrimaryPlayer) return;
            int shopId = 0;
            if (__instance.healthHaver.IsAlive && !__instance.IsGhost)
                foreach (BaseShopController shop in StaticReferenceManager.AllShops)
                {
                    if (shop == null) continue;
                    BelloBinding binding = plugin.BindBello(shop);
                    if (binding != null && binding.Room == __instance.CurrentRoom) { shopId = binding.Id; break; }
                }
            bool firing = shopId != 0 && __instance.IsFiring;
            if (plugin.belloLastLocalFact.Shop == shopId && plugin.belloLastLocalFact.IsFiring == firing
                && (shopId == 0 || Time.unscaledTime < plugin.belloLocalPublishAt)) return;
            BelloFiringFact fact = new BelloFiringFact { Slot = plugin.mySlot, Shop = shopId,
                IsFiring = firing, Sequence = ++plugin.belloFiringSequence };
            plugin.SendWorldPacket(BelloReactionWire.WriteFiring(fact, ProtocolRevision), plugin.manualPeer);
            plugin.belloLastLocalFact = fact;
            plugin.belloLocalPublishAt = Time.unscaledTime + BelloReactionWire.RefreshSeconds;
        }

        private static bool BelloShopUpdatePrefix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            BelloBinding binding = plugin.BindBello(__instance);
            if (binding == null) return true;
            if (!plugin.IsClient && ReadBelloState(__instance) == BelloShopState.TeleportAway)
                foreach (Peer peer in plugin.remotePlayers.Values)
                {
                    RoomHandler room = plugin.ResolveRemoteRoom(peer);
                    if (room != null && room != binding.Room && room.IsSealed)
                        belloPreventTeleportField.SetValue(__instance, true);
                }
            return !plugin.IsClient || !binding.PresentationOwned;
        }

        private static void BelloStealFailedPostfix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return;
            BelloBinding binding = plugin.BindBello(__instance);
            if (binding == null || !binding.PresentationOwned) return;
            binding.PresentationOwned = false;
            binding.Keeper.aiAnimator.enabled = binding.AnimatorEnabled;
            binding.Keeper.spriteAnimator.enabled = binding.SpriteAnimatorEnabled;
        }

        private static void BelloShopUpdatePostfix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return;
            BelloBinding binding = plugin.BindBello(__instance);
            if (binding == null) return;
            BelloShopState state = ReadBelloState(__instance);
            if (state == BelloShopState.Default || state == BelloShopState.GunDrawn)
                foreach (KeyValuePair<int, Peer> entry in plugin.remotePlayers)
                {
                    BelloRemoteFiring remote;
                    if (plugin.belloRemoteFiring.TryGetValue(entry.Key, out remote)
                        && remote.Fact.Shop == binding.Id && remote.Fact.IsFiring
                        && Time.unscaledTime - remote.At <= 1.5f
                        && plugin.IsRemoteTargetEligible(entry.Key, entry.Value))
                    { belloPlayerFiredMethod.Invoke(__instance, null); break; }
                }
            plugin.PublishBelloReaction(binding);
        }

        private static bool BelloPlayerFiredPrefix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.BindBello(__instance) == null;
        }

        private static void BelloPlayerFiredPostfix(BaseShopController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return;
            BelloBinding binding = plugin.BindBello(__instance);
            if (binding != null) plugin.PublishBelloReaction(binding);
        }

        private static IEnumerable<CodeInstruction> BelloShopUpdateTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            MethodInfo getter = AccessTools.PropertyGetter(typeof(BaseShopController), "State");
            MethodInfo presence = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BelloRemoteShopPresence");
            for (int index = 0; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                if (index >= 3 && instruction.opcode == OpCodes.Ldc_I4_0
                    && Equals(body[index - 3].operand, getter) && body[index - 2].opcode == OpCodes.Ldc_I4_2
                    && (body[index - 1].opcode == OpCodes.Bne_Un || body[index - 1].opcode == OpCodes.Bne_Un_S))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    load.blocks.AddRange(instruction.blocks);
                    yield return load;
                    yield return new CodeInstruction(OpCodes.Call, presence);
                }
                else yield return instruction;
            }
        }

        private static bool BelloRemoteShopPresence(BaseShopController shop)
        {
            EtgMultiplayerPlugin plugin = Instance;
            BelloBinding binding;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient
                || !plugin.belloBindings.TryGetValue(shop, out binding)) return false;
            foreach (Peer peer in plugin.remotePlayers.Values)
            {
                if (plugin.ResolveRemoteRoom(peer) == binding.Room) return true;
                BelloRemoteFiring remote;
                if (plugin.belloRemoteFiring.TryGetValue(peer.assignedSlot, out remote)
                    && remote.Fact.Shop == binding.Id && Time.unscaledTime - remote.At <= 1.5f
                    && plugin.IsRemoteTargetEligible(peer.assignedSlot, peer)) return true;
            }
            return false;
        }

        private static IEnumerable<CodeInstruction> BelloGoneItemsTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo items = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BelloItemsForState");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, belloItemsField))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = items;
                }
                yield return instruction;
            }
        }

        private static List<ShopItemController> BelloItemsForState(BaseShopController shop)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.belloGoneReplay == shop
                && ReadBelloState(shop) == BelloShopState.Gone) return belloNoItems;
            return (List<ShopItemController>)belloItemsField.GetValue(shop);
        }

        private void HandleBelloFiring(byte[] packet, Peer connection)
        {
            BelloFiringFact fact;
            if (!BelloReactionWire.TryReadFiring(packet, ProtocolRevision, out fact)
                || fact.Slot != connection.assignedSlot) return;
            BelloRemoteFiring previous;
            if (belloRemoteFiring.TryGetValue(connection.assignedSlot, out previous)
                && unchecked((int)(fact.Sequence - previous.Fact.Sequence)) <= 0) return;
            belloRemoteFiring[connection.assignedSlot] = new BelloRemoteFiring { Fact = fact, At = SampleArrivalTime() };
            if (!fact.IsFiring) return;
            foreach (BaseShopController shop in StaticReferenceManager.AllShops)
            {
                if (shop == null) continue;
                BelloBinding binding = BindBello(shop);
                if (binding == null || binding.Id != fact.Shop) continue;
                BelloShopState state = ReadBelloState(shop);
                if (IsRemoteTargetEligible(connection.assignedSlot, connection)
                    && (state == BelloShopState.Default || state == BelloShopState.GunDrawn))
                    belloPlayerFiredMethod.Invoke(shop, null);
                break;
            }
        }

        private void HandleBelloReaction(byte[] packet)
        {
            BelloReactionFrame frame;
            if (!BelloReactionWire.TryReadReaction(packet, ProtocolRevision, out frame)) return;
            BelloReactionFrame previous;
            if (belloReactions.TryGetValue(frame.Shop, out previous)
                && unchecked((int)(frame.Sequence - previous.Sequence)) <= 0) return;
            belloReactions[frame.Shop] = frame;
        }

        private void TickBelloReactions()
        {
            if (!sessionStarted || GameManager.Instance == null || GameManager.Instance.Dungeon == null) return;
            foreach (BaseShopController shop in StaticReferenceManager.AllShops)
            {
                if (shop == null) continue;
                BelloBinding binding = BindBello(shop);
                if (binding == null) continue;
                if (IsClient)
                {
                    BelloReactionFrame frame;
                    if (belloReactions.TryGetValue(binding.Id, out frame) && frame.Sequence != binding.AppliedSequence)
                        ApplyBelloReaction(binding, frame);
                    continue;
                }
                if (!hosting) continue;
                binding.Target = null;
                float distance = float.MaxValue;
                Vector2 origin = binding.Keeper.specRigidbody.GetUnitCenter(ColliderType.HitBox);
                foreach (PlayerController player in GameManager.Instance.AllPlayers)
                {
                    if (player == null || !player.healthHaver.IsAlive || player.IsGhost
                        || player.CurrentRoom != binding.Room || player.IsStealthed) continue;
                    float candidate = (player.specRigidbody.GetUnitCenter(ColliderType.HitBox) - origin).sqrMagnitude;
                    if (candidate < distance) { distance = candidate; binding.Target = player.specRigidbody; }
                }
                foreach (KeyValuePair<int, Peer> entry in remotePlayers)
                {
                    if (ResolveRemoteRoom(entry.Value) != binding.Room)
                    {
                        BelloRemoteFiring remote;
                        if (!belloRemoteFiring.TryGetValue(entry.Key, out remote) || remote.Fact.Shop != binding.Id
                            || Time.unscaledTime - remote.At > 1.5f
                            || !IsRemoteTargetEligible(entry.Key, entry.Value)) continue;
                    }
                    SpeculativeRigidbody body;
                    if (entry.Value.remoteStealthed || !remoteTargetBodies.TryGetValue(entry.Key, out body)
                        || body == null) continue;
                    float candidate = (body.GetUnitCenter(ColliderType.HitBox) - origin).sqrMagnitude;
                    if (candidate < distance) { distance = candidate; binding.Target = body; }
                }
                if ((int)belloHitCountField.GetValue(shop) != 0)
                    binding.Keeper.bulletBank.FixedPlayerRigidbody = ReadBelloState(shop) == BelloShopState.Hostile
                        ? binding.Target : null;
                PublishBelloReaction(binding);
            }
        }

        private void TickBelloPresentation()
        {
            if (!sessionStarted || !IsClient) return;
            foreach (BelloBinding binding in belloBindings.Values)
            {
                BelloReactionFrame frame;
                if (binding.Shop == null || !binding.PresentationOwned
                    || !belloReactions.TryGetValue(binding.Id, out frame) || frame.Clip.Length == 0) continue;
                tk2dSpriteAnimator animator = binding.Keeper.spriteAnimator;
                tk2dSpriteAnimationClip clip = animator.GetClipByName(frame.Clip);
                if (clip == null) continue;
                if (animator.CurrentClip != clip) animator.Play(clip, 0f, 0f, true);
                int animationFrame = Mathf.Min(frame.AnimationFrame, clip.frames.Length - 1);
                if (animator.CurrentFrame != animationFrame) animator.SetFrame(animationFrame, false);
            }
        }

        private void PublishBelloReaction(BelloBinding binding)
        {
            BelloShopState state = ReadBelloState(binding.Shop);
            int hits = (int)belloHitCountField.GetValue(binding.Shop);
            if (hits == 0 && state == BelloShopState.Default) return;
            if (binding.PublishedHitCount == hits && binding.PublishedState == state
                && Time.unscaledTime < binding.PublishAt) return;
            if (state == BelloShopState.Gone && binding.PublishedState == BelloShopState.TeleportAway)
                binding.TeleportCompleted = true;
            tk2dSpriteAnimator animator = binding.Keeper.spriteAnimator;
            List<ShopItemController> items = (List<ShopItemController>)belloItemsField.GetValue(binding.Shop);
            List<BelloPrice> prices = new List<BelloPrice>();
            for (int index = 0; index < items.Count; index++)
            {
                ShopItemController item = items[index];
                if (item != null && (state != BelloShopState.Gone || !item.Acquired))
                    prices.Add(new BelloPrice { Index = (byte)index, Locked = item.Locked,
                    Current = item.CurrentPrice, Override = item.OverridePrice });
            }
            BelloReactionFrame frame = new BelloReactionFrame { Shop = binding.Id, Sequence = ++belloReactionSequence,
                State = state, HitCount = (byte)hits, FsmEnabled = binding.Shop.shopkeepFSM.enabled,
                Interactable = binding.Keeper.IsInteractable, CatActive = binding.Shop.cat.activeSelf,
                EmptyFutureShops = (bool)belloEmptyField.GetValue(null), Facing = binding.Keeper.aiAnimator.FacingDirection,
                TeleportCompleted = binding.TeleportCompleted,
                PreventTeleport = (bool)belloPreventTeleportField.GetValue(binding.Shop),
                Clip = animator.CurrentClip != null ? animator.CurrentClip.name : "",
                AnimationFrame = (ushort)animator.CurrentFrame, Prices = prices.ToArray() };
            if (!BroadcastWorldPacket(BelloReactionWire.WriteReaction(frame, ProtocolRevision))) return;
            binding.PublishedHitCount = hits;
            binding.PublishedState = state;
            binding.PublishAt = Time.unscaledTime + BelloReactionWire.RefreshSeconds;
        }

        private void ApplyBelloReaction(BelloBinding binding, BelloReactionFrame frame)
        {
            BaseShopController shop = binding.Shop;
            BelloShopState state = ReadBelloState(shop);
            binding.AppliedSequence = frame.Sequence;
            if (!binding.PresentationOwned && (byte)state >= (byte)BelloShopState.PreTeleportAway
                && (byte)frame.State <= (byte)state) return;
            int hits = (int)belloHitCountField.GetValue(shop);
            if (frame.HitCount >= 1 && hits < 1) shop.shopkeepFSM.SendEvent("betrayalWarning");
            if (frame.HitCount >= 2 && hits < 2) shop.shopkeepFSM.SendEvent("betrayal");
            if (frame.TeleportCompleted && !binding.TeleportApplied)
            {
                binding.TeleportApplied = true;
                PlayerController local = GameManager.Instance.BestActivePlayer;
                if (!frame.PreventTeleport && local != null && local.CurrentRoom == binding.Room)
                {
                    local.EscapeRoom(PlayerController.EscapeSealedRoomStyle.TELEPORTER, false);
                    AkSoundEngine.PostEvent("Play_OBJ_teleport_depart_01", local.gameObject);
                }
            }
            if ((byte)frame.State >= (byte)BelloShopState.Hostile && binding.Keeper.IsTalking)
                HutongGames.PlayMaker.Actions.EndConversation.ForceEndConversation(binding.Keeper);
            if (state != frame.State)
            {
                object nativeState = Enum.ToObject(belloStateField.FieldType, (byte)frame.State);
                if (frame.State == BelloShopState.Hostile)
                {
                    belloStateField.SetValue(shop, nativeState);
                    shop.shopkeepFSM.enabled = false;
                    binding.Keeper.IsInteractable = false;
                    belloLockItemsMethod.Invoke(shop, null);
                    binding.Keeper.behaviorSpeculator.InterruptAndDisable();
                }
                else
                {
                    belloGoneReplay = shop;
                    try { belloStateSetter.Invoke(shop, new object[] { nativeState }); }
                    finally { belloGoneReplay = null; }
                }
            }
            belloHitCountField.SetValue(shop, (int)frame.HitCount);
            if (frame.EmptyFutureShops) belloEmptyField.SetValue(null, true);
            shop.shopkeepFSM.enabled = frame.FsmEnabled;
            binding.Keeper.IsInteractable = frame.Interactable;
            shop.cat.SetActive(frame.CatActive);
            List<ShopItemController> items = (List<ShopItemController>)belloItemsField.GetValue(shop);
            if (frame.State == BelloShopState.Gone)
            {
                HashSet<byte> remaining = new HashSet<byte>();
                foreach (BelloPrice price in frame.Prices) remaining.Add(price.Index);
                for (int index = 0; index < items.Count; index++)
                    if (items[index] != null && !items[index].Acquired && !remaining.Contains((byte)index))
                        items[index].ForceOutOfStock();
            }
            foreach (BelloPrice price in frame.Prices)
            {
                if (price.Index >= items.Count || items[price.Index] == null) continue;
                ShopItemController item = items[price.Index];
                item.CurrentPrice = price.Current;
                item.OverridePrice = price.Override;
                item.Locked = price.Locked;
                if (state != frame.State && frame.State == BelloShopState.Gone && price.Override == 0 && item.SetsFlagOnSteal)
                    GameStatsManager.Instance.SetFlag(item.FlagToSetOnSteal, true);
            }
            tk2dSpriteAnimator animator = binding.Keeper.spriteAnimator;
            if ((byte)frame.State >= (byte)BelloShopState.Hostile)
            {
                binding.PresentationOwned = true;
                binding.Keeper.aiAnimator.enabled = animator.enabled = false;
            }
            binding.Keeper.aiAnimator.FacingDirection = frame.Facing;
            if (frame.Clip.Length != 0)
            {
                tk2dSpriteAnimationClip clip = animator.GetClipByName(frame.Clip);
                if (clip != null)
                {
                    int animationFrame = Mathf.Min(frame.AnimationFrame, clip.frames.Length - 1);
                    if (animator.CurrentClip != clip) animator.Play(clip, 0f, 0f, true);
                    animator.SetFrame(animationFrame, false);
                }
            }
            foreach (PlayerController player in GameManager.Instance.AllPlayers)
                if (player != null) player.ForceRefreshInteractable = true;
        }

        private static bool BelloTargetRigidbodyPrefix(BehaviorSpeculator __instance, ref SpeculativeRigidbody __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return true;
            foreach (BelloBinding binding in plugin.belloBindings.Values)
                if (binding.Shop != null && binding.Keeper.behaviorSpeculator == __instance
                    && ReadBelloState(binding.Shop) == BelloShopState.Hostile)
                { __result = binding.Target; return false; }
            return true;
        }

        private static bool BelloTargetVelocityPrefix(BehaviorSpeculator __instance, ref Vector2 __result)
        {
            SpeculativeRigidbody target = null;
            if (BelloTargetRigidbodyPrefix(__instance, ref target)) return true;
            __result = target != null ? target.Velocity : Vector2.zero;
            return false;
        }

        private static void BelloBankProjectilePostfix(AIBulletBank __instance, string bulletName, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient || __result == null) return;
            foreach (BelloBinding binding in plugin.belloBindings.Values)
            {
                if (binding.Shop == null || (__instance != binding.Keeper.bulletBank
                    && __instance.gameActor != binding.Keeper)) continue;
                AIBulletBank.Entry entry = __instance.GetBullet(bulletName);
                if (entry == null || entry.BulletObject == null) return;
                uint resource = TrapBulletResourceHash(entry.BulletObject);
                plugin.RegisterHostProjectile(__result.GetComponent<Projectile>(), TrapOwnerFamily, 0,
                    (ushort)resource, (byte)(resource >> 16), (byte)(resource >> 24));
                return;
            }
        }

        private void IndexBelloBulletTemplates()
        {
            foreach (BaseShopController shop in StaticReferenceManager.AllShops)
            {
                if (shop == null || shop.cat == null || shop.baseShopType != BaseShopController.AdditionalShopType.NONE) continue;
                TalkDoerLite keeper = (TalkDoerLite)belloKeeperField.GetValue(shop);
                if (keeper == null || keeper.bulletBank == null) continue;
                foreach (AIBulletBank.Entry entry in keeper.bulletBank.Bullets)
                {
                    if (entry.BulletObject == null) continue;
                    uint resource = TrapBulletResourceHash(entry.BulletObject);
                    Projectile prefab = entry.BulletObject.GetComponent<Projectile>();
                    if (prefab != null)
                    {
                        trapBulletTemplates[resource] = prefab;
                        trapBulletKinds[resource] = TrapBulletKindBank;
                        belloBulletResources.Add(resource);
                    }
                }
            }
        }

        private static void BelloBulletIndexPostfix(bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__result && plugin != null && plugin.sessionStarted) plugin.IndexBelloBulletTemplates();
        }

        private void ApplyBelloProjectileOwner(NetworkProjectile state)
        {
            if (IsTrapOwner(state.owner) && state.projectile != null
                && belloBulletResources.Contains(TrapBulletHash(state)))
                state.projectile.OwnerName = StringTableManager.GetEnemiesString("#JUSTICE_ENCNAME");
        }

        private void RemoveBelloParticipant(int slot)
        {
            belloRemoteFiring.Remove(slot);
        }

        private void ClearBelloReactions()
        {
            foreach (BelloBinding binding in belloBindings.Values)
                if (binding.Keeper != null)
                {
                    if (binding.PresentationOwned)
                    {
                        binding.Keeper.aiAnimator.enabled = binding.AnimatorEnabled;
                        binding.Keeper.spriteAnimator.enabled = binding.SpriteAnimatorEnabled;
                    }
                    if (binding.Keeper.bulletBank.FixedPlayerRigidbody == binding.Target)
                        binding.Keeper.bulletBank.FixedPlayerRigidbody = null;
                }
            belloBindings.Clear();
            belloRemoteFiring.Clear();
            belloReactions.Clear();
            belloBulletResources.Clear();
            belloLastLocalFact = new BelloFiringFact();
            belloFiringSequence = belloReactionSequence = 0;
            belloLocalPublishAt = 0f;
            belloGoneReplay = null;
        }
    }
}
