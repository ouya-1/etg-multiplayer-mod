using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ArmorDropSequenceGateCore
    {
        private uint outgoing;
        private Receiver downstream;

        internal struct Receiver
        {
            private bool seen;
            private uint previous;

            internal bool TryAccept(uint sequence)
            {
                if (seen && unchecked((int)(sequence - previous)) <= 0) return false;
                seen = true;
                previous = sequence;
                return true;
            }

            internal void ResetSeen() { seen = false; }
        }

        internal uint NextSequence()
        {
            outgoing = outgoing == uint.MaxValue ? 1u : outgoing + 1u;
            return outgoing;
        }

        internal bool ShouldReplay(uint sequence, int slot, int localSlot)
        {
            return downstream.TryAccept(sequence) && slot != localSlot;
        }

        internal void ResetSeen() { downstream.ResetSeen(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerArmorDrop = PlayerArmorDropWire.Message;
        private readonly ArmorDropSequenceGateCore armorDropSequenceGate = new ArmorDropSequenceGateCore();

        public static IEnumerable<CodeInstruction> PlayerArmorDropTranspiler(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            MethodInfo trigger = AccessTools.Method(typeof(DebrisObject), "Trigger",
                new Type[] { typeof(Vector3), typeof(float), typeof(float) });
            FieldInfo prefabField = AccessTools.Field(typeof(PlayerController), "lostAllArmorVFX");
            LocalBuilder prefab = generator.DeclareLocal(typeof(GameObject));
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, prefabField))
                {
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Stloc, prefab);
                }
                else if ((instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call)
                    && Equals(instruction.operand, trigger))
                {
                    CodeInstruction loadPrefab = new CodeInstruction(OpCodes.Ldloc, prefab);
                    loadPrefab.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return loadPrefab;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerArmorDropTrigger");
                    yield return instruction;
                }
                else yield return instruction;
            }
        }

        public static void PlayerArmorDropTrigger(DebrisObject debris, Vector3 force, float height,
            float angularVelocityModifier, GameObject prefab, PlayerController player)
        {
            debris.Trigger(force, height, angularVelocityModifier);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.LocalVitalsReady() || player != GameManager.Instance.PrimaryPlayer
                || player.characterIdentity != PlayableCharacters.Soldier) return;
            PlayerController marine = ((GameObject)BraveResources.Load("PlayerMarine")).GetComponent<PlayerController>();
            Vector3 position = debris.transform.position;
            PlayerArmorDropEvent value = new PlayerArmorDropEvent {
                Slot = plugin.IsClient ? plugin.mySlot : (byte)0,
                Alternate = prefab == marine.lostAllArmorAltVfx, Sequence = plugin.armorDropSequenceGate.NextSequence(),
                X = position.x, Y = position.y, Z = position.z, Height = height, Spin = debris.angularVelocity
            };
            byte[] packet = PlayerArmorDropWire.Build(value, ProtocolRevision);
            if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer);
            else plugin.BroadcastWorldPacket(packet);
        }

        private void HandlePlayerArmorDropUplink(byte[] packet, Peer connection)
        {
            PlayerArmorDropEvent value = PlayerArmorDropWire.Read(packet);
            if (value.Slot != connection.assignedSlot || !connection.armorDrops.TryAccept(value.Sequence)) return;
            value.Sequence = armorDropSequenceGate.NextSequence();
            BroadcastWorldPacket(PlayerArmorDropWire.Build(value, ProtocolRevision));
            ReplayPlayerArmorDrop(value);
        }

        private void HandlePlayerArmorDrop(byte[] packet)
        {
            PlayerArmorDropEvent value = PlayerArmorDropWire.Read(packet);
            if (armorDropSequenceGate.ShouldReplay(value.Sequence, value.Slot, mySlot)) ReplayPlayerArmorDrop(value);
        }

        private static void ReplayPlayerArmorDrop(PlayerArmorDropEvent value)
        {
            PlayerController marine = ((GameObject)BraveResources.Load("PlayerMarine")).GetComponent<PlayerController>();
            GameObject prefab = value.Alternate ? marine.lostAllArmorAltVfx : marine.lostAllArmorVFX;
            GameObject spawned = SpawnManager.SpawnDebris(prefab, new Vector3(value.X, value.Y, value.Z), Quaternion.identity);
            DebrisObject debris = spawned.GetComponent<DebrisObject>();
            debris.Trigger(Vector3.zero, value.Height, 0f);
            debris.angularVelocity = value.Spin;
        }
    }
}
