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
        private sealed class TorchBinding
        {
            internal TorchController Torch;
            internal Dungeon Dungeon;
            internal int Id;
        }
        private static readonly List<TorchBinding> torchBindings = new List<TorchBinding>();
        private readonly Dictionary<int, TorchEvent> torchStates = new Dictionary<int, TorchEvent>();
        private static readonly FieldInfo torchLitField = AccessTools.Field(typeof(TorchController), "m_isLit");
        private static readonly MethodInfo torchCollision = AccessTools.Method(typeof(TorchController), "AnyCollision");

        private void InstallTorchHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TorchController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TorchStartPostfix"));
            harmony.Patch(AccessTools.Method(typeof(TorchController), "OnEnterTrigger"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TorchTriggerTranspiler"));
        }

        public static void TorchStartPostfix(TorchController __instance)
        {
            torchBindings.Add(new TorchBinding { Torch = __instance, Dungeon = GameManager.Instance.Dungeon,
                Id = EnvironmentId(TorchWire.EnvironmentKind, __instance) });
        }

        public static IEnumerable<CodeInstruction> TorchTriggerTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SubmitTorchCollision");
            foreach (CodeInstruction instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && Equals(instruction.operand, torchCollision))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        public static void SubmitTorchCollision(TorchController torch, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient)
            {
                bool before = (bool)torchLitField.GetValue(torch);
                torchCollision.Invoke(torch, new object[] { projectile });
                if (plugin != null && plugin.sessionStarted && plugin.hosting && plugin.EnvironmentSceneReady()
                    && before != (bool)torchLitField.GetValue(torch)) plugin.PublishTorch(torch, projectile.LastVelocity);
                return;
            }
            if (!plugin.EnvironmentSceneReady() || !plugin.TransportReady || !plugin.HasManualPeer) return;
            uint transaction = ++plugin.environmentRequestCounter;
            if (transaction == 0) transaction = ++plugin.environmentRequestCounter;
            Vector3 position = torch.transform.position;
            TorchEvent value = new TorchEvent { Id = EnvironmentId(TorchWire.EnvironmentKind, torch), Revision = transaction,
                X = position.x, Y = position.y, DamageTypes = (int)projectile.damageTypes,
                VelocityX = projectile.LastVelocity.x, VelocityY = projectile.LastVelocity.y, Slot = plugin.mySlot, Request = true };
            plugin.DispatchEnvironmentRequest(TorchWire.Build(value, ProtocolRevision), value.Id, transaction);
        }

        private void PublishTorch(TorchController torch, Vector2 velocity)
        {
            int id = EnvironmentId(TorchWire.EnvironmentKind, torch);
            TorchEvent previous;
            torchStates.TryGetValue(id, out previous);
            uint revision = previous.Revision + 1;
            if (revision == 0) revision = 1;
            Vector3 position = torch.transform.position;
            TorchEvent value = new TorchEvent { Id = id, Revision = revision, X = position.x, Y = position.y,
                VelocityX = velocity.x, VelocityY = velocity.y, Lit = (bool)torchLitField.GetValue(torch) };
            torchStates[id] = value;
            BroadcastWorldPacket(TorchWire.Build(value, ProtocolRevision));
        }

        private byte ApplyTorchRequest(TorchEvent value)
        {
            foreach (TorchBinding binding in torchBindings)
            {
                if (binding.Torch == null || binding.Dungeon != GameManager.Instance.Dungeon || binding.Id != value.Id) continue;
                bool lit = (bool)torchLitField.GetValue(binding.Torch);
                bool water = (value.DamageTypes & (int)CoreDamageTypes.Water) != 0;
                bool fire = (value.DamageTypes & (int)CoreDamageTypes.Fire) != 0;
                bool next = lit;
                if (lit && (water || binding.Torch.anyProjectileBreaks)) next = false;
                else if (!lit && binding.Torch.canBeRelit && fire) next = true;
                if (next != lit)
                {
                    Vector2 velocity = new Vector2(value.VelocityX, value.VelocityY);
                    TorchApply(binding.Torch, next, velocity);
                    PublishTorch(binding.Torch, velocity);
                }
                return EnvironmentAckApplied;
            }
            return EnvironmentAckUnknown;
        }

        private void HandleTorchState(TorchEvent value)
        {
            if (value.Request) return;
            TorchEvent previous;
            if (torchStates.TryGetValue(value.Id, out previous) && unchecked((int)(value.Revision - previous.Revision)) <= 0) return;
            torchStates[value.Id] = value;
            foreach (TorchBinding binding in torchBindings)
                if (binding.Torch != null && binding.Dungeon == GameManager.Instance.Dungeon && binding.Id == value.Id)
                    TorchApply(binding.Torch, value.Lit, new Vector2(value.VelocityX, value.VelocityY));
        }

        private void TickTorches()
        {
            for (int index = torchBindings.Count - 1; index >= 0; index--)
            {
                TorchBinding binding = torchBindings[index];
                if (binding.Torch == null || binding.Dungeon != GameManager.Instance.Dungeon)
                {
                    torchBindings.RemoveAt(index);
                    continue;
                }
                TorchEvent value;
                bool known = torchStates.TryGetValue(binding.Id, out value);
                if (IsClient)
                {
                    if (known) TorchApply(binding.Torch, value.Lit, new Vector2(value.VelocityX, value.VelocityY));
                }
                else if (hosting)
                {
                    if (!known || value.Lit != (bool)torchLitField.GetValue(binding.Torch)) PublishTorch(binding.Torch, Vector2.zero);
                    else BroadcastWorldPacket(TorchWire.Build(value, ProtocolRevision));
                }
            }
        }

        private static void TorchApply(TorchController torch, bool lit, Vector2 sourceVelocity)
        {
            if ((bool)torchLitField.GetValue(torch) == lit) return;
            torchLitField.SetValue(torch, lit);
            for (int index = 0; index < torch.renderers.Length; index++)
            {
                torch.renderers[index].enabled = lit;
                if (lit) torch.visibilityManager.RemoveIgnoredRenderer(torch.renderers[index]);
                else torch.visibilityManager.AddIgnoredRenderer(torch.renderers[index]);
            }
            if (torch.Cell != null && torch.Cell.cellVisualData.lightObject != null)
                torch.Cell.cellVisualData.lightObject.SetActive(lit);
            if (lit)
            {
                torch.douseVfx.DestroyAll();
                torch.flameAnimator.GetComponent<Renderer>().enabled = true;
                torch.flameAnimator.Play(torch.flameAnim);
                return;
            }
            Vector3 point = !torch.douseOffset ? (Vector3)torch.specRigidbody.UnitCenter : torch.douseOffset.position;
            torch.douseVfx.SpawnAtPosition(point, 0f, null, null, null, null, true, null, torch.sprite);
            if (torch.createsShardsOnDouse)
                for (int index = 0; index < torch.douseShards.Length; index++)
                    torch.douseShards[index].SpawnShards(torch.douseOffset.position
                        + (sourceVelocity * -1f).normalized.ToVector3ZUp(), sourceVelocity * -1f,
                        -30f, 30f, 0f, 0.5f, 1f, null);
            if (torch.disappearAfterDouse)
            {
                if (!torch.canBeRelit)
                {
                    if (!string.IsNullOrEmpty(torch.dousedAnim)) torch.flameAnimator.PlayAndDestroyObject(torch.dousedAnim);
                    else UnityEngine.Object.Destroy(torch.flameAnimator.gameObject);
                }
                else if (!string.IsNullOrEmpty(torch.dousedAnim)) torch.flameAnimator.PlayAndDisableRenderer(torch.dousedAnim);
                else torch.flameAnimator.GetComponent<Renderer>().enabled = false;
            }
            else if (!string.IsNullOrEmpty(torch.dousedAnim)) torch.flameAnimator.Play(torch.dousedAnim);
        }
    }
}
