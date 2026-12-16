using System;
using System.Collections.Generic;
using Dungeonator;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcTutorialBinding
        {
            internal int Id;
            internal TalkDoerLite Npc;
            internal PlayMakerFSM Machine;
            internal uint AppliedSequence;
        }

        private readonly Dictionary<int, NpcTutorialBinding> npcTutorialBindings =
            new Dictionary<int, NpcTutorialBinding>();
        private readonly Dictionary<int, NpcTutorialKill> npcTutorialPending =
            new Dictionary<int, NpcTutorialKill>();
        private readonly HashSet<int> npcTutorialFinalized = new HashSet<int>();
        private uint npcTutorialSequence;
        private float npcTutorialScanAt;

        private static bool IsNpcTutorialKnight(TalkDoerLite npc)
        {
            return npc != null
                && (npc.name == "NPC_Tutorial_Knight_007_boss" || npc.name == "NPC_Tutorial_Knight_007_boss(Clone)");
        }

        private NpcTutorialBinding BindNpcTutorial(TalkDoerLite npc)
        {
            if (!IsNpcTutorialKnight(npc) || npc.ParentRoom == null) return null;
            int id = NetworkRoomKey(npc.ParentRoom.area.basePosition);
            NpcTutorialBinding binding;
            if (npcTutorialBindings.TryGetValue(id, out binding) && binding.Npc == npc) return binding;
            PlayMakerFSM machine = Array.Find(npc.GetComponents<PlayMakerFSM>(),
                candidate => candidate.FsmName == "Tutorial Knight 003 pits");
            if (machine == null) return null;
            binding = new NpcTutorialBinding { Id = id, Npc = npc, Machine = machine };
            npcTutorialBindings[id] = binding;
            NpcTutorialKill pending;
            if (IsClient && npcTutorialPending.TryGetValue(id, out pending))
            {
                ApplyNpcTutorialKill(binding, pending);
                if (binding.AppliedSequence == pending.Sequence) npcTutorialPending.Remove(id);
            }
            return binding;
        }

        private void CaptureNpcTutorialKill(HealthHaver health)
        {
            GameManager manager = GameManager.Instance;
            if (manager == null || !manager.InTutorial || !sessionStarted || IsClient) return;
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch (Exception) { }
            if (actor == null || actor.ParentRoom == null) return;
            int healthId = 0;
            try { healthId = health.GetInstanceID(); } catch (Exception) { }
            if (healthId == 0 || !npcTutorialFinalized.Add(healthId)) return;
            RoomHandler room = actor.ParentRoom;
            bool tutorialKnight = false;
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs)
                if (IsNpcTutorialKnight(npc) && npc.ParentRoom == room
                    && ReferenceEquals(npc.HostileObject, actor)) { tutorialKnight = true; break; }
            if (!tutorialKnight) return;
            BroadcastWorldPacket(NpcTutorialWire.Write(new NpcTutorialKill {
                Sequence = ++npcTutorialSequence, RoomX = room.area.basePosition.x,
                RoomY = room.area.basePosition.y }, ProtocolRevision));
        }

        private void HandleNpcTutorialKill(byte[] packet)
        {
            if (!IsClient) return;
            NpcTutorialKill value;
            if (!NpcTutorialWire.TryRead(packet, ProtocolRevision, out value)) return;
            int id = NetworkRoomKey(new IntVector2(value.RoomX, value.RoomY));
            NpcTutorialBinding binding;
            if (!npcTutorialBindings.TryGetValue(id, out binding)
                || binding.Npc == null || binding.Machine == null)
            {
                NpcTutorialKill held;
                if (!npcTutorialPending.TryGetValue(id, out held)
                    || unchecked((int)(value.Sequence - held.Sequence)) > 0)
                    npcTutorialPending[id] = value;
                return;
            }
            NpcTutorialKill pending;
            bool hasPending = npcTutorialPending.TryGetValue(id, out pending);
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
                    npcTutorialPending.Remove(id);
                return;
            }
            npcTutorialPending[id] = value;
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

        private void TickNpcTutorial()
        {
            if (!sessionStarted || Time.unscaledTime < npcTutorialScanAt) return;
            npcTutorialScanAt = Time.unscaledTime + 1f;
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs) BindNpcTutorial(npc);
            if (!IsClient) return;
            List<int> completed = null;
            foreach (KeyValuePair<int, NpcTutorialKill> pending in npcTutorialPending)
            {
                NpcTutorialBinding binding;
                if (!npcTutorialBindings.TryGetValue(pending.Key, out binding)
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
                foreach (int id in completed) npcTutorialPending.Remove(id);
        }

        private void ClearNpcTutorial()
        {
            npcTutorialBindings.Clear();
            npcTutorialPending.Clear();
            npcTutorialFinalized.Clear();
            npcTutorialSequence = 0;
            npcTutorialScanAt = 0f;
        }
    }
}
