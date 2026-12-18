using System;
using EtgMultiplayer;

// #642 离线：0xDA 可踢物 Interact 音效包的布局、边界与往返
// （真源 src/EtgMultiplayerKickableKickAudioWire.cs）。
public static class KickableKickAudioWireTests
{
    private const byte Revision = 154;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static KickableKickAudioWire.Record Row(uint kickId, uint seq, byte requester)
    {
        KickableKickAudioWire.Record record;
        record.kickId = kickId;
        record.eventSeq = seq;
        record.requesterSlot = requester;
        return record;
    }

    public static int Main()
    {
        Check(KickableKickAudioWire.Message == 0xDA, "message id");
        Check(KickableKickAudioWire.HeaderSize == 8, "header size");
        Check(KickableKickAudioWire.RecordSize == 16, "record size");
        Check(KickableKickAudioWire.MaxOwnerSlot == 3, "owner slot cap");
        Check(KickableKickAudioWire.EventName == "Play_OBJ_table_flip_01", "native event name");
        Check(KickableKickAudioWire.MaxRecords ==
            (WireProtocol.MaxInnerPayload - KickableKickAudioWire.HeaderSize) / KickableKickAudioWire.RecordSize,
            "max records derives from the datagram budget");
        Check(KickableKickAudioWire.MaxRecords >= 60, "max records covers a batch");

        KickableKickAudioWire.Record[] one = new KickableKickAudioWire.Record[] { Row(41, 7, 2) };
        byte[] packet = KickableKickAudioWire.Build(0, one, 0, 1, Revision);
        Check(packet != null && packet.Length == 8 + 16, "one record packet length");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "magic");
        Check(packet[4] == 0xDA, "opcode byte");
        Check(packet[5] == 1, "count");
        Check(packet[6] == 0, "owner slot");
        Check(packet[7] == Revision, "revision");

        byte ownerSlot;
        KickableKickAudioWire.Record[] back;
        Check(KickableKickAudioWire.TryRead(packet, Revision, out ownerSlot, out back), "read back");
        Check(ownerSlot == 0 && back.Length == 1, "header round trip");
        Check(back[0].kickId == 41, "kick id round trip");
        Check(back[0].eventSeq == 7, "event seq round trip");
        Check(back[0].requesterSlot == 2, "requester slot round trip");

        // 主机自己踢（requester 0）与远端请求（1/2/3）都要能过。
        for (byte requester = 0; requester <= 3; requester++)
        {
            byte[] p = KickableKickAudioWire.Build(0, new[] { Row(1, (uint)(requester + 1), requester) }, 0, 1, Revision);
            KickableKickAudioWire.Record[] r;
            Check(KickableKickAudioWire.TryRead(p, Revision, out ownerSlot, out r), "requester " + requester + " validates");
            Check(r[0].requesterSlot == requester, "requester " + requester + " round trip");
        }

        // 多记录 + 切片。
        KickableKickAudioWire.Record[] many = new KickableKickAudioWire.Record[]
            { Row(1, 1, 0), Row(2, 2, 3), Row(3, 3, 1) };
        byte[] sliced = KickableKickAudioWire.Build(0, many, 1, 2, Revision);
        Check(sliced != null && sliced.Length == 8 + 2 * 16, "sliced packet length");
        KickableKickAudioWire.Record[] slicedBack;
        Check(KickableKickAudioWire.TryRead(sliced, Revision, out ownerSlot, out slicedBack), "sliced validates");
        Check(slicedBack.Length == 2 && slicedBack[0].kickId == 2 && slicedBack[1].kickId == 3, "sliced order");

        // ---- 负控 ----
        Check(KickableKickAudioWire.Build(0, one, 0, 0, Revision) == null, "zero count rejected");
        Check(KickableKickAudioWire.Build(4, one, 0, 1, Revision) == null, "owner slot above max rejected");
        Check(KickableKickAudioWire.Build(0, one, 1, 1, Revision) == null, "slice past end rejected");
        Check(KickableKickAudioWire.Build(0, null, 0, 1, Revision) == null, "null records rejected");

        Check(KickableKickAudioWire.Build(0, new[] { Row(0, 1, 0) }, 0, 1, Revision) == null, "zero kick id rejected");
        Check(KickableKickAudioWire.Build(0, new[] { Row(1, 0, 0) }, 0, 1, Revision) == null, "zero event seq rejected");
        Check(KickableKickAudioWire.Build(0, new[] { Row(1, 1, 4) }, 0, 1, Revision) == null,
            "requester slot above max rejected");

        Check(!KickableKickAudioWire.Validate(packet, (byte)(Revision + 1)), "wrong revision rejected");
        byte[] shortPacket = new byte[packet.Length - 1];
        Array.Copy(packet, shortPacket, shortPacket.Length);
        Check(!KickableKickAudioWire.Validate(shortPacket, Revision), "truncated packet rejected");
        byte[] longPacket = new byte[packet.Length + 16];
        Array.Copy(packet, longPacket, packet.Length);
        Check(!KickableKickAudioWire.Validate(longPacket, Revision), "trailing bytes rejected");
        byte[] badMagic = (byte[])packet.Clone();
        badMagic[0] ^= 0xFF;
        Check(!KickableKickAudioWire.Validate(badMagic, Revision), "wrong magic rejected");
        byte[] badOpcode = (byte[])packet.Clone();
        badOpcode[4] = 0xD9;   // #572 占用的号，本通道必须拒绝
        Check(!KickableKickAudioWire.Validate(badOpcode, Revision), "foreign opcode 0xD9 rejected");
        byte[] badSlot = (byte[])packet.Clone();
        badSlot[6] = 4;
        Check(!KickableKickAudioWire.Validate(badSlot, Revision), "owner slot above max rejected in packet");
        byte[] zeroCount = (byte[])packet.Clone();
        zeroCount[5] = 0;
        Check(!KickableKickAudioWire.Validate(zeroCount, Revision), "zero count rejected in packet");
        byte[] badReserved = (byte[])packet.Clone();
        badReserved[8 + 9] = 1;
        Check(!KickableKickAudioWire.Validate(badReserved, Revision), "reserved byte rejected");
        byte[] badRequester = (byte[])packet.Clone();
        badRequester[8 + 8] = 4;
        Check(!KickableKickAudioWire.Validate(badRequester, Revision), "requester slot above max rejected in packet");

        Console.WriteLine("PASS " + checks + " checks");
        return 0;
    }
}
