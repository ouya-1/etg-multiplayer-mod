using System;
using System.Collections.Generic;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;
using NpcTutorialBinding = EtgMultiplayer.EtgMultiplayerPlugin.NpcTutorialBinding;
using NpcTutorialTailState = EtgMultiplayer.EtgMultiplayerPlugin.NpcTutorialTailState;

namespace EtgMultiplayer
{
    internal static class TutorialKnightKillReplay
    {
        private static bool IsNpcTutorialKnight(TalkDoerLite npc)
        {
            return npc != null
                && (npc.name == "NPC_Tutorial_Knight_007_boss" || npc.name == "NPC_Tutorial_Knight_007_boss(Clone)");
        }

        private static NpcTutorialBinding BindNpcTutorial(EtgMultiplayerPlugin plugin, NpcTutorialTailState npcTutorialTail, TalkDoerLite npc)
        {
            if (!IsNpcTutorialKnight(npc) || npc.ParentRoom == null) return null;
            int id = EtgMultiplayerPlugin.TutorialRoomKey(npc.ParentRoom.area.basePosition);
            NpcTutorialBinding binding;
            if (npcTutorialTail.npcTutorialBindings.TryGetValue(id, out binding) && binding.Npc == npc) return binding;
            PlayMakerFSM machine = Array.Find(npc.GetComponents<PlayMakerFSM>(),
                candidate => candidate.FsmName == "Tutorial Knight 003 pits");
            if (machine == null) return null;
            binding = new NpcTutorialBinding { Id = id, Npc = npc, Machine = machine };
            npcTutorialTail.npcTutorialBindings[id] = binding;
            NpcTutorialKill pending;
            if (plugin.TutorialIsClient && npcTutorialTail.npcTutorialPending.TryGetValue(id, out pending))
            {
                ApplyNpcTutorialKill(binding, pending);
                if (binding.AppliedSequence == pending.Sequence) npcTutorialTail.npcTutorialPending.Remove(id);
            }
            return binding;
        }

        internal static bool Capture(NpcTutorialTailState npcTutorialTail, HealthHaver health, out NpcTutorialKill kill)
        {
            kill = default(NpcTutorialKill);
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch (Exception) { }
            if (actor == null || actor.ParentRoom == null) return false;
            int healthId = 0;
            try { healthId = health.GetInstanceID(); } catch (Exception) { }
            if (healthId == 0 || !npcTutorialTail.npcTutorialFinalized.Add(healthId)) return false;
            RoomHandler room = actor.ParentRoom;
            bool tutorialKnight = false;
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs)
                if (IsNpcTutorialKnight(npc) && npc.ParentRoom == room
                    && ReferenceEquals(npc.HostileObject, actor)) { tutorialKnight = true; break; }
            if (!tutorialKnight) return false;
            kill = new NpcTutorialKill {
                Sequence = ++npcTutorialTail.npcTutorialSequence, RoomX = room.area.basePosition.x,
                RoomY = room.area.basePosition.y };
            return true;
        }

        internal static void Handle(NpcTutorialTailState npcTutorialTail, int id, NpcTutorialKill value)
        {
            NpcTutorialBinding binding;
            if (!npcTutorialTail.npcTutorialBindings.TryGetValue(id, out binding)
                || binding.Npc == null || binding.Machine == null)
            {
                NpcTutorialKill held;
                if (!npcTutorialTail.npcTutorialPending.TryGetValue(id, out held)
                    || unchecked((int)(value.Sequence - held.Sequence)) > 0)
                    npcTutorialTail.npcTutorialPending[id] = value;
                return;
            }
            NpcTutorialKill pending;
            bool hasPending = npcTutorialTail.npcTutorialPending.TryGetValue(id, out pending);
            bool handled = false;
            if (binding.AppliedSequence != 0
                && unchecked((int)(value.Sequence - binding.AppliedSequence)) <= 0)
            {
                handled = true;
            }
            else
            {
                ApplyNpcTutorialKill(binding, value);
                handled = binding.AppliedSequence == value.Sequence;
            }
            if (handled)
            {
                if (hasPending
                    && unchecked((int)(value.Sequence - pending.Sequence)) >= 0)
                    npcTutorialTail.npcTutorialPending.Remove(id);
                return;
            }
            npcTutorialTail.npcTutorialPending[id] = value;
        }

        private static void ApplyNpcTutorialKill(NpcTutorialBinding binding, NpcTutorialKill value)
        {
            if (binding.AppliedSequence != 0
                && unchecked((int)(value.Sequence - binding.AppliedSequence)) <= 0) return;
            if (!binding.Machine.Fsm.Started || !binding.Machine.Fsm.Active
                || binding.Machine.Fsm.ActiveState == null
                || binding.Machine.Fsm.ActiveState.Name != "Wait For Fight End") return;
            binding.AppliedSequence = value.Sequence;
            binding.Machine.Fsm.Event("enemyKilled");
        }

        internal static void Tick(EtgMultiplayerPlugin plugin, NpcTutorialTailState npcTutorialTail)
        {
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs) BindNpcTutorial(plugin, npcTutorialTail, npc);
            if (!plugin.TutorialIsClient) return;
            List<int> completed = null;
            foreach (KeyValuePair<int, NpcTutorialKill> pending in npcTutorialTail.npcTutorialPending)
            {
                NpcTutorialBinding binding;
                if (!npcTutorialTail.npcTutorialBindings.TryGetValue(pending.Key, out binding)
                    || binding.Npc == null || binding.Machine == null) continue;
                if (binding.AppliedSequence != 0
                    && unchecked((int)(pending.Value.Sequence - binding.AppliedSequence)) <= 0)
                {
                    if (completed == null) completed = new List<int>();
                    completed.Add(pending.Key);
                    continue;
                }
                ApplyNpcTutorialKill(binding, pending.Value);
                if (binding.AppliedSequence != pending.Value.Sequence) continue;
                if (completed == null) completed = new List<int>();
                completed.Add(pending.Key);
            }
            if (completed != null)
                foreach (int id in completed) npcTutorialTail.npcTutorialPending.Remove(id);
        }

        internal static void Clear(NpcTutorialTailState npcTutorialTail)
        {
            npcTutorialTail.npcTutorialBindings.Clear();
            npcTutorialTail.npcTutorialPending.Clear();
            npcTutorialTail.npcTutorialFinalized.Clear();
            npcTutorialTail.npcTutorialSequence = 0;
            npcTutorialTail.npcTutorialScanAt = 0f;
        }
    }
}
