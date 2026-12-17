using System;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcBlocknerBinding
        {
            internal int Id;
            internal TalkDoerLite Npc;
            internal PlayMakerFSM Machine;
            internal RoomHandler Room;
            internal uint Attempt = 1, Sequence, AppliedAttempt;
            internal byte Phase, AppliedPhase, PendingCommand;
            internal float PublishAt, PendingAt;
            internal bool RemoteDriven, Applying, BossDead, RoomCleared, Rewarded, NativeRestartOnEnable, PendingReset;
            internal Vector2 EndPosition;
            internal float EndFacing;
            internal int Enemy = -1;
            internal NpcBlocknerFrame Received;
            internal Action Reset;
        }

        private sealed class BlocknerState
        {
            public readonly Dictionary<int, NpcBlocknerBinding> npcBlockners = new Dictionary<int, NpcBlocknerBinding>();
            public readonly Dictionary<int, NpcBlocknerFrame> npcBlocknerFrames = new Dictionary<int, NpcBlocknerFrame>();
            public float npcBlocknerScanAt;
        }

        private readonly BlocknerState blocknerState = new BlocknerState();

        partial void InstallNpcBlocknerHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            foreach (Type action in new[] { typeof(StartPathMoving), typeof(StopPathMoving), typeof(EnsurePlayersAreInRoomArea),
                typeof(BeginConversation), typeof(DialogueBox), typeof(SpawnEnemies),
                typeof(HutongGames.PlayMaker.Actions.SendMessage), typeof(PreloadBossBar),
                typeof(BecomeHostile), typeof(EndHositlity) })
                harmony.Patch(AccessTools.Method(action, "OnEnter"),
                    prefix: new HarmonyMethod(hooks, "NpcBlocknerActionPrefix") { priority = Priority.First },
                    postfix: new HarmonyMethod(hooks, "NpcBlocknerActionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath"),
                prefix: new HarmonyMethod(hooks, "NpcBlocknerDeathPrefix"));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "ProcessRoomEvents"),
                postfix: new HarmonyMethod(hooks, "NpcBlocknerRoomEventPostfix"));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "DeregisterEnemy"),
                postfix: new HarmonyMethod(hooks, "NpcBlocknerRoomClearedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(BraveBehaviour), "SendPlaymakerEvent", new[] { typeof(string) }),
                prefix: new HarmonyMethod(hooks, "NpcBlocknerEventPrefix"));
        }

        private NpcBlocknerBinding BindNpcBlockner(TalkDoerLite npc)
        {
            if (npc == null || (npc.name != "NPC_ManfredRival_001" && npc.name != "NPC_ManfredRival_001(Clone)")) return null;
            RoomHandler room = npc.ParentRoom;
            if (room == null) return null;
            int id = NetworkRoomKey(room.area.basePosition);
            NpcBlocknerBinding binding;
            if (blocknerState.npcBlockners.TryGetValue(id, out binding) && binding.Npc == npc) return binding;
            if (binding != null) binding.Room.OnDarkSoulsReset -= binding.Reset;
            PlayMakerFSM machine = Array.Find(npc.GetComponents<PlayMakerFSM>(), candidate => candidate.FsmName == "ManfredRival");
            if (machine == null) return null;
            binding = new NpcBlocknerBinding { Id = id, Npc = npc, Machine = machine, Room = room,
                NativeRestartOnEnable = machine.Fsm.RestartOnEnable };
            binding.Reset = delegate {
                if (IsClient || binding.Machine.Fsm.Active
                    || binding.Machine.Fsm.ActiveState.Name != "Wait For Fight End") return;
                binding.PendingReset = true;
                if (binding.Npc.HostileObject != null)
                    binding.EndFacing = binding.Npc.HostileObject.aiAnimator.FacingDirection;
            };
            room.OnDarkSoulsReset += binding.Reset;
            machine.Fsm.RestartOnEnable = false;
            blocknerState.npcBlockners[id] = binding;
            return binding;
        }

        public static bool NpcBlocknerActionPrefix(FsmStateAction __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance.Fsm.Name != "ManfredRival") return true;
            NpcBlocknerBinding binding = plugin.BindNpcBlockner(__instance.Owner.GetComponent<TalkDoerLite>());
            if (binding == null) return true;
            string state = __instance.State.Name;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            bool inRoom = player != null && player.CurrentRoom == binding.Room;
            if (__instance is StartPathMoving && state == "Move Up")
            {
                if (plugin.IsClient)
                {
                    if (binding.Phase == NpcBlocknerWire.Idle)
                        plugin.RequestNpcBlockner(binding, NpcBlocknerWire.Approach);
                    return false;
                }
                binding.Phase = NpcBlocknerWire.Approach;
                binding.PublishAt = 0f;
            }
            if (__instance is EnsurePlayersAreInRoomArea)
            {
                if (plugin.IsClient && !binding.Applying
                    && binding.Phase != NpcBlocknerWire.Intro && binding.Phase != NpcBlocknerWire.Combat)
                {
                    if (binding.Phase == NpcBlocknerWire.Approach || binding.Phase == NpcBlocknerWire.Retry)
                        plugin.RequestNpcBlockner(binding, NpcBlocknerWire.Intro);
                    return false;
                }
                if (!plugin.IsClient && state == "Teleport to Center")
                {
                    binding.Phase = NpcBlocknerWire.Intro;
                    binding.PublishAt = 0f;
                }
                if (!inRoom) { __instance.Finish(); return false; }
            }
            if (__instance is BeginConversation || __instance is DialogueBox)
            {
                bool success = state == "Success Speech Shiledless";
                bool intro = state == "Teleport to Center" || state == "Final Notice";
                if (((success || state == "First Speech") && !inRoom)
                    || (!success && (binding.RemoteDriven || (intro && (!inRoom || plugin.IsClient)))))
                {
                    __instance.Finish();
                    return false;
                }
            }
            if (__instance is StopPathMoving && plugin.IsClient && !binding.Applying
                && binding.Phase != NpcBlocknerWire.Intro && binding.Phase != NpcBlocknerWire.Combat)
            {
                __instance.Finish();
                return false;
            }
            if (__instance is PreloadBossBar && !inRoom)
            {
                __instance.Finish();
                return false;
            }
            if (plugin.IsClient && (__instance is SpawnEnemies || __instance is HutongGames.PlayMaker.Actions.SendMessage))
            {
                __instance.Finish();
                return false;
            }
            if (__instance is BecomeHostile && plugin.IsClient)
            {
                if (binding.Phase != NpcBlocknerWire.Combat) return false;
                SetNpcVisibility.SetVisible(binding.Npc, false);
                __instance.Finish();
                return false;
            }
            if (__instance is EndHositlity && (plugin.IsClient
                || binding.PendingReset || (binding.Npc.HostileObject == null && binding.BossDead)))
            {
                if (!plugin.IsClient || binding.Applying)
                {
                    Vector2 position = plugin.IsClient ? new Vector2(binding.Received.X, binding.Received.Y)
                        : __instance.State.Name == "Reset Room" ? (Vector2)binding.Npc.transform.position : binding.EndPosition;
                    binding.Npc.transform.position = new Vector3(position.x, position.y, binding.Npc.transform.position.z);
                    binding.Npc.specRigidbody.Reinitialize();
                    OnNpcBlocknerObstacleReinitialized(binding.Npc.specRigidbody);
                    SetNpcVisibility.SetVisible(binding.Npc, true);
                    binding.Npc.aiAnimator.FacingDirection = plugin.IsClient ? binding.Received.Facing : binding.EndFacing;
                    binding.Npc.aiAnimator.LockFacingDirection = true;
                }
                __instance.Finish();
                return false;
            }
            return true;
        }

        public static void NpcBlocknerActionPostfix(FsmStateAction __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || __instance.Fsm.Name != "ManfredRival") return;
            NpcBlocknerBinding binding = plugin.BindNpcBlockner(__instance.Owner.GetComponent<TalkDoerLite>());
            if (binding == null) return;
            if (__instance is BecomeHostile)
            {
                binding.Enemy = plugin.EnemyIdForActor(binding.Npc.HostileObject);
                binding.Phase = NpcBlocknerWire.Combat;
                binding.BossDead = binding.RoomCleared = false;
                binding.RemoteDriven = false;
                binding.PublishAt = 0f;
            }
            else if (__instance is EndHositlity)
            {
                if (__instance.State.Name == "Success") binding.Phase = NpcBlocknerWire.Won;
                else if (__instance.State.Name == "Reset Room")
                {
                    binding.Attempt++;
                    binding.Phase = NpcBlocknerWire.Retry;
                    binding.Enemy = -1;
                    binding.BossDead = false;
                    binding.RoomCleared = false;
                    binding.PendingReset = false;
                }
                binding.PublishAt = 0f;
            }
        }

        public static bool NpcBlocknerEventPrefix(BraveBehaviour __instance, string eventName)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || (eventName != "roomCleared" && eventName != "resetRoomLikeDarkSouls")) return true;
            NpcBlocknerBinding binding = plugin.BindNpcBlockner(__instance as TalkDoerLite);
            if (binding == null) return true;
            return !plugin.IsClient && (eventName != "roomCleared" || (binding.BossDead && binding.RoomCleared));
        }

        public static void NpcBlocknerDeathPrefix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            foreach (NpcBlocknerBinding binding in plugin.blocknerState.npcBlockners.Values)
                if (binding.Npc != null && binding.Npc.HostileObject == __instance)
                {
                    binding.BossDead = true;
                    binding.EndPosition = (Vector2)binding.Npc.transform.position
                        + __instance.specRigidbody.UnitBottomLeft - binding.Npc.specRigidbody.UnitBottomLeft;
                    binding.EndFacing = __instance.aiAnimator.FacingDirection;
                }
        }

        public static void NpcBlocknerRoomEventPostfix(RoomHandler __instance, RoomEventTriggerCondition eventCondition)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || eventCondition != RoomEventTriggerCondition.ON_ENEMIES_CLEARED) return;
            NpcBlocknerBinding binding;
            if (plugin.blocknerState.npcBlockners.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out binding)
                && binding.Phase == NpcBlocknerWire.Combat) binding.RoomCleared = true;
        }

        partial void NoteNpcBlocknerReward(GungeonFlags flag)
        {
            if (flag != GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL) return;
            foreach (NpcBlocknerBinding binding in blocknerState.npcBlockners.Values)
                if (binding.Phase == NpcBlocknerWire.Combat && binding.BossDead)
                    binding.Rewarded = true;
        }

        public static void NpcBlocknerRoomClearedPostfix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            NpcBlocknerBinding binding;
            if (!plugin.blocknerState.npcBlockners.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out binding)
                || binding.Phase != NpcBlocknerWire.Combat || !binding.BossDead || !binding.RoomCleared
                || binding.Machine.Fsm.ActiveState.Name != "Wait For Fight End") return;
            binding.Machine.Fsm.Event("roomCleared");
        }

        private void RequestNpcBlockner(NpcBlocknerBinding binding, byte command)
        {
            if (binding.PendingCommand != 0 || !TransportReady || !HasManualPeer) return;
            uint transaction = ResolveEnvironmentTransaction();
            binding.PendingCommand = command; binding.PendingAt = Time.unscaledTime;
            DispatchEnvironmentRequest(NpcBlocknerWire.Write(new NpcBlocknerFrame { Id = binding.Id,
                Sequence = transaction, Attempt = binding.Attempt, Phase = command, Slot = mySlot, Request = true },
                ProtocolRevision), binding.Id, transaction);
        }

        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        {
            NpcBlocknerFrame request = NpcBlocknerWire.Read(packet);
            NpcBlocknerBinding binding;
            Vector2 position;
            if (!blocknerState.npcBlockners.TryGetValue(request.Id, out binding) || binding.Npc == null) return EnvironmentAckUnknown;
            if (!binding.Machine.Fsm.Started || !binding.Machine.Fsm.Active) return EnvironmentAckBusy;
            if (request.Attempt != binding.Attempt) return EnvironmentAckUnknown;
            if (binding.Phase == NpcBlocknerWire.Won || binding.Phase == NpcBlocknerWire.Combat
                || binding.Phase == NpcBlocknerWire.Intro
                || (request.Phase == NpcBlocknerWire.Approach && binding.RemoteDriven)) return EnvironmentAckTerminal;
            if (IsCoopDown(slot) || !TryCoopPosition(slot, out position)
                || ((Vector3)position).GetAbsoluteRoom() != binding.Room) return EnvironmentAckUnknown;
            if (request.Phase == NpcBlocknerWire.Approach && binding.Phase != NpcBlocknerWire.Idle)
                return EnvironmentAckTerminal;
            if (request.Phase == NpcBlocknerWire.Intro && binding.Phase == NpcBlocknerWire.Idle)
                return EnvironmentAckBusy;
            binding.RemoteDriven = true;
            EndConversation.ForceEndConversation(binding.Npc);
            binding.Machine.Fsm.SetState(request.Phase == NpcBlocknerWire.Approach ? "Look Behind You" : "Teleport to Center");
            binding.PublishAt = 0f;
            return EnvironmentAckApplied;
        }

        private void HandleNpcBlocknerState(byte[] packet)
        {
            NpcBlocknerFrame value = NpcBlocknerWire.Read(packet), previous;
            if (value.Request || (blocknerState.npcBlocknerFrames.TryGetValue(value.Id, out previous)
                && unchecked((int)(value.Sequence - previous.Sequence)) <= 0)) return;
            blocknerState.npcBlocknerFrames[value.Id] = value;
        }

        private void ApplyNpcBlocknerState(NpcBlocknerBinding binding, NpcBlocknerFrame frame)
        {
            bool changed = binding.AppliedAttempt != frame.Attempt || binding.AppliedPhase != frame.Phase;
            binding.Received = frame;
            binding.Attempt = frame.Attempt; binding.Phase = frame.Phase;
            if (frame.Rewarded && !GameStatsManager.Instance.GetFlag(GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL))
                GameStatsManager.Instance.SetFlag(GungeonFlags.TUTORIAL_KILLED_MANFREDS_RIVAL, true);
            if (frame.Phase == NpcBlocknerWire.Idle) return;
            PathMover mover = binding.Npc.GetComponent<PathMover>();
            if (mover != null) mover.Paused = true;
            binding.Npc.specRigidbody.CollideWithOthers = frame.Phase != NpcBlocknerWire.Approach;
            binding.Npc.transform.position = new Vector3(frame.X, frame.Y, binding.Npc.transform.position.z);
            binding.Npc.specRigidbody.Reinitialize();
            OnNpcBlocknerObstacleReinitialized(binding.Npc.specRigidbody);
            binding.Npc.specRigidbody.Velocity = Vector2.zero;
            if (frame.Phase != NpcBlocknerWire.Won || changed)
                binding.Npc.aiAnimator.FacingDirection = frame.Facing;
            EnemyState enemy;
            binding.Npc.HostileObject = frame.Enemy >= 0 && enemyStates.TryGetValue(frame.Enemy, out enemy) ? enemy.actor : null;
            if (!changed) return;
            binding.AppliedAttempt = frame.Attempt; binding.AppliedPhase = frame.Phase;
            if (binding.PendingCommand == NpcBlocknerWire.Approach
                || frame.Phase != NpcBlocknerWire.Approach) binding.PendingCommand = 0;
            binding.Applying = true;
            try
            {
                EndConversation.ForceEndConversation(binding.Npc);
                binding.Machine.FsmVariables.FindFsmBool("HasDoneIntroYet").Value = true;
                if (frame.Phase == NpcBlocknerWire.Approach) binding.Machine.Fsm.SetState("Wait For Path Complete");
                else if (frame.Phase == NpcBlocknerWire.Intro) binding.Machine.Fsm.SetState("Teleport to Center");
                else if (frame.Phase == NpcBlocknerWire.Combat)
                {
                    SetNpcVisibility.SetVisible(binding.Npc, false);
                    binding.Machine.Fsm.SetState("Begin Fight");
                }
                else if (frame.Phase == NpcBlocknerWire.Won) binding.Machine.Fsm.SetState("Success");
                else if (frame.Phase == NpcBlocknerWire.Retry) binding.Machine.Fsm.SetState("Reset Room");
            }
            finally { binding.Applying = false; }
        }

        private void TickNpcBlockner()
        {
            if (!sessionStarted || generationAssemblyOpen || currentFloorDescriptor == null
                || IsHostOrClientLoading() || !FloorAlreadyStandsHere(currentFloorDescriptor)) return;
            if (IsClient) TickEnvironmentRequests(NpcBlocknerWire.EnvironmentKind);
            if (Time.unscaledTime >= blocknerState.npcBlocknerScanAt)
            {
                blocknerState.npcBlocknerScanAt = Time.unscaledTime + 1f;
                foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs) BindNpcBlockner(npc);
            }
            foreach (NpcBlocknerBinding binding in blocknerState.npcBlockners.Values)
            {
                if (binding.Npc == null || !binding.Machine.Fsm.Started || !binding.Machine.Fsm.Active) continue;
                if (!IsClient)
                {
                    if (binding.PendingReset) binding.Machine.Fsm.SetState("Reset Room");
                    else NpcBlocknerRoomClearedPostfix(binding.Room);
                }
                if (IsClient)
                {
                    NpcBlocknerFrame frame;
                    if (blocknerState.npcBlocknerFrames.TryGetValue(binding.Id, out frame)) ApplyNpcBlocknerState(binding, frame);
                    if (binding.PendingCommand != 0 && Time.unscaledTime - binding.PendingAt >= EnvironmentRequestTotalTimeout)
                    {
                        binding.PendingCommand = 0;
                        EndConversation.ForceEndConversation(binding.Npc);
                        binding.Machine.Fsm.SetState(binding.Phase == NpcBlocknerWire.Idle ? "Idle" : "Wait For Player Approach");
                    }
                    continue;
                }
                if (Time.unscaledTime < binding.PublishAt) continue;
                binding.PublishAt = Time.unscaledTime + 0.1f;
                Vector3 position = binding.Npc.transform.position;
                BroadcastWorldPacket(NpcBlocknerWire.Write(new NpcBlocknerFrame { Id = binding.Id,
                    Attempt = binding.Attempt, Sequence = ++binding.Sequence, Phase = binding.Phase,
                    Enemy = binding.Enemy, Rewarded = binding.Rewarded, X = position.x, Y = position.y,
                    Facing = binding.Npc.aiAnimator.FacingDirection }, ProtocolRevision));
            }
        }

        private void ClearNpcBlockner()
        {
            foreach (NpcBlocknerBinding binding in blocknerState.npcBlockners.Values)
            {
                binding.Room.OnDarkSoulsReset -= binding.Reset;
                if (binding.Machine != null) binding.Machine.Fsm.RestartOnEnable = binding.NativeRestartOnEnable;
            }
            blocknerState.npcBlockners.Clear(); blocknerState.npcBlocknerFrames.Clear(); blocknerState.npcBlocknerScanAt = 0f;
        }

        static partial void OnNpcBlocknerObstacleReinitialized(object obstacle);
    }
}
