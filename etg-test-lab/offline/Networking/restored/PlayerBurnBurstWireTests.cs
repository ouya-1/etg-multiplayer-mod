using System;
using EtgMultiplayer;

// #639 离线：0xD7 玩家着火红径向爆点包的布局、边界与往返（真源 src/EtgMultiplayerPlayerBurnBurstWire.cs）。
public static class PlayerBurnBurstWireTests
{
    private const byte Revision = 152;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static PlayerBurnBurstWire.Record Row(uint id, float minX, float minY, float maxX, float maxY)
    {
        PlayerBurnBurstWire.Record record;
        record.eventId = id;
        record.minX = minX; record.minY = minY; record.minZ = minY;
        record.maxX = maxX; record.maxY = maxY; record.maxZ = maxY;
        return record;
    }

    public static int Main()
    {
        Check(PlayerBurnBurstWire.Message == 0xD7, "message id");
        Check(PlayerBurnBurstWire.HeaderSize == 8, "header size");
        Check(PlayerBurnBurstWire.RecordSize == 28, "record size");
        Check(PlayerBurnBurstWire.MaxRecords ==
            (WireProtocol.MaxInnerPayload - PlayerBurnBurstWire.HeaderSize) / PlayerBurnBurstWire.RecordSize,
            "max records derives from the datagram budget");
        Check(PlayerBurnBurstWire.MaxRecords >= 30, "max records covers a burst batch");

        PlayerBurnBurstWire.Record[] one = new PlayerBurnBurstWire.Record[]
            { Row(7, 10.5f, 20.25f, 11.5f, 21.25f) };
        byte[] packet = PlayerBurnBurstWire.Build(2, one, 0, 1, Revision);
        Check(packet != null && packet.Length == PlayerBurnBurstWire.HeaderSize + PlayerBurnBurstWire.RecordSize,
            "one record packet length");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "magic");
        Check(packet[4] == 0xD7, "opcode byte");
        Check(packet[5] == 1, "count");
        Check(packet[6] == 2, "owner slot");
        Check(packet[7] == Revision, "revision");
        Check(PlayerBurnBurstWire.Validate(packet, Revision), "own packet validates");

        byte ownerSlot;
        PlayerBurnBurstWire.Record[] back;
        Check(PlayerBurnBurstWire.TryRead(packet, Revision, out ownerSlot, out back), "read back");
        Check(ownerSlot == 2, "slot round trip");
        Check(back != null && back.Length == 1, "record count round trip");
        Check(back[0].eventId == 7, "event id round trip");
        Check(Math.Abs(back[0].minX - 10.5f) < 0.0001f && Math.Abs(back[0].minY - 20.25f) < 0.0001f,
            "min position round trip");
        Check(Math.Abs(back[0].maxX - 11.5f) < 0.0001f && Math.Abs(back[0].maxY - 21.25f) < 0.0001f,
            "max position round trip");
        Check(back[0].minZ == back[0].minY && back[0].maxZ == back[0].maxY, "z round trip");

        // 多记录与跨记录切片。
        PlayerBurnBurstWire.Record[] many = new PlayerBurnBurstWire.Record[]
        {
            Row(1, 0f, 0f, 1f, 1f), Row(2, 2f, 2f, 3f, 3f), Row(3, 4f, 4f, 5f, 5f)
        };
        byte[] sliced = PlayerBurnBurstWire.Build(0, many, 1, 2, Revision);
        Check(sliced != null && sliced.Length == 8 + 2 * 28, "sliced packet length");
        PlayerBurnBurstWire.Record[] slicedBack;
        Check(PlayerBurnBurstWire.TryRead(sliced, Revision, out ownerSlot, out slicedBack), "sliced packet validates");
        Check(ownerSlot == 0 && slicedBack.Length == 2, "sliced count");
        Check(slicedBack[0].eventId == 2 && slicedBack[1].eventId == 3, "sliced order");

        // 负数坐标与小数都要能过（世界坐标可负）。
        PlayerBurnBurstWire.Record[] negative = new PlayerBurnBurstWire.Record[]
            { Row(9, -12.75f, -3.5f, -11.25f, -2.75f) };
        byte[] negPacket = PlayerBurnBurstWire.Build(3, negative, 0, 1, Revision);
        Check(negPacket != null && PlayerBurnBurstWire.Validate(negPacket, Revision), "negative coords validate");

        // ---- 负控：每一种都必须被拒 ----
        Check(PlayerBurnBurstWire.Build(2, one, 0, 0, Revision) == null, "zero count rejected");
        Check(PlayerBurnBurstWire.Build(4, one, 0, 1, Revision) == null, "slot above max rejected");
        Check(PlayerBurnBurstWire.Build(2, one, 1, 1, Revision) == null, "slice past end rejected");
        Check(PlayerBurnBurstWire.Build(2, null, 0, 1, Revision) == null, "null records rejected");

        PlayerBurnBurstWire.Record zeroId = Row(0, 0f, 0f, 1f, 1f);
        Check(PlayerBurnBurstWire.Build(0, new[] { zeroId }, 0, 1, Revision) == null, "zero event id rejected");
        PlayerBurnBurstWire.Record nan = Row(1, float.NaN, 0f, 1f, 1f);
        Check(PlayerBurnBurstWire.Build(0, new[] { nan }, 0, 1, Revision) == null, "NaN min rejected");
        PlayerBurnBurstWire.Record infinity = Row(1, 0f, 0f, 1f, float.PositiveInfinity);
        Check(PlayerBurnBurstWire.Build(0, new[] { infinity }, 0, 1, Revision) == null,
            "infinity max rejected");

        // 版本不符、截断、超长、错 magic 都必须被拒。
        Check(!PlayerBurnBurstWire.Validate(packet, (byte)(Revision + 1)), "wrong revision rejected");
        byte[] shortPacket = new byte[packet.Length - 1];
        Array.Copy(packet, shortPacket, shortPacket.Length);
        Check(!PlayerBurnBurstWire.Validate(shortPacket, Revision), "truncated packet rejected");
        byte[] longPacket = new byte[packet.Length + 28];
        Array.Copy(packet, longPacket, packet.Length);
        Check(!PlayerBurnBurstWire.Validate(longPacket, Revision), "trailing bytes rejected");
        byte[] badMagic = (byte[])packet.Clone();
        badMagic[0] ^= 0xFF;
        Check(!PlayerBurnBurstWire.Validate(badMagic, Revision), "wrong magic rejected");
        byte[] badOpcode = (byte[])packet.Clone();
        badOpcode[4] = 0xD8;
        Check(!PlayerBurnBurstWire.Validate(badOpcode, Revision), "wrong opcode rejected");
        byte[] badSlot = (byte[])packet.Clone();
        badSlot[6] = 4;
        Check(!PlayerBurnBurstWire.Validate(badSlot, Revision), "slot above max in packet rejected");
        byte[] zeroCount = (byte[])packet.Clone();
        zeroCount[5] = 0;
        Check(!PlayerBurnBurstWire.Validate(zeroCount, Revision), "zero count in packet rejected");

        // 区域两端相同（退化成一个点）仍是合法记录：原生碰撞盒理论上可能有零尺寸，不该在界上炸。
        PlayerBurnBurstWire.Record[] degenerate = new PlayerBurnBurstWire.Record[]
            { Row(11, 5f, 5f, 5f, 5f) };
        Check(PlayerBurnBurstWire.Validate(PlayerBurnBurstWire.Build(0, degenerate, 0, 1, Revision), Revision),
            "degenerate region validates");

        Console.WriteLine("PASS " + checks + " checks");
        return 0;
    }
}
