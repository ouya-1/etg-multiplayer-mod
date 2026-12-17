using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #246：头 20→24B（尾部 sourceMillis，见 Protocol.Revision 135 注释）。记录布局不变。
        private const int PlayerShotHeaderSize = 24;
        private const int PlayerShotSourceOffset = 20;

        internal sealed class PlayerShotOwnerLease
        {
            public Peer owner;
            public object lifetime;
            public PeerHandle host;
            public bool client;
            public Guid session;
            public uint epoch, binding;
            public int floor, slot;
        }

        private readonly Dictionary<int, PlayerShotOwnerLease> playerShotOwners =
            new Dictionary<int, PlayerShotOwnerLease>();
        private object playerShotLifetime = new object();
        private readonly PlayerShotSourceClockCore playerShotSourceClock = new PlayerShotSourceClockCore();
        private PlayerShotOwnerLease localPlayerShotOwner { get { return playerShotSourceClock.LocalLease; } }

        private sealed class PlayerShotSourceClockCore
        {
            private PlayerShotOwnerLease localPlayerShotOwner;
            private long sourceClockNetGaps, sourceClockSourceStalls, sourceClockAnomalies, sourceClockRelocations;

            internal PlayerShotOwnerLease LocalLease { get { return localPlayerShotOwner; } }
            internal long NetGaps { get { return sourceClockNetGaps; } }
            internal long SourceStalls { get { return sourceClockSourceStalls; } }
            internal long Anomalies { get { return sourceClockAnomalies; } }
            internal long Relocations { get { return sourceClockRelocations; } }

            internal void BindLocalLease(Guid session, uint epoch, int floor, int slot, uint binding,
                object lifetime, bool client, PeerHandle host)
            {
                localPlayerShotOwner = new PlayerShotOwnerLease { session = session, epoch = epoch,
                    floor = floor, slot = slot, binding = binding, lifetime = lifetime, client = client, host = host };
            }

            internal void RevokeLocalLease() { localPlayerShotOwner = null; }

            internal void RecordGap(byte kind)
            {
                if (kind == 1) sourceClockNetGaps++;
                else if (kind == 2) sourceClockSourceStalls++;
            }

            internal void RecordAnomaly() { sourceClockAnomalies++; }
            internal void RecordRelocation() { sourceClockRelocations++; }

            internal void ResetCounters()
            {
                sourceClockNetGaps = sourceClockSourceStalls = sourceClockAnomalies = 0;
                sourceClockRelocations = 0;
            }
        }

        private static bool IsCompletePlayerShotPacket(byte[] data, bool ending, int offset = 0, int length = -1)
        {
            if (data == null) return false;
            if (length < 0) length = data.Length - offset;
            return length >= PlayerShotHeaderSize
                && BitConverter.ToUInt32(data, offset) == Magic
                && data[offset + 4] == (ending ? MsgPlayerShotEnds : MsgPlayerShots)
                && data[offset + 5] <= MaxPeers && data[offset + 6] > 0 && data[offset + 6] <= (ending ? 240 : 20)
                && data[offset + 7] == ProtocolRevision
                && length == PlayerShotHeaderSize + data[offset + 6] * (ending ? 4 : PlayerShotRecordSize)
                && BitConverter.ToUInt32(data, offset + 8) != 0
                && BitConverter.ToInt32(data, offset + 12) >= 0
                && BitConverter.ToUInt32(data, offset + 16) != 0;
        }

        private Peer PlayerShotPeer(int slot)
        {
            Peer owner;
            if (IsClient) return remotePlayers.TryGetValue(slot, out owner) ? owner : null;
            return FindPeerBySlot(slot);
        }

        private bool PlayerShotOwnerContextCurrent(PlayerShotOwnerLease lease)
        {
            if (lease == null || !sessionStarted || sessionEpoch == 0
                || !ReferenceEquals(lease.lifetime, playerShotLifetime)
                || lease.client != IsClient || (IsClient && !lease.host.Equals(manualPeer))
                || lease.session != wireSessionId || lease.epoch != sessionEpoch
                || lease.floor != (IsClient ? myFloor : hostFloorCounter)
                || lease.binding == 0 || lease.slot == (IsClient ? mySlot : 0)) return false;
            Peer owner = PlayerShotPeer(lease.slot);
            return owner != null && ReferenceEquals(lease.owner, owner)
                && owner.originBinding == lease.binding
                && (IsClient ? !ClientRecoveryBlocked : !owner.recoveryRequired && !owner.transportRecoveryPending);
        }

        private bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease)
        {
            PlayerShotOwnerLease current;
            return lease != null && playerShotOwners.TryGetValue(lease.slot, out current)
                && ReferenceEquals(current, lease) && PlayerShotOwnerContextCurrent(lease);
        }

        private bool TryPlayerShotOwner(byte[] packet, out PlayerShotOwnerLease lease)
        {
            return TryPlayerShotOwner(packet[5], BitConverter.ToInt32(packet, 12),
                BitConverter.ToUInt32(packet, 16), out lease);
        }

        private bool TryPlayerShotOwner(int slot, int floor, uint binding, out PlayerShotOwnerLease lease)
        {
            lease = null;
            Peer owner = PlayerShotPeer(slot);
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0
                || floor != (IsClient ? myFloor : hostFloorCounter)
                || binding == 0 || currentEnvelopeBinding != binding || owner == null
                || owner.originBinding != binding || slot == (IsClient ? mySlot : 0)) return false;
            Guid session = wireSessionId;
            uint epoch = sessionEpoch;
            object lifetime = playerShotLifetime;
            bool client = IsClient;
            PeerHandle host = manualPeer;
            PlayerShotOwnerLease current;
            if (playerShotOwners.TryGetValue(slot, out current) && PlayerShotOwnerCurrent(current))
            {
                lease = current;
                return true;
            }
            if (current != null) RetirePlayerShotOwner(slot, current);
            lease = new PlayerShotOwnerLease { owner = owner, session = session,
                epoch = epoch, floor = floor, binding = binding, slot = slot,
                lifetime = lifetime, client = client, host = host };
            if (!PlayerShotOwnerContextCurrent(lease)) { lease = null; return false; }
            if (playerShotOwners.TryGetValue(slot, out current) && PlayerShotOwnerCurrent(current))
            {
                lease = current;
                return true;
            }
            playerShotOwners[slot] = lease;
            return true;
        }

        private void RetirePlayerShotOwner(int slot, PlayerShotOwnerLease expected)
        {
            PlayerShotOwnerLease current;
            if (expected == null || !playerShotOwners.TryGetValue(slot, out current)
                || !ReferenceEquals(current, expected)) return;
            playerShotOwners.Remove(slot);
            ClearEndedTeammateShotsForSlot(slot);
            lastCasingTime[slot] = 0f;
            lastCasingPosition[slot] = Vector2.zero;
            // #246：owner 退役后该 slot 的源时钟 offset 必须重新播种（前 8 包）。
            if (slot >= 0 && slot < playerShotSourceOffset.Length) playerShotSourceOffset[slot].Reset();
            // Detach every old entry before a callback can admit a replacement owner.
            List<KeyValuePair<ulong, PlayerShot>> retiring =
                new List<KeyValuePair<ulong, PlayerShot>>(teammateShots);
            foreach (KeyValuePair<ulong, PlayerShot> pair in retiring)
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                {
                    teammateShots.Remove(pair.Key);
                    playerShotLifecycleCounters.RecordRetiredShot();
                }
            RetirePlayerMeshes(slot);
            foreach (KeyValuePair<ulong, PlayerShot> pair in retiring)
                if (ReferenceEquals(pair.Value.ownerLease, expected))
                    DestroyPlayerShotVisual(pair.Value);
        }

        private void ForceRetirePlayerShotSlot(int slot)
        {
            if (slot <= 0 || slot > MaxPeers) return;
            PlayerShotOwnerLease lease;
            if (playerShotOwners.TryGetValue(slot, out lease) && lease != null)
            {
                RetirePlayerShotOwner(slot, lease);
                return;
            }
            ClearEndedTeammateShotsForSlot(slot);
            if (slot < playerShotSourceOffset.Length) playerShotSourceOffset[slot].Reset();
        }

        private void RetirePlayerShotPeer(Peer peer)
        {
            if (peer == null) return;
            PlayerShotOwnerLease lease;
            if (playerShotOwners.TryGetValue(peer.assignedSlot, out lease)
                && ReferenceEquals(lease.owner, peer)) RetirePlayerShotOwner(peer.assignedSlot, lease);
        }

        private bool PlayerShotRenderCurrent(ulong key, PlayerShot shot)
        {
            PlayerShot current;
            return shot != null && teammateShots.TryGetValue(key, out current)
                && ReferenceEquals(current, shot) && PlayerShotOwnerCurrent(shot.ownerLease);
        }

        private bool PrepareLocalPlayerShotOwner()
        {
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0) return false;
            uint binding = LocalOriginBinding();
            int floor = IsClient ? myFloor : hostFloorCounter, slot = IsClient ? mySlot : 0;
            if (binding == 0 || floor < 0 || (IsClient && (slot == 0 || ClientRecoveryBlocked))) return false;
            PlayerShotOwnerLease lease = localPlayerShotOwner;
            if (lease != null && lease.session == wireSessionId && lease.epoch == sessionEpoch
                && ReferenceEquals(lease.lifetime, playerShotLifetime)
                && lease.client == IsClient && (!IsClient || lease.host.Equals(manualPeer))
                && lease.floor == floor && lease.slot == slot && lease.binding == binding) return true;
            localPlayerShots.Clear();
            pendingPlayerShotReplays.Clear();
            pendingPlayerShotEnds.Clear();
            playerShotSourceClock.BindLocalLease(wireSessionId, sessionEpoch, floor, slot, binding,
                playerShotLifetime, IsClient, manualPeer);
            playerShotLifecycleCounters.WakeSnapshots();
            return true;
        }

        // #246：发送端的源采样时刻。量化口径=Time.unscaledTime 毫秒（真实时间；hit-stop 照走），
        // 与 0x30 表现钟同域；中继缓存头原样携带该值，重发不重打。
        private static uint SourceMillisNow()
        {
            return SourceClock.ToMillis(Time.unscaledTime);
        }

        private byte[] BuildPlayerShotHeader(byte type, int count, int recordSize, uint sourceMillis, byte[] packet = null)
        {
            if (!PrepareLocalPlayerShotOwner() || count <= 0
                || count > (type == MsgPlayerShotEnds ? 240 : 20)) return null;
            if (packet == null) packet = new byte[PlayerShotHeaderSize + count * recordSize];
            if (++playerShotSequence == 0) ++playerShotSequence;
            WritePlayerShotHeader(packet, type, count, localPlayerShotOwner, playerShotSequence, sourceMillis,
                AllocA1Pilot.Legacy(AllocA1Pilot.PlayerShotWireBit));
            return packet;
        }

        private static void WritePlayerShotHeader(byte[] packet, byte type, int count, PlayerShotOwnerLease owner,
            uint sequence, uint sourceMillis, bool legacy = false)
        {
            // #300 P0-W1：24B 包头布局不变（magic+0/type+4/slot+5/count+6/rev+7/sequence+8/
            // floor+12/binding+16/sourceMillis+20）；5 个 32 位字段默认手写小端直写，
            // bit16 下逐字保留旧 BitConverter 路径。单字节字段两条路径共用。
            if (legacy) Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            else ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = type; packet[5] = (byte)owner.slot;
            packet[6] = (byte)count; packet[7] = ProtocolRevision;
            if (legacy) Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            else ProjectileWire.WriteUInt32(packet, 8, sequence);
            if (legacy) Array.Copy(BitConverter.GetBytes(owner.floor), 0, packet, 12, 4);
            else ProjectileWire.WriteUInt32(packet, 12, unchecked((uint)owner.floor));
            if (legacy) Array.Copy(BitConverter.GetBytes(owner.binding), 0, packet, 16, 4);
            else ProjectileWire.WriteUInt32(packet, 16, owner.binding);
            if (legacy) Array.Copy(BitConverter.GetBytes(sourceMillis), 0, packet, PlayerShotSourceOffset, 4);
            else ProjectileWire.WriteUInt32(packet, PlayerShotSourceOffset, sourceMillis);
        }

        private byte[] BuildPlayerShotEndsPacket(List<uint> ends, PlayerShotOwnerLease expected, byte[] packet = null)
        {
            if (expected == null || !ReferenceEquals(expected, localPlayerShotOwner)) return null;
            // 0x78 同 24B 头：该字段是结束批构建时的源时刻（诊断/保序），收端不用于插值。
            packet = BuildPlayerShotHeader(MsgPlayerShotEnds, ends.Count, 4, SourceMillisNow(), packet);
            if (packet == null || !ReferenceEquals(expected, localPlayerShotOwner)) return null;
            for (int i = 0; i < ends.Count; i++)
                ProjectileWire.WriteUInt32(packet, PlayerShotHeaderSize + i * 4, ends[i]);
            return packet;
        }

        // #246 诊断：两通道共用计数（只读、有界节流打印）与有界 TRACE 环。零逐帧分配。
        private const int SourceClockTraceCapacity = 512;
        private readonly EtgMultiplayerSourceClockDiagnosticsCore sourceClockDiagnostics =
            new EtgMultiplayerSourceClockDiagnosticsCore(SourceClockTraceCapacity);

        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint sourceMillis, float receivedAt,
            float displayTime, byte mode, byte flags)
        {
            if (!SourceClock.Trace) return;
            SourceClockTraceRow row;
            row.channel = channel; row.slot = slot; row.id = id; row.sourceMillis = sourceMillis;
            row.receivedAt = receivedAt; row.displayTime = displayTime; row.mode = mode; row.flags = flags;
            sourceClockDiagnostics.Record(row);
        }

        private void SourceClockCountMode(byte mode)
        {
            if (!SourceClock.Diag) return;
            sourceClockDiagnostics.CountMode(mode);
        }

        private void SourceClockDiagLog()
        {
            if (!SourceClock.Diag) return;
            float now = Time.unscaledTime;
            if (!sourceClockDiagnostics.TryBeginLog(now)) return;
            LogBoth("[source-clock] netGaps=" + playerShotSourceClock.NetGaps + " sourceStalls=" + playerShotSourceClock.SourceStalls
                + " anomalies=" + playerShotSourceClock.Anomalies + " relocations=" + playerShotSourceClock.Relocations
                + " extrapFrames=" + sourceClockDiagnostics.ExtrapFrames + " holdFrames=" + sourceClockDiagnostics.HoldFrames
                + " recoverFrames=" + sourceClockDiagnostics.RecoverFrames + " shapeRejected=" + projectilesState.projectileSnapshotShapeRejected
                + " legacy=" + (SourceClock.Legacy ? 1 : 0)
                // #267 F0c/F0f：估计器只读快照 + 逐帧目标冻结/推进计数（零行为、零 wire）。
                + " offset=" + SourceClock.DiagOffset.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                + " offsetSeeded=" + (SourceClock.DiagSeeded ? 1 : 0)
                + " rejectedAge=" + SourceClock.DiagRejectedAges
                + " fallback=" + (SourceClock.DiagFallback ? 1 : 0)
                + " freezeFrames=" + SourceClock.FrozenFrames
                + " advanceFrames=" + SourceClock.AdvanceFrames
                + " freezeRatio=" + SourceClock.FrozenRatio().ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static void DestroyPlayerShotVisual(PlayerShot shot)
        {
            if (shot.afterImage != null) shot.afterImage.Stop();
            shot.afterImage = null;
            tk2dSprite visual = shot.visual;
            shot.visual = null;
            if (visual != null) UnityEngine.Object.Destroy(visual.gameObject);
        }
    }
}
