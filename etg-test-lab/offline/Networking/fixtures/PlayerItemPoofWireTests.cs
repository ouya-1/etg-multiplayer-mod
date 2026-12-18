using System;
using EtgMultiplayer;

// #640/#647 离线：0xD8 玩家道具一次性 poof 包的布局、边界与往返
// （真源 src/EtgMultiplayerPlayerItemPoofWire.cs）。
public static class PlayerItemPoofWireTests
{
    private const byte Revision = 153;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static PlayerItemPoofWire.Record Row(uint item, uint seq, string field,
        float x, float y, float z)
    {
        PlayerItemPoofWire.Record record;
        record.itemId = item;
        record.eventSeq = seq;
        record.field = field;
        record.x = x; record.y = y; record.z = z;
        return record;
    }

    public static int Main()
    {
        Check(PlayerItemPoofWire.Message == 0xD8, "message id");
        Check(PlayerItemPoofWire.HeaderSize == 8, "header size");
        Check(PlayerItemPoofWire.RecordSize == 48, "record size");
        Check(PlayerItemPoofWire.NameMax == 24, "field name cap");
        Check(PlayerItemPoofWire.MaxRecords ==
            (WireProtocol.MaxInnerPayload - PlayerItemPoofWire.HeaderSize) / PlayerItemPoofWire.RecordSize,
            "max records derives from the datagram budget");
        Check(PlayerItemPoofWire.MaxRecords >= 20, "max records covers a burst batch");

        // 两张票各自的真实字段名都在 24 字节以内。
        Check("BlinkpoofVfx".Length <= PlayerItemPoofWire.NameMax, "blink field fits");
        Check("poofVfx".Length <= PlayerItemPoofWire.NameMax, "stealth field fits");

        PlayerItemPoofWire.Record[] one = new PlayerItemPoofWire.Record[]
            { Row(436, 7, "BlinkpoofVfx", 10.5f, 20.25f, 20.25f) };
        byte[] packet = PlayerItemPoofWire.Build(0, one, 0, 1, Revision);
        Check(packet != null && packet.Length == 8 + 48, "one record packet length");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "magic");
        Check(packet[4] == 0xD8, "opcode byte");
        Check(packet[5] == 1, "count");
        Check(packet[6] == 0, "owner slot");
        Check(packet[7] == Revision, "revision");

        byte ownerSlot;
        PlayerItemPoofWire.Record[] back;
        Check(PlayerItemPoofWire.TryRead(packet, Revision, out ownerSlot, out back), "read back");
        Check(ownerSlot == 0 && back.Length == 1, "header round trip");
        Check(back[0].itemId == 436, "item id round trip");
        Check(back[0].eventSeq == 7, "event seq round trip");
        Check(back[0].field == "BlinkpoofVfx", "field name round trip");
        Check(Math.Abs(back[0].x - 10.5f) < 0.0001f, "x round trip");
        Check(Math.Abs(back[0].y - 20.25f) < 0.0001f, "y round trip");
        Check(Math.Abs(back[0].z - 20.25f) < 0.0001f, "z round trip");

        // 多记录 + 切片；两张票混合在一包里。
        PlayerItemPoofWire.Record[] many = new PlayerItemPoofWire.Record[]
        {
            Row(436, 1, "BlinkpoofVfx", 0f, 0f, 0f),
            Row(462, 2, "poofVfx", 1f, 1f, 1f),
            Row(462, 3, "poofVfx", 2f, 2f, 2f)
        };
        byte[] sliced = PlayerItemPoofWire.Build(1, many, 1, 2, Revision);
        Check(sliced != null && sliced.Length == 8 + 2 * 48, "sliced packet length");
        PlayerItemPoofWire.Record[] slicedBack;
        Check(PlayerItemPoofWire.TryRead(sliced, Revision, out ownerSlot, out slicedBack), "sliced validates");
        Check(ownerSlot == 1 && slicedBack.Length == 2, "sliced header");
        Check(slicedBack[0].itemId == 462 && slicedBack[0].eventSeq == 2, "sliced order 0");
        Check(slicedBack[1].itemId == 462 && slicedBack[1].eventSeq == 3, "sliced order 1");

        // 负数坐标合法（世界坐标可负）。
        PlayerItemPoofWire.Record[] negative = new PlayerItemPoofWire.Record[]
            { Row(436, 9, "BlinkpoofVfx", -12.75f, -3.5f, -3.5f) };
        Check(PlayerItemPoofWire.Validate(PlayerItemPoofWire.Build(3, negative, 0, 1, Revision), Revision),
            "negative coords validate");

        // ---- 负控 ----
        Check(PlayerItemPoofWire.Build(0, one, 0, 0, Revision) == null, "zero count rejected");
        Check(PlayerItemPoofWire.Build(4, one, 0, 1, Revision) == null, "slot above max rejected");
        Check(PlayerItemPoofWire.Build(0, one, 1, 1, Revision) == null, "slice past end rejected");
        Check(PlayerItemPoofWire.Build(0, null, 0, 1, Revision) == null, "null records rejected");

        Check(PlayerItemPoofWire.Build(0, new[] { Row(0, 1, "poofVfx", 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "zero item id rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 0, "poofVfx", 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "zero event seq rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, "", 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "empty field name rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, "poof Vfx", 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "space in field name rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, "1poof", 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "field name starting with digit rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, "poof-vfx", 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "hyphen in field name rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, new string('a', 25), 0f, 0f, 0f) }, 0, 1, Revision) == null,
            "overlong field name rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, "poofVfx", float.NaN, 0f, 0f) }, 0, 1, Revision) == null,
            "NaN x rejected");
        Check(PlayerItemPoofWire.Build(0, new[] { Row(436, 1, "poofVfx", 0f, float.PositiveInfinity, 0f) }, 0, 1, Revision) == null,
            "infinity y rejected");

        Check(!PlayerItemPoofWire.Validate(packet, (byte)(Revision + 1)), "wrong revision rejected");
        byte[] shortPacket = new byte[packet.Length - 1];
        Array.Copy(packet, shortPacket, shortPacket.Length);
        Check(!PlayerItemPoofWire.Validate(shortPacket, Revision), "truncated packet rejected");
        byte[] longPacket = new byte[packet.Length + 48];
        Array.Copy(packet, longPacket, packet.Length);
        Check(!PlayerItemPoofWire.Validate(longPacket, Revision), "trailing bytes rejected");
        byte[] badMagic = (byte[])packet.Clone();
        badMagic[0] ^= 0xFF;
        Check(!PlayerItemPoofWire.Validate(badMagic, Revision), "wrong magic rejected");
        byte[] badOpcode = (byte[])packet.Clone();
        badOpcode[4] = 0xD9;
        Check(!PlayerItemPoofWire.Validate(badOpcode, Revision), "wrong opcode rejected");
        byte[] badSlot = (byte[])packet.Clone();
        badSlot[6] = 4;
        Check(!PlayerItemPoofWire.Validate(badSlot, Revision), "slot above max rejected in packet");
        byte[] zeroCount = (byte[])packet.Clone();
        zeroCount[5] = 0;
        Check(!PlayerItemPoofWire.Validate(zeroCount, Revision), "zero count rejected in packet");
        // 保留位必须为 0；字段名尾部必须 NUL。
        byte[] badReserved = (byte[])packet.Clone();
        badReserved[8 + 9] = 1;
        Check(!PlayerItemPoofWire.Validate(badReserved, Revision), "reserved byte rejected");
        byte[] badTail = (byte[])packet.Clone();
        badTail[8 + 24 + 12] = (byte)'x';
        Check(!PlayerItemPoofWire.Validate(badTail, Revision), "non-NUL field tail rejected");

        // 24 字节满长字段名可往返（边界值）。
        string full = new string('a', 24);
        byte[] fullPacket = PlayerItemPoofWire.Build(0, new[] { Row(1, 1, full, 0f, 0f, 0f) }, 0, 1, Revision);
        PlayerItemPoofWire.Record[] fullBack;
        Check(PlayerItemPoofWire.TryRead(fullPacket, Revision, out ownerSlot, out fullBack), "24-byte name validates");
        Check(fullBack[0].field == full, "24-byte name round trip");

        Console.WriteLine("PASS " + checks + " checks");
        return 0;
    }
}
