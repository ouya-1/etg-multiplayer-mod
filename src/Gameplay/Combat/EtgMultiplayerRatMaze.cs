using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
        {
            public bool Equals(T left, T right)
            {
                return ReferenceEquals(left, right);
            }

            public int GetHashCode(T value)
            {
                return value == null ? 0 : RuntimeHelpers.GetHashCode(value);
            }
        }

        private static RoomHandler FindRoomByKey(List<RoomHandler> rooms, int roomKey)
        {
            if (rooms == null) return null;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room != null && NetworkRoomKey(room.area.basePosition) == roomKey) return room;
            }
            return null;
        }

        private static readonly FieldInfo RatMazeStep = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_currentTargetDirectionIndex");
        private static readonly FieldInfo RatMazeLivingRoom = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_currentLivingRoomIndex");
        private static readonly FieldInfo RatMazeErrors = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_errors");
        private static readonly FieldInfo RatMazeEntered = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_playerHasLeftEntrance");
        private static readonly FieldInfo RatMazeActive = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_mazeIsActive");
        private static readonly FieldInfo RatMazeInitialized = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_isInitialized");
        private static readonly MethodInfo RatMazeOcclusion = AccessTools.Method(typeof(ResourcefulRatMazeSystemController), "HandleNearestExitOcclusion");

        private sealed class RatMazeTailState
        {
            internal readonly Dictionary<JournalEntry, FloorDescriptor> ratNoteContexts =
                new Dictionary<JournalEntry, FloorDescriptor>(new ReferenceComparer<JournalEntry>());
            internal ResourcefulRatMazeSystemController ratMazeController;
            internal RoomHandler ratMazeTerminalRoom;
            internal float ratMazePublishTimer;
            internal bool ratMazeNativeOcclusion;
        }

        private readonly RatMazeTailState ratMazeTailState = new RatMazeTailState();
        private readonly EtgMultiplayerRatMazeBaselineCore ratMazeBaseline = new EtgMultiplayerRatMazeBaselineCore();

        private bool RatMazeFloor
        {
            get { return sessionStarted && currentFloorDescriptor != null && currentFloorDescriptor.scene == ResourcefulRatScene; }
        }

        private bool RatMazeBaselineReady
        {
            get { return !IsClient || !RatMazeFloor || ratMazeBaseline.StoredFrame.HasValue
                && ratMazeBaseline.AppliedSequence == ratMazeBaseline.StoredFrame.Value.Sequence; }
        }

        private void InstallRatMazeHooks(Harmony harmony)
        {
            InstallRatMazeInputHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(ResourcefulRatMazeSystemController), "Initialize"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatMazeInitializedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ResourcefulRatMazeSystemController), "Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatMazeUpdatePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatMazeUpdatePostfix"));
            harmony.Patch(RatMazeOcclusion,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatMazeOcclusionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(JournalEntry), "GetAmmonomiconFullEntry"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatNoteDescriptionPrefix"));
        }

        public static void RatMazeInitializedPostfix(ResourcefulRatMazeSystemController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.RatMazeFloor) plugin.ratMazeTailState.ratMazeController = __instance;
        }

        public static bool RatMazeUpdatePrefix(ResourcefulRatMazeSystemController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.RatMazeFloor) return true;
            plugin.ratMazeTailState.ratMazeNativeOcclusion = false;
            if (plugin.IsClient)
            {
                plugin.ratMazeTailState.ratMazeController = __instance;
                if (RatMazeInitialized != null && !(bool)RatMazeInitialized.GetValue(__instance))
                    __instance.Initialize();
            }
            return !plugin.IsClient && plugin.SelectRatMazeInput(__instance);
        }

        public static void RatMazeOcclusionPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.RatMazeFloor && !plugin.IsClient && plugin.ratMazeInputCore.HasDecision)
                plugin.ratMazeTailState.ratMazeNativeOcclusion = true;
        }

        public static void RatMazeUpdatePostfix(ResourcefulRatMazeSystemController __instance,
            bool ___m_isInitialized, int ___m_currentTargetDirectionIndex, int ___m_currentLivingRoomIndex,
            int ___m_errors, bool ___m_playerHasLeftEntrance, bool ___m_mazeIsActive)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.RatMazeFloor || !___m_isInitialized
                || !plugin.EnvironmentSceneReady()) return;
            RatMazeFrame frame = new RatMazeFrame {
                Step = (byte)___m_currentTargetDirectionIndex, LivingRoom = (byte)___m_currentLivingRoomIndex,
                Errors = (byte)___m_errors, Entered = ___m_playerHasLeftEntrance, Active = ___m_mazeIsActive,
                Occlusion = plugin.ratMazeTailState.ratMazeNativeOcclusion
            };
            if (plugin.ratMazeBaseline.StoredFrame.HasValue && frame.SameProgress(plugin.ratMazeBaseline.StoredFrame.Value))
            {
                plugin.ratMazeInputCore.ClearDecision();
                return;
            }
            frame.Move = frame.Entered || plugin.ratMazeBaseline.StoredFrame.HasValue && plugin.ratMazeBaseline.StoredFrame.Value.Entered;
            plugin.ratMazeTailState.ratMazeController = __instance;
            if (frame.Move && plugin.ratMazeInputCore.Driver > 0 && !plugin.ratMazeInputCore.NativeWarped)
            {
                RatMazeInput input = plugin.ratMazeInputCore.Decision.Value;
                frame.X = input.Frame.X; frame.Y = input.Frame.Y;
                frame.FootOffsetX = input.Frame.FootOffsetX; frame.FootOffsetY = input.Frame.FootOffsetY;
                frame.Room = NetworkRoomKey(input.Room.area.basePosition);
                plugin.MoveRatMazePlayer(frame, input.Room);
            }
            frame.Sequence = plugin.ratMazeBaseline.StoredFrame.HasValue ? plugin.ratMazeBaseline.StoredFrame.Value.Sequence + 1 : 1;
            plugin.ratMazeBaseline.StoreFrame(frame);
            plugin.ratMazeTailState.ratMazeTerminalRoom = !frame.Active && frame.Entered ? GameManager.Instance.PrimaryPlayer.CurrentRoom : null;
            plugin.PublishRatMazeState(true);
            if (frame.Move && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null
                && GameManager.Instance.PrimaryPlayer.specRigidbody != null)
                plugin.RelocateDownedAnchorsTo(GameManager.Instance.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox));
            plugin.ratMazeInputCore.ClearDecision();
            if (!frame.Entered) plugin.ratMazeInputCore.ReleaseDriver();
        }

        private void PublishRatMazeState(bool transition = false)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player.CurrentRoom == null) return;
            RatMazeFrame frame = ratMazeBaseline.StoredFrame.Value;
            if (!transition)
            {
                frame.Occlusion = false;
                if (!frame.Entered || (!frame.Active
                    && (ratMazeTailState.ratMazeTerminalRoom != null && player.CurrentRoom != ratMazeTailState.ratMazeTerminalRoom
                        || player.CurrentRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)))
                {
                    frame.Move = false;
                    ratMazeBaseline.StoreFrame(frame);
                    BroadcastWorldPacket(RatMazeWire.Write(frame, Magic, ProtocolRevision));
                    ratMazeTailState.ratMazePublishTimer = 0.75f;
                    return;
                }
            }
            Vector2 point = player.transform.position.XY();
            Vector2 offset = player.specRigidbody.UnitBottomLeft - point;
            frame.X = point.x; frame.Y = point.y;
            frame.FootOffsetX = offset.x; frame.FootOffsetY = offset.y;
            frame.Room = NetworkRoomKey(player.CurrentRoom.area.basePosition);
            RatMazeInput? selected;
            if (!transition && ratMazeInputCore.Driver > 0 && TryRatMazeInput(ratMazeInputCore.Driver, out selected))
            {
                RatMazeInput input = selected.Value;
                frame.X = input.Frame.X; frame.Y = input.Frame.Y;
                frame.FootOffsetX = input.Frame.FootOffsetX; frame.FootOffsetY = input.Frame.FootOffsetY;
                frame.Room = NetworkRoomKey(input.Room.area.basePosition);
            }
            ratMazeBaseline.StoreFrame(frame);
            BroadcastWorldPacket(RatMazeWire.Write(frame, Magic, ProtocolRevision));
            ratMazeTailState.ratMazePublishTimer = 0.75f;
        }

        private void HandleRatMazeState(byte[] packet)
        {
            RatMazeFrame frame;
            if (!RatMazeFloor || !IsClient || !RatMazeWire.TryRead(packet, Magic, ProtocolRevision, out frame)) return;
            if (ratMazeBaseline.StoredFrame.HasValue)
            {
                RatMazeFrame previous = ratMazeBaseline.StoredFrame.Value;
                int order = unchecked((int)(frame.Sequence - previous.Sequence));
                if (order < 0) return;
                // 原生按落点找最近出口。待执行的传送不能被同房位置心跳移到另一个出口。
                if (order == 0 && previous.Occlusion && ratMazeBaseline.AppliedSequence != frame.Sequence
                    && frame.Move && frame.Room == previous.Room) return;
            }
            ratMazeBaseline.StoreFrame(frame);
        }

        private void ResetRatMazeRecoveryBaseline()
        {
            ratMazeBaseline.ResetRecovery();
        }

        private bool ApplyRatMazeBaseline()
        {
            if (!IsClient || !RatMazeFloor) return true;
            if (!ratMazeBaseline.StoredFrame.HasValue || ratMazeTailState.ratMazeController == null || !EnvironmentSceneReady()
                || clientRecoveryRequired && !clientRecoveryApplied
                || clientHostResumeRequired && !clientHostResumeApplied) return false;
            RatMazeFrame frame = ratMazeBaseline.StoredFrame.Value;
            if (ratMazeBaseline.AppliedSequence == frame.Sequence) return true;
            RoomHandler target = FindRoomByKey(GameManager.Instance.Dungeon.data.rooms, frame.Room);
            if (target == null) return false;
            RatMazeStep.SetValue(ratMazeTailState.ratMazeController, (int)frame.Step);
            RatMazeLivingRoom.SetValue(ratMazeTailState.ratMazeController, (int)frame.LivingRoom);
            RatMazeErrors.SetValue(ratMazeTailState.ratMazeController, (int)frame.Errors);
            RatMazeEntered.SetValue(ratMazeTailState.ratMazeController, frame.Entered);
            RatMazeActive.SetValue(ratMazeTailState.ratMazeController, frame.Active);
            if (frame.Move) MoveRatMazePlayer(frame, target);
            ratMazeBaseline.MarkApplied(frame.Sequence);
            return true;
        }

        private void MoveRatMazePlayer(RatMazeFrame frame, RoomHandler target)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Vector2 cameraOffset = GameManager.Instance.MainCameraController.transform.position.XY()
                - player.transform.position.XY();
            Vector2 localOffset = player.specRigidbody.UnitBottomLeft - player.transform.position.XY();
            Vector2 landing = new Vector2(frame.X + frame.FootOffsetX, frame.Y + frame.FootOffsetY) - localOffset;
            player.WarpToPointAndBringCoopPartner(landing, false, true);
            player.ForceChangeRoom(target);
            if (frame.Occlusion)
                RatMazeOcclusion.Invoke(ratMazeTailState.ratMazeController, new object[] { player });
            Transform camera = GameManager.Instance.MainCameraController.transform;
            camera.position = (player.transform.position.XY() + cameraOffset).ToVector3ZUp(camera.position.z);
        }

        private void TickRatMaze(float dt)
        {
            if (!RatMazeFloor || !EnvironmentSceneReady()) return;
            if (IsClient)
            {
                if (HasManualPeer && !ClientRecoveryBlocked) ApplyRatMazeBaseline();
                SendRatMazeInput(dt);
            }
            else if (ratMazeBaseline.StoredFrame.HasValue)
            {
                ratMazeTailState.ratMazePublishTimer -= dt;
                if (ratMazeTailState.ratMazePublishTimer <= 0f) PublishRatMazeState();
            }
        }

        private void ClearRatMaze()
        {
            ratMazeTailState.ratMazeController = null;
            ratMazeTailState.ratMazeTerminalRoom = null;
            ratMazeBaseline.Clear();
            ratMazeTailState.ratMazePublishTimer = 0f;
            ratMazeTailState.ratNoteContexts.Clear();
            ratMazeInputCore.ClearInputs();
            ratMazeTailState.ratMazeNativeOcclusion = false;
            ratMazeInputCore.ClearNativeWarped();
        }

        public static void RatNoteDescriptionPrefix(JournalEntry __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (int)__instance.SpecialIdentifier < (int)JournalEntry.CustomJournalEntryType.RAT_NOTE_01
                || (int)__instance.SpecialIdentifier > (int)JournalEntry.CustomJournalEntryType.RAT_NOTE_06) return;
            FloorDescriptor context = plugin.RatMazeFloor ? plugin.currentFloorDescriptor : null;
            FloorDescriptor previous;
            if (plugin.ratMazeTailState.ratNoteContexts.TryGetValue(__instance, out previous) && ReferenceEquals(previous, context)) return;
            __instance.ClearCache();
            plugin.ratMazeTailState.ratNoteContexts[__instance] = context;
        }
    }
}
