using System;
using System.Collections.Generic;
using UnityEngine;
using Lease = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotLeasePort;

namespace EtgMultiplayer
{
    internal static class PlayerShotLeasePolicy
    {
        internal const int PlayerShotHeaderSize = 24, PlayerShotSourceOffset = 20;

        internal static bool IsCompletePlayerShotPacket(byte[] data, bool ending, int offset = 0, int length = -1)
        {
            if (data == null) return false;
            if (length < 0) length = data.Length - offset;
            return length >= PlayerShotHeaderSize
                && BitConverter.ToUInt32(data, offset) == Port.WireMagic
                && data[offset + 4] == (ending ? Port.Ends : Port.Shots)
                && data[offset + 5] <= Port.Peers && data[offset + 6] > 0 && data[offset + 6] <= (ending ? 240 : 20)
                && data[offset + 7] == Port.Revision
                && length == PlayerShotHeaderSize + data[offset + 6] * (ending ? 4 : Port.Records)
                && BitConverter.ToUInt32(data, offset + 8) != 0
                && BitConverter.ToInt32(data, offset + 12) >= 0
                && BitConverter.ToUInt32(data, offset + 16) != 0;
        }

        internal static bool PlayerShotOwnerContextCurrent(Port p, Lease lease)
        {
            if (lease == null || !p.Started || p.Epoch == 0
                || !ReferenceEquals(lease.lifetime, p.Lifetime)
                || lease.client != p.Client || (p.Client && !lease.host.Equals(p.Host))
                || lease.session != p.Session || lease.epoch != p.Epoch
                || lease.floor != p.Floor
                || lease.binding == 0 || lease.slot == p.Slot) return false;
            Peer owner = p.PeerAt(lease.slot);
            return owner != null && ReferenceEquals(lease.owner, owner)
                && owner.originBinding == lease.binding
                && (p.Client ? !p.Blocked : !owner.recoveryRequired && !owner.transportRecoveryPending);
        }

        internal static bool PlayerShotOwnerCurrent(Port p, Lease lease)
        {
            Lease current;
            return lease != null && p.Find(lease.slot, out current)
                && ReferenceEquals(current, lease) && PlayerShotOwnerContextCurrent(p, lease);
        }

        internal static bool TryPlayerShotOwner(Port p, byte[] packet, out Lease lease)
        {
            return TryPlayerShotOwner(p, packet[5], BitConverter.ToInt32(packet, 12),
                BitConverter.ToUInt32(packet, 16), out lease);
        }

        internal static bool TryPlayerShotOwner(Port p, int slot, int floor, uint binding, out Lease lease)
        {
            lease = null;
            Peer owner = p.PeerAt(slot);
            if (!p.Started || p.Session == Guid.Empty || p.Epoch == 0
                || floor != p.Floor
                || binding == 0 || p.Binding != binding || owner == null
                || owner.originBinding != binding || slot == p.Slot) return false;
            Guid session = p.Session;
            uint epoch = p.Epoch;
            object lifetime = p.Lifetime;
            bool client = p.Client;
            PeerHandle host = p.Host;
            Lease current;
            if (p.Find(slot, out current) && PlayerShotOwnerCurrent(p, current))
            {
                lease = current;
                return true;
            }
            if (current != null) p.Retire(slot, current);
            lease = new Lease { owner = owner, session = session,
                epoch = epoch, floor = floor, binding = binding, slot = slot,
                lifetime = lifetime, client = client, host = host };
            if (!PlayerShotOwnerContextCurrent(p, lease)) { lease = null; return false; }
            if (p.Find(slot, out current) && PlayerShotOwnerCurrent(p, current))
            {
                lease = current;
                return true;
            }
            p.Install(slot, lease);
            return true;
        }

        internal static void RetirePlayerShotPeer(Port p, Peer peer)
        {
            if (peer == null) return;
            Lease lease;
            if (p.Find(peer.assignedSlot, out lease)
                && ReferenceEquals(lease.owner, peer)) p.Retire(peer.assignedSlot, lease);
        }

        internal static bool PrepareLocalPlayerShotOwner(Port p)
        {
            if (!p.Started || p.Session == Guid.Empty || p.Epoch == 0) return false;
            uint binding = p.LocalBinding();
            int floor = p.Floor, slot = p.Slot;
            if (binding == 0 || floor < 0 || (p.Client && (slot == 0 || p.Blocked))) return false;
            Lease lease = p.Local;
            if (lease != null && lease.session == p.Session && lease.epoch == p.Epoch
                && ReferenceEquals(lease.lifetime, p.Lifetime)
                && lease.client == p.Client && (!p.Client || lease.host.Equals(p.Host))
                && lease.floor == floor && lease.slot == slot && lease.binding == binding) return true;
            p.Bind(floor, slot, binding);
            return true;
        }

        internal static uint SourceMillisNow()
        {
            return SourceClock.ToMillis(Time.unscaledTime);
        }

        internal static byte[] BuildPlayerShotHeader(Port p, byte type, int count, int recordSize, uint sourceMillis, byte[] packet = null)
        {
            if (!PrepareLocalPlayerShotOwner(p) || count <= 0
                || count > (type == Port.Ends ? 240 : 20)) return null;
            if (packet == null) packet = new byte[PlayerShotHeaderSize + count * recordSize];
            uint sequence = p.NextSequence();
            WritePlayerShotHeader(packet, type, count, p.Local, sequence, sourceMillis,
                AllocA1Pilot.Legacy(AllocA1Pilot.PlayerShotWireBit));
            return packet;
        }

        internal static void WritePlayerShotHeader(byte[] packet, byte type, int count, Lease owner,
            uint sequence, uint sourceMillis, bool legacy = false)
        {
            // #300 P0-W1：24B 包头布局不变（magic+0/type+4/slot+5/count+6/rev+7/sequence+8/
            // floor+12/binding+16/sourceMillis+20）；5 个 32 位字段默认手写小端直写，
            // bit16 下逐字保留旧 BitConverter 路径。单字节字段两条路径共用。
            if (legacy) Array.Copy(BitConverter.GetBytes(Port.WireMagic), 0, packet, 0, 4);
            else ProjectileWire.WriteUInt32(packet, 0, Port.WireMagic);
            packet[4] = type; packet[5] = (byte)owner.slot;
            packet[6] = (byte)count; packet[7] = Port.Revision;
            if (legacy) Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            else ProjectileWire.WriteUInt32(packet, 8, sequence);
            if (legacy) Array.Copy(BitConverter.GetBytes(owner.floor), 0, packet, 12, 4);
            else ProjectileWire.WriteUInt32(packet, 12, unchecked((uint)owner.floor));
            if (legacy) Array.Copy(BitConverter.GetBytes(owner.binding), 0, packet, 16, 4);
            else ProjectileWire.WriteUInt32(packet, 16, owner.binding);
            if (legacy) Array.Copy(BitConverter.GetBytes(sourceMillis), 0, packet, PlayerShotSourceOffset, 4);
            else ProjectileWire.WriteUInt32(packet, PlayerShotSourceOffset, sourceMillis);
        }

        internal static byte[] BuildPlayerShotEndsPacket(Port p, List<uint> ends, Lease expected, byte[] packet = null)
        {
            if (expected == null || !ReferenceEquals(expected, p.Local)) return null;
            // 0x78 同 24B 头：该字段是结束批构建时的源时刻（诊断/保序），收端不用于插值。
            packet = BuildPlayerShotHeader(p, Port.Ends, ends.Count, 4, SourceMillisNow(), packet);
            if (packet == null || !ReferenceEquals(expected, p.Local)) return null;
            for (int i = 0; i < ends.Count; i++)
                ProjectileWire.WriteUInt32(packet, PlayerShotHeaderSize + i * 4, ends[i]);
            return packet;
        }
    }
}
