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
        private sealed class RatMazeInput
        {
            internal RatMazeInputFrame Frame;
            internal RoomHandler Room;
            internal Vector2 Center;
            internal float ReceivedAt;
        }

        private static readonly FieldInfo RatMazeRooms = AccessTools.Field(typeof(ResourcefulRatMazeSystemController), "m_centralRoomSeries");
        private readonly Dictionary<int, RatMazeInput> ratMazeInputs = new Dictionary<int, RatMazeInput>();
        private readonly RatMazeInput hostRatMazeInput = new RatMazeInput();
        private RatMazeInput ratMazeDecision;
        private int ratMazeDriver = -1;
        private bool ratMazeNativeWarped;
        private float ratMazeInputTimer;

        private void InstallRatMazeInputHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ResourcefulRatMazeSystemController), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatMazeInputTranspiler"));
            foreach (string method in new[] { "HandleContinuance", "HandleVictory", "HandleFailure" })
                harmony.Patch(AccessTools.Method(typeof(ResourcefulRatMazeSystemController), method),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RatMazeLandingTranspiler"));
        }

        private bool TryRatMazeInput(int slot, out RatMazeInput input)
        {
            input = null;
            if (!CoopSlotConnected(slot) || IsCoopDown(slot)) return false;
            if (slot == 0)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (player.IsGhost || player.healthHaver.IsDead || player.CurrentRoom == null) return false;
                Vector2 point = player.transform.position.XY();
                Vector2 foot = player.specRigidbody.UnitBottomLeft - point;
                hostRatMazeInput.Room = player.CurrentRoom;
                hostRatMazeInput.Center = player.CenterPosition;
                hostRatMazeInput.Frame = new RatMazeInputFrame { X = point.x, Y = point.y,
                    FootOffsetX = foot.x, FootOffsetY = foot.y, InExit = player.InExitCell };
                input = hostRatMazeInput;
                return true;
            }
            return ratMazeInputs.TryGetValue(slot, out input) && ratMazeFrame.HasValue
                && input.Frame.Sequence == ratMazeFrame.Value.Sequence
                && Time.unscaledTime - input.ReceivedAt <= 1.5f;
        }

        private bool SelectRatMazeInput(ResourcefulRatMazeSystemController controller)
        {
            ratMazeDecision = null;
            ratMazeNativeWarped = false;
            if (!EnvironmentSceneReady()) return false;
            controller.Initialize();
            if (ratMazeDriver >= 0 && CoopSlotConnected(ratMazeDriver) && !IsCoopDown(ratMazeDriver))
                return TryRatMazeInput(ratMazeDriver, out ratMazeDecision);
            ratMazeDriver = -1;
            bool entered = (bool)RatMazeEntered.GetValue(controller);
            RoomHandler first = ((List<RoomHandler>)RatMazeRooms.GetValue(controller))[0];
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                RatMazeInput candidate;
                if (!TryRatMazeInput(slot, out candidate) || !entered && candidate.Room != first) continue;
                ratMazeDriver = slot;
                ratMazeDecision = candidate;
                return true;
            }
            return false;
        }

        private void SendRatMazeInput(float dt)
        {
            if (!RatMazeBaselineReady || ClientRecoveryBlocked || IsCoopDown(mySlot) || !HasManualPeer) return;
            if (ratMazeFrame.HasValue && !ratMazeFrame.Value.Active) return;
            ratMazeInputTimer -= dt;
            if (ratMazeInputTimer > 0f) return;
            ratMazeInputTimer = 0.1f;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Vector2 point = player.transform.position.XY();
            Vector2 foot = player.specRigidbody.UnitBottomLeft - point;
            RatMazeInputFrame frame = new RatMazeInputFrame {
                Slot = mySlot, Sequence = ratMazeAppliedSequence,
                Room = NetworkRoomKey(player.CurrentRoom.area.basePosition), X = point.x, Y = point.y,
                FootOffsetX = foot.x, FootOffsetY = foot.y, InExit = player.InExitCell
            };
            SendWorldPacket(RatMazeInputWire.Write(frame, Magic, ProtocolRevision), manualPeer);
        }

        private void HandleRatMazeInput(byte[] packet, Peer connection)
        {
            RatMazeInputFrame frame;
            if (!RatMazeFloor || IsClient || !EnvironmentSceneReady()
                || !RatMazeInputWire.TryRead(packet, Magic, ProtocolRevision, out frame)
                || frame.Slot != connection.assignedSlot || !CoopSlotConnected(frame.Slot)
                || IsCoopDown(frame.Slot)) return;
            RoomHandler room = FindRoomByKey(GameManager.Instance.Dungeon.data.rooms, frame.Room);
            PlayerVitals vitals;
            if (room == null || !playerVitals.TryGetValue(frame.Slot, out vitals)) return;
            RatMazeInput entry;
            if (!ratMazeInputs.TryGetValue(frame.Slot, out entry))
            {
                entry = new RatMazeInput();
                ratMazeInputs[frame.Slot] = entry;
            }
            entry.Frame = frame;
            entry.Room = room;
            entry.Center = new Vector2(frame.X, frame.Y) + vitals.hitboxOffset;
            entry.ReceivedAt = Time.unscaledTime;
        }

        public static IEnumerable<CodeInstruction> RatMazeInputTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                MemberInfo member = instruction.operand as MemberInfo;
                string replacement = null;
                if (member != null)
                {
                    if (member.Name == "get_BestActivePlayer") replacement = "RatMazeDecisionPlayer";
                    else if (member.Name == "IsGhost" && instruction.opcode == OpCodes.Ldfld) replacement = "RatMazeDecisionGhost";
                    else if (member.Name == "get_IsDead") replacement = "RatMazeDecisionDead";
                    else if (member.Name == "get_CurrentRoom") replacement = "RatMazeDecisionRoom";
                    else if (member.Name == "get_CenterPosition") replacement = "RatMazeDecisionCenter";
                    else if (member.Name == "get_InExitCell") replacement = "RatMazeDecisionExit";
                }
                CodeInstruction copy = new CodeInstruction(instruction);
                if (replacement != null)
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return copy;
            }
        }

        public static IEnumerable<CodeInstruction> RatMazeLandingTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            int playerPositions = 0;
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            for (int index = 0; index < body.Count; index++)
            {
                CodeInstruction copy = new CodeInstruction(body[index]);
                MethodInfo method = copy.operand as MethodInfo;
                if (method != null && method.Name == "get_CurrentRoom")
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatMazeDecisionRoom");
                }
                else if (method != null && method.Name == "WarpToPointAndBringCoopPartner")
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatMazeNativeWarp");
                }
                yield return copy;
                if (method != null && method.Name == "XY" && index >= 3
                    && body[index - 3].opcode == OpCodes.Ldarg_1
                    && (body[index - 2].operand as MethodInfo) != null
                    && ((MethodInfo)body[index - 2].operand).Name == "get_transform"
                    && (body[index - 1].operand as MethodInfo) != null
                    && ((MethodInfo)body[index - 1].operand).Name == "get_position")
                {
                    playerPositions++;
                    if (playerPositions == 2)
                        yield return new CodeInstruction(OpCodes.Call,
                            AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatMazeDecisionOrigin"));
                }
            }
        }

        private static RatMazeInput RemoteRatMazeDecision
        {
            get { return Instance != null && Instance.RatMazeFloor && !Instance.IsClient && Instance.ratMazeDriver > 0
                ? Instance.ratMazeDecision : null; }
        }

        public static PlayerController RatMazeDecisionPlayer(GameManager manager)
        {
            return RemoteRatMazeDecision != null ? manager.PrimaryPlayer : manager.BestActivePlayer;
        }
        public static bool RatMazeDecisionGhost(PlayerController player)
        {
            return RemoteRatMazeDecision == null && player.IsGhost;
        }
        public static bool RatMazeDecisionDead(HealthHaver health)
        {
            return RemoteRatMazeDecision == null && health.IsDead;
        }
        public static RoomHandler RatMazeDecisionRoom(PlayerController player)
        {
            RatMazeInput input = RemoteRatMazeDecision;
            return input == null ? player.CurrentRoom : input.Room;
        }
        public static Vector2 RatMazeDecisionCenter(PlayerController player)
        {
            RatMazeInput input = RemoteRatMazeDecision;
            return input == null ? player.CenterPosition : input.Center;
        }
        public static bool RatMazeDecisionExit(PlayerController player)
        {
            RatMazeInput input = RemoteRatMazeDecision;
            return input == null ? player.InExitCell : input.Frame.InExit;
        }
        public static Vector2 RatMazeDecisionOrigin(Vector2 original)
        {
            RatMazeInput input = RemoteRatMazeDecision;
            return input == null ? original : new Vector2(input.Frame.X, input.Frame.Y);
        }
        public static void RatMazeNativeWarp(PlayerController player, Vector2 target, bool poof, bool followers)
        {
            RatMazeInput input = RemoteRatMazeDecision;
            if (input != null)
            {
                Vector2 localFoot = player.specRigidbody.UnitBottomLeft - player.transform.position.XY();
                target += new Vector2(input.Frame.FootOffsetX, input.Frame.FootOffsetY) - localFoot;
            }
            player.WarpToPointAndBringCoopPartner(target, poof, followers);
            if (Instance != null) Instance.ratMazeNativeWarped = true;
        }
    }
}
