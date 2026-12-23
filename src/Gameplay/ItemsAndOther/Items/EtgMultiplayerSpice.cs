using System.Runtime.InteropServices;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct SpiceNative
        {
            [FieldOffset(0)] public uint Value;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write32(byte[] packet, int offset)
            {
                if (packet == null) throw new ArgumentNullException("destinationArray");
                if (packet.Length - offset < 4) throw new ArgumentException("Destination array was not long enough.");
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }

        }

        private const byte MsgSpiceState = SpiceWire.Message;
        private const string GenerationSpiceKey = "P:Spice";
        private readonly SpiceStageSyncCore spiceStageSync = new SpiceStageSyncCore();
        private readonly GenerationSpiceStageCore generationSpice = new GenerationSpiceStageCore();

        private sealed class GenerationSpiceStageCore
        {
            private byte generationSpiceStage;

            public byte Stage { get { return generationSpiceStage; } }

            public void CaptureHost(byte teamStage)
            {
                generationSpiceStage = teamStage;
            }

            public bool TryApplyClientSnapshot(string text)
            {
                // Match the original out-field write even when parsing or range validation fails.
                return byte.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out generationSpiceStage)
                    && generationSpiceStage <= 4;
            }
        }

        private sealed class SpiceStageSyncCore
        {
            private byte spiceStage;
            private uint spiceReportSequence, spiceStateSequence;
            private float spiceSendTimer;

            public byte Stage { get { return spiceStage; } }

            public uint NextSequence(bool isClient)
            {
                return isClient ? ++spiceReportSequence : ++spiceStateSequence;
            }

            public void RecordHostBroadcast(byte stage)
            {
                spiceStage = stage;
            }

            public void ReceiveHostState(byte slot, uint sequence, byte stage)
            {
                if (slot != 0 || unchecked((int)(sequence - spiceStateSequence)) <= 0) return;
                spiceStateSequence = sequence;
                spiceStage = stage;
            }

            public bool IsPublishDue(float dt)
            {
                spiceSendTimer -= dt;
                if (spiceSendTimer > 0f) return false;
                spiceSendTimer = 0.5f;
                return true;
            }

            public void ResetSession()
            {
                spiceStage = 0;
                spiceReportSequence = spiceStateSequence = 0;
                spiceSendTimer = 0f;
            }
        }

        private void InstallSpiceHooks(Harmony harmony)
        {
            foreach (Type type in new Type[] { typeof(GenericLootTable), typeof(LootData),
                typeof(RewardManager), typeof(UINotificationController) })
            {
                string method = type == typeof(GenericLootTable) ? "GetCompiledCollection"
                    : type == typeof(UINotificationController) ? "SetupTexts" : "GetItemForPlayer";
                harmony.Patch(AccessTools.Method(type, method),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SpiceCountTranspiler"));
            }
            harmony.Patch(AccessTools.Method(typeof(SpiceItem), "DoEffect"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SpiceUsedPostfix"));
        }

        public static int SpiceLootCount(PlayerController player, bool secondary)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return player.spiceCount;
            if (secondary) return 0;
            if (plugin.generationAssemblyOpen) return plugin.generationSpice.Stage;
            if (plugin.IsClient) return plugin.spiceStageSync.Stage;
            int count = Math.Min(4, GameManager.Instance.PrimaryPlayer.spiceCount);
            foreach (Peer peer in plugin.peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && !peer.recoveryRequired)
                    count += peer.spiceStage;
            return Math.Min(4, count);
        }

        public static IEnumerable<CodeInstruction> SpiceCountTranspiler(IEnumerable<CodeInstruction> original)
        {
            FieldInfo count = AccessTools.Field(typeof(PlayerController), "spiceCount");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpiceLootCount");
            int reads = 0;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, count))
                {
                    yield return new CodeInstruction(instruction) {
                        opcode = reads++ == 0 ? OpCodes.Ldc_I4_0 : OpCodes.Ldc_I4_1, operand = null };
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
                else yield return instruction;
            }
        }

        public static void SpiceUsedPostfix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && GameManager.Instance.PrimaryPlayer == __0) plugin.PublishSpiceState();
        }

        private void PublishSpiceState()
        {
            if (!LocalVitalsReady() || applyingRecovery || clientInventoryPreparation != null || ClientRecoveryBlocked) return;
            byte stage = (byte)(IsClient ? Math.Min(4, GameManager.Instance.PrimaryPlayer.spiceCount)
                : SpiceLootCount(GameManager.Instance.PrimaryPlayer, false));
            uint sequence = spiceStageSync.NextSequence(IsClient);
            byte[] packet = new byte[12];
            new SpiceNative { Value = Magic }.Write32(packet, 0);
            packet[4] = MsgSpiceState;
            packet[5] = IsClient ? mySlot : (byte)0;
            packet[6] = stage;
            packet[7] = ProtocolRevision;
            new SpiceNative { Value = sequence }.Write32(packet, 8);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else { spiceStageSync.RecordHostBroadcast(stage); BroadcastWorldPacket(packet); }
        }

        private void HandleSpiceState(byte[] packet, Peer sender = null)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (IsClient)
            {
                spiceStageSync.ReceiveHostState(packet[5], sequence, packet[6]);
            }
            else
            {
                if (unchecked((int)(sequence - sender.spiceSequence)) <= 0) return;
                sender.spiceSequence = sequence;
                byte reported = Math.Min((byte)4, packet[6]);
                if (reported > sender.spiceStage) sender.spiceStage = reported;
                PublishSpiceState();
            }
        }

        private void TickSpice(float dt)
        {
            if (!sessionStarted) return;
            if (spiceStageSync.IsPublishDue(dt)) PublishSpiceState();
        }
    }
}
