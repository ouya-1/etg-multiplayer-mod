using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public struct ConsumablePickupVfxScope
        {
            public bool entered;
            public PickupObject previousPickup;
            public PlayerController previousPlayer;
        }

        private static PickupObject activeConsumablePickupVfx;
        private static PlayerController activeConsumablePickupPlayer;
        private uint consumablePickupVfxSequence;
        private readonly ConsumablePickupVfxSeenCore consumablePickupVfxGate = new ConsumablePickupVfxSeenCore();

        private sealed class ConsumablePickupVfxSeenCore
        {
            private bool hasConsumablePickupVfxSeen;
            private uint consumablePickupVfxSeen;

            internal bool TryAccept(uint sequence)
            {
                if (hasConsumablePickupVfxSeen && unchecked((int)(sequence - consumablePickupVfxSeen)) <= 0) return false;
                hasConsumablePickupVfxSeen = true;
                consumablePickupVfxSeen = sequence;
                return true;
            }

            internal void Reset()
            {
                hasConsumablePickupVfxSeen = false;
            }
        }

        private void InstallConsumablePickupVfxHooks(Harmony harmony)
        {
            HarmonyMethod prefix = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConsumablePickupVfxPrefix");
            HarmonyMethod finalizer = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConsumablePickupVfxFinalizer");
            harmony.Patch(AccessTools.Method(typeof(HealthPickup), "Pickup", new[] { typeof(PlayerController) }),
                prefix: prefix, finalizer: finalizer);
            harmony.Patch(AccessTools.Method(typeof(AmmoPickup), "Pickup", new[] { typeof(PlayerController) }),
                prefix: prefix, finalizer: finalizer);
            harmony.Patch(AccessTools.Method(typeof(GameActor), "PlayEffectOnActor",
                new[] { typeof(GameObject), typeof(Vector3), typeof(bool), typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConsumablePickupVfxPlayEffectPostfix"));
        }

        public static void ConsumablePickupVfxPrefix(PickupObject __instance, PlayerController player, out ConsumablePickupVfxScope __state)
        {
            __state.entered = true;
            __state.previousPickup = activeConsumablePickupVfx;
            __state.previousPlayer = activeConsumablePickupPlayer;
            activeConsumablePickupVfx = __instance;
            activeConsumablePickupPlayer = player;
        }

        public static void ConsumablePickupVfxFinalizer(ConsumablePickupVfxScope __state)
        {
            if (!__state.entered) return;
            activeConsumablePickupVfx = __state.previousPickup;
            activeConsumablePickupPlayer = __state.previousPlayer;
        }

        public static void ConsumablePickupVfxPlayEffectPostfix(GameActor __instance, GameObject effect)
        {
            if (floorSweepSilentDepth > 0) return;
            PickupObject pickup = activeConsumablePickupVfx;
            if (pickup == null || effect == null || __instance != activeConsumablePickupPlayer) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.LocalVitalsReady() || __instance != GameManager.Instance.PrimaryPlayer)
                return;
            ConsumablePickupVfxKind kind;
            HealthPickup health = pickup as HealthPickup;
            AmmoPickup ammo = pickup as AmmoPickup;
            if (health != null && (pickup.PickupObjectId == 73 || pickup.PickupObjectId == 85
                || pickup.PickupObjectId == 120))
            {
                if (effect == health.healVFX) kind = ConsumablePickupVfxKind.Healing;
                else if (effect == health.armorVFX) kind = ConsumablePickupVfxKind.Armor;
                else return;
            }
            else if (ammo != null && (pickup.PickupObjectId == 78 || pickup.PickupObjectId == 600)
                && effect == ammo.pickupVFX) kind = ConsumablePickupVfxKind.Ammo;
            else return;
            if (++plugin.consumablePickupVfxSequence == 0) ++plugin.consumablePickupVfxSequence;
            ConsumablePickupVfxEvent value = new ConsumablePickupVfxEvent {
                Slot = plugin.IsClient ? plugin.mySlot : (byte)0, Kind = kind,
                PickupId = (ushort)pickup.PickupObjectId, Sequence = plugin.consumablePickupVfxSequence
            };
            byte[] packet = ConsumablePickupVfxWire.Build(value, ProtocolRevision);
            if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer);
            else plugin.BroadcastWorldPacket(packet);
        }

        private void HandleConsumablePickupVfxUplink(byte[] packet, Peer connection)
        {
            ConsumablePickupVfxEvent value = ConsumablePickupVfxWire.Read(packet);
            if (value.Slot != connection.assignedSlot || (connection.hasConsumablePickupVfxSequence
                && unchecked((int)(value.Sequence - connection.consumablePickupVfxSequence)) <= 0)) return;
            connection.hasConsumablePickupVfxSequence = true;
            connection.consumablePickupVfxSequence = value.Sequence;
            if (++consumablePickupVfxSequence == 0) ++consumablePickupVfxSequence;
            value.Sequence = consumablePickupVfxSequence;
            BroadcastWorldPacket(ConsumablePickupVfxWire.Build(value, ProtocolRevision));
            ReplayConsumablePickupVfx(value);
        }

        private void HandleConsumablePickupVfx(byte[] packet)
        {
            ConsumablePickupVfxEvent value = ConsumablePickupVfxWire.Read(packet);
            if (!consumablePickupVfxGate.TryAccept(value.Sequence)) return;
            if (value.Slot != mySlot) ReplayConsumablePickupVfx(value);
        }

        private void ReplayConsumablePickupVfx(ConsumablePickupVfxEvent value)
        {
            GameObject ghost = null;
            int key = 0;
            foreach (KeyValuePair<int, Peer> entry in remotePlayers)
            {
                if (entry.Value.assignedSlot != value.Slot) continue;
                key = entry.Key;
                ghosts.TryGetValue(key, out ghost);
                break;
            }
            tk2dBaseSprite body = BodySpriteFor(key, ghost);
            if (body == null) return;
            PickupObject pickup = PickupObjectDatabase.GetById(value.PickupId);
            if (pickup == null) return;
            GameObject prefab = null;
            if (value.Kind == ConsumablePickupVfxKind.Ammo)
            {
                AmmoPickup ammo = pickup as AmmoPickup;
                if (ammo != null) prefab = ammo.pickupVFX;
            }
            else
            {
                HealthPickup health = pickup as HealthPickup;
                if (health != null)
                    prefab = value.Kind == ConsumablePickupVfxKind.Healing ? health.healVFX : health.armorVFX;
            }
            if (prefab == null) return;
            GameObject spawned = SpawnManager.SpawnVFX(prefab, ignoresPools: true);
            if (spawned == null) return;
            tk2dBaseSprite sprite = spawned.GetComponent<tk2dBaseSprite>();
            if (sprite == null)
            {
                UnityEngine.Object.Destroy(spawned);
                return;
            }
            sprite.PlaceAtPositionByAnchor(body.WorldCenter.ToVector3ZUp(), tk2dBaseSprite.Anchor.MiddleCenter);
            spawned.transform.parent = ghost.transform;
            sprite.HeightOffGround = 0.2f;
            body.AttachRenderer(sprite);
            spawned.transform.localPosition = spawned.transform.localPosition.QuantizeFloor(0.0625f);
        }
    }
}
