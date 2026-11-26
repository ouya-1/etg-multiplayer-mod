// #77 离线门（不启动游戏、不编译产品）：0xCE 侍从一次性事件的线上契约 + 0xC3 尾追加 part 2 的
// 布局/白名单/键冲突负控。真机结论一律不在这里判（见 tests/analyze_bulletking_receipts.py）。
using System;
using EtgMultiplayer;

public static class BulletKingPresentationTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static byte[] ToadiePacket(byte kind, byte flags, short dx, short dy, uint seq)
    {
        byte[] data = new byte[BulletKingToadieWire.HeaderSize + BulletKingToadieWire.RecordSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), data, 4);
        data[4] = BulletKingToadieWire.Message;
        data[BulletKingToadieWire.ReservedOffset] = 0;
        data[BulletKingToadieWire.CountOffset] = 1;
        data[BulletKingToadieWire.RevisionOffset] = WireProtocol.Revision;
        int at = BulletKingToadieWire.HeaderSize;
        Array.Copy(BitConverter.GetBytes((ushort)42), 0, data, at + BulletKingToadieWire.IdOffset, 2);
        data[at + BulletKingToadieWire.KindOffset] = kind;
        data[at + BulletKingToadieWire.FlagsOffset] = flags;
        Array.Copy(BitConverter.GetBytes(dx), 0, data, at + BulletKingToadieWire.DirectionXOffset, 2);
        Array.Copy(BitConverter.GetBytes(dy), 0, data, at + BulletKingToadieWire.DirectionYOffset, 2);
        Array.Copy(BitConverter.GetBytes(seq), 0, data, at + BulletKingToadieWire.SequenceOffset, 4);
        return data;
    }

    private static byte[] SubPartPacket(byte part, byte flags, uint seq)
    {
        byte[] data = new byte[EnemySubPartsWire.HeaderSize + EnemySubPartsWire.RecordSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), data, 4);
        data[4] = EnemySubPartsWire.Message;
        data[EnemySubPartsWire.ReservedOffset] = 0;
        data[EnemySubPartsWire.CountOffset] = 1;
        data[EnemySubPartsWire.RevisionOffset] = WireProtocol.Revision;
        int at = EnemySubPartsWire.HeaderSize;
        Array.Copy(BitConverter.GetBytes((ushort)5), 0, data, at + EnemySubPartsWire.IdOffset, 2);
        data[at + EnemySubPartsWire.PartOffset] = part;
        data[at + EnemySubPartsWire.FlagsOffset] = flags;
        Array.Copy(BitConverter.GetBytes(EnemySubPartsWire.Key("scepter_idle")), 0, data,
            at + EnemySubPartsWire.ClipKeyOffset, 4);
        Array.Copy(BitConverter.GetBytes((ushort)3), 0, data, at + EnemySubPartsWire.FrameOffset, 2);
        Array.Copy(BitConverter.GetBytes((ushort)7), 0, data, at + EnemySubPartsWire.SpriteIdOffset, 2);
        Array.Copy(BitConverter.GetBytes((short)-32), 0, data, at + EnemySubPartsWire.PosXOffset, 2);
        Array.Copy(BitConverter.GetBytes((short)48), 0, data, at + EnemySubPartsWire.PosYOffset, 2);
        Array.Copy(BitConverter.GetBytes((short)9000), 0, data, at + EnemySubPartsWire.AngleOffset, 2);
        Array.Copy(BitConverter.GetBytes((ushort)1000), 0, data, at + EnemySubPartsWire.ScaleXOffset, 2);
        Array.Copy(BitConverter.GetBytes((ushort)1000), 0, data, at + EnemySubPartsWire.ScaleYOffset, 2);
        Array.Copy(BitConverter.GetBytes(seq), 0, data, at + EnemySubPartsWire.SeqOffset, 4);
        return data;
    }

    private static void ToadieWireChecks()
    {
        Check(BulletKingToadieWire.Message == 0xCE, "0xCE opcode");
        Check(BulletKingToadieWire.HeaderSize == 8, "header 8");
        Check(BulletKingToadieWire.RecordSize == 12, "record 12");
        Check(BulletKingToadieWire.MaxRecords == (WireProtocol.MaxInnerPayload - 8) / 12, "MaxRecords from budget");
        Check(8 + 12 * BulletKingToadieWire.MaxRecords <= WireProtocol.MaxInnerPayload, "MaxRecords fits inner payload");
        Check(BulletKingToadieWire.HeaderSize + 12 * BulletKingToadieWire.MaxRecordsPerPacket
            + WireProtocol.EnvelopeSize <= WireProtocol.DatagramBudget, "sender batch fits MTU");
        Check(BulletKingToadieWire.MaxRecordsPerPacket < BulletKingToadieWire.MaxRecords, "sender batch is a hard sub-limit");
        Check(BulletKingToadieWire.ResendCount >= 2, "resend count");
        Check(BulletKingToadieWire.ResendInterval > 0f && BulletKingToadieWire.ResendInterval <= 0.2f, "resend window");
        Check(BulletKingToadieWire.IsRegisteredGuid(BulletKingToadieWire.ToadieGuid), "toadie guid registered");
        Check(BulletKingToadieWire.IsRegisteredGuid(BulletKingToadieWire.AngryToadieGuid), "angry toadie guid registered");
        Check(!BulletKingToadieWire.IsRegisteredGuid("475c20c1fd474dfbad54954e7cba29c1"), "tarnisher is not a toadie");
        Check(!BulletKingToadieWire.IsRegisteredGuid("") && !BulletKingToadieWire.IsRegisteredGuid(null), "empty guid");

        // 编解码往返：字段逐项相等（含方向量化）。
        BulletKingToadieWire.Batch batch = new BulletKingToadieWire.Batch();
        batch.Records = new BulletKingToadieWire.Record[2];
        batch.Records[0] = new BulletKingToadieWire.Record { Id = 0, Kind = BulletKingToadieWire.ScepterDrop, Sequence = 3 };
        batch.Records[1] = new BulletKingToadieWire.Record
        {
            Id = 9, Kind = BulletKingToadieWire.HatLoss, Flags = BulletKingToadieWire.FlagHasDirection,
            DirectionX = 600, DirectionY = -800, Sequence = 11
        };
        Check(BulletKingToadieWire.Valid(batch), "valid batch");
        byte[] packet = BulletKingToadieWire.Encode(batch, WireProtocol.Revision);
        Check(packet != null && packet.Length == 8 + 2 * 12, "encoded length");
        Check(EnemySubPartsWire.Message != BulletKingToadieWire.Message, "0xCE distinct from 0xC3");
        BulletKingToadieWire.Batch back;
        Check(BulletKingToadieWire.TryRead(packet, WireProtocol.Revision, out back), "roundtrip accepted");
        Check(back.Records.Length == 2, "roundtrip count");
        Check(back.Records[0].Id == 0 && back.Records[0].Kind == BulletKingToadieWire.ScepterDrop
            && back.Records[0].Sequence == 3 && back.Records[0].DirectionX == 0 && back.Records[0].DirectionY == 0,
            "roundtrip valid ID zero scepter drop");
        Check(back.Records[1].Id == 9 && back.Records[1].DirectionX == 600 && back.Records[1].DirectionY == -800
            && back.Records[1].Sequence == 11 && BulletKingToadieWire.HasDirection(back.Records[1].Flags),
            "roundtrip hat loss");

        // 截断/超长/坏头一律整包拒绝，绝不半解码。
        byte[] shortPacket = new byte[packet.Length - 1];
        Array.Copy(packet, shortPacket, shortPacket.Length);
        Check(!BulletKingToadieWire.Valid(shortPacket, WireProtocol.Revision), "truncated packet rejected");
        byte[] longPacket = new byte[packet.Length + 12];
        Array.Copy(packet, longPacket, packet.Length);
        Check(!BulletKingToadieWire.Valid(longPacket, WireProtocol.Revision), "trailing bytes rejected");
        Check(!BulletKingToadieWire.Valid(null, WireProtocol.Revision), "null packet");
        Check(!BulletKingToadieWire.Valid(new byte[8], WireProtocol.Revision), "empty-count packet");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.ScepterDrop, 0, 0, 0, 0),
            WireProtocol.Revision), "zero sequence rejected");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(0, 0, 0, 0, 1), WireProtocol.Revision), "kind 0 rejected");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(3, 0, 0, 0, 1), WireProtocol.Revision), "kind 3 rejected");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.ScepterDrop, 2, 0, 0, 1),
            WireProtocol.Revision), "unknown flags rejected");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.ScepterDrop, 0, 10, 0, 1),
            WireProtocol.Revision), "scepter drop with direction rejected");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.ScepterDrop,
            BulletKingToadieWire.FlagHasDirection, 0, 0, 1), WireProtocol.Revision),
            "scepter drop with direction flag rejected");
        Check(BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.HatLoss, 0, 0, 0, 1),
            WireProtocol.Revision), "hat loss without direction allowed");
        Check(BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.HatLoss,
            BulletKingToadieWire.FlagHasDirection, 1000, -1000, 1), WireProtocol.Revision),
            "hat loss with direction allowed");
        Check(!BulletKingToadieWire.Valid(ToadiePacket(BulletKingToadieWire.HatLoss,
            BulletKingToadieWire.FlagHasDirection, 1001, 0, 1), WireProtocol.Revision),
            "direction above +1000 rejected");
        byte[] wrongOpcode = ToadiePacket(BulletKingToadieWire.HatLoss, 0, 0, 0, 1);
        wrongOpcode[4] = EnemySubPartsWire.Message;
        Check(!BulletKingToadieWire.Valid(wrongOpcode, WireProtocol.Revision), "opcode mismatch rejected");
        byte[] wrongRevision = ToadiePacket(BulletKingToadieWire.HatLoss, 0, 0, 0, 1);
        wrongRevision[BulletKingToadieWire.RevisionOffset] = unchecked((byte)(WireProtocol.Revision + 1));
        Check(!BulletKingToadieWire.Valid(wrongRevision, WireProtocol.Revision), "revision mismatch rejected");
        byte[] reservedSet = ToadiePacket(BulletKingToadieWire.HatLoss, 0, 0, 0, 1);
        reservedSet[BulletKingToadieWire.ReservedOffset] = 1;
        Check(!BulletKingToadieWire.Valid(reservedSet, WireProtocol.Revision), "reserved byte must be zero");

        // 方向量化：±1000 夹取、NaN/Inf 归零。
        Check(BulletKingToadieWire.QuantizeDirection(1f) == 1000, "direction +1");
        Check(BulletKingToadieWire.QuantizeDirection(-1f) == -1000, "direction -1");
        Check(BulletKingToadieWire.QuantizeDirection(0.6f) == 600, "direction 0.6");
        Check(BulletKingToadieWire.QuantizeDirection(5f) == 1000, "direction clamp high");
        Check(BulletKingToadieWire.QuantizeDirection(-5f) == -1000, "direction clamp low");
        Check(BulletKingToadieWire.QuantizeDirection(float.NaN) == 0, "direction NaN");
        Check(BulletKingToadieWire.QuantizeDirection(float.PositiveInfinity) == 0, "direction infinity");

        // 单包记录上限：超过 MaxRecords 直接组不出包。
        BulletKingToadieWire.Batch tooMany = new BulletKingToadieWire.Batch();
        tooMany.Records = new BulletKingToadieWire.Record[BulletKingToadieWire.MaxRecords + 1];
        for (int i = 0; i < tooMany.Records.Length; i++)
            tooMany.Records[i] = new BulletKingToadieWire.Record { Id = 1, Kind = BulletKingToadieWire.HatLoss, Sequence = 1 };
        Check(!BulletKingToadieWire.Valid(tooMany), "over-limit batch rejected");
        Check(BulletKingToadieWire.Encode(tooMany, WireProtocol.Revision) == null, "over-limit encode returns null");
    }

    private static void SubPartPartTwoChecks()
    {
        Check(EnemySubPartsWire.PartVfx == 0 && EnemySubPartsWire.PartShadow == 1, "existing part indices unchanged");
        Check(EnemySubPartsWire.PartToadieScepter == 2, "part 2 appended");
        Check(EnemySubPartsWire.RecordSize == 30, "shared C3 record includes vfx clock");
        Check(EnemySubPartsWire.MaxRecords == 38, "38 C3 records fit the datagram");
        string path;
        Check(EnemySubPartsWire.TryGetPartPath(EnemySubPartsWire.PartVfx, out path) && path == "vfx", "part 0 path");
        Check(EnemySubPartsWire.TryGetPartPath(EnemySubPartsWire.PartShadow, out path) && path == "shadow", "part 1 path");
        Check(EnemySubPartsWire.TryGetPartPath(EnemySubPartsWire.PartToadieScepter, out path)
            && path == EnemySubPartsWire.ToadieScepterPath, "part 2 path");
        Check(!EnemySubPartsWire.TryGetPartPath(3, out path), "part 3 has no path");
        Check(EnemySubPartsWire.IsToadieGuid(EnemySubPartsWire.ToadieGuid), "toadie guid via IsToadieGuid");
        Check(EnemySubPartsWire.IsToadieGuid(EnemySubPartsWire.AngryToadieGuid), "angry toadie guid via IsToadieGuid");
        Check(!EnemySubPartsWire.IsToadieGuid(EnemySubPartsWire.TarnisherGuid), "tarnisher is not a toadie guid");
        Check(EnemySubPartsWire.IsRegisteredGuid(EnemySubPartsWire.TarnisherGuid), "tarnisher stays registered");
        Check(!EnemySubPartsWire.IsRegisteredGuid(EnemySubPartsWire.ToadieGuid),
            "toadie must NOT enter the generic vfx/shadow binding path");

        byte flags = (byte)(EnemySubPartsWire.FlagClipPresent | EnemySubPartsWire.FlagSpritePresent
            | EnemySubPartsWire.FlagVisible);
        byte[] part2 = SubPartPacket(EnemySubPartsWire.PartToadieScepter, flags, 9);
        Check(EnemySubPartsWire.Validate(part2, WireProtocol.Revision), "part 2 packet valid");
        EnemySubPartsWire.Record record = new EnemySubPartsWire.Record();
        Check(EnemySubPartsWire.ReadRecord(part2, 0, record), "part 2 record readable");
        Check(record.part == EnemySubPartsWire.PartToadieScepter && record.id == 5, "part 2 record identity");
        Check(record.clipKey == EnemySubPartsWire.Key("scepter_idle"), "part 2 clip key");
        Check(record.frame == 3 && record.spriteId == 7 && record.seq == 9, "part 2 payload fields");
        Check(record.x == -32 && record.y == 48 && record.angle == 9000, "part 2 local transform fields");
        Check(record.scaleX == 1000 && record.scaleY == 1000, "part 2 scale fields");

        Check(!EnemySubPartsWire.Validate(SubPartPacket(3, flags, 9), WireProtocol.Revision),
            "unknown part rejected");
        Check(!EnemySubPartsWire.ReadRecord(SubPartPacket(3, flags, 9), 0, record),
            "unknown part record rejected");
        Check(!EnemySubPartsWire.Validate(SubPartPacket(EnemySubPartsWire.PartToadieScepter,
            (byte)(flags | 0x40), 9), WireProtocol.Revision), "part 2 unknown flags rejected");
        // 0xC3 的 seq=0 由接收端判（既有 #203 语义），线上只需结构合法。

        // 键冲突负控：既有的 (id<<1)|part 打包只留了 1 位给 part，part=2 会直接吃掉 id 的最低位：
        //   奇数 id：((id<<1)|2) == ((id<<1)|0)  ⇒ 与自己的 part 0 撞键；
        //   偶数 id：((id<<1)|2) == (((id+1)<<1)|0) ⇒ 与下一具敌人的 part 0 撞键。
        // 这正是 part 2 必须走独立表的原因（见 EtgMultiplayerEnemySubParts.cs 的三张表）。
        long oddIdPart0 = ((long)5 << 1) | 0;
        long oddIdPart2 = ((long)5 << 1) | 2;
        Check(oddIdPart2 == oddIdPart0, "part 2 aliases part 0 of the same (odd) id in the 1-bit packing");
        long evenIdPart2 = ((long)6 << 1) | 2;
        Check(evenIdPart2 == (((long)7 << 1) | 0), "part 2 aliases the next id's part 0 in the 1-bit packing");
        long wideId5Part2 = ((long)5 << 2) | 2;
        long wideId6Part0 = ((long)6 << 2) | 0;
        Check(wideId5Part2 != wideId6Part0, "a 2-bit part packing would be collision free (not used, kept as proof)");
    }

    public static int Main()
    {
        ToadieWireChecks();
        SubPartPartTwoChecks();
        Console.WriteLine("PASS bulletking presentation offline: " + checks + " checks");
        EtgMultiplayerPlugin.CheckBulletKingZeroIdReplay();
        return EtgMultiplayerPlugin.CheckBulletKingCaptureAndRetirement();
    }
}
