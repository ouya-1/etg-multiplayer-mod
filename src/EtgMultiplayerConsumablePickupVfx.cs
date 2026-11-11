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
        private uint consumablePickupVfxSequence, consumablePickupVfxSeen;
        private bool hasConsumablePickupVfxSeen;

        private void InstallConsumablePickupVfxHooks(Harmony harmony)
        {
            HarmonyMethod transpiler = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ConsumablePickupVfxTranspiler");
            harmony.Patch(AccessTools.Method(typeof(HealthPickup), "Pickup", new[] { typeof(PlayerController) }),
                transpiler: transpiler);
            harmony.Patch(AccessTools.Method(typeof(AmmoPickup), "Pickup", new[] { typeof(PlayerController) }),
                transpiler: transpiler);
        }

        public static IEnumerable<CodeInstruction> ConsumablePickupVfxTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo original = AccessTools.Method(typeof(GameActor), "PlayEffectOnActor",
                new[] { typeof(GameObject), typeof(Vector3), typeof(bool), typeof(bool), typeof(bool) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayConsumablePickupVfx");
            foreach (CodeInstruction instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && Equals(instruction.operand, original))
                {
                    CodeInstruction loadPickup = new CodeInstruction(OpCodes.Ldarg_0);
                    loadPickup.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return loadPickup;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        public static GameObject PlayConsumablePickupVfx(GameActor actor, GameObject effect, Vector3 offset,
            bool attached, bool alreadyMiddleCenter, bool useHitbox, PickupObject pickup)
        {
            GameObject spawned = actor.PlayEffectOnActor(effect, offset, attached, alreadyMiddleCenter, useHitbox);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.LocalVitalsReady() || actor != GameManager.Instance.PrimaryPlayer)
                return spawned;
            ConsumablePickupVfxKind kind;
            HealthPickup health = pickup as HealthPickup;
            AmmoPickup ammo = pickup as AmmoPickup;
            if (health != null && (pickup.PickupObjectId == 73 || pickup.PickupObjectId == 85
                || pickup.PickupObjectId == 120))
            {
                if (effect == health.healVFX) kind = ConsumablePickupVfxKind.Healing;
                else if (effect == health.armorVFX) kind = ConsumablePickupVfxKind.Armor;
                else return spawned;
            }
            else if (ammo != null && (pickup.PickupObjectId == 78 || pickup.PickupObjectId == 600)
                && effect == ammo.pickupVFX) kind = ConsumablePickupVfxKind.Ammo;
            else return spawned;
            if (++plugin.consumablePickupVfxSequence == 0) ++plugin.consumablePickupVfxSequence;
            ConsumablePickupVfxEvent value = new ConsumablePickupVfxEvent {
                Slot = plugin.IsClient ? plugin.mySlot : (byte)0, Kind = kind,
                PickupId = (ushort)pickup.PickupObjectId, Sequence = plugin.consumablePickupVfxSequence
            };
            byte[] packet = ConsumablePickupVfxWire.Build(value, ProtocolRevision);
            if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer);
            else plugin.BroadcastWorldPacket(packet);
            return spawned;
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
            if (hasConsumablePickupVfxSeen && unchecked((int)(value.Sequence - consumablePickupVfxSeen)) <= 0)
                return;
            hasConsumablePickupVfxSeen = true;
            consumablePickupVfxSeen = value.Sequence;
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
            GameObject prefab = value.Kind == ConsumablePickupVfxKind.Ammo
                ? ((AmmoPickup)pickup).pickupVFX : value.Kind == ConsumablePickupVfxKind.Healing
                    ? ((HealthPickup)pickup).healVFX : ((HealthPickup)pickup).armorVFX;
            if (prefab == null) return;
            GameObject spawned = SpawnManager.SpawnVFX(prefab, ignoresPools: true);
            tk2dBaseSprite sprite = spawned.GetComponent<tk2dBaseSprite>();
            sprite.PlaceAtPositionByAnchor(body.WorldCenter.ToVector3ZUp(), tk2dBaseSprite.Anchor.MiddleCenter);
            spawned.transform.parent = ghost.transform;
            sprite.HeightOffGround = 0.2f;
            body.AttachRenderer(sprite);
            spawned.transform.localPosition = spawned.transform.localPosition.QuantizeFloor(0.0625f);
        }
    }
}
