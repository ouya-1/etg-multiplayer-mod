using System;
using System.IO;

namespace EtgMultiplayer
{
    internal static class ProjectileReflectionTransportWire
    {
        internal const byte Message = ProjectileReflectionDeliveryWire.PacketKind;
        internal const byte Hello = 1, Offer = 2, Accept = 3, Delivery = 4;
        internal const int HeaderSize = ProjectileReflectionDeliveryWire.WorldHeaderSize;
        internal const int HelloSize = 40, OfferSize = 148;

        internal sealed class Frame
        {
            internal byte Kind, Slot;
            internal ulong ClientGeneration, HostGeneration;
            internal Guid Challenge;
            internal uint ClientBinding, HostBinding;
            internal ProjectileReflectionDeliveryRoute Route;
            internal byte[] Packet;
        }

        private static bool Generation(ulong value) { return value != 0 && value != ulong.MaxValue; }

        private static bool AuthorityRoute(ProjectileReflectionDeliveryRoute route)
        {
            return route != null && route.IsValid && route.Branch != Guid.Empty
                && route.Local.Slot == 0 && route.Remote.Slot > 0
                && route.Local.Incarnation == route.AuthorityIncarnation;
        }

        private static void Header(BinaryWriter writer, byte kind, byte slot)
        {
            writer.Write(WireProtocol.Magic);
            writer.Write(Message);
            writer.Write(slot);
            writer.Write(kind);
            writer.Write(WireProtocol.Revision);
        }

        internal static byte[] EncodeHello(byte slot, ulong generation, Guid challenge,
            uint clientBinding, uint hostBinding)
        {
            if (slot == 0 || slot >= 4 || !Generation(generation) || challenge == Guid.Empty
                || clientBinding == 0 || hostBinding == 0) return null;
            byte[] encoded = new byte[HelloSize];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                Header(writer, Hello, slot);
                writer.Write(generation);
                writer.Write(challenge.ToByteArray());
                writer.Write(clientBinding);
                writer.Write(hostBinding);
                return encoded;
            }
        }

        internal static byte[] EncodeOffer(byte kind, ulong clientGeneration, Guid challenge,
            ulong hostGeneration, ProjectileReflectionDeliveryRoute route)
        {
            if ((kind != Offer && kind != Accept) || !Generation(clientGeneration)
                || !Generation(hostGeneration) || challenge == Guid.Empty || !AuthorityRoute(route)) return null;
            byte[] encoded = new byte[OfferSize];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                Header(writer, kind, kind == Offer ? (byte)0 : route.Remote.Slot);
                writer.Write(clientGeneration);
                writer.Write(challenge.ToByteArray());
                writer.Write(hostGeneration);
                writer.Write(route.WireSession.ToByteArray());
                writer.Write(route.Branch.ToByteArray());
                writer.Write(route.AuthorityIncarnation.ToByteArray());
                writer.Write(route.Floor);
                writer.Write(route.Stream.ToByteArray());
                ProjectileReflectionDeliveryWire.WriteParticipant(writer, route.Local);
                ProjectileReflectionDeliveryWire.WriteParticipant(writer, route.Remote);
                return encoded;
            }
        }

        internal static byte[] WrapDelivery(byte[] packet)
        {
            ProjectileReflectionDeliveryWire.RouteFields route;
            ulong sequence;
            uint hash;
            if (packet == null || !ProjectileReflectionDeliveryWire.TryReadHeader(packet, 0, packet.Length,
                out route, out sequence, out hash)) return null;
            byte[] encoded = new byte[HeaderSize + packet.Length];
            encoded[0] = unchecked((byte)WireProtocol.Magic);
            encoded[1] = unchecked((byte)(WireProtocol.Magic >> 8));
            encoded[2] = unchecked((byte)(WireProtocol.Magic >> 16));
            encoded[3] = (byte)(WireProtocol.Magic >> 24);
            encoded[4] = Message;
            encoded[5] = route.Local.Slot;
            encoded[6] = Delivery;
            encoded[7] = WireProtocol.Revision;
            Buffer.BlockCopy(packet, 0, encoded, HeaderSize, packet.Length);
            return encoded;
        }

        internal static bool Validate(byte[] packet)
        {
            return Validate(packet, 0, packet == null ? 0 : packet.Length);
        }

        internal static bool Validate(byte[] packet, int offset, int length)
        {
            Frame ignored;
            return TryRead(packet, offset, length, false, out ignored);
        }

        internal static bool TryRead(byte[] packet, out Frame frame)
        {
            return TryRead(packet, 0, packet == null ? 0 : packet.Length, true, out frame);
        }

        private static bool TryRead(byte[] packet, int offset, int length, bool materialize, out Frame frame)
        {
            frame = null;
            if (packet == null || offset < 0 || length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || offset > packet.Length - length || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic
                || packet[offset + 4] != Message || packet[offset + 5] >= 4
                || packet[offset + 7] != WireProtocol.Revision) return false;
            byte kind = packet[offset + 6], slot = packet[offset + 5];
            ProjectileReflectionDeliveryWire.RouteFields route;
            if (kind == Delivery)
            {
                int deliveryLength = length - HeaderSize;
                ulong sequence;
                uint hash;
                if (!ProjectileReflectionDeliveryWire.TryReadHeader(packet, offset + HeaderSize, deliveryLength,
                    out route, out sequence, out hash) || route.Local.Slot != slot) return false;
                if (materialize)
                {
                    byte[] inner = new byte[deliveryLength];
                    Buffer.BlockCopy(packet, offset + HeaderSize, inner, 0, inner.Length);
                    frame = new Frame { Kind = kind, Slot = slot, Route = route.ToRoute(), Packet = inner };
                }
                return true;
            }
            if (kind == Hello ? (slot == 0 || length != HelloSize)
                : ((kind != Offer && kind != Accept) || length != OfferSize)) return false;
            ulong clientGeneration = BitConverter.ToUInt64(packet, offset + HeaderSize);
            Guid challenge = EnvelopeCodec.ReadGuid(packet, offset + HeaderSize + 8);
            if (!Generation(clientGeneration) || challenge == Guid.Empty) return false;
            if (kind == Hello)
            {
                uint clientBinding = BitConverter.ToUInt32(packet, offset + HeaderSize + 24);
                uint hostBinding = BitConverter.ToUInt32(packet, offset + HeaderSize + 28);
                if (clientBinding == 0 || hostBinding == 0) return false;
                if (materialize) frame = new Frame { Kind = kind, Slot = slot, ClientGeneration = clientGeneration,
                    Challenge = challenge, ClientBinding = clientBinding, HostBinding = hostBinding };
                return true;
            }
            ulong hostGeneration = BitConverter.ToUInt64(packet, offset + HeaderSize + 24);
            route = ProjectileReflectionDeliveryWire.ReadRouteFields(packet, offset + HeaderSize + 32);
            if (!Generation(hostGeneration) || !route.IsValid || route.Branch == Guid.Empty || route.Local.Slot != 0
                || route.Local.Incarnation != route.Authority || slot != (kind == Offer ? (byte)0 : route.Remote.Slot)) return false;
            if (materialize) frame = new Frame { Kind = kind, Slot = slot, ClientGeneration = clientGeneration,
                Challenge = challenge, HostGeneration = hostGeneration, Route = route.ToRoute() };
            return true;
        }
    }
}
