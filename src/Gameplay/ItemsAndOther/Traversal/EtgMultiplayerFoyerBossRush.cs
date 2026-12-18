using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte FoyerShortcutKindRequest = 1;
        private const byte FoyerShortcutKindState = 2;
        private const byte FoyerShortcutFlagAnimate = 1 << 0;
        private const byte FoyerShortcutFlagDirRight = 1 << 1;
        private const byte FoyerShortcutFlagBossRushPaid = 1 << 2;
        private const byte FoyerShortcutFlagHasTarget = 1 << 3;
        private const int FoyerShortcutMaxTargetBytes = 64;

        private static readonly FieldInfo RushShortcuts = AccessTools.Field(typeof(ShortcutElevatorController), "availableShortcuts");
        private static readonly FieldInfo RushSelection = AccessTools.Field(typeof(ShortcutElevatorController), "m_selectedShortcutIndex");
        private static readonly FieldInfo RushPaid = AccessTools.Field(typeof(ShortcutElevatorController), "m_bossRushValid");
        private static readonly FieldInfo RushRotating = AccessTools.Field(typeof(ShortcutElevatorController), "m_isRotating");
        private static readonly FieldInfo RushDeparting = AccessTools.Field(typeof(ShortcutElevatorController), "m_isDeparting");
        private static readonly FieldInfo RushQueuedLeft = AccessTools.Field(typeof(ShortcutElevatorController), "m_queuedRotationLeft");
        private static readonly FieldInfo RushQueuedRight = AccessTools.Field(typeof(ShortcutElevatorController), "m_queuedRotationRight");
        private static readonly MethodInfo RushCheckPlayers = AccessTools.Method(typeof(ShortcutElevatorController), "CheckPlayerPositions");
        private static readonly MethodInfo RushSetSherpaText = AccessTools.Method(typeof(ShortcutElevatorController), "SetSherpaText");
        private static readonly MethodInfo RushRotateLeftMethod = AccessTools.Method(typeof(ShortcutElevatorController), "RotateLeft", new Type[] { typeof(PressurePlate) });
        private static readonly MethodInfo RushRotateRightMethod = AccessTools.Method(typeof(ShortcutElevatorController), "RotateRight", new Type[] { typeof(PressurePlate) });
        private static readonly FieldInfo OptionsLastShortcutTargetField = AccessTools.Field(typeof(GameOptions), "lastUsedShortcutTarget");

        private sealed class FoyerRushPlatformCore
        {
            private ShortcutElevatorController observedElevator;
            private SpeculativeRigidbody observedFloor;

            internal ShortcutElevatorController Elevator { get { return observedElevator; } }
            internal SpeculativeRigidbody Floor { get { return observedFloor; } }

            internal void ObserveHostEntrance(ShortcutElevatorController elevator, SpeculativeRigidbody floor)
            {
                observedElevator = elevator;
                observedFloor = floor;
            }

            internal void RestoreAfterReadyReset(ShortcutElevatorController elevator, SpeculativeRigidbody floor)
            {
                observedElevator = elevator;
                observedFloor = floor;
            }

            internal void ClearEntrance()
            {
                observedElevator = null;
                observedFloor = null;
            }
        }

        private readonly FoyerRushPlatformCore foyerRushPlatform = new FoyerRushPlatformCore();
        private ShortcutElevatorController foyerRushElevator { get { return foyerRushPlatform.Elevator; } }
        private sealed class FoyerBossRushDisplayState
        {
            internal ShortcutElevatorController foyerShortcutController;
            internal bool suppressClientShortcutStartRotate;
            internal bool lastHostShortcutDirRight = true;
            internal ushort hostFoyerShortcutSeq;
            internal ushort clientFoyerShortcutSeq;
            internal bool hasPendingFoyerShortcutState;
            internal byte pendingFoyerShortcutFlags;
            internal int pendingFoyerShortcutDefinedIndex = -1;
            internal string pendingFoyerShortcutTarget = "";
            internal float nextClientShortcutRequestAt;
        }

        private readonly FoyerBossRushDisplayState foyerBossRushDisplayState = new FoyerBossRushDisplayState();
        private SpeculativeRigidbody foyerRushFloor { get { return foyerRushPlatform.Floor; } }
        private ShortcutDefinition? foyerRushSelection;
        private bool foyerRushFrozen;

        private void InstallFoyerBossRushHooks(Harmony harmony)
        {
            Type pluginType = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(ShortcutElevatorController), "OnElevatorTriggerEnter"),
                prefix: new HarmonyMethod(pluginType.GetMethod("FoyerBossRushPrefix")));
            harmony.Patch(AccessTools.Method(typeof(ShortcutElevatorController), "HandleRushTriggerEntered"),
                prefix: new HarmonyMethod(pluginType.GetMethod("FoyerBossRushPaymentPrefix")));

            MethodInfo startMethod = AccessTools.Method(typeof(ShortcutElevatorController), "Start");
            if (startMethod != null)
            {
                harmony.Patch(startMethod,
                    prefix: new HarmonyMethod(pluginType, "FoyerShortcutStartPrefix"),
                    finalizer: new HarmonyMethod(pluginType, "FoyerShortcutStartFinalizer"));
            }
            if (RushRotateLeftMethod != null)
            {
                harmony.Patch(RushRotateLeftMethod,
                    prefix: new HarmonyMethod(pluginType, "FoyerShortcutRotateLeftPrefix"));
            }
            if (RushRotateRightMethod != null)
            {
                harmony.Patch(RushRotateRightMethod,
                    prefix: new HarmonyMethod(pluginType, "FoyerShortcutRotateRightPrefix"));
            }
            MethodInfo rotateCoroutine = AccessTools.Method(typeof(ShortcutElevatorController), "RotateRight",
                new Type[] { typeof(string), typeof(string), typeof(int), typeof(int) });
            if (rotateCoroutine != null)
            {
                harmony.Patch(rotateCoroutine,
                    prefix: new HarmonyMethod(pluginType, "FoyerShortcutRotateCoroutinePrefix"));
                MethodInfo moveNext = AccessTools.EnumeratorMoveNext(rotateCoroutine);
                if (moveNext != null)
                {
                    harmony.Patch(moveNext,
                        transpiler: new HarmonyMethod(pluginType, "FoyerShortcutRotateMoveNextTranspiler"));
                }
            }
            MethodInfo paymentValid = AccessTools.Method(typeof(ShortcutElevatorController), "SetBossRushPaymentValid");
            if (paymentValid != null)
            {
                harmony.Patch(paymentValid,
                    postfix: new HarmonyMethod(pluginType, "FoyerShortcutPaymentValidPostfix"));
            }
        }

        private static IEnumerator EmptyShortcutEnumerator()
        {
            yield break;
        }

        public static void FoyerShortcutStartPrefix(ShortcutElevatorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            plugin.foyerBossRushDisplayState.foyerShortcutController = __instance;
            if (plugin.IsClient && GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsFoyer)
                plugin.foyerBossRushDisplayState.suppressClientShortcutStartRotate = true;
        }

        public static void FoyerShortcutStartFinalizer(ShortcutElevatorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.foyerBossRushDisplayState.suppressClientShortcutStartRotate = false;
            if (__instance == null || !GameManager.HasInstance || GameManager.Instance == null || !GameManager.Instance.IsFoyer) return;
            plugin.foyerBossRushDisplayState.foyerShortcutController = __instance;

            if (plugin.IsClient)
            {
                EnsureClientShortcutPlatesBound(__instance);
                if (plugin.foyerBossRushDisplayState.hasPendingFoyerShortcutState)
                    plugin.ApplyClientFoyerShortcutState(false);
            }
        }

        private static void EnsureClientShortcutPlatesBound(ShortcutElevatorController elevator)
        {
            if (elevator == null || RushShortcuts == null) return;
            List<ShortcutDefinition> avail = RushShortcuts.GetValue(elevator) as List<ShortcutDefinition>;
            if (avail != null && avail.Count > 0) return;
            if (elevator.RotateLeftPlate != null && RushRotateLeftMethod != null)
            {
                Action<PressurePlate> leftDel = (Action<PressurePlate>)Delegate.CreateDelegate(
                    typeof(Action<PressurePlate>), elevator, RushRotateLeftMethod);
                elevator.RotateLeftPlate.OnPressurePlateDepressed = (Action<PressurePlate>)Delegate.Combine(
                    elevator.RotateLeftPlate.OnPressurePlateDepressed, leftDel);
            }
            if (elevator.RotateRightPlate != null && RushRotateRightMethod != null)
            {
                Action<PressurePlate> rightDel = (Action<PressurePlate>)Delegate.CreateDelegate(
                    typeof(Action<PressurePlate>), elevator, RushRotateRightMethod);
                elevator.RotateRightPlate.OnPressurePlateDepressed = (Action<PressurePlate>)Delegate.Combine(
                    elevator.RotateRightPlate.OnPressurePlateDepressed, rightDel);
            }
        }

        public static bool FoyerShortcutRotateLeftPrefix(ShortcutElevatorController __instance, PressurePlate obj)
        {
            return HandleFoyerShortcutPlatePress(__instance, false);
        }

        public static bool FoyerShortcutRotateRightPrefix(ShortcutElevatorController __instance, PressurePlate obj)
        {
            return HandleFoyerShortcutPlatePress(__instance, true);
        }

        private static bool HandleFoyerShortcutPlatePress(ShortcutElevatorController elevator, bool dirRight)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (plugin == null || elevator == null || gm == null || !gm.IsFoyer) return true;
            if (!plugin.hosting && !plugin.IsClient) return true;
            plugin.foyerBossRushDisplayState.foyerShortcutController = elevator;
            if (plugin.IsClient)
            {
                plugin.SendFoyerShortcutRotateRequest(dirRight);
                return false;
            }
            plugin.TryHostRotateShortcut(elevator, dirRight);
            return false;
        }

        public static bool FoyerShortcutRotateCoroutinePrefix(ShortcutElevatorController __instance,
            int change, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            plugin.foyerBossRushDisplayState.foyerShortcutController = __instance;
            if (plugin.IsClient && plugin.foyerBossRushDisplayState.suppressClientShortcutStartRotate)
            {
                __result = EmptyShortcutEnumerator();
                return false;
            }
            if (plugin.hosting && !plugin.IsClient)
                plugin.foyerBossRushDisplayState.lastHostShortcutDirRight = change >= 0;
            return true;
        }

        public static IEnumerable<CodeInstruction> FoyerShortcutRotateMoveNextTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo helper = AccessTools.Method(typeof(EtgMultiplayerPlugin), "WriteShortcutLastUsedTarget",
                new Type[] { typeof(GameOptions), typeof(string) });
            foreach (CodeInstruction inst in instructions)
            {
                if (OptionsLastShortcutTargetField != null && helper != null
                    && inst.opcode == OpCodes.Stfld && Equals(inst.operand, OptionsLastShortcutTargetField))
                {
                    yield return new CodeInstruction(OpCodes.Call, helper);
                }
                else
                {
                    yield return inst;
                }
            }
        }

        public static void WriteShortcutLastUsedTarget(GameOptions options, string target)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient) return;
            if (options != null) options.lastUsedShortcutTarget = target;
            if (plugin != null && plugin.hosting && !plugin.IsClient
                && GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsFoyer)
            {
                plugin.BroadcastFoyerShortcutStateFromHost(true);
            }
        }

        public static void FoyerShortcutPaymentValidPostfix(ShortcutElevatorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            plugin.foyerBossRushDisplayState.foyerShortcutController = __instance;
            if (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsFoyer)
                plugin.BroadcastFoyerShortcutStateFromHost(false);
        }

        internal bool TryHostRotateShortcut(ShortcutElevatorController elevator, bool dirRight)
        {
            if (elevator == null || !hosting || IsClient || sessionStarted) return false;
            if (RushShortcuts == null || RushRotating == null || RushDeparting == null) return false;
            List<ShortcutDefinition> avail = RushShortcuts.GetValue(elevator) as List<ShortcutDefinition>;
            if (avail == null || avail.Count == 0) return false;
            if ((bool)RushDeparting.GetValue(elevator)) return false;
            bool playersClear = RushCheckPlayers == null || (bool)RushCheckPlayers.Invoke(elevator, null);
            if (!playersClear) return false;

            foyerBossRushDisplayState.lastHostShortcutDirRight = dirRight;
            bool rotating = (bool)RushRotating.GetValue(elevator);
            if (!rotating)
            {
                string baseAnim = dirRight ? "bullet_elevator_turn" : "bullet_elevator_turn_reverse";
                string shellAnim = dirRight ? "bullet_elevator_bullet_turn" : "bullet_elevator_bullet_turn_reverse";
                elevator.StartCoroutine(elevator.RotateRight(baseAnim, shellAnim, dirRight ? 1 : -1));
            }
            else
            {
                if (RushQueuedLeft != null) RushQueuedLeft.SetValue(elevator, !dirRight);
                if (RushQueuedRight != null) RushQueuedRight.SetValue(elevator, dirRight);
            }
            return true;
        }

        private void SendFoyerShortcutRotateRequest(bool dirRight)
        {
            if (!IsClient || mySlot == 0 || !HasManualPeer || sessionStarted) return;
            if (Time.unscaledTime < foyerBossRushDisplayState.nextClientShortcutRequestAt) return;
            foyerBossRushDisplayState.nextClientShortcutRequestAt = Time.unscaledTime + 0.35f;
            byte[] packet = BuildFoyerShortcutRequestPacket((byte)mySlot, dirRight);
            SendTo(packet, manualPeer);
        }

        internal static byte[] BuildFoyerShortcutRequestPacket(byte slot, bool dirRight)
        {
            byte[] packet = new byte[24];
            WritePacketHeader(packet, MsgFoyerShortcutSync, slot, Vector3.zero, 0, 0, 0);
            packet[6] = FoyerShortcutKindRequest;
            packet[7] = (byte)(dirRight ? 1 : 2);
            return packet;
        }

        internal static byte[] BuildFoyerShortcutStatePacket(ushort seq, bool animate, bool dirRight,
            bool bossRushPaid, int definedIndex, string targetLevelName)
        {
            byte[] targetBytes = string.IsNullOrEmpty(targetLevelName)
                ? new byte[0]
                : Encoding.UTF8.GetBytes(targetLevelName);
            int targetLen = targetBytes.Length > FoyerShortcutMaxTargetBytes ? FoyerShortcutMaxTargetBytes : targetBytes.Length;
            int totalLen = 12 + targetLen;
            if (totalLen < 24) totalLen = 24;
            byte[] packet = new byte[totalLen];
            WritePacketHeader(packet, MsgFoyerShortcutSync, 0, Vector3.zero, 0, 0, 0);
            byte flags = 0;
            if (animate) flags |= FoyerShortcutFlagAnimate;
            if (dirRight) flags |= FoyerShortcutFlagDirRight;
            if (bossRushPaid) flags |= FoyerShortcutFlagBossRushPaid;
            if (definedIndex >= 0 || targetLen > 0) flags |= FoyerShortcutFlagHasTarget;
            packet[6] = FoyerShortcutKindState;
            packet[7] = flags;
            packet[8] = (byte)(seq & 0xFF);
            packet[9] = (byte)((seq >> 8) & 0xFF);
            int clampedIndex = definedIndex < -1 ? -1 : (definedIndex > 127 ? 127 : definedIndex);
            packet[10] = unchecked((byte)(sbyte)clampedIndex);
            packet[11] = (byte)targetLen;
            if (targetLen > 0) Buffer.BlockCopy(targetBytes, 0, packet, 12, targetLen);
            return packet;
        }

        internal static bool TryParseFoyerShortcutStatePacket(byte[] data, out ushort seq, out byte flags,
            out int definedIndex, out string targetLevelName)
        {
            seq = 0;
            flags = 0;
            definedIndex = -1;
            targetLevelName = "";
            if (data == null || data.Length < 12 || data[4] != MsgFoyerShortcutSync
                || data[6] != FoyerShortcutKindState) return false;
            flags = data[7];
            seq = (ushort)(data[8] | (data[9] << 8));
            definedIndex = unchecked((sbyte)data[10]);
            int targetLen = data[11];
            if (targetLen > FoyerShortcutMaxTargetBytes || 12 + targetLen > data.Length) return false;
            if (targetLen > 0)
                targetLevelName = Encoding.UTF8.GetString(data, 12, targetLen);
            return true;
        }

        internal static bool IsCompleteFoyerShortcutPacket(byte[] data, int offset, int length)
        {
            if (data == null || offset < 0 || length < 8 || offset + length > data.Length) return false;
            byte kind = data[offset + 6];
            if (kind == FoyerShortcutKindRequest)
                return length == PacketSize && (data[offset + 7] == 1 || data[offset + 7] == 2);
            if (kind == FoyerShortcutKindState)
            {
                if (length < 12) return false;
                int targetLen = data[offset + 11];
                if (targetLen > FoyerShortcutMaxTargetBytes) return false;
                int expectedLen = 12 + targetLen < PacketSize ? PacketSize : 12 + targetLen;
                return length == expectedLen;
            }
            return false;
        }

        private ShortcutElevatorController ResolveFoyerShortcutController()
        {
            if (foyerBossRushDisplayState.foyerShortcutController != null) return foyerBossRushDisplayState.foyerShortcutController;
            if (foyerRushElevator != null) return foyerRushElevator;
            foyerBossRushDisplayState.foyerShortcutController = UnityEngine.Object.FindObjectOfType<ShortcutElevatorController>();
            return foyerBossRushDisplayState.foyerShortcutController;
        }

        private byte[] CaptureHostFoyerShortcutStatePacket(bool animate)
        {
            ShortcutElevatorController elevator = ResolveFoyerShortcutController();
            if (elevator == null) return null;
            ShortcutDefinition? current = ReadFoyerRushSelection(elevator);
            int definedIdx = -1;
            string target = "";
            if (current.HasValue)
            {
                target = current.Value.targetLevelName ?? "";
                if (elevator.definedShortcuts != null)
                {
                    for (int i = 0; i < elevator.definedShortcuts.Length; i++)
                    {
                        if (elevator.definedShortcuts[i].targetLevelName == current.Value.targetLevelName
                            && elevator.definedShortcuts[i].IsBossRush == current.Value.IsBossRush
                            && elevator.definedShortcuts[i].IsSuperBossRush == current.Value.IsSuperBossRush)
                        {
                            definedIdx = i;
                            break;
                        }
                    }
                }
            }
            bool paid = RushPaid != null && (bool)RushPaid.GetValue(elevator);
            foyerBossRushDisplayState.hostFoyerShortcutSeq++;
            if (foyerBossRushDisplayState.hostFoyerShortcutSeq == 0) foyerBossRushDisplayState.hostFoyerShortcutSeq = 1;
            return BuildFoyerShortcutStatePacket(foyerBossRushDisplayState.hostFoyerShortcutSeq, animate, foyerBossRushDisplayState.lastHostShortcutDirRight,
                paid, definedIdx, target);
        }

        private void BroadcastFoyerShortcutStateFromHost(bool animate)
        {
            if (!hosting || IsClient || sessionStarted) return;
            byte[] packet = CaptureHostFoyerShortcutStatePacket(animate);
            if (packet == null) return;
            foreach (Peer peer in peers.Values)
            {
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout)
                    SendTo(packet, peer.handle);
            }
        }

        private void SendFoyerShortcutStateToPeer(Peer peer)
        {
            if (!hosting || IsClient || sessionStarted || peer == null) return;
            byte[] packet = CaptureHostFoyerShortcutStatePacket(false);
            if (packet != null) SendTo(packet, peer.handle);
        }

        private void HandleFoyerShortcutSyncHost(byte[] data, PeerHandle from)
        {
            if (!hosting || IsClient || sessionStarted || data == null || data.Length < 8) return;
            if (data[6] != FoyerShortcutKindRequest) return;
            Peer peer;
            if (!peers.TryGetValue(from, out peer) || peer.assignedSlot < 1
                || peer.assignedSlot > MaxPeers || peer.lastRx >= PeerTimeout) return;
            if (!GameManager.HasInstance || GameManager.Instance == null || !GameManager.Instance.IsFoyer) return;
            bool dirRight = data[7] != 2;
            ShortcutElevatorController elevator = ResolveFoyerShortcutController();
            if (elevator != null)
                TryHostRotateShortcut(elevator, dirRight);
        }

        private void HandleFoyerShortcutSyncClient(byte[] data)
        {
            if (!IsClient || sessionStarted) return;
            ushort seq;
            byte flags;
            int definedIndex;
            string target;
            if (!TryParseFoyerShortcutStatePacket(data, out seq, out flags, out definedIndex, out target)) return;
            if (foyerBossRushDisplayState.clientFoyerShortcutSeq != 0 && (short)(seq - foyerBossRushDisplayState.clientFoyerShortcutSeq) <= 0) return;
            foyerBossRushDisplayState.clientFoyerShortcutSeq = seq;
            foyerBossRushDisplayState.hasPendingFoyerShortcutState = true;
            foyerBossRushDisplayState.pendingFoyerShortcutFlags = flags;
            foyerBossRushDisplayState.pendingFoyerShortcutDefinedIndex = definedIndex;
            foyerBossRushDisplayState.pendingFoyerShortcutTarget = target ?? "";
            bool animate = (flags & FoyerShortcutFlagAnimate) != 0;
            ApplyClientFoyerShortcutState(animate);
        }

        private static bool TryResolveShortcutDefinition(ShortcutElevatorController elevator,
            int definedIndex, string targetLevelName, out ShortcutDefinition resolved)
        {
            resolved = default(ShortcutDefinition);
            if (elevator == null || elevator.definedShortcuts == null || elevator.definedShortcuts.Length == 0) return false;
            if (definedIndex >= 0 && definedIndex < elevator.definedShortcuts.Length)
            {
                resolved = elevator.definedShortcuts[definedIndex];
                return true;
            }
            if (!string.IsNullOrEmpty(targetLevelName))
            {
                for (int i = 0; i < elevator.definedShortcuts.Length; i++)
                {
                    if (elevator.definedShortcuts[i].targetLevelName == targetLevelName)
                    {
                        resolved = elevator.definedShortcuts[i];
                        return true;
                    }
                }
            }
            return false;
        }

        private static int EnsureClientAvailableShortcutIndex(ShortcutElevatorController elevator, ShortcutDefinition def)
        {
            if (elevator == null || RushShortcuts == null) return -1;
            List<ShortcutDefinition> avail = RushShortcuts.GetValue(elevator) as List<ShortcutDefinition>;
            if (avail == null) return -1;
            for (int i = 0; i < avail.Count; i++)
            {
                if (avail[i].targetLevelName == def.targetLevelName
                    && avail[i].IsBossRush == def.IsBossRush
                    && avail[i].IsSuperBossRush == def.IsSuperBossRush)
                    return i;
            }
            avail.Add(def);
            return avail.Count - 1;
        }

        internal static void SnapAnimatorToEndFrame(tk2dSpriteAnimator animator, string clipName)
        {
            if (animator == null || string.IsNullOrEmpty(clipName)) return;
            tk2dSpriteAnimationClip clip = animator.GetClipByName(clipName);
            if (clip == null || clip.frames == null || clip.frames.Length == 0) return;
            animator.Play(clip);
            animator.SetFrame(clip.frames.Length - 1);
            animator.Stop();
        }

        private void ApplyClientFoyerShortcutState(bool animate)
        {
            if (!IsClient || !foyerBossRushDisplayState.hasPendingFoyerShortcutState) return;
            if (!GameManager.HasInstance || GameManager.Instance == null || !GameManager.Instance.IsFoyer) return;
            ShortcutElevatorController elevator = ResolveFoyerShortcutController();
            if (elevator == null) return;

            bool paid = (foyerBossRushDisplayState.pendingFoyerShortcutFlags & FoyerShortcutFlagBossRushPaid) != 0;
            bool dirRight = (foyerBossRushDisplayState.pendingFoyerShortcutFlags & FoyerShortcutFlagDirRight) != 0;
            bool hasTarget = (foyerBossRushDisplayState.pendingFoyerShortcutFlags & FoyerShortcutFlagHasTarget) != 0;
            if (RushPaid != null) RushPaid.SetValue(elevator, paid);
            if (!hasTarget) return;

            ShortcutDefinition def;
            if (!TryResolveShortcutDefinition(elevator, foyerBossRushDisplayState.pendingFoyerShortcutDefinedIndex, foyerBossRushDisplayState.pendingFoyerShortcutTarget, out def))
                return;
            int availIdx = EnsureClientAvailableShortcutIndex(elevator, def);
            if (availIdx < 0) return;

            bool rotating = RushRotating != null && (bool)RushRotating.GetValue(elevator);
            if (animate && !rotating)
            {
                string baseAnim = dirRight ? "bullet_elevator_turn" : "bullet_elevator_turn_reverse";
                string shellAnim = dirRight ? "bullet_elevator_bullet_turn" : "bullet_elevator_bullet_turn_reverse";
                foyerBossRushDisplayState.suppressClientShortcutStartRotate = false;
                elevator.StartCoroutine(elevator.RotateRight(baseAnim, shellAnim, dirRight ? 1 : -1, availIdx));
                return;
            }

            if (RushSelection != null) RushSelection.SetValue(elevator, availIdx);
            if (!rotating)
            {
                SnapAnimatorToEndFrame(elevator.RotatorBase, dirRight ? "bullet_elevator_turn" : "bullet_elevator_turn_reverse");
                SnapAnimatorToEndFrame(elevator.RotatorShells, dirRight ? "bullet_elevator_bullet_turn" : "bullet_elevator_bullet_turn_reverse");
                SnapAnimatorToEndFrame(elevator.Elevator, "bullet_elevator_arrive");
                if (elevator.Elevator != null && elevator.Elevator.sprite != null && elevator.Elevator.sprite.renderer != null)
                    elevator.Elevator.sprite.renderer.enabled = true;
                if (elevator.ElevatorFloor != null) elevator.ElevatorFloor.enabled = true;
                if (elevator.PlayerBlocker != null) elevator.PlayerBlocker.enabled = false;
            }
            elevator.UpdateFloorSprite(def);
            if (RushSetSherpaText != null && !string.IsNullOrEmpty(def.sherpaTextKey))
                RushSetSherpaText.Invoke(elevator, new object[] { def.sherpaTextKey });
        }

        public static bool FoyerBossRushPaymentPrefix(ShortcutElevatorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !GameManager.Instance.IsFoyer) return true;
            ShortcutDefinition? choice = ReadFoyerRushSelection(__instance);
            if (!choice.HasValue || !choice.Value.IsBossRush || (bool)RushPaid.GetValue(__instance)) return true;
            TextBoxManager.ShowInfoBox(__instance.transform.position + new Vector3(0f, 2f, 0f),
                __instance.transform, 5f, MenuText("Boss Rush is started and paid for by the host; clients do not need to pay.",
                    "Boss Rush由主机发起并支付，客机无需付款"));
            return false;
        }

        private static ShortcutDefinition? ReadFoyerRushSelection(ShortcutElevatorController elevator)
        {
            if (elevator == null || RushShortcuts == null || RushSelection == null) return null;
            List<ShortcutDefinition> choices = RushShortcuts.GetValue(elevator) as List<ShortcutDefinition>;
            int selected = (int)RushSelection.GetValue(elevator);
            return choices != null && selected >= 0 && selected < choices.Count ? choices[selected] : (ShortcutDefinition?)null;
        }

        private bool FoyerRushAvailable()
        {
            GameManager gm = GameManager.Instance;
            ShortcutDefinition? choice = ReadFoyerRushSelection(foyerRushElevator);
            return gm != null && gm.IsFoyer && !gm.IsLoadingLevel && !gm.IsPaused
                && choice.HasValue
                && (!foyerRushFrozen || choice.Equals(foyerRushSelection))
                && foyerRushFloor != null && foyerRushFloor.renderer != null && foyerRushFloor.renderer.enabled
                && ((!choice.Value.IsBossRush && !choice.Value.IsSuperBossRush)
                    || (RushPaid != null && (bool)RushPaid.GetValue(foyerRushElevator)))
                && RushRotating != null && !(bool)RushRotating.GetValue(foyerRushElevator)
                && RushDeparting != null && !(bool)RushDeparting.GetValue(foyerRushElevator);
        }

        private bool FoyerRushContains(int slot)
        {
            Vector2 point;
            bool connected;
            ObserveFoyerSlot(slot, out point, out connected);
            if (!connected || !IsFinite(point.x) || !IsFinite(point.y)) return false;
            if (slot == mySlot)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (player == null) return false;
                point = player.SpriteBottomCenter.XY();
            }
            return foyerRushFloor.ContainsPoint(point, int.MaxValue, true);
        }

        private bool UseFoyerRushAssembly()
        {
            if (foyerRushFrozen) return true;
            // A front-door prepare cannot be redirected by a later elevator collision.
            return lobbyStage == 0 && FoyerRushAvailable() && FoyerRushContains(mySlot);
        }

        private byte FoyerRushAssemblyMask()
        {
            if (!FoyerRushAvailable()) return 0;
            byte mask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (FoyerRushContains(slot)) mask |= (byte)(1 << slot);
            return (byte)(mask & lobbyMembers & lobbyFoyerMask & ~lobbyHoldMask);
        }

        private void FreezeFoyerRushEntry()
        {
            foyerRushFrozen = UseFoyerRushAssembly();
            foyerRushSelection = foyerRushFrozen ? ReadFoyerRushSelection(foyerRushElevator) : null;
        }

        private void ResetFoyerRushEntry()
        {
            foyerRushFrozen = false;
            foyerRushSelection = null;
            foyerRushPlatform.ClearEntrance();
            foyerBossRushDisplayState.foyerShortcutController = null;
            foyerBossRushDisplayState.suppressClientShortcutStartRotate = false;
            foyerBossRushDisplayState.hostFoyerShortcutSeq = 0;
            foyerBossRushDisplayState.clientFoyerShortcutSeq = 0;
            foyerBossRushDisplayState.hasPendingFoyerShortcutState = false;
            foyerBossRushDisplayState.pendingFoyerShortcutFlags = 0;
            foyerBossRushDisplayState.pendingFoyerShortcutDefinedIndex = -1;
            foyerBossRushDisplayState.pendingFoyerShortcutTarget = "";
        }

        public static bool FoyerBossRushPrefix(ShortcutElevatorController __instance,
            SpeculativeRigidbody otherSpecRigidbody, SpeculativeRigidbody sourceSpecRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.Instance;
            if (plugin == null || gm == null || !gm.IsFoyer || (!plugin.hosting && !plugin.IsClient)) return true;
            // The client follows the host's descriptor, even if its local rotator selected a different entry.
            if (plugin.IsClient) return false;
            if (otherSpecRigidbody == null || otherSpecRigidbody.GetComponent<PlayerController>() != gm.PrimaryPlayer) return false;
            if (!plugin.sessionStarted && plugin.lobbyStage == 0)
            {
                plugin.foyerRushPlatform.ObserveHostEntrance(__instance, sourceSpecRigidbody);
            }
            if (__instance != plugin.foyerRushElevator || sourceSpecRigidbody != plugin.foyerRushFloor) return false;
            // Only the original collision may start the native coroutine, after the shared prepare commits.
            return plugin.sessionStarted && plugin.foyerRushFrozen && plugin.lobbyLoadMembers != 0
                && plugin.FoyerRushAssemblyMask() == plugin.lobbyLoadMembers;
        }

        #region Steam directory host ports
        private readonly EtgMultiplayer.SteamDirectoryCoordinator steamDirectory;
        private const byte RejectReasonRemoved = EtgMultiplayer.SteamDirectoryCoordinator.RejectReasonRemoved;
        private const float SteamMembershipRefreshSeconds = EtgMultiplayer.SteamDirectoryCoordinator.SteamMembershipRefreshSeconds;
        private System.Guid admissionAttemptId { get { return sessionAdmission.AdmissionAttemptId; } }

        // CacheCensusReporter reads these exact fields (including the nested holder type).
        // They are readonly views of the service's original collections, not copies.
        private readonly Dictionary<Guid, PendingLobbyRemoval> pendingLobbyRemovals;
        private readonly List<SteamRoomListing> directoryRooms;
        private readonly Dictionary<ulong, string> steamMembershipSnapshot;
        private readonly List<ulong> steamMembershipOrder;
        private readonly List<string> steamMembershipNames;
        private readonly SteamDirectoryTailState steamDirectoryTailState;

        public EtgMultiplayerPlugin()
        {
            steamDirectory = new EtgMultiplayer.SteamDirectoryCoordinator(new SteamDirectoryHost(this));
            pendingLobbyRemovals = steamDirectory.pendingLobbyRemovals;
            directoryRooms = steamDirectory.directoryRooms;
            steamMembershipSnapshot = steamDirectory.steamMembershipSnapshot;
            steamMembershipOrder = steamDirectory.steamMembershipOrder;
            steamMembershipNames = steamDirectory.steamMembershipNames;
            steamDirectoryTailState = steamDirectory.steamDirectoryTailState;
        }

        internal sealed class PendingLobbyRemoval
        {
            public PeerHandle handle;
            public Guid attempt;
            public string steamId;
            public byte[] packet;
            public float nextSendAt, expiresAt;
        }

        internal sealed class SteamDirectoryTailState
        {
            internal Steamworks.CallResult<Steamworks.LobbyMatchList_t> directoryQuery;
            internal Steamworks.Callback<Steamworks.LobbyDataUpdate_t> directoryDataUpdate;
            internal readonly HashSet<ulong> directoryPending = new HashSet<ulong>();
            internal readonly List<SteamRoomListing> directoryIncoming = new List<SteamRoomListing>();
            internal float directoryMarkerAt;
            internal int directoryGeneration;
            internal float directoryDeadline, directoryNextClick;
            internal float directoryJoinDeadline;
            internal int directoryFailureCount;
        }

        internal struct SteamDirectoryHost
        {
            private readonly EtgMultiplayerPlugin owner;
            internal SteamDirectoryHost(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal bool Hosting { get { return owner.hosting; } }
            internal bool Client { get { return owner.IsClient; } }
            internal byte Kick { get { return MsgLobbyKick; } }
            internal byte Hello { get { return MsgHello; } }
            internal byte Reject { get { return MsgReject; } }
            internal byte Leave { get { return MsgLeaveSession; } }
            internal byte Protocol { get { return ProtocolRevision; } }
            internal uint Epoch { get { return owner.lobbyEpoch; } }
            internal Guid Attempt { get { return owner.admissionAttemptId; } }
            internal PeerHandle ManualPeer { get { return owner.manualPeer; } }
            internal void WriteRemovalHeader(byte[] packet, byte opcode, byte reason)
            { WritePacketHeader(packet, opcode, 0, UnityEngine.Vector3.zero, reason, 0, 0); }
            internal bool IsSteamPeer(PeerHandle handle) { return owner.IsSteamPeerHandle(handle); }
            internal string PeerSteamId(PeerHandle handle) { return owner.SteamIdOfPeer(handle); }
            internal void Send(byte[] packet, PeerHandle handle) { owner.SendTo(packet, handle); }
            internal void Forget(string id) { owner.ForgetSteamPeerRecord(id); }
            internal Guid ReadId(byte[] packet, int offset) { return ReadParticipantId(packet, offset); }
            internal bool CompletePacket(byte[] packet, int offset, int length) { return IsCompletePacket(packet, offset, length); }
            internal void ReleaseProtection() { owner.ReleaseRecoveryProtection(); }
            internal void ResetSession() { owner.ResetLocalSessionState(); }
            internal void Teardown(string reason) { owner.SteamSessionTeardown(reason); }
            internal void LinkError(string message) { owner.connectionState.SetLinkError(message); }
            internal void ReopenMenuAfterLeave() { owner.sessionAdmission.RequestMenuReopenAfterLeave(); }
            internal void Log(string message) { owner.LogBoth(message); }

            internal SteamLobbySession Lobby { get { return owner.steamLobby; } }
            internal Steamworks.CSteamID LobbyId { get { return owner.steamLobbyId; } }
            internal bool HasLobby { get { return owner.SteamHasLobby; } }
            internal bool Removed(string id) { return owner.lobbyRemovedSteamIds.Contains(id); }
            internal bool IsHostSide() { return owner.SteamIsHostSide(); }
            internal bool Started { get { return owner.sessionStarted; } }
            internal bool Returning { get { return owner.lobbyReturning; } }
            internal byte Stage { get { return owner.lobbyStage; } }
            internal bool AllowMidRunJoin { get { return owner.allowMidRunJoin; } }
            internal bool AllowJoinHere() { return owner.MidRunJoinAllowedInCurrentScene(); }
            internal int OccupiedSeats() { return owner.OccupiedRunSeats(); }
            internal bool EntryCommitted { get { return owner.teamEntryCommitted; } }
            internal byte Difficulty() { return owner.GetAuthoritativeLobbyDifficultyPresetCode(); }
            internal ushort RecoveryFormat { get { return EtgMultiplayerPlugin.RecoveryFormat; } }
            internal uint Content() { return owner.LocalContentFingerprint(); }
            internal string OwnId() { return OwnSteamId(); }
            internal string BridgeRoot() { return SteamSocketsBridgeRoot(); }
            internal SteamRoomDispositionCore Disposition { get { return owner.steamRoomDisposition; } }
            internal void ClearPresence() { owner.steamRoomPresence.Clear(); }
            internal void RefreshRoster() { owner.RefreshSteamRoster(); }
            internal void Notice(string text, float seconds) { owner.SetSteamNotice(text, seconds); }
            internal string Text(string english, string chinese) { return MenuText(english, chinese); }
            internal void Install() { owner.InstallSteamBridge(); }
            internal string Availability() { return owner.SteamAvailabilityDetail(); }
            internal bool Join(string id) { return owner.BeginSteamJoinLobby(id); }
            internal void DirectoryJoinAccepted(string id)
            {
                owner.networkMenuJoinView.SteamJoinAccepted(id);
                owner.networkMenuJoinView.MarkDirectoryOrigin();
                owner.joinClock.BeginAttempt(UnityEngine.Time.unscaledTime);
                owner.SetNetworkMenuView(NetworkMenuView.Connecting);
            }
        }

        private string steamRoomName { get { return steamDirectory.SteamRoomName; } set { steamDirectory.SteamRoomName = value; } }
        private EtgMultiplayer.SteamRoomVisibility steamRoomVisibility { get { return steamDirectory.RoomVisibility; } }
        private string directoryError { get { return steamDirectory.DirectoryError; } }
        private string directoryJoinTarget { get { return steamDirectory.DirectoryJoinTarget; } }
        private float directoryCompletedAt { get { return steamDirectory.DirectoryCompletedAt; } }
        private string directoryCompletedClock { get { return steamDirectory.DirectoryCompletedClock; } }
        private uint directoryRevision { get { return steamDirectory.DirectoryRevision; } }
        private bool directoryStale { get { return steamDirectory.DirectoryStale; } }
        private bool steamRoomPublicationPending { get { return steamDirectory.SteamRoomPublicationPending; } }
        private bool directoryBusy { get { return steamDirectory.DirectoryBusy; } }
        private bool directoryFriends { get { return steamDirectory.DirectoryFriends; } set { steamDirectory.DirectoryFriends = value; } }
        private bool directoryOnlyJoinable { get { return steamDirectory.DirectoryOnlyJoinable; } set { steamDirectory.DirectoryOnlyJoinable = value; } }
        private bool directoryOnlyCompatible { get { return steamDirectory.DirectoryOnlyCompatible; } set { steamDirectory.DirectoryOnlyCompatible = value; } }
        private bool directoryNearby { get { return steamDirectory.DirectoryNearby; } set { steamDirectory.DirectoryNearby = value; } }
        private EtgMultiplayer.SteamRoomDirectoryVisibilityCore steamDirectoryVisibility { get { return steamDirectory.steamDirectoryVisibility; } }
        private EtgMultiplayer.SteamDirectoryLocations directoryLocations { get { return steamDirectory.directoryLocations; } }

        private void QueueLobbyRemoval(System.Guid identity, System.Guid attempt, EtgMultiplayer.PeerHandle handle, int slot, bool rejection)
        { steamDirectory.QueueLobbyRemoval(identity, attempt, handle, slot, rejection); }
        private bool SteamRemovalPending(string sender)
        { return steamDirectory.SteamRemovalPending(sender); }
        private bool HasPendingLobbyRemovalForHandle(EtgMultiplayer.PeerHandle handle)
        { return steamDirectory.HasPendingLobbyRemovalForHandle(handle); }
        private void FinishLobbyRemoval(System.Guid identity)
        { steamDirectory.FinishLobbyRemoval(identity); }
        private void ClearLobbyRemovals()
        { steamDirectory.ClearLobbyRemovals(); }
        private void TickLobbyRemovals()
        { steamDirectory.TickLobbyRemovals(); }
        private bool HandleRemovedPeerPacket(byte[] packet, EtgMultiplayer.PeerHandle from, int offset = 0)
        { return steamDirectory.HandleRemovedPeerPacket(packet, from, offset); }
        private void AcceptLobbyRemoval(byte[] packet)
        { steamDirectory.AcceptLobbyRemoval(packet); }
        private bool RefreshSteamMembership(ulong departed = 0UL)
        { return steamDirectory.RefreshSteamMembership(departed); }
        private bool IsActualSteamMember(string id)
        { return steamDirectory.IsActualSteamMember(id); }
        private static bool IsActualSteamMember(Steamworks.CSteamID lobby, string id)
        { return EtgMultiplayer.SteamDirectoryCoordinator.IsActualSteamMember(lobby, id); }
        private bool IsExpectedSteamMember(string id)
        { return steamDirectory.IsExpectedSteamMember(id); }
        private bool BindSteamParticipant(EtgMultiplayer.PeerHandle handle, System.Guid identity, int slot)
        { return steamDirectory.BindSteamParticipant(handle, identity, slot); }
        private bool IsSteamControlPeer(string id)
        { return steamDirectory.IsSteamControlPeer(id); }
        private bool SteamPacketAuthorized(ulong member, byte[] packet, int offset, int count)
        { return steamDirectory.SteamPacketAuthorized(member, packet, offset, count); }
        private void ReleaseSteamParticipant(System.Guid identity)
        { steamDirectory.ReleaseSteamParticipant(identity); }
        private void TickSteamRoomPublication()
        { steamDirectory.TickSteamRoomPublication(); }
        private void ReleaseStaleSteamLobby(ulong value)
        { steamDirectory.ReleaseStaleSteamLobby(value); }
        private bool PublishSteamDiscovery(string phase)
        { return steamDirectory.PublishSteamDiscovery(phase); }
        private bool SetSteamRoomJoinable(bool joinable, string phase)
        { return steamDirectory.SetSteamRoomJoinable(joinable, phase); }
        private bool ChangeSteamVisibility(EtgMultiplayer.SteamRoomVisibility next)
        { return steamDirectory.ChangeSteamVisibility(next); }
        private bool SteamVisibilityChangeAvailable()
        { return steamDirectory.SteamVisibilityChangeAvailable(); }
        private bool ValidateSteamRoomAuthority(Steamworks.CSteamID lobby, string text, out bool recovering)
        { return steamDirectory.ValidateSteamRoomAuthority(lobby, text, out recovering); }
        private void RequestSteamDirectory(bool force)
        { steamDirectory.RequestSteamDirectory(force); }
        private void JoinDirectoryRoom(string id)
        { steamDirectory.JoinDirectoryRoom(id); }
        private void TickSteamDirectory()
        { steamDirectory.TickSteamDirectory(); }
        private void CancelSteamDirectory()
        { steamDirectory.CancelSteamDirectory(); }
        private void ClearSteamParticipantBindings()
        { steamDirectory.ClearSteamParticipantBindings(); }
        #endregion
    }
}
