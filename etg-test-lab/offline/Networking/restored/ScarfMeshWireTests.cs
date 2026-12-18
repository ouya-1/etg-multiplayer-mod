using System;
using EtgMultiplayer;

// #643 离线：0xDB 玩家围巾网格包的布局、边界与往返（真源 src/EtgMultiplayerScarfMeshWire.cs）。
public static class ScarfMeshWireTests
{
    private const byte Revision = 155;
    private const int Vertices = 20;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static float[] Sample()
    {
        float[] vertices = new float[Vertices * 3];
        for (int i = 0; i < Vertices; i++)
        {
            vertices[i * 3] = i * 0.125f;
            vertices[i * 3 + 1] = -i * 0.25f;
            vertices[i * 3 + 2] = -3f + i * 0.0625f;
        }
        return vertices;
    }

    public static int Main()
    {
        Check(ScarfMeshWire.Message == 0xDB, "message id");
        Check(ScarfMeshWire.HeaderSize == 16, "header size");
        Check(ScarfMeshWire.VertexSize == 12, "vertex size");
        Check(ScarfMeshWire.VertexCount == 20, "native vertex count");
        Check(ScarfMeshWire.AbsentCount == 0, "absent count sentinel");
        Check(ScarfMeshWire.ItemId == 436, "native item id");
        Check(ScarfMeshWire.MaxOwnerSlot == 3, "owner slot cap");
        Check(ScarfMeshWire.MaxLayer == 31, "layer cap");
        Check(ScarfMeshWire.PacketSize == 16 + 20 * 12, "present packet size");
        Check(ScarfMeshWire.HeaderSize + 20 * ScarfMeshWire.VertexSize <= WireProtocol.MaxInnerPayload,
            "present packet fits the datagram budget");

        // ---- 有源：20 顶点 ----
        float[] vertices = Sample();
        byte[] packet = ScarfMeshWire.Build(0, 436, ScarfMeshWire.FlagVisible, 22, 7u, vertices,
            ScarfMeshWire.VertexCount, Revision);
        Check(packet != null && packet.Length == ScarfMeshWire.PacketSize, "present packet length");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "magic");
        Check(packet[4] == 0xDB, "opcode byte");
        Check(packet[5] == 20, "count");
        Check(packet[6] == 0, "owner slot");
        Check(packet[7] == Revision, "revision");
        Check(packet[8] == (436 & 0xff) && packet[9] == (436 >> 8), "item id little endian");
        Check(packet[10] == ScarfMeshWire.FlagVisible, "visible flag");
        Check(packet[11] == 22, "layer");
        Check(BitConverter.ToUInt32(packet, 12) == 7u, "seq");

        byte ownerSlot, flags, layer;
        ushort itemId;
        uint seq;
        float[] back;
        Check(ScarfMeshWire.TryRead(packet, Revision, out ownerSlot, out itemId, out flags, out layer,
            out seq, out back), "read back");
        Check(ownerSlot == 0 && itemId == 436 && seq == 7u, "header round trip");
        Check(flags == ScarfMeshWire.FlagVisible && layer == 22, "flags/layer round trip");
        Check(back != null && back.Length == Vertices * 3, "vertex count round trip");
        bool same = true;
        for (int i = 0; i < vertices.Length; i++) if (vertices[i] != back[i]) same = false;
        Check(same, "vertex values round trip");

        // ---- 缺席：count = 0 ----
        byte[] absent = ScarfMeshWire.Build(0, 436, 0, 0, 9u, null, 0, Revision);
        Check(absent != null && absent.Length == ScarfMeshWire.HeaderSize, "absent packet header only");
        Check(absent[5] == 0, "absent count byte");
        float[] absentVertices;
        Check(ScarfMeshWire.TryRead(absent, Revision, out ownerSlot, out itemId, out flags, out layer,
            out seq, out absentVertices), "absent packet reads");
        Check(absentVertices == null && seq == 9u, "absent packet carries no vertices");

        // ---- 每槽位 / 每层的边界 ----
        for (byte slot = 0; slot <= 3; slot++)
        {
            byte[] perSlot = ScarfMeshWire.Build(slot, 436, 0, slot, (uint)(slot + 1), null, 0, Revision);
            float[] ignored;
            Check(ScarfMeshWire.TryRead(perSlot, Revision, out ownerSlot, out itemId, out flags,
                out layer, out seq, out ignored) && ownerSlot == slot && layer == slot,
                "slot " + slot + " round trip");
        }
        Check(ScarfMeshWire.Build(0, 436, 0, 31, 1u, null, 0, Revision) != null, "layer 31 accepted");
        Check(ScarfMeshWire.Build(0, 436, 0, 32, 1u, null, 0, Revision) == null, "layer 32 rejected");
        Check(ScarfMeshWire.Build(4, 436, 0, 0, 1u, null, 0, Revision) == null, "owner slot 4 rejected");

        // ---- 负控：形状 ----
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 0u, null, 0, Revision) == null, "zero seq rejected");
        Check(ScarfMeshWire.Build(0, 437, 0, 0, 1u, null, 0, Revision) == null, "foreign item id rejected");
        Check(ScarfMeshWire.Build(0, 436, 0x02, 0, 1u, null, 0, Revision) == null, "unknown flag bit rejected");
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 1u, vertices, 19, Revision) == null, "count 19 rejected");
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 1u, vertices, 21, Revision) == null, "count 21 rejected");
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 1u, null, 20, Revision) == null, "present without vertices rejected");
        float[] shortVertices = new float[Vertices * 3 - 1];
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 1u, shortVertices, 20, Revision) == null,
            "short vertex array rejected");
        float[] nanVertices = Sample();
        nanVertices[5] = float.NaN;
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 1u, nanVertices, 20, Revision) == null, "NaN vertex rejected");
        float[] infinityVertices = Sample();
        infinityVertices[7] = float.PositiveInfinity;
        Check(ScarfMeshWire.Build(0, 436, 0, 0, 1u, infinityVertices, 20, Revision) == null,
            "infinite vertex rejected");

        Check(!ScarfMeshWire.Validate(packet, (byte)(Revision + 1)), "wrong revision rejected");
        Check(!ScarfMeshWire.Validate(packet, 154), "previous revision rejected");
        byte[] shortPacket = new byte[packet.Length - 1];
        Array.Copy(packet, shortPacket, shortPacket.Length);
        Check(!ScarfMeshWire.Validate(shortPacket, Revision), "truncated packet rejected");
        byte[] longPacket = new byte[packet.Length + 12];
        Array.Copy(packet, longPacket, packet.Length);
        Check(!ScarfMeshWire.Validate(longPacket, Revision), "trailing bytes rejected");
        byte[] badMagic = (byte[])packet.Clone();
        badMagic[0] ^= 0xFF;
        Check(!ScarfMeshWire.Validate(badMagic, Revision), "wrong magic rejected");
        byte[] badOpcode = (byte[])packet.Clone();
        badOpcode[4] = 0xDA;
        Check(!ScarfMeshWire.Validate(badOpcode, Revision), "foreign opcode 0xDA rejected");
        byte[] badSlot = (byte[])packet.Clone();
        badSlot[6] = 4;
        Check(!ScarfMeshWire.Validate(badSlot, Revision), "owner slot above max rejected in packet");
        byte[] badLayer = (byte[])packet.Clone();
        badLayer[11] = 32;
        Check(!ScarfMeshWire.Validate(badLayer, Revision), "layer above max rejected in packet");
        byte[] badFlag = (byte[])packet.Clone();
        badFlag[10] = 0x80;
        Check(!ScarfMeshWire.Validate(badFlag, Revision), "unknown flag bit rejected in packet");
        byte[] badItem = (byte[])packet.Clone();
        badItem[8] = 0;
        badItem[9] = 0;
        Check(!ScarfMeshWire.Validate(badItem, Revision), "foreign item id rejected in packet");
        byte[] zeroSeq = (byte[])packet.Clone();
        Array.Clear(zeroSeq, 12, 4);
        Check(!ScarfMeshWire.Validate(zeroSeq, Revision), "zero seq rejected in packet");
        byte[] badCount = (byte[])packet.Clone();
        badCount[5] = 10;
        Check(!ScarfMeshWire.Validate(badCount, Revision), "count 10 rejected in packet");
        byte[] nanPacket = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes(float.NaN), 0, nanPacket, ScarfMeshWire.HeaderSize, 4);
        Check(!ScarfMeshWire.Validate(nanPacket, Revision), "NaN vertex rejected in packet");
        byte[] absentTrailing = (byte[])absent.Clone();
        byte[] grown = new byte[absent.Length + 12];
        Array.Copy(absentTrailing, grown, absentTrailing.Length);
        Check(!ScarfMeshWire.Validate(grown, Revision), "absent packet with trailing bytes rejected");

        Console.WriteLine("PASS " + checks + " checks");
        return 0;
    }
}
