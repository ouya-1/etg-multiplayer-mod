using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgSuperhotReport = 0xFE;
        private const byte MsgSuperhotState = 0xD9;
        private const byte SuperhotCadenceMarker = 1;

        private struct SuperhotSample
        {
            public float movementRatio;
            public int watchCount;
            public bool rolling;
        }

        private GameObject superhotTimeSource;
        private bool superhotApplied;
        private float superhotMultiplier = 1f;
        private float superhotSendTimer;
        private uint superhotSendSequence, superhotReceivedSequence;
        private bool superhotRemoteActive;
        private IdleBroadcastCadence superhotBroadcast;

        private void InstallSuperhotHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(SuperhotItem), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SuperhotTimeTranspiler"));
        }

        public static IEnumerable<CodeInstruction> SuperhotTimeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo native = AccessTools.Method(typeof(BraveTime), "SetTimeScaleMultiplier",
                new Type[] { typeof(float), typeof(GameObject) });
            MethodInfo network = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetNativeSuperhotTimeScale");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(native)) instruction.operand = network;
                yield return instruction;
            }
        }

        private static void SetNativeSuperhotTimeScale(float multiplier, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted)
            {
                BraveTime.ClearMultiplier(source);
                return;
            }
            BraveTime.SetTimeScaleMultiplier(multiplier, source);
        }

        private void TickSuperhot(float dt)
        {
            if (!sessionStarted || localSessionLeftNatively)
            {
                ApplySuperhotMultiplier(1f);
                return;
            }

            GameManager manager = GameManager.Instance;
            bool floorEstablished = IsClient ? ClientFloorEstablished()
                : !manager.IsLoadingLevel && !manager.IsFoyer && !hostFloorLoading;
            SuperhotSample local = new SuperhotSample();
            if (floorEstablished && !ClientRecoveryBlocked)
            {
                PlayerController player = manager.PrimaryPlayer;
                if (player != null && player.healthHaver != null && player.specRigidbody != null
                    && !localDowned && !player.IsGhost && !player.healthHaver.IsDead && !player.IsFalling
                    && (player.CurrentInputState == PlayerInputState.AllInput
                        || player.CurrentInputState == PlayerInputState.OnlyMovement))
                {
                    float moveSpeed = player.stats != null ? player.stats.MovementSpeed : 0f;
                    local.movementRatio = moveSpeed > 0.0001f
                        ? Mathf.Clamp01(player.specRigidbody.Velocity.magnitude / moveSpeed) : 0f;
                    local.rolling = player.IsDodgeRolling;
                    foreach (PassiveItem item in player.passiveItems)
                        if (item is SuperhotItem && item.PickedUp && item.Owner == player) local.watchCount++;
                }
            }

            bool watchesPresent = local.watchCount != 0;
            if (IsClient)
            {
                ApplySuperhotMultiplier(floorEstablished ? superhotMultiplier : 1f);
            }
            else
            {
                float movementRatio = local.movementRatio;
                long watches = local.rolling ? 0 : local.watchCount;
                foreach (Peer peer in peers.Values)
                {
                    if (peer.superhotFloor != hostFloorCounter
                        || peer.recoveryRequired || peer.transportRecoveryPending || peer.lastRx >= PeerTimeout)
                        continue;
                    movementRatio = Mathf.Max(movementRatio, peer.superhot.movementRatio);
                    watchesPresent |= peer.superhot.watchCount != 0;
                    if (!peer.superhot.rolling) watches += peer.superhot.watchCount;
                }
                superhotMultiplier = floorEstablished
                    ? Mathf.Pow(Mathf.Lerp(0.01f, 1f, movementRatio), watches) : 1f;
                ApplySuperhotMultiplier(superhotMultiplier);
            }

            superhotSendTimer -= dt;
            if (superhotSendTimer > 0f) return;
            superhotSendTimer = 1f / Mathf.Max(cfgSendRateHz.Value, 1f);
            bool active = floorEstablished && (watchesPresent || (IsClient && superhotRemoteActive));
            if (!superhotBroadcast.ShouldSend(Time.unscaledTime, active)) return;
            if (++superhotSendSequence == 0) superhotSendSequence++;
            byte[] packet = BuildPacket(IsClient ? MsgSuperhotReport : MsgSuperhotState,
                IsClient ? mySlot : (byte)0, Vector3.zero,
                (IsClient ? local.rolling : active) ? (byte)1 : (byte)0, ProtocolRevision,
                (ushort)(IsClient ? myFloor : hostFloorCounter));
            Array.Copy(BitConverter.GetBytes(superhotSendSequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(IsClient ? local.movementRatio : superhotMultiplier), 0, packet, 12, 4);
            if (IsClient)
            {
                Array.Copy(BitConverter.GetBytes(local.watchCount), 0, packet, 16, 4);
                SendWorldPacket(packet, manualPeer);
            }
            else
            {
                packet[16] = SuperhotCadenceMarker;
                BroadcastWorldPacket(packet);
            }
        }

        private void HandleSuperhotReport(byte[] packet, Peer peer)
        {
            if (peer.superhotFloor != hostFloorCounter && peer.loadedFloor != hostFloorCounter) return;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (peer.superhotSequence != 0 && unchecked((int)(sequence - peer.superhotSequence)) <= 0) return;
            peer.superhotSequence = sequence;
            peer.superhotFloor = hostFloorCounter;
            peer.superhot = new SuperhotSample {
                movementRatio = BitConverter.ToSingle(packet, 12),
                watchCount = BitConverter.ToInt32(packet, 16),
                rolling = packet[6] != 0
            };
        }

        private void HandleSuperhotState(byte[] packet)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (superhotReceivedSequence != 0 && unchecked((int)(sequence - superhotReceivedSequence)) <= 0) return;
            superhotReceivedSequence = sequence;
            superhotMultiplier = BitConverter.ToSingle(packet, 12);
            superhotRemoteActive = packet[16] != SuperhotCadenceMarker || packet[6] != 0;
        }

        private void ApplySuperhotMultiplier(float multiplier)
        {
            if (multiplier == 1f)
            {
                if (superhotApplied) BraveTime.ClearMultiplier(superhotTimeSource);
                superhotApplied = false;
                return;
            }
            if (superhotTimeSource == null)
            {
                superhotTimeSource = new GameObject("EtgmSuperhotClock");
                superhotTimeSource.transform.SetParent(transform, false);
            }
            BraveTime.SetTimeScaleMultiplier(multiplier, superhotTimeSource);
            superhotApplied = true;
        }

        private void ClearSuperhotClock()
        {
            ApplySuperhotMultiplier(1f);
            superhotMultiplier = 1f;
            superhotReceivedSequence = 0;
            superhotSendTimer = 0f;
            superhotRemoteActive = false;
            superhotBroadcast = default(IdleBroadcastCadence);
            foreach (Peer peer in peers.Values)
            {
                peer.superhot = new SuperhotSample();
                peer.superhotSequence = 0;
                peer.superhotFloor = 0;
            }
        }
    }
}
