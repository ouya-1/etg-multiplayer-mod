using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class CompanionPetWire
    {
        internal const byte Message = 0x25;
        internal const byte Request = 0, Started = 1, Stop = 2, Ended = 3;
        internal const int Size = 44;

        internal sealed class Frame
        {
            internal byte Kind, Owner, Petter;
            internal uint OwnerBinding, PetterBinding, Companion, Sequence;
            internal Vector2 BodyOffset, HitboxOffset;

            internal bool OwnerReply { get { return Kind == Started || Kind == Ended; } }
            internal byte SenderSlot { get { return OwnerReply ? Owner : Petter; } }
            internal uint SenderBinding { get { return OwnerReply ? OwnerBinding : PetterBinding; } }
            internal byte RecipientSlot { get { return OwnerReply ? Petter : Owner; } }
            internal uint RecipientBinding { get { return OwnerReply ? PetterBinding : OwnerBinding; } }
        }

        internal static byte[] Build(Frame frame, byte revision)
        {
            byte[] packet = new byte[Size];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = revision;
            packet[6] = frame.Kind;
            packet[7] = frame.Owner;
            packet[8] = frame.Petter;
            ProjectileWire.WriteUInt32(packet, 12, frame.OwnerBinding);
            ProjectileWire.WriteUInt32(packet, 16, frame.PetterBinding);
            ProjectileWire.WriteUInt32(packet, 20, frame.Companion);
            ProjectileWire.WriteUInt32(packet, 24, frame.Sequence);
            ProjectileWire.WriteSingle(packet, 28, frame.BodyOffset.x);
            ProjectileWire.WriteSingle(packet, 32, frame.BodyOffset.y);
            ProjectileWire.WriteSingle(packet, 36, frame.HitboxOffset.x);
            ProjectileWire.WriteSingle(packet, 40, frame.HitboxOffset.y);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength != Size || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] != revision || packet[start + 6] > Ended
                || packet[start + 7] > 3 || packet[start + 8] > 3 || packet[start + 7] == packet[start + 8]
                || packet[start + 9] != 0 || packet[start + 10] != 0 || packet[start + 11] != 0
                || BitConverter.ToUInt32(packet, start + 12) == 0 || BitConverter.ToUInt32(packet, start + 16) == 0
                || BitConverter.ToUInt32(packet, start + 20) == 0 || BitConverter.ToUInt32(packet, start + 24) == 0) return false;
            for (int offset = 28; offset < Size; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            return new Frame { Kind = packet[6], Owner = packet[7], Petter = packet[8],
                OwnerBinding = BitConverter.ToUInt32(packet, 12), PetterBinding = BitConverter.ToUInt32(packet, 16),
                Companion = BitConverter.ToUInt32(packet, 20), Sequence = BitConverter.ToUInt32(packet, 24),
                BodyOffset = new Vector2(BitConverter.ToSingle(packet, 28), BitConverter.ToSingle(packet, 32)),
                HitboxOffset = new Vector2(BitConverter.ToSingle(packet, 36), BitConverter.ToSingle(packet, 40)) };
        }
    }
}
