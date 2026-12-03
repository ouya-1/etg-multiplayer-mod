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
            internal bool? InitialLit;
            internal int Repeats;
            internal float ResendAt;
        }
        private static readonly List<TorchBinding> torchBindings = new List<TorchBinding>();
        private readonly Dictionary<int, TorchEvent> torchStates = new Dictionary<int, TorchEvent>();
        private const float TorchRepairInterval = 10f;
        private int torchResendCursor;
        private static readonly FieldInfo torchLitField = AccessTools.Field(typeof(TorchController), "m_isLit");
        private static readonly MethodInfo torchCollision = AccessTools.Method(typeof(TorchController), "AnyCollision");

        private void InstallTorchHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TorchController), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TorchStartPostfix"));
            harmony.Patch(AccessTools.Method(typeof(TorchController), "OnEnterTrigger"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TorchTriggerPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TorchTriggerTranspiler"));
        }

        public static void TorchStartPostfix(TorchController __instance)
        {
            Dungeon dungeon = GameManager.Instance.Dungeon;
            foreach (TorchBinding binding in torchBindings)
                if (binding.Torch == __instance && binding.Dungeon == dungeon) return;
            torchBindings.Add(new TorchBinding { Torch = __instance, Dungeon = dungeon,
                Id = EnvironmentId(TorchWire.EnvironmentKind, __instance), InitialLit = (bool)torchLitField.GetValue(__instance),
                ResendAt = Time.unscaledTime + TorchRepairInterval });
        }

        public static bool TorchTriggerPrefix(TorchController __instance, CollisionData __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;

            SpeculativeRigidbody other = __2.OtherRigidbody;
            Projectile projectile = other ? other.projectile : null;
            if (!plugin.IsClient) return !IsShadowProjectile(projectile);
            if (!projectile || !__instance.specRigidbody) return false;
            if (__instance.m_isLit)
                __instance.sparkVfx.SpawnAtPosition(__instance.specRigidbody.UnitCenter);
            if (projectile.Owner && projectile.Owner == GameManager.Instance.PrimaryPlayer)
                SubmitTorchCollision(__instance, projectile, true);
            return false;
        }

        public static IEnumerable<CodeInstruction> TorchTriggerTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ObserveNativeTorchCollision");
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

        private static void ObserveNativeTorchCollision(TorchController torch, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            bool before = (bool)torchLitField.GetValue(torch);
            torchCollision.Invoke(torch, new object[] { projectile });
            if (plugin != null && plugin.sessionStarted && plugin.hosting && plugin.EnvironmentSceneReady()
                && before != (bool)torchLitField.GetValue(torch)) plugin.PublishTorch(torch, projectile.LastVelocity);
        }

        public static void SubmitTorchCollision(TorchController torch, Projectile projectile, bool triggerHit = false)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!triggerHit && (plugin == null || !plugin.IsClient || !plugin.sessionStarted))
            {
                ObserveNativeTorchCollision(torch, projectile);
                return;
            }
            if (plugin == null || !plugin.EnvironmentSceneReady() || !plugin.TransportReady || !plugin.HasManualPeer) return;
            if (!TorchCollisionCanChangeState(torch, projectile.damageTypes, triggerHit)
                && !(triggerHit && torch.m_isLit && (torch.deployGoop || torch.igniteGoop))) return;
            uint transaction = ++plugin.environmentRequestCounter;
            if (transaction == 0) transaction = ++plugin.environmentRequestCounter;
            Vector3 position = torch.transform.position;
            TorchEvent value = new TorchEvent { Id = EnvironmentId(TorchWire.EnvironmentKind, torch), Revision = transaction,
                X = position.x, Y = position.y, DamageTypes = (int)projectile.damageTypes | (triggerHit ? 0 : TorchWire.BeamHitFlag),
                VelocityX = projectile.LastVelocity.x, VelocityY = projectile.LastVelocity.y, Slot = plugin.mySlot, Request = true };
            plugin.DispatchEnvironmentRequest(TorchWire.Build(value, ProtocolRevision), value.Id, transaction);
        }

        private static bool TorchCollisionCanChangeState(TorchController torch, CoreDamageTypes damage, bool triggerHit)
        {
            bool douses = torch.anyProjectileBreaks || (damage & CoreDamageTypes.Water) != 0;
            bool relights = torch.canBeRelit && (damage & CoreDamageTypes.Fire) != 0;
            if (triggerHit) return douses || relights;
            return torch.m_isLit ? douses : relights;
        }

        private void PublishTorch(TorchController torch, Vector2 velocity, bool baseline = false)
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
            foreach (TorchBinding binding in torchBindings)
                if (binding.Torch == torch && binding.Dungeon == GameManager.Instance.Dungeon)
                {
                    binding.Repeats = baseline ? 0 : 2;
                    binding.ResendAt = Time.unscaledTime + (baseline ? TorchRepairInterval : 0.75f);
                    break;
                }
            BroadcastWorldPacket(TorchWire.Build(value, ProtocolRevision));
        }

        private byte ApplyTorchRequest(TorchEvent value)
        {
            bool beamHit = (value.DamageTypes & TorchWire.BeamHitFlag) != 0;
            foreach (TorchBinding binding in torchBindings)
            {
                TorchController torch = binding.Torch;
                if (torch == null || binding.Dungeon != GameManager.Instance.Dungeon || binding.Id != value.Id || !torch.specRigidbody) continue;
                bool lit = (bool)torchLitField.GetValue(torch);
                if (lit && !beamHit)
                {
                    torch.sparkVfx.SpawnAtPosition(torch.specRigidbody.UnitCenter);
                    if (torch.deployGoop)
                        DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(torch.goopToDeploy)
                            .TimedAddGoopCircle(torch.specRigidbody.UnitBottomCenter, torch.goopRadius);
                    if (torch.igniteGoop)
                    {
                        Vector2 center = new Vector2(torch.specRigidbody.UnitCenter.x, torch.transform.position.y);
                        for (int index = 0; index < StaticReferenceManager.AllGoops.Count; index++)
                            StaticReferenceManager.AllGoops[index].IgniteGoopCircle(center, torch.igniteRadius);
                    }
                }
                bool water = (value.DamageTypes & (int)CoreDamageTypes.Water) != 0;
                bool fire = (value.DamageTypes & (int)CoreDamageTypes.Fire) != 0;
                bool next = lit;
                if (lit && (water || torch.anyProjectileBreaks)) next = false;
                else if (!lit && torch.canBeRelit && fire) next = true;
                if (next != lit)
                {
                    Vector2 velocity = new Vector2(value.VelocityX, value.VelocityY);
                    TorchApply(torch, next, velocity);
                    PublishTorch(torch, velocity);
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
                if (binding.Dungeon != GameManager.Instance.Dungeon
                    || (binding.Torch == null && (IsClient || !torchStates.ContainsKey(binding.Id))))
                {
                    torchBindings.RemoveAt(index);
                    continue;
                }
                if (binding.Torch == null) continue;
                TorchEvent value;
                bool known = torchStates.TryGetValue(binding.Id, out value);
                if (IsClient)
                {
                    if (known) TorchApply(binding.Torch, value.Lit, new Vector2(value.VelocityX, value.VelocityY));
                }
                else if (hosting)
                {
                    bool lit = (bool)torchLitField.GetValue(binding.Torch);
                    if (known ? value.Lit != lit : binding.InitialLit.HasValue && binding.InitialLit.Value != lit)
                        PublishTorch(binding.Torch, Vector2.zero);
                    else if (!known && !binding.InitialLit.HasValue)
                    {
                        binding.InitialLit = lit;
                        binding.ResendAt = Time.unscaledTime + TorchRepairInterval;
                    }
                }
            }
            if (!IsClient && hosting) ResendTorchStates();
        }

        private void ResendTorchStates()
        {
            int remaining = torchBindings.Count, budget = 8;
            float now = Time.unscaledTime;
            while (remaining-- > 0 && budget > 0)
            {
                if (torchResendCursor >= torchBindings.Count) torchResendCursor = 0;
                TorchBinding binding = torchBindings[torchResendCursor++];
                if (now < binding.ResendAt) continue;
                TorchEvent value;
                if (torchStates.TryGetValue(binding.Id, out value))
                {
                    if (binding.Repeats > 0) binding.Repeats--;
                    binding.ResendAt = now + (binding.Repeats > 0 ? 0.75f : TorchRepairInterval);
                    BroadcastWorldPacket(TorchWire.Build(value, ProtocolRevision));
                }
                else if (binding.Torch != null) PublishTorch(binding.Torch, Vector2.zero, true);
                else continue;
                budget--;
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
