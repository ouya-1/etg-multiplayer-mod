using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly MethodInfo NativeCloneEffect = AccessTools.Method(typeof(PlayerController), "HandleCloneEffect");
        private readonly TeamCloneWaitSlotCore teamCloneWaitSlot = new TeamCloneWaitSlotCore();
        private bool localCloneWaiting { get { return teamCloneWaitSlot.LocalWaiting; } }
        private byte teamCloneSlot { get { return teamCloneWaitSlot.SelectedSlot; } }

        private sealed class TeamCloneWaitSlotCore
        {
            private bool localCloneWaiting;
            private byte teamCloneSlot;

            internal bool LocalWaiting { get { return localCloneWaiting; } }
            internal byte SelectedSlot { get { return teamCloneSlot; } }

            internal void RequestLocalClone() { localCloneWaiting = true; }
            internal void ClearLocalWait() { localCloneWaiting = false; }
            internal void SelectWaitingSlot(int slot) { teamCloneSlot = (byte)(slot + 1); }
            internal void ReleaseTeamSlot() { teamCloneSlot = 0; }

            internal byte ApplyLocalVitals(byte flags)
            {
                if ((flags & 1) == 0) ClearLocalWait();
                else if (localCloneWaiting) flags |= 4;
                return flags;
            }

            internal void RestoreJournalWait(byte flags) { localCloneWaiting = (flags & 4) != 0; }
        }

        private readonly CloneFloorPreparationCore cloneFloorPreparation = new CloneFloorPreparationCore();
        private bool clonePreparationPending { get { return cloneFloorPreparation.Pending; } }

        private sealed class CloneFloorPreparationCore
        {
            private bool clonePreparationPending;
            private int preparedCloneFloor = -1;
            private byte localCloneSlot;

            internal bool Pending { get { return clonePreparationPending; } }
            internal bool HasPreparedFloor(int floor) { return preparedCloneFloor == floor; }
            internal bool OwnsCloneSlot(int slot) { return localCloneSlot == slot; }

            internal void RecordSelection(int floor, byte selected)
            {
                preparedCloneFloor = floor;
                localCloneSlot = selected;
            }

            internal void BeginPending() { clonePreparationPending = true; }
            internal void EndPending() { clonePreparationPending = false; }
            // Team-slot cleanup happens between these two steps when the native effect fails.
            internal void ReleaseFailedSlot() { localCloneSlot = 0; }
            internal void ForgetFailedFloor() { preparedCloneFloor = -1; }

            internal void ResetRunSelection()
            {
                preparedCloneFloor = -1;
                localCloneSlot = 0;
            }
        }

        private IEnumerator clonePreparationRoutine;

        public static bool NetworkClonePrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || GameManager.Instance.PrimaryPlayer != __instance) return true;
            plugin.teamCloneWaitSlot.RequestLocalClone();
            return false;
        }

        private bool TryBeginTeamClone()
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                PlayerVitals vitals;
                bool waiting = slot == 0 ? localCloneWaiting
                    : playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 4) != 0;
                if (!waiting) continue;
                teamCloneWaitSlot.SelectWaitingSlot(slot);
                BeginLocalClone(hostFloorCounter + 1, teamCloneSlot);
                return true;
            }
            return false;
        }

        private void BeginLocalClone(int floor, byte selected)
        {
            if (!sessionStarted || IsClient && link != LinkState.Connected
                || cloneFloorPreparation.HasPreparedFloor(floor) || clonePreparationRoutine != null) return;
            clonePreparationRoutine = PrepareLocalClone(floor, selected);
            StartCoroutine(clonePreparationRoutine);
        }

        private void CancelLocalClone()
        {
            IEnumerator routine = clonePreparationRoutine;
            if (routine == null) return;
            StopCoroutine(routine);
            ((IDisposable)routine).Dispose();
        }

        private IEnumerator PrepareLocalClone(int floor, byte selected)
        {
            if (!sessionStarted || cloneFloorPreparation.HasPreparedFloor(floor)) yield break;
            uint epoch = sessionEpoch;
            IEnumerator effect = null;
            bool completed = false;
            try
            {
                cloneFloorPreparation.RecordSelection(floor, selected);
                teamCloneWaitSlot.ClearLocalWait();
                cloneFloorPreparation.BeginPending();
                if (localDowned) RestoreCoopPlayer(false);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.healthHaver.IsVulnerable = true;
                effect = (IEnumerator)NativeCloneEffect.Invoke(player, null);
                while (true)
                {
                    if (!sessionStarted || sessionEpoch != epoch || IsClient && link != LinkState.Connected) yield break;
                    if (!effect.MoveNext()) break;
                    yield return effect.Current;
                }
                completed = true;
            }
            finally
            {
                bool disposed = false;
                try
                {
                    IDisposable disposable = effect as IDisposable;
                    if (disposable != null) disposable.Dispose();
                    disposed = true;
                }
                finally
                {
                    cloneFloorPreparation.EndPending();
                    clonePreparationRoutine = null;
                    if (!completed || !disposed)
                    {
                        cloneFloorPreparation.ReleaseFailedSlot();
                        teamCloneWaitSlot.ReleaseTeamSlot();
                        cloneFloorPreparation.ForgetFailedFloor();
                        if (GameUIRoot.Instance != null) GameUIRoot.Instance.ToggleUICamera(true);
                        if (Pixelator.HasInstance && Pixelator.Instance != null)
                            Pixelator.Instance.FadeToBlack(0.25f, true);
                    }
                }
            }
        }

        public static IEnumerable<CodeInstruction> NetworkCloneTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo setIndex = AccessTools.Method(typeof(GameManager), "SetNextLevelIndex");
            MethodInfo next = AccessTools.Method(typeof(GameManager), "DelayedLoadNextLevel");
            MethodInfo rush = AccessTools.Method(typeof(GameManager), "DelayedLoadBossrushFloor");
            MethodInfo remove = AccessTools.Method(typeof(PlayerController), "RemovePassiveItem");
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo target = instruction.operand as MethodInfo;
                string replacement = target == setIndex ? "CloneSetNextLevelIndex"
                    : target == next ? "CloneDelayedNextLevel"
                    : target == rush ? "CloneDelayedBossrushFloor"
                    : target == remove ? "CloneRemovePassiveItem" : null;
                if (replacement != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static void CloneSetNextLevelIndex(GameManager manager, int index)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) manager.SetNextLevelIndex(index);
        }

        public static void CloneDelayedNextLevel(GameManager manager, float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && manager.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH)
            {
                CloneDelayedBossrushFloor(manager, delay);
                return;
            }
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.teamCloneSlot != 0)
            {
                if (plugin.TryBeginHostCheckpoint(plugin.DescribeNativeDestination(null, true), true, null)) return;
            }
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) manager.DelayedLoadNextLevel(delay);
        }

        public static void CloneDelayedBossrushFloor(GameManager manager, float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.teamCloneSlot != 0)
            {
                int nextIndex = (int)NativeNextFloor.GetValue(manager) + 1;
                string flow, prefab;
                foreach (GameLevelDefinition definition in manager.dungeonFloors)
                    if (BossRushRoutes.TryResolve((byte)manager.CurrentGameMode, nextIndex, definition.dungeonSceneName, out flow, out prefab))
                    {
                        FloorDescriptor floor = new FloorDescriptor {
                            epoch = plugin.sessionEpoch, generation = plugin.hostFloorCounter + 1,
                            seed = DerivedSeed(plugin.hostSeed, plugin.hostFloorCounter + 1),
                            nextIndex = nextIndex, scene = definition.dungeonSceneName,
                            bossRushMode = (byte)manager.CurrentGameMode, cloneSlot = plugin.teamCloneSlot,
                            pastMode = (byte)((GameManager.IsCoopPast ? 1 : 0) | (GameManager.IsGunslingerPast ? 2 : 0))
                        };
                        if (plugin.TryBeginHostCheckpoint(floor, false, floor.scene)) return;
                        break;
                    }
            }
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) manager.DelayedLoadBossrushFloor(delay);
        }

        public static void CloneRemovePassiveItem(PlayerController player, int id)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || player != GameManager.Instance.PrimaryPlayer
                || plugin.cloneFloorPreparation.OwnsCloneSlot((plugin.IsClient ? plugin.mySlot : 0) + 1)) player.RemovePassiveItem(id);
        }
    }
}
