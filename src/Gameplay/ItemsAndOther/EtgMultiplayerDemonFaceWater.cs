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
        private sealed class DemonFaceWaterBinding
        {
            internal DemonFaceController Face;
            internal Dungeon Dungeon;
            internal int Id;
        }
        private static readonly List<DemonFaceWaterBinding> demonFaceWaterBindings = new List<DemonFaceWaterBinding>();
        private static readonly MethodInfo demonFaceWaterHit = AccessTools.Method(typeof(DemonFaceController), "HitWithWater");
        private static readonly FieldInfo demonFaceWaterDrunk = AccessTools.Field(typeof(DemonFaceController),
            "m_hasDrunkDeeplyFromTheSweetSweetWaters");

        private void InstallDemonFaceWaterHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DemonFaceController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DemonFaceWaterStartPostfix"));
            harmony.Patch(AccessTools.Method(typeof(DemonFaceController), "HandleTrigger"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DemonFaceWaterTriggerTranspiler"));
            harmony.Patch(demonFaceWaterHit,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DemonFaceWaterHitPostfix"));
        }

        public static void DemonFaceWaterStartPostfix(DemonFaceController __instance)
        {
            demonFaceWaterBindings.Add(new DemonFaceWaterBinding { Face = __instance,
                Dungeon = GameManager.Instance.Dungeon, Id = EnvironmentId(DemonFaceWaterWire.EnvironmentKind, __instance) });
        }

        public static IEnumerable<CodeInstruction> DemonFaceWaterTriggerTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SubmitDemonFaceWater");
            foreach (CodeInstruction instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && Equals(instruction.operand, demonFaceWaterHit))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        public static void SubmitDemonFaceWater(DemonFaceController face)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient)
            {
                demonFaceWaterHit.Invoke(face, null);
                return;
            }
            if ((bool)demonFaceWaterDrunk.GetValue(face) || !plugin.EnvironmentSceneReady()
                || !plugin.TransportReady || !plugin.HasManualPeer) return;
            int id = EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face);
            foreach (ClientEnvironmentRequest pending in plugin.environmentState.pendingEnvironmentRequests.Values)
                if (pending.id == id) return;
            foreach (byte[] pending in plugin.environmentState.pendingEnvironmentSends)
                if (BitConverter.ToInt32(pending, 8) == id) return;
            uint transaction = plugin.ResolveEnvironmentTransaction();
            Vector3 position = face.transform.position;
            DemonFaceWaterEvent value = new DemonFaceWaterEvent { Id = id, Sequence = transaction,
                X = position.x, Y = position.y, Slot = plugin.mySlot, Request = true };
            plugin.DispatchEnvironmentRequest(DemonFaceWaterWire.Build(value, ProtocolRevision), id, transaction);
        }

        public static void DemonFaceWaterHitPostfix(DemonFaceController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || !plugin.EnvironmentSceneReady() || !(bool)demonFaceWaterDrunk.GetValue(__instance)) return;
            plugin.PublishDemonFaceWater(__instance, EnvironmentId(DemonFaceWaterWire.EnvironmentKind, __instance));
        }

        private void PublishDemonFaceWater(DemonFaceController face, int id)
        {
            if (environmentState.environmentStates.ContainsKey(id)) return;
            EnvironmentState state = new EnvironmentState { id = id, kind = DemonFaceWaterWire.EnvironmentKind,
                revision = 1, position = face.transform.position, terminalTrigger = true };
            environmentState.environmentStates[id] = state;
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value)
        {
            foreach (DemonFaceWaterBinding binding in demonFaceWaterBindings)
            {
                if (binding.Face == null || binding.Dungeon != GameManager.Instance.Dungeon || binding.Id != value.Id) continue;
                if ((bool)demonFaceWaterDrunk.GetValue(binding.Face))
                {
                    PublishDemonFaceWater(binding.Face, binding.Id);
                    return EnvironmentAckTerminal;
                }
                demonFaceWaterHit.Invoke(binding.Face, null);
                return EnvironmentAckApplied;
            }
            return EnvironmentAckUnknown;
        }

        private void HandleDemonFaceWaterState(DemonFaceWaterEvent value)
        {
            if (value.Request) return;
            ClearPendingEnvironmentRequestsForObject(value.Id);
            environmentState.environmentStates[value.Id] = new EnvironmentState { id = value.Id, kind = DemonFaceWaterWire.EnvironmentKind,
                revision = value.Sequence, position = new Vector2(value.X, value.Y),
                lastStatus = EnvironmentTriggered, terminalTrigger = true };
            TickDemonFaceWater();
        }

        private void TickDemonFaceWater()
        {
            for (int index = demonFaceWaterBindings.Count - 1; index >= 0; index--)
            {
                DemonFaceWaterBinding binding = demonFaceWaterBindings[index];
                if (binding.Face == null || binding.Dungeon != GameManager.Instance.Dungeon)
                {
                    demonFaceWaterBindings.RemoveAt(index);
                    continue;
                }
                if (IsClient)
                {
                    if (environmentState.environmentStates.ContainsKey(binding.Id)) demonFaceWaterDrunk.SetValue(binding.Face, true);
                }
                else if (hosting && (bool)demonFaceWaterDrunk.GetValue(binding.Face))
                    PublishDemonFaceWater(binding.Face, binding.Id);
            }
        }
    }
}
