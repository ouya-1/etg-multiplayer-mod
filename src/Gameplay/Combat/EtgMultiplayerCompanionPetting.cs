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
        private sealed class LocalCompanionPet
        {
            internal PlayerController Player;
            internal CompanionProxy Target;
            internal CompanionPetWire.Frame Frame;
            internal bool Started;
            internal float NextSend;
        }

        private sealed class OwnedCompanionPet
        {
            internal CompanionController Companion;
            internal Peer Petter;
            internal CompanionPetWire.Frame Frame;
        }

        private sealed class CompanionPettingState
        {
            public readonly Dictionary<int, OwnedCompanionPet> ownedCompanionPets = new Dictionary<int, OwnedCompanionPet>();
            public LocalCompanionPet localCompanionPet;
            public uint companionPetSequence;
        }

        private readonly CompanionPettingState companionPetting = new CompanionPettingState();
        private static readonly FieldInfo CompanionPetDirection = AccessTools.Field(typeof(PlayerController), "m_petDirection");
        private static readonly FieldInfo CompanionPetQueuedAnimation = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");

        private void InstallCompanionPetHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandlePlayerInput"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetInputTranspiler"));
            harmony.Patch(AccessTools.PropertyGetter(typeof(PlayerController), "IsPetting"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetPlayerStatePostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetPlayerUpdateTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "DidUnstealthyAction"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetPlayerActionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionFollowPlayerBehavior), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetFollowTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(CompanionController), "DoPet"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetNativeStartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CompanionController), "StopPet"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionPetNativeStartPrefix"));
        }

        public static IEnumerable<CodeInstruction> CompanionPetInputTranspiler(IEnumerable<CodeInstruction> original)
        {
            FieldInfo enemies = AccessTools.Field(typeof(StaticReferenceManager), "AllEnemies");
            foreach (CodeInstruction instruction in original)
            {
                if (Equals(instruction.operand, enemies))
                {
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetNativeCandidates"));
                }
                else yield return instruction;
            }
        }

        public static List<AIActor> CompanionPetNativeCandidates(PlayerController player)
        {
            List<AIActor> actors = StaticReferenceManager.AllEnemies;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.CompanionLocalReady() || player != GameManager.Instance.PrimaryPlayer
                || plugin.companionPetting.localCompanionPet != null) return actors;
            foreach (AIActor actor in actors)
            {
                if (actor == null || actor.IsNormalEnemy || actor.CompanionOwner == null) continue;
                CompanionController companion = actor.GetComponent<CompanionController>();
                if (companion != null && companion.CanBePet
                    && Vector2.Distance(player.CenterPosition, companion.specRigidbody.GetUnitCenter(ColliderType.HitBox)) <= 2.5f)
                    return actors;
            }
            foreach (var slot in plugin.companionProxies)
            {
                Peer owner;
                if (!plugin.remotePlayers.TryGetValue(slot.Key, out owner)) continue;
                foreach (CompanionProxy target in slot.Value.Values)
                {
                    if (target.go == null || !target.canBePet
                        || Vector2.Distance(player.CenterPosition, (Vector2)target.go.transform.position + target.petHitboxOffset) > 2.5f)
                        continue;
                    if (++plugin.companionPetting.companionPetSequence == 0) ++plugin.companionPetting.companionPetSequence;
                    var frame = new CompanionPetWire.Frame { Kind = CompanionPetWire.Request,
                        Owner = (byte)slot.Key, Petter = plugin.IsClient ? plugin.mySlot : (byte)0,
                        OwnerBinding = owner.originBinding, PetterBinding = plugin.LocalOriginBinding(),
                        Companion = target.key, Sequence = plugin.companionPetting.companionPetSequence,
                        BodyOffset = player.specRigidbody.UnitCenter - (Vector2)player.transform.position,
                        HitboxOffset = player.CenterPosition - (Vector2)player.transform.position };
                    plugin.companionPetting.localCompanionPet = new LocalCompanionPet { Player = player, Target = target, Frame = frame };
                    plugin.SendCompanionPet(frame);
                    plugin.companionPetting.localCompanionPet.NextSend = Time.unscaledTime + GameplayHeartbeatInterval;
                    return actors;
                }
            }
            return actors;
        }

        public static void CompanionPetPlayerStatePostfix(PlayerController __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.companionPetting.localCompanionPet != null && plugin.companionPetting.localCompanionPet.Started
                && plugin.companionPetting.localCompanionPet.Player == __instance) __result = true;
        }

        public static IEnumerable<CodeInstruction> CompanionPetPlayerUpdateTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo state = AccessTools.PropertyGetter(typeof(PlayerController), "IsPetting");
            foreach (CodeInstruction instruction in original)
            {
                if (Equals(instruction.operand, state))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetNativePlayerState");
                }
                yield return instruction;
            }
        }

        public static bool CompanionPetNativePlayerState(PlayerController player) { return player.m_pettingTarget != null; }

        public static void CompanionPetPlayerActionPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.companionPetting.localCompanionPet != null && plugin.companionPetting.localCompanionPet.Player == __instance)
                plugin.StopLocalCompanionPet(true);
        }

        public static IEnumerable<CodeInstruction> CompanionPetFollowTranspiler(IEnumerable<CodeInstruction> original)
        {
            var instructions = new List<CodeInstruction>(original);
            MethodInfo state = AccessTools.PropertyGetter(typeof(CompanionController), "IsBeingPet");
            FieldInfo petter = AccessTools.Field(typeof(CompanionController), "m_pettingDoer");
            for (int index = 0; index < instructions.Count; index++)
            {
                CodeInstruction instruction = instructions[index];
                if (Equals(instruction.operand, state))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetFollowState");
                }
                else if (Equals(instruction.operand, petter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionPetFollowCenter");
                    index += 2;
                }
                yield return instruction;
            }
        }

        public static bool CompanionPetFollowState(CompanionController companion)
        {
            return companion.IsBeingPet || (Instance != null && Instance.FindOwnedCompanionPet(companion) != null);
        }

        public static Vector2 CompanionPetFollowCenter(CompanionController companion)
        {
            OwnedCompanionPet state = Instance != null ? Instance.FindOwnedCompanionPet(companion) : null;
            return state != null ? (Vector2)state.Petter.netPos + state.Frame.BodyOffset : companion.m_pettingDoer.specRigidbody.UnitCenter;
        }

        private OwnedCompanionPet FindOwnedCompanionPet(CompanionController companion)
        {
            foreach (OwnedCompanionPet state in companionPetting.ownedCompanionPets.Values)
                if (state.Frame.Kind == CompanionPetWire.Started && state.Companion == companion) return state;
            return null;
        }

        public static void CompanionPetNativeStartPrefix(CompanionController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            OwnedCompanionPet state = plugin != null ? plugin.FindOwnedCompanionPet(__instance) : null;
            if (state != null) plugin.EndOwnedCompanionPet(state);
        }

        private void SendCompanionPet(CompanionPetWire.Frame frame)
        {
            byte[] packet = CompanionPetWire.Build(frame, ProtocolRevision);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else RouteCompanionPet(packet, frame);
        }

        private void HandleCompanionPetUplink(byte[] packet, Peer connection)
        {
            CompanionPetWire.Frame frame = CompanionPetWire.ReadValidated(packet);
            bool ownerReply = frame.Kind == CompanionPetWire.Started || frame.Kind == CompanionPetWire.Ended;
            if ((ownerReply ? frame.Owner : frame.Petter) != connection.assignedSlot
                || (ownerReply ? frame.OwnerBinding : frame.PetterBinding) != connection.originBinding
                || currentEnvelopeBinding != connection.originBinding) return;
            RouteCompanionPet(packet, frame);
        }

        private void RouteCompanionPet(byte[] packet, CompanionPetWire.Frame frame)
        {
            bool ownerReply = frame.Kind == CompanionPetWire.Started || frame.Kind == CompanionPetWire.Ended;
            byte target = ownerReply ? frame.Petter : frame.Owner;
            uint binding = ownerReply ? frame.PetterBinding : frame.OwnerBinding;
            if (target == 0)
            {
                if (binding == LocalOriginBinding()) ApplyCompanionPet(frame);
                return;
            }
            Peer peer = FindPeerBySlot(target);
            if (peer != null && peer.originBinding == binding)
                SendWrappedPoseForOrigin(packet, (ushort)hostFloorCounter,
                    ownerReply ? frame.OwnerBinding : frame.PetterBinding, peer.handle);
        }

        private void HandleCompanionPet(byte[] packet)
        {
            CompanionPetWire.Frame frame = CompanionPetWire.ReadValidated(packet);
            bool ownerReply = frame.Kind == CompanionPetWire.Started || frame.Kind == CompanionPetWire.Ended;
            if ((ownerReply ? frame.Petter : frame.Owner) != mySlot
                || (ownerReply ? frame.PetterBinding : frame.OwnerBinding) != LocalOriginBinding()
                || (ownerReply ? frame.OwnerBinding : frame.PetterBinding) != currentEnvelopeBinding) return;
            ApplyCompanionPet(frame);
        }

        private void ApplyCompanionPet(CompanionPetWire.Frame frame)
        {
            if (frame.Kind == CompanionPetWire.Started || frame.Kind == CompanionPetWire.Ended)
            {
                LocalCompanionPet local = companionPetting.localCompanionPet;
                if (local == null || local.Frame.Sequence != frame.Sequence || local.Frame.OwnerBinding != frame.OwnerBinding
                    || local.Frame.Companion != frame.Companion || local.Frame.Owner != frame.Owner) return;
                if (frame.Kind == CompanionPetWire.Ended) { StopLocalCompanionPet(false); return; }
                if (local.Frame.Kind == CompanionPetWire.Stop) { SendCompanionPet(local.Frame); return; }
                if (local.Started) return;
                if (local.Target.go == null || local.Player == null || local.Player.IsGhost
                    || (local.Player.CurrentInputState != PlayerInputState.AllInput && local.Player.CurrentInputState != PlayerInputState.FoyerInputOnly)
                    || local.Player.IsInCombat || local.Player.IsDodgeRolling
                    || local.Player.m_pettingTarget != null || (bool)CompanionPetQueuedAnimation.GetValue(local.Player))
                { StopLocalCompanionPet(true); return; }
                local.Started = true;
                local.Player.spriteAnimator.Play("pet");
                local.Player.ToggleGunRenderers(false, "petting");
                local.Player.ToggleHandRenderers(false, "petting");
                CompanionPetDirection.SetValue(local.Player,
                    local.Target.go.transform.position.x + local.Target.petBodyOffset.x > local.Player.specRigidbody.UnitCenter.x ? 0f : 180f);
                return;
            }
            OwnedCompanionPet previous;
            if (companionPetting.ownedCompanionPets.TryGetValue(frame.Petter, out previous)
                && previous.Frame.PetterBinding == frame.PetterBinding)
            {
                int order = unchecked((int)(frame.Sequence - previous.Frame.Sequence));
                if (order < 0) return;
                if (order == 0)
                {
                    if (frame.Kind == CompanionPetWire.Stop) EndOwnedCompanionPet(previous);
                    else SendCompanionPet(previous.Frame);
                    return;
                }
            }
            if (previous != null) EndOwnedCompanionPet(previous);
            CompanionController companion = null;
            foreach (LocalCompanion entry in companionLocalLive)
                if (entry.key == frame.Companion && entry.kind == CompanionKindActor)
                {
                    AIActor actor = entry.target as AIActor;
                    if (actor != null) companion = actor.GetComponent<CompanionController>();
                    break;
                }
            Peer petter;
            remotePlayers.TryGetValue(frame.Petter, out petter);
            bool accepted = frame.Kind == CompanionPetWire.Request && companion != null && companion.CanBePet
                && petter != null && petter.hasPos && petter.originBinding == frame.PetterBinding
                && Vector2.Distance((Vector2)petter.netPos + frame.HitboxOffset,
                    companion.specRigidbody.GetUnitCenter(ColliderType.HitBox)) <= 2.5f;
            frame.Kind = accepted ? CompanionPetWire.Started : CompanionPetWire.Ended;
            var state = new OwnedCompanionPet { Companion = companion, Petter = petter, Frame = frame };
            if (accepted)
            {
                OwnedCompanionPet current = FindOwnedCompanionPet(companion);
                if (current != null) EndOwnedCompanionPet(current);
                companion.StopPet();
                companion.aiAnimator.LockFacingDirection = true;
                bool onRight = companion.specRigidbody.UnitCenter.x > petter.netPos.x + frame.BodyOffset.x;
                companion.aiAnimator.FacingDirection = onRight ? 180f : 0f;
                companion.m_petOffset = onRight ? new Vector2(.3125f, -.625f) : new Vector2(-.8125f, -.625f);
                companion.aiAnimator.PlayUntilCancelled("pet");
            }
            companionPetting.ownedCompanionPets[frame.Petter] = state;
            SendCompanionPet(frame);
        }

        private void EndOwnedCompanionPet(OwnedCompanionPet state)
        {
            if (state.Frame.Kind == CompanionPetWire.Started && state.Companion != null)
            {
                state.Companion.aiAnimator.EndAnimationIf("pet");
                state.Companion.aiAnimator.LockFacingDirection = false;
            }
            state.Frame.Kind = CompanionPetWire.Ended;
            SendCompanionPet(state.Frame);
        }

        private void StopLocalCompanionPet(bool notifyOwner)
        {
            LocalCompanionPet state = companionPetting.localCompanionPet;
            if (state == null) return;
            if (notifyOwner && state.Frame.Kind == CompanionPetWire.Stop) return;
            state.Started = false;
            if (!notifyOwner) companionPetting.localCompanionPet = null;
            if (state.Player != null && state.Player.m_pettingTarget == null)
            {
                state.Player.ToggleGunRenderers(true, "petting");
                state.Player.ToggleHandRenderers(true, "petting");
            }
            if (notifyOwner)
            {
                state.Frame.Kind = CompanionPetWire.Stop;
                SendCompanionPet(state.Frame);
            }
        }

        private void TickCompanionPetting()
        {
            if (!CompanionLocalReady()) { ClearCompanionPetting(); return; }
            LocalCompanionPet local = companionPetting.localCompanionPet;
            if (local != null)
            {
                Peer owner;
                if (local.Player != GameManager.Instance.PrimaryPlayer
                    || !remotePlayers.TryGetValue(local.Frame.Owner, out owner) || owner.originBinding != local.Frame.OwnerBinding)
                    StopLocalCompanionPet(false);
                else if (local.Frame.Kind != CompanionPetWire.Stop && (local.Target.go == null
                    || local.Player.IsDodgeRolling || local.Player.m_pettingTarget != null
                    || (local.Started && (!local.Player.spriteAnimator.IsPlaying("pet")
                        || Vector2.Distance(local.Player.specRigidbody.UnitCenter,
                            (Vector2)local.Target.go.transform.position + local.Target.petBodyOffset) > 3f))))
                    StopLocalCompanionPet(true);
                else if (Time.unscaledTime >= local.NextSend)
                {
                    SendCompanionPet(local.Frame);
                    local.NextSend = Time.unscaledTime + GameplayHeartbeatInterval;
                }
            }
            foreach (OwnedCompanionPet state in companionPetting.ownedCompanionPets.Values)
            {
                if (state.Frame.Kind != CompanionPetWire.Started) continue;
                Peer current;
                if (state.Companion == null || !remotePlayers.TryGetValue(state.Frame.Petter, out current)
                    || current != state.Petter || current.originBinding != state.Frame.PetterBinding || !current.hasPos
                    || !state.Companion.aiAnimator.IsPlaying("pet")
                    || Vector2.Distance(state.Companion.specRigidbody.UnitCenter,
                        (Vector2)current.netPos + state.Frame.BodyOffset) > 3f)
                    EndOwnedCompanionPet(state);
            }
        }

        private void ClearCompanionPetting()
        {
            StopLocalCompanionPet(false);
            foreach (OwnedCompanionPet state in companionPetting.ownedCompanionPets.Values)
                if (state.Frame.Kind == CompanionPetWire.Started) EndOwnedCompanionPet(state);
            companionPetting.ownedCompanionPets.Clear();
        }

        private void ClearCompanionPetSlot(int slot)
        {
            if (companionPetting.localCompanionPet != null && companionPetting.localCompanionPet.Frame.Owner == slot) StopLocalCompanionPet(false);
            OwnedCompanionPet owned;
            if (companionPetting.ownedCompanionPets.TryGetValue(slot, out owned))
            {
                EndOwnedCompanionPet(owned);
                companionPetting.ownedCompanionPets.Remove(slot);
            }
        }
    }
}
