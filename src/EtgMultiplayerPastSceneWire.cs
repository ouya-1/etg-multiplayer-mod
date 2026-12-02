using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace EtgMultiplayer
{
    public static class PastSceneWire
    {
        public const byte Message = 0xF5;
        public const byte MsgPastSceneControl = 0xFA;
        public const int HeaderSize = 28;
        public const int MaxFrameBytes = 512 * 1024;
        public const byte View = 1;
        public const byte Mesh = 2;
        public const byte Particles = 3;
        public const byte Label = 4;
        public const byte Dialogue = 5;
        public const byte Warp = 6;
        public const byte FloorBreak = 7;
        public const byte Outcome = 8;
        public const byte Clockhair = 9;
        public const byte End = 10;
        public const byte Credits = 11;
        public const byte Door = 12;
        public const byte Camera = 13;
        public const byte Rigidbody = 14;
        public const byte Fog = 15;
        public const byte World = 16;
        public const byte Tunnel = 17;
        public const byte PitTiles = 18;
        public const int MaxPitTileDimension = 256;
        public const byte Player = 19;

        [Flags]
        public enum ViewFlags
        {
            None = 0,
            Ark = 1,
            GunsHidden = 2,
            HandsHidden = 4,
            HostBodyHidden = 8,
            AllPlayersHidden = 16,
            FollowersHidden = 32
        }

        public sealed class Property
        {
            public string Name;
            public byte Type;
            public float[] Values = new float[0];
            public string Texture = "";
        }

        public sealed class MaterialState
        {
            public string Shader = "";
            public string Texture = "";
            public string[] Keywords = new string[0];
            public Property[] Properties = new Property[0];
        }

        public sealed class Frame
        {
            public byte Kind;
            public ushort Floor;
            public uint Id;
            public uint Sequence;
            public bool Visible;
            public int Layer;
            public int SortingLayer;
            public int SortingOrder;
            public string Source = "";
            public string Text = "";
            public float[] Values = new float[0];
            public float[] Vertices = new float[0];
            public float[] Uv = new float[0];
            public float[] Uv2 = new float[0];
            public float[] Normals = new float[0];
            public byte[] Colors = new byte[0];
            public int[][] Triangles = new int[0][];
            public MaterialState[] Materials = new MaterialState[0];
        }

        public static byte[][] Encode(Frame frame, byte revision)
        {
            byte[] body;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(frame.Visible);
                writer.Write(frame.Layer);
                writer.Write(frame.SortingLayer);
                writer.Write(frame.SortingOrder);
                writer.Write(frame.Source);
                writer.Write(frame.Text);
                WriteFloats(writer, frame.Values);
                WriteFloats(writer, frame.Vertices);
                WriteFloats(writer, frame.Uv);
                WriteFloats(writer, frame.Uv2);
                WriteFloats(writer, frame.Normals);
                writer.Write(frame.Colors.Length);
                writer.Write(frame.Colors);
                writer.Write(frame.Triangles.Length);
                foreach (int[] triangles in frame.Triangles)
                {
                    writer.Write(triangles.Length);
                    foreach (int index in triangles) writer.Write(index);
                }
                writer.Write(frame.Materials.Length);
                foreach (MaterialState material in frame.Materials)
                {
                    writer.Write(material.Shader);
                    writer.Write(material.Texture);
                    writer.Write(material.Keywords.Length);
                    foreach (string keyword in material.Keywords) writer.Write(keyword);
                    writer.Write(material.Properties.Length);
                    foreach (Property property in material.Properties)
                    {
                        writer.Write(property.Name);
                        writer.Write(property.Type);
                        WriteFloats(writer, property.Values);
                        writer.Write(property.Texture);
                    }
                }
                body = stream.ToArray();
            }
            if (body.Length > MaxFrameBytes) throw new ArgumentException("Past scene frame exceeds budget");
            int capacity = WireProtocol.MaxInnerPayload - HeaderSize;
            int count = (body.Length + capacity - 1) / capacity;
            byte[][] packets = new byte[count][];
            for (int fragment = 0; fragment < count; fragment++)
            {
                int offset = fragment * capacity;
                int length = Math.Min(capacity, body.Length - offset);
                byte[] packet = new byte[HeaderSize + length];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
                packet[4] = IsControl(frame.Kind) ? MsgPastSceneControl : Message;
                packet[5] = frame.Kind;
                packet[7] = revision;
                Array.Copy(BitConverter.GetBytes(frame.Sequence), 0, packet, 8, 4);
                Array.Copy(BitConverter.GetBytes(frame.Id), 0, packet, 12, 4);
                Array.Copy(BitConverter.GetBytes(frame.Floor), 0, packet, 16, 2);
                Array.Copy(BitConverter.GetBytes((ushort)fragment), 0, packet, 18, 2);
                Array.Copy(BitConverter.GetBytes((ushort)count), 0, packet, 20, 2);
                Array.Copy(BitConverter.GetBytes(body.Length), 0, packet, 24, 4);
                Array.Copy(body, offset, packet, HeaderSize, length);
                packets[fragment] = packet;
            }
            return packets;
        }

        public static bool ValidPacket(byte[] packet, byte revision)
        {
            return packet != null && ValidPacketRange(packet, 0, packet.Length, revision);
        }

        internal static bool ValidPacketRange(byte[] packet, int offset, int count, byte revision)
        {
            if (count <= HeaderSize || count > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic) return false;
            byte opcode = packet[offset + 4], kind = packet[offset + 5];
            if ((opcode != Message && opcode != MsgPastSceneControl)
                || kind < View || kind > Player || opcode != (IsControl(kind) ? MsgPastSceneControl : Message)
                || packet[offset + 6] != 0 || packet[offset + 7] != revision
                || BitConverter.ToUInt32(packet, offset + 8) == 0 || packet[offset + 22] != 0 || packet[offset + 23] != 0) return false;
            int length = BitConverter.ToInt32(packet, offset + 24);
            int capacity = WireProtocol.MaxInnerPayload - HeaderSize;
            int fragments = BitConverter.ToUInt16(packet, offset + 20);
            int fragment = BitConverter.ToUInt16(packet, offset + 18);
            return length > 0 && length <= MaxFrameBytes && fragments == (length + capacity - 1) / capacity
                && fragment < fragments && count == HeaderSize + Math.Min(capacity, length - fragment * capacity);
        }

        public static bool IsControl(byte kind)
        {
            return kind == Warp || kind == FloorBreak || kind == Outcome || kind == End
                || kind == Dialogue || kind == World || kind == PitTiles;
        }

        private static void WriteFloats(BinaryWriter writer, float[] values)
        {
            writer.Write(values.Length);
            foreach (float value in values) writer.Write(value);
        }

        private static float[] ReadFloats(BinaryReader reader)
        {
            int count = ReadCount(reader, 131072, 4);
            float[] values = new float[count];
            for (int index = 0; index < count; index++)
            {
                float value = reader.ReadSingle();
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException();
                values[index] = value;
            }
            return values;
        }

        private static int ReadCount(BinaryReader reader, int maximum, int width)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > maximum || count * (long)width > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException();
            return count;
        }

        private static Frame Decode(byte[] body, byte kind, ushort floor, uint id, uint sequence)
        {
            using (MemoryStream stream = new MemoryStream(body, false))
            using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
            {
                Frame frame = new Frame { Kind = kind, Floor = floor, Id = id, Sequence = sequence,
                    Visible = reader.ReadBoolean(), Layer = reader.ReadInt32(), SortingLayer = reader.ReadInt32(),
                    SortingOrder = reader.ReadInt32(), Source = reader.ReadString(), Text = reader.ReadString(),
                    Values = ReadFloats(reader), Vertices = ReadFloats(reader), Uv = ReadFloats(reader), Uv2 = ReadFloats(reader),
                    Normals = ReadFloats(reader) };
                frame.Colors = reader.ReadBytes(ReadCount(reader, MaxFrameBytes, 1));
                frame.Triangles = new int[ReadCount(reader, 32, 4)][];
                for (int submesh = 0; submesh < frame.Triangles.Length; submesh++)
                {
                    int[] triangles = new int[ReadCount(reader, 131072, 4)];
                    for (int index = 0; index < triangles.Length; index++) triangles[index] = reader.ReadInt32();
                    frame.Triangles[submesh] = triangles;
                }
                frame.Materials = new MaterialState[ReadCount(reader, 32, 4)];
                for (int index = 0; index < frame.Materials.Length; index++)
                {
                    MaterialState material = new MaterialState { Shader = reader.ReadString(), Texture = reader.ReadString() };
                    material.Keywords = new string[ReadCount(reader, 128, 1)];
                    for (int keyword = 0; keyword < material.Keywords.Length; keyword++) material.Keywords[keyword] = reader.ReadString();
                    material.Properties = new Property[ReadCount(reader, 64, 1)];
                    for (int property = 0; property < material.Properties.Length; property++)
                    {
                        Property value = new Property { Name = reader.ReadString(), Type = reader.ReadByte(),
                            Values = ReadFloats(reader), Texture = reader.ReadString() };
                        if (value.Type > 2 || (value.Type == 0 && value.Values.Length != 1)
                            || (value.Type == 1 && value.Values.Length != 4)
                            || (value.Type == 2 && value.Values.Length != 0)) throw new InvalidDataException();
                        material.Properties[property] = value;
                    }
                    frame.Materials[index] = material;
                }
                if (stream.Position != stream.Length || frame.Layer < 0 || frame.Layer > 31) return null;
                int expected = kind == View ? 26 : kind == Warp ? 3 : kind == FloorBreak ? 2
                    : kind == Outcome ? 6 : kind == Clockhair ? 8 : kind == Dialogue ? 4 : kind == Label ? 6
                    : kind == Credits ? 8 : kind == End ? 0 : kind == Door ? 2 : kind == Camera ? 21
                    : kind == Rigidbody ? 6 : kind == Fog ? 3 : kind == World ? 2 : kind == Tunnel ? 23
                    : kind == PitTiles ? 5 : kind == Player ? 5 : 9;
                if (frame.Values.Length != expected) return null;
                if (kind == View && (frame.Values[25] < 0f || frame.Values[25] > 63f
                    || frame.Values[25] != (int)frame.Values[25])) return null;
                if (kind == World && (frame.Values[0] != 0f && frame.Values[0] != 1f
                    || frame.Values[1] != 0f && frame.Values[1] != 1f)) return null;
                if (kind == Mesh)
                {
                    int vertices = frame.Vertices.Length / 3;
                    if (frame.Vertices.Length % 3 != 0 || frame.Uv.Length != vertices * 2
                        || (frame.Uv2.Length != 0 && frame.Uv2.Length != vertices * 2)
                        || (frame.Normals.Length != 0 && frame.Normals.Length != vertices * 3)
                        || (frame.Colors.Length != 0 && frame.Colors.Length != vertices * 4)
                        || frame.Triangles.Length != frame.Materials.Length) return null;
                    foreach (int[] triangles in frame.Triangles)
                    {
                        if (triangles.Length % 3 != 0) return null;
                        foreach (int index in triangles) if (index < 0 || index >= vertices) return null;
                    }
                }
                if (kind == Particles && (frame.Vertices.Length % 10 != 0
                    || frame.Colors.Length != frame.Vertices.Length / 10 * 4 || frame.Materials.Length != 1)) return null;
                return frame;
            }
        }

        public sealed class Assembler
        {
            private sealed class Pending
            {
                public uint Sequence;
                public ushort Floor;
                public byte Kind;
                public byte[] Body;
                public bool[] Received;
                public int Count;
            }

            private const int MaxPooledItems = 8;
            private readonly Dictionary<uint, Pending> pending = new Dictionary<uint, Pending>();
            private readonly Dictionary<uint, uint> applied = new Dictionary<uint, uint>();
            private readonly Stack<Pending> pendingPool = new Stack<Pending>();
            private readonly List<byte[]> bodyPool = new List<byte[]>();
            private readonly List<bool[]> receivedPool = new List<bool[]>();

            private Pending RentPending(uint sequence, ushort floor, byte kind, int bodyLength, int fragmentCount)
            {
                Pending entry = pendingPool.Count > 0 ? pendingPool.Pop() : new Pending();
                entry.Sequence = sequence;
                entry.Floor = floor;
                entry.Kind = kind;
                entry.Count = 0;
                entry.Body = RentBody(bodyLength);
                entry.Received = RentReceived(fragmentCount);
                return entry;
            }

            private byte[] RentBody(int bodyLength)
            {
                for (int i = bodyPool.Count - 1; i >= 0; i--)
                {
                    if (bodyPool[i].Length == bodyLength)
                    {
                        byte[] reused = bodyPool[i];
                        bodyPool.RemoveAt(i);
                        return reused;
                    }
                }
                return new byte[bodyLength];
            }

            private bool[] RentReceived(int fragmentCount)
            {
                for (int i = receivedPool.Count - 1; i >= 0; i--)
                {
                    if (receivedPool[i].Length == fragmentCount)
                    {
                        bool[] reused = receivedPool[i];
                        receivedPool.RemoveAt(i);
                        Array.Clear(reused, 0, reused.Length);
                        return reused;
                    }
                }
                return new bool[fragmentCount];
            }

            private void ReturnPending(Pending entry)
            {
                if (entry == null) return;
                if (entry.Body != null && bodyPool.Count < MaxPooledItems)
                    bodyPool.Add(entry.Body);
                if (entry.Received != null && receivedPool.Count < MaxPooledItems)
                    receivedPool.Add(entry.Received);
                entry.Body = null;
                entry.Received = null;
                entry.Count = 0;
                if (pendingPool.Count < MaxPooledItems)
                    pendingPool.Push(entry);
            }

            public Frame Accept(byte[] packet)
            {
                uint id = BitConverter.ToUInt32(packet, 12);
                uint sequence = BitConverter.ToUInt32(packet, 8);
                uint previous;
                if (applied.TryGetValue(id, out previous) && unchecked((int)(sequence - previous)) <= 0) return null;
                Pending value;
                if (!pending.TryGetValue(id, out value) || value.Sequence != sequence)
                {
                    if (value != null && unchecked((int)(sequence - value.Sequence)) <= 0) return null;
                    if (value != null) ReturnPending(value);
                    value = RentPending(sequence, BitConverter.ToUInt16(packet, 16), packet[5],
                        BitConverter.ToInt32(packet, 24), BitConverter.ToUInt16(packet, 20));
                    pending[id] = value;
                }
                if (value.Kind != packet[5] || value.Floor != BitConverter.ToUInt16(packet, 16)
                    || value.Body.Length != BitConverter.ToInt32(packet, 24)) return null;
                int fragment = BitConverter.ToUInt16(packet, 18);
                if (value.Received[fragment]) return null;
                Array.Copy(packet, HeaderSize, value.Body, fragment * (WireProtocol.MaxInnerPayload - HeaderSize), packet.Length - HeaderSize);
                value.Received[fragment] = true;
                value.Count++;
                if (value.Count != value.Received.Length) return null;
                pending.Remove(id);
                Frame frame = null;
                try { frame = Decode(value.Body, value.Kind, value.Floor, id, sequence); }
                catch (InvalidDataException) { frame = null; }
                catch (IOException) { frame = null; }
                catch (ArgumentException) { frame = null; }
                finally { ReturnPending(value); }
                if (frame != null) applied[id] = sequence;
                return frame;
            }

            public void Clear()
            {
                foreach (Pending entry in pending.Values) ReturnPending(entry);
                pending.Clear();
                applied.Clear();
            }
        }
    }
}
