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
            using (MemoryStream stream = new MemoryStream(HelloSize))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                Header(writer, Hello, slot);
                writer.Write(generation);
                writer.Write(challenge.ToByteArray());
                writer.Write(clientBinding);
                writer.Write(hostBinding);
                return stream.ToArray();
            }
        }

        internal static byte[] EncodeOffer(byte kind, ulong clientGeneration, Guid challenge,
            ulong hostGeneration, ProjectileReflectionDeliveryRoute route)
        {
            if ((kind != Offer && kind != Accept) || !Generation(clientGeneration)
                || !Generation(hostGeneration) || challenge == Guid.Empty || !AuthorityRoute(route)) return null;
            using (MemoryStream stream = new MemoryStream(OfferSize))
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
                return stream.ToArray();
            }
        }

        internal static byte[] WrapDelivery(byte[] packet)
        {
            ProjectileReflectionDeliveryWire.Frame frame;
            if (!ProjectileReflectionDeliveryWire.TryRead(packet, out frame)) return null;
            using (MemoryStream stream = new MemoryStream(HeaderSize + packet.Length))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                Header(writer, Delivery, frame.Route.Local.Slot);
                writer.Write(packet);
                return stream.ToArray();
            }
        }

        internal static bool Validate(byte[] packet)
        {
            Frame frame;
            return TryRead(packet, out frame);
        }

        internal static bool TryRead(byte[] packet, out Frame frame)
        {
            frame = null;
            if (packet == null || packet.Length < HeaderSize || packet.Length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic || packet[4] != Message
                || packet[5] >= 4 || packet[7] != WireProtocol.Revision) return false;
            byte kind = packet[6], slot = packet[5];
            if (kind == Delivery)
            {
                byte[] inner = new byte[packet.Length - HeaderSize];
                Array.Copy(packet, HeaderSize, inner, 0, inner.Length);
                ProjectileReflectionDeliveryWire.Frame delivery;
                if (!ProjectileReflectionDeliveryWire.TryRead(inner, out delivery)
                    || delivery.Route.Local.Slot != slot) return false;
                frame = new Frame { Kind = kind, Slot = slot, Route = delivery.Route, Packet = inner };
                return true;
            }
            if ((kind == Hello && (slot == 0 || packet.Length != HelloSize))
                || ((kind == Offer || kind == Accept) && packet.Length != OfferSize)
                || (kind != Hello && kind != Offer && kind != Accept)) return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(packet, false)))
            {
                reader.BaseStream.Position = HeaderSize;
                Frame decoded = new Frame { Kind = kind, Slot = slot,
                    ClientGeneration = reader.ReadUInt64(), Challenge = new Guid(reader.ReadBytes(16)) };
                if (!Generation(decoded.ClientGeneration) || decoded.Challenge == Guid.Empty) return false;
                if (kind == Hello)
                {
                    decoded.ClientBinding = reader.ReadUInt32();
                    decoded.HostBinding = reader.ReadUInt32();
                    if (decoded.ClientBinding == 0 || decoded.HostBinding == 0) return false;
                }
                else
                {
                    decoded.HostGeneration = reader.ReadUInt64();
                    Guid session = new Guid(reader.ReadBytes(16)), branch = new Guid(reader.ReadBytes(16));
                    Guid authority = new Guid(reader.ReadBytes(16));
                    ushort floor = reader.ReadUInt16();
                    Guid stream = new Guid(reader.ReadBytes(16));
                    decoded.Route = new ProjectileReflectionDeliveryRoute(session, branch, authority,
                        floor, stream, ProjectileReflectionDeliveryWire.ReadParticipant(reader),
                        ProjectileReflectionDeliveryWire.ReadParticipant(reader));
                    if (!Generation(decoded.HostGeneration) || !AuthorityRoute(decoded.Route)
                        || slot != (kind == Offer ? (byte)0 : decoded.Route.Remote.Slot)) return false;
                }
                frame = decoded;
                return true;
            }
        }
    }
}
