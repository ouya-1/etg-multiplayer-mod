using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MovingHazardCorrection
        {
            public MovingPathHazardEntry entry;
            public MovingHazardWire.Record record;
            public bool movingPixels;
            public float receivedAt;
        }

        private sealed class MovingHazardNodeWait
        {
            public uint sequence;
            public float deadline;
        }

        private readonly Dictionary<SpeculativeRigidbody, MovingHazardCorrection> movingHazardCorrections
            = new Dictionary<SpeculativeRigidbody, MovingHazardCorrection>();
        private readonly Dictionary<PathMover, MovingHazardNodeWait> movingHazardNodeWaits
            = new Dictionary<PathMover, MovingHazardNodeWait>();
        private readonly Dictionary<PathMover, MovingHazardNodeWait> movingHazardRemoteWaits
            = new Dictionary<PathMover, MovingHazardNodeWait>();
        private uint movingHazardNodeWaitSequence;

        private static void InstallMovingHazardPhysics(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PhysicsEngine), "LateUpdate"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MovingHazardPhysicsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PathMover), "PathTargetReached"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MovingHazardNodeWaitTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PathMover), "PathToNextNode"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MovingHazardPathDeparturePrefix"));
            harmony.Patch(AccessTools.Method(typeof(PathMover), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MovingHazardPathDestroyedPrefix"));
        }

        private static IEnumerable<CodeInstruction> MovingHazardNodeWaitTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo invoke = AccessTools.Method(typeof(MonoBehaviour), "Invoke", new[] { typeof(string), typeof(float) });
            MethodInfo capture = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MovingHazardNodeInvoke");
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = original;
                if (Equals(instruction.operand, invoke))
                {
                    instruction = new CodeInstruction(original);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = capture;
                }
                yield return instruction;
            }
        }

        private static void MovingHazardNodeInvoke(PathMover mover, string method, float delay)
        {
            if (Instance != null)
                Instance.movingHazardNodeWaits[mover] = new MovingHazardNodeWait {
                    sequence = ++Instance.movingHazardNodeWaitSequence, deadline = Time.time + delay,
                };
            mover.Invoke(method, delay);
        }

        private static void MovingHazardPathDeparturePrefix(PathMover __instance)
        {
            if (Instance != null) Instance.movingHazardNodeWaits.Remove(__instance);
        }

        private static void MovingHazardPathDestroyedPrefix(PathMover __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.movingHazardNodeWaits.Remove(__instance);
            plugin.movingHazardRemoteWaits.Remove(__instance);
            SpeculativeRigidbody body = __instance.specRigidbody;
            if (ReferenceEquals(body, null)) return;
            body.OnPreMovement -= plugin.MovingHazardPreMovement;
            body.OnPostRigidbodyMovement -= plugin.MovingHazardPostMovement;
            plugin.movingHazardCorrections.Remove(body);
        }

        private static IEnumerable<CodeInstruction> MovingHazardPhysicsTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            FieldInfo pathMode = AccessTools.Field(typeof(SpeculativeRigidbody), "PathMode");
            FieldInfo pathTarget = AccessTools.Field(typeof(SpeculativeRigidbody), "PathTarget");
            FieldInfo position = AccessTools.Field(typeof(SpeculativeRigidbody), "m_position");
            MethodInfo pathEnd = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MovingHazardPathEndEnabled");
            MethodInfo imparted = AccessTools.PropertyGetter(typeof(SpeculativeRigidbody), "ImpartedPixelsToMove");
            FieldInfo pixelX = AccessTools.Field(typeof(IntVector2), "x");
            MethodInfo movementPixels = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MovingHazardReadMovementPixels");
            for (int index = 0; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                if (index + 6 < body.Count && instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, pathMode)
                    && (body[index + 1].opcode == OpCodes.Brfalse || body[index + 1].opcode == OpCodes.Brfalse_S)
                    && Equals(body[index + 3].operand, pathTarget) && Equals(body[index + 6].operand, position))
                {
                    instruction = new CodeInstruction(instruction);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = pathEnd;
                }
                else if (index + 3 < body.Count && Equals(instruction.operand, imparted)
                    && body[index + 3].opcode == OpCodes.Ldfld && Equals(body[index + 3].operand, pixelX))
                {
                    instruction = new CodeInstruction(instruction);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = movementPixels;
                }
                yield return instruction;
            }
        }

        private static bool MovingHazardPathEndEnabled(SpeculativeRigidbody body)
        {
            MovingHazardCorrection correction;
            return body.PathMode && (Instance == null
                || !Instance.movingHazardCorrections.TryGetValue(body, out correction)
                || !correction.movingPixels || body.ImpartedPixelsToMove == IntVector2.Zero);
        }

        private static IntVector2 MovingHazardReadMovementPixels(SpeculativeRigidbody body)
        {
            IntVector2 pixels = body.ImpartedPixelsToMove;
            MovingHazardCorrection correction;
            if (Instance != null && Instance.movingHazardCorrections.TryGetValue(body, out correction)
                && correction.movingPixels && pixels == IntVector2.Zero)
            {
                correction.movingPixels = false;
                if (body.PathMode)
                    body.Velocity = (PhysicsEngine.PixelToUnit(body.PathTarget) - body.Position.UnitPosition).normalized * body.PathSpeed;
            }
            return pixels;
        }

        private void QueueMovingHazardCorrection(MovingPathHazardEntry entry, MovingHazardWire.Record record)
        {
            MovingHazardCorrection correction;
            if (!movingHazardCorrections.TryGetValue(entry.body, out correction))
            {
                correction = new MovingHazardCorrection();
                movingHazardCorrections.Add(entry.body, correction);
                entry.body.OnPreMovement += MovingHazardPreMovement;
                entry.body.OnPostRigidbodyMovement += MovingHazardPostMovement;
            }
            correction.entry = entry;
            correction.record = record;
            correction.receivedAt = Time.time;
        }

        private void MovingHazardPreMovement(SpeculativeRigidbody body)
        {
            MovingHazardCorrection correction = movingHazardCorrections[body];
            MovingHazardWire.Record record = correction.record;
            PathMover mover = correction.entry.mover;
            Vector2 position = body.Position.UnitPosition;
            float targetX, targetY;
            int mode = ComputeMovingHazardCorrection(position.x, position.y, record.X, record.Y,
                mover.CurrentIndex, record.CurrentIndex, out targetX, out targetY);
            int targetDelta = (record.Flags & MovingHazardWire.FlagDeltaNegative) != 0 ? -1 : 1;
            int localDelta = PathMoverDeltaField != null ? (int)PathMoverDeltaField.GetValue(mover) : 1;
            bool sameWait = mover.CurrentIndex == record.CurrentIndex && localDelta == targetDelta
                && !body.PathMode && mover.IsInvoking("PathToNextNode");

            mover.Paused = (record.Flags & MovingHazardWire.FlagPaused) != 0;
            if ((record.Flags & MovingHazardWire.FlagNodeDelay) != 0)
            {
                MovingHazardNodeWait remoteWait;
                bool keepNativeWait = sameWait;
                if (!movingHazardRemoteWaits.TryGetValue(mover, out remoteWait) || remoteWait.sequence != record.WaitSequence)
                {
                    if (remoteWait != null) keepNativeWait = false;
                    MovingHazardNodeWait nativeWait;
                    float deadline = sameWait && remoteWait == null && movingHazardNodeWaits.TryGetValue(mover, out nativeWait)
                        ? nativeWait.deadline : correction.receivedAt + record.WaitSeconds;
                    remoteWait = new MovingHazardNodeWait { sequence = record.WaitSequence, deadline = deadline };
                    movingHazardRemoteWaits[mover] = remoteWait;
                }
                if (!keepNativeWait || !movingHazardNodeWaits.ContainsKey(mover))
                {
                    mover.CancelInvoke("PathToNextNode");
                    MovingHazardNodeInvoke(mover, "PathToNextNode", Mathf.Max(0f, remoteWait.deadline - Time.time));
                }
            }
            else
            {
                mover.CancelInvoke("PathToNextNode");
                movingHazardNodeWaits.Remove(mover);
                movingHazardRemoteWaits.Remove(mover);
            }
            if (PathMoverDeltaField != null)
                PathMoverDeltaField.SetValue(mover, targetDelta);
            if (PathMoverIndexField != null) PathMoverIndexField.SetValue(mover, (int)record.CurrentIndex);
            body.PathTarget = PhysicsEngine.UnitToPixel(mover.GetPositionOfNode(record.CurrentIndex));
            body.PathMode = (record.Flags & MovingHazardWire.FlagPathActive) != 0;
            body.PathSpeed = mover.Paused ? 0f : Mathf.Abs(mover.PathSpeed);
            if (!body.PathMode) body.Velocity = Vector2.zero;

            IntVector2 pixels = mode == 0 ? IntVector2.Zero
                : PhysicsEngine.UnitToPixel(new Vector2(targetX, targetY)) - body.Position.PixelPosition;
            correction.movingPixels = pixels != IntVector2.Zero;
            body.ImpartedPixelsToMove += pixels;
        }

        private void MovingHazardPostMovement(SpeculativeRigidbody body, Vector2 unitDelta, IntVector2 pixelDelta)
        {
            body.OnPreMovement -= MovingHazardPreMovement;
            body.OnPostRigidbodyMovement -= MovingHazardPostMovement;
            movingHazardCorrections.Remove(body);
        }

        private void ClearMovingHazardCorrections()
        {
            foreach (SpeculativeRigidbody body in movingHazardCorrections.Keys)
            {
                if (body == null) continue;
                body.OnPreMovement -= MovingHazardPreMovement;
                body.OnPostRigidbodyMovement -= MovingHazardPostMovement;
            }
            movingHazardCorrections.Clear();
            movingHazardRemoteWaits.Clear();
        }
    }
}
