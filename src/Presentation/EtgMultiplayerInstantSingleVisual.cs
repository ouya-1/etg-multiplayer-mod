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
        private const byte MsgInstantSingleVisual = InstantSingleVisualWire.Message;

        private sealed class InstantSingleVisualCapture
        {
            internal EtgMultiplayerPlugin Plugin;
            internal GameObject Prefab;
            internal int GunId;
            internal readonly VisualWireScratch<InstantSingleVisualWire.Call> CallBuffer =
                new VisualWireScratch<InstantSingleVisualWire.Call>(InstantSingleVisualWire.MaxCalls);
            internal readonly VisualWireScratch<InstantSingleVisualWire.Pose> PoseBuffer =
                new VisualWireScratch<InstantSingleVisualWire.Pose>(InstantSingleVisualWire.MaxPoses);
            internal readonly List<InstantSingleVisualWire.Call> Calls = new List<InstantSingleVisualWire.Call>();
            internal readonly List<KeyValuePair<GameObject, bool>> Spawned = new List<KeyValuePair<GameObject, bool>>();
        }

        // Each nested Harmony scope owns its lists and buffers until its finalizer exits.
        private sealed class InstantSingleVisualState
        {
            internal readonly Stack<InstantSingleVisualCapture> instantVisualFree = new Stack<InstantSingleVisualCapture>();
            internal uint instantSingleVisualSequence;
            internal readonly Dictionary<int, KeyValuePair<uint, uint>> instantSingleVisualSeen
                = new Dictionary<int, KeyValuePair<uint, uint>>();
        }

        private readonly InstantSingleVisualState instantSingleVisualState = new InstantSingleVisualState();
        private static InstantSingleVisualCapture instantSingleVisualScope;

        private void InstallInstantSingleVisualHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "Move"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeginInstantSingleVisual"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "InstantSingleVisualTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FinishInstantSingleVisual"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new[] { typeof(GameObject), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "InstantSingleVisualSpawnTwo"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "InstantSingleVisualSpawnThree"));
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "InstantSingleVisualSpawnFour"));
        }

        public static void BeginInstantSingleVisual(InstantDamageOneEnemyProjectile __instance, out object __state)
        {
            __state = instantSingleVisualScope;
            instantSingleVisualScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.LocalVitalsReady() || __instance.Owner != GameManager.Instance.PrimaryPlayer
                || __instance.DamagedEnemyVFX == null) return;
            ushort gunId = NoRemoteGun;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                Gun gun = pickup as Gun;
                if (gun == null || !gun.CanCriticalFire || gun.CriticalReplacementProjectile == null) continue;
                InstantDamageOneEnemyProjectile critical = gun.CriticalReplacementProjectile
                    .GetComponent<InstantDamageOneEnemyProjectile>();
                if (critical != null && critical.DamagedEnemyVFX == __instance.DamagedEnemyVFX)
                {
                    gunId = plugin.ToWireGunId(gun.PickupObjectId);
                    break;
                }
            }
            if (gunId == NoRemoteGun) return;
            InstantSingleVisualCapture capture = plugin.instantSingleVisualState.instantVisualFree.Count == 0
                ? new InstantSingleVisualCapture() : plugin.instantSingleVisualState.instantVisualFree.Pop();
            capture.Plugin = plugin;
            capture.GunId = gunId;
            capture.Prefab = __instance.DamagedEnemyVFX;
            instantSingleVisualScope = capture;
        }

        public static IEnumerable<CodeInstruction> InstantSingleVisualTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo method = instruction.operand as MethodInfo;
                string wrapper = null;
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) && method != null)
                {
                    if (method.DeclaringType == typeof(Pixelator) && method.Name == "FadeToColor") wrapper = "InstantSingleVisualWhite";
                    else if (method.DeclaringType == typeof(Pixelator) && method.Name == "TimedFreezeFrame") wrapper = "InstantSingleVisualFreeze";
                    else if (method.DeclaringType == typeof(StickyFrictionManager) && method.Name == "RegisterCustomStickyFriction") wrapper = "InstantSingleVisualFriction";
                }
                if (wrapper != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), wrapper);
                }
                yield return instruction;
            }
        }

        public static void InstantSingleVisualWhite(Pixelator pixelator, float duration, Color color, bool reverse, float hold)
        {
            pixelator.FadeToColor(duration, color, reverse, hold);
            if (instantSingleVisualScope != null)
                instantSingleVisualScope.Calls.Add(new InstantSingleVisualWire.Call { Kind = InstantSingleVisualWire.White,
                    Duration = duration, Hold = hold, Color = color, Options = (byte)(reverse ? 1 : 0) });
        }

        public static void InstantSingleVisualFreeze(Pixelator pixelator, float duration, float hold)
        {
            pixelator.TimedFreezeFrame(duration, hold);
            if (instantSingleVisualScope != null)
                instantSingleVisualScope.Calls.Add(new InstantSingleVisualWire.Call { Kind = InstantSingleVisualWire.Freeze,
                    Duration = duration, Hold = hold });
        }

        public static void InstantSingleVisualFriction(StickyFrictionManager manager, float length, float magnitude,
            bool falloff, bool ignoreFrictReduction)
        {
            manager.RegisterCustomStickyFriction(length, magnitude, falloff, ignoreFrictReduction);
            if (instantSingleVisualScope != null)
                instantSingleVisualScope.Calls.Add(new InstantSingleVisualWire.Call { Kind = InstantSingleVisualWire.Friction,
                    Duration = length, Hold = magnitude, Options = (byte)((falloff ? 1 : 0) | (ignoreFrictReduction ? 2 : 0)) });
        }

        public static void InstantSingleVisualSpawnTwo(GameObject __0, bool __1, GameObject __result)
        {
            RecordInstantSingleVisualSpawn(__0, __result, __1);
        }

        public static void InstantSingleVisualSpawnThree(GameObject __0, GameObject __result)
        {
            RecordInstantSingleVisualSpawn(__0, __result, false);
        }

        public static void InstantSingleVisualSpawnFour(GameObject __0, bool __3, GameObject __result)
        {
            RecordInstantSingleVisualSpawn(__0, __result, __3);
        }

        private static void RecordInstantSingleVisualSpawn(GameObject prefab, GameObject spawned, bool ignorePools)
        {
            InstantSingleVisualCapture capture = instantSingleVisualScope;
            if (capture != null && prefab == capture.Prefab && spawned != null)
                capture.Spawned.Add(new KeyValuePair<GameObject, bool>(spawned, ignorePools));
        }

        public static void FinishInstantSingleVisual(object __state)
        {
            InstantSingleVisualCapture capture = instantSingleVisualScope;
            instantSingleVisualScope = (InstantSingleVisualCapture)__state;
            if (capture == null) return;
            try
            {
                if (capture.Calls.Count != 0 || capture.Spawned.Count != 0)
                    SendInstantSingleVisual(capture);
            }
            finally
            {
                capture.Calls.Clear();
                capture.Spawned.Clear();
                capture.Prefab = null;
                capture.Plugin.instantSingleVisualState.instantVisualFree.Push(capture);
                capture.Plugin = null;
            }
        }

        private static void SendInstantSingleVisual(InstantSingleVisualCapture capture)
        {
            EtgMultiplayerPlugin plugin = capture.Plugin;
            InstantSingleVisualWire.Pose[] poses = capture.PoseBuffer.Get(capture.Spawned.Count);
            for (int index = 0; index < poses.Length; index++)
            {
                GameObject spawned = capture.Spawned[index].Key;
                tk2dBaseSprite sprite = spawned.GetComponent<tk2dBaseSprite>();
                poses[index] = new InstantSingleVisualWire.Pose { Position = spawned.transform.position,
                    Rotation = spawned.transform.rotation, Scale = spawned.transform.localScale,
                    SpriteScale = sprite.scale, Height = sprite.HeightOffGround,
                    Flags = (byte)((capture.Spawned[index].Value ? InstantSingleVisualWire.IgnorePools : 0)
                        | (sprite.FlipX ? InstantSingleVisualWire.FlipX : 0) | (sprite.FlipY ? InstantSingleVisualWire.FlipY : 0)
                        | (sprite.IsPerpendicular ? InstantSingleVisualWire.Perpendicular : 0)) };
            }
            if (++plugin.instantSingleVisualState.instantSingleVisualSequence == 0) ++plugin.instantSingleVisualState.instantSingleVisualSequence;
            byte[] packet = InstantSingleVisualWire.Build(new InstantSingleVisualWire.Frame {
                Slot = plugin.IsClient ? plugin.mySlot : (byte)0, Sequence = plugin.instantSingleVisualState.instantSingleVisualSequence,
                GunId = capture.GunId, Calls = capture.CallBuffer.Copy(capture.Calls), Poses = poses }, ProtocolRevision);
            if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer); else plugin.BroadcastWorldPacket(packet);
        }

        private void HandleInstantSingleVisualUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding
                || !ReceiveInstantSingleVisual(packet)) return;
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool ReceiveInstantSingleVisual(byte[] packet)
        {
            InstantSingleVisualWire.Frame frame = InstantSingleVisualWire.ReadValidated(packet);
            Peer owner = PlayerShotPeer(frame.Slot);
            if (frame.Slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return false;
            KeyValuePair<uint, uint> seen;
            if (instantSingleVisualState.instantSingleVisualSeen.TryGetValue(frame.Slot, out seen) && seen.Key == currentEnvelopeBinding
                && unchecked((int)(frame.Sequence - seen.Value)) <= 0) return false;
            Gun gun = pickupWireMap != null ? pickupWireMap.ShadowGun(FromWireGunId(frame.GunId)) : null;
            InstantDamageOneEnemyProjectile critical = gun != null && gun.CriticalReplacementProjectile != null
                ? gun.CriticalReplacementProjectile.GetComponent<InstantDamageOneEnemyProjectile>() : null;
            if (gun == null || !gun.CanCriticalFire || critical == null
                || (frame.Poses.Length > 0 && critical.DamagedEnemyVFX == null)) return false;
            instantSingleVisualState.instantSingleVisualSeen[frame.Slot] = new KeyValuePair<uint, uint>(currentEnvelopeBinding, frame.Sequence);
            foreach (InstantSingleVisualWire.Call call in frame.Calls)
            {
                if (call.Kind == InstantSingleVisualWire.White)
                    Pixelator.Instance.FadeToColor(call.Duration, call.Color, (call.Options & 1) != 0, call.Hold);
                else if (call.Kind == InstantSingleVisualWire.Friction)
                    StickyFrictionManager.Instance.RegisterCustomStickyFriction(call.Duration, call.Hold,
                        (call.Options & 1) != 0, (call.Options & 2) != 0);
                else Pixelator.Instance.TimedFreezeFrame(call.Duration, call.Hold);
            }
            if (frame.Poses.Length > 0)
            {
                GameObject prefab = critical.DamagedEnemyVFX;
                foreach (InstantSingleVisualWire.Pose pose in frame.Poses)
                {
                    GameObject spawned = SpawnManager.SpawnVFX(prefab, pose.Position, pose.Rotation,
                        (pose.Flags & InstantSingleVisualWire.IgnorePools) != 0);
                    spawned.transform.localScale = pose.Scale;
                    tk2dBaseSprite sprite = spawned.GetComponent<tk2dBaseSprite>();
                    sprite.scale = pose.SpriteScale;
                    sprite.HeightOffGround = pose.Height;
                    sprite.FlipX = (pose.Flags & InstantSingleVisualWire.FlipX) != 0;
                    sprite.FlipY = (pose.Flags & InstantSingleVisualWire.FlipY) != 0;
                    sprite.IsPerpendicular = (pose.Flags & InstantSingleVisualWire.Perpendicular) != 0;
                }
            }
            return true;
        }

        private void ClearInstantSingleVisualSlot(int slot)
        {
            instantSingleVisualState.instantSingleVisualSeen.Remove(slot);
        }

        private void ClearInstantSingleVisual()
        {
            instantSingleVisualState.instantSingleVisualSeen.Clear();
            instantSingleVisualScope = null;
        }
    }
}
