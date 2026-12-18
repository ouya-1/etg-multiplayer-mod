using System;
using EtgMultiplayer;

// #371 离线：0xD4 形态状态包的布局、白名单与状态名（真源 src/EtgMultiplayerEnemyFormWire.cs）。
public static class EnemyFormWireTests
{
    private const byte Revision = 147;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static EnemyFormWire.Record Row(ushort id, byte adapter, byte state, byte flags, byte seq)
    {
        EnemyFormWire.Record record = new EnemyFormWire.Record();
        record.id = id;
        record.adapter = adapter;
        record.state = state;
        record.flags = flags;
        record.seq = seq;
        return record;
    }

    public static int Main()
    {
        Check(EnemyFormWire.HeaderSize == 8, "header size");
        Check(EnemyFormWire.RecordSize == 8, "record size");
        Check(EnemyFormWire.MaxRecords ==
            (WireProtocol.MaxInnerPayload - EnemyFormWire.HeaderSize) / EnemyFormWire.RecordSize,
            "max records derives from the datagram budget");
        Check(EnemyFormWire.MaxRecords >= 100, "max records covers a large floor");

        EnemyFormWire.Record[] one = new EnemyFormWire.Record[]
            { Row(0xBEEF, EnemyFormWire.AdapterBloodbulon,
                  (byte)2, (byte)(EnemyFormWire.FlagTransitioning | EnemyFormWire.FlagHidden), (byte)200) };
        byte[] packet = EnemyFormWire.Build(Revision, one, 0, 1);
        Check(packet != null && packet.Length == EnemyFormWire.HeaderSize + EnemyFormWire.RecordSize,
            "one record packet length");
        Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic, "magic");
        Check(packet[4] == 0xD4, "message id");
        Check(packet[5] == 1, "count");
        Check(packet[6] == Revision, "revision");
        Check(packet[7] == 0, "header reserved byte is zero");
        Check(EnemyFormWire.Valid(packet, Revision), "own packet validates");

        EnemyFormWire.Record back;
        Check(EnemyFormWire.TryRead(packet, 0, out back), "read back");
        Check(back.id == 0xBEEF, "id round trip");
        Check(back.adapter == EnemyFormWire.AdapterBloodbulon, "adapter round trip");
        Check(back.state == 2, "state round trip");
        Check((back.flags & EnemyFormWire.FlagTransitioning) != 0, "flags round trip");
        Check(back.seq == 200, "seq round trip");

        // 多个记录与切片。
        EnemyFormWire.Record[] many = new EnemyFormWire.Record[]
        {
            Row(1, EnemyFormWire.AdapterTBulon, 0, 0, 1),
            Row(2, EnemyFormWire.AdapterShelleton, 1, EnemyFormWire.FlagTransitioning, 2),
            Row(3, EnemyFormWire.AdapterTransform, 3, EnemyFormWire.FlagNoCollision, 3),
        };
        byte[] slice = EnemyFormWire.Build(Revision, many, 1, 2);
        Check(slice != null && slice[5] == 2, "slice count");
        EnemyFormWire.Record second;
        Check(EnemyFormWire.TryRead(slice, 0, out second) && second.id == 2, "slice first id");
        EnemyFormWire.Record third;
        Check(EnemyFormWire.TryRead(slice, 1, out third) && third.id == 3, "slice second id");
        Check(!EnemyFormWire.TryRead(slice, 2, out third), "index past count refused");
        Check(!EnemyFormWire.TryRead(slice, -1, out third), "negative index refused");

        // 严格形状：长度、count、revision、保留字节、adapter/flags/seq 任一违反整包拒绝。
        Check(!EnemyFormWire.Valid(null, Revision), "null refused");
        Check(!EnemyFormWire.Valid(new byte[EnemyFormWire.HeaderSize - 1], Revision), "short header refused");
        byte[] truncated = new byte[packet.Length - 1];
        Array.Copy(packet, truncated, truncated.Length);
        Check(!EnemyFormWire.Valid(truncated, Revision), "truncated body refused");
        byte[] padded = new byte[packet.Length + 1];
        Array.Copy(packet, padded, packet.Length);
        Check(!EnemyFormWire.Valid(padded, Revision), "padded body refused");
        byte[] oldRevision = (byte[])packet.Clone();
        oldRevision[6] = 146;
        Check(!EnemyFormWire.Valid(oldRevision, Revision), "previous revision refused");
        byte[] reserved = (byte[])packet.Clone();
        reserved[7] = 1;
        Check(!EnemyFormWire.Valid(reserved, Revision), "header reserved refused");
        byte[] zeroCount = (byte[])packet.Clone();
        zeroCount[5] = 0;
        Check(!EnemyFormWire.Valid(zeroCount, Revision), "count zero refused");
        byte[] badAdapter = (byte[])packet.Clone();
        badAdapter[EnemyFormWire.HeaderSize + 2] = 9;
        Check(!EnemyFormWire.Valid(badAdapter, Revision), "unknown adapter refused");
        byte[] reservedAdapter = (byte[])packet.Clone();
        reservedAdapter[EnemyFormWire.HeaderSize + 2] = EnemyFormWire.AdapterNone;
        Check(!EnemyFormWire.Valid(reservedAdapter, Revision), "reserved adapter 0 refused");
        byte[] badFlags = (byte[])packet.Clone();
        badFlags[EnemyFormWire.HeaderSize + 4] = 0x80;
        Check(!EnemyFormWire.Valid(badFlags, Revision), "unknown flag bit refused");
        byte[] zeroSeq = (byte[])packet.Clone();
        zeroSeq[EnemyFormWire.HeaderSize + 5] = 0;
        Check(!EnemyFormWire.Valid(zeroSeq, Revision), "zero seq refused");
        byte[] recordReserved = (byte[])packet.Clone();
        recordReserved[EnemyFormWire.HeaderSize + 6] = 1;
        Check(!EnemyFormWire.Valid(recordReserved, Revision), "non-Displacer shadow byte refused");
        byte[] recordReservedByte = (byte[])packet.Clone();
        recordReservedByte[EnemyFormWire.HeaderSize + 7] = 1;
        Check(!EnemyFormWire.Valid(recordReservedByte, Revision), "record reserved byte refused");
        byte[] wrongMagic = (byte[])packet.Clone();
        wrongMagic[0] = 0;
        Check(!EnemyFormWire.Valid(wrongMagic, Revision), "wrong magic refused");

        // 构造侧拒绝。
        Check(EnemyFormWire.Build(Revision, null, 0, 1) == null, "null records refused");
        Check(EnemyFormWire.Build(Revision, one, 0, 0) == null, "zero count refused");
        Check(EnemyFormWire.Build(Revision, one, 1, 1) == null, "start past end refused");
        Check(EnemyFormWire.Build(Revision, one, 0, 2) == null, "count past end refused");
        Check(EnemyFormWire.Build(Revision, new EnemyFormWire.Record[] { Row(1, 9, 0, 0, 1) }, 0, 1) == null,
            "unknown adapter refused on build");
        Check(EnemyFormWire.Build(Revision, new EnemyFormWire.Record[] { Row(1, EnemyFormWire.AdapterNone, 0, 0, 1) }, 0, 1)
            == null, "reserved adapter refused on build");
        Check(EnemyFormWire.Build(Revision, new EnemyFormWire.Record[] { Row(1, EnemyFormWire.AdapterTBulon, 0, 0x80, 1) }, 0, 1)
            == null, "unknown flags refused on build");
        Check(EnemyFormWire.Build(Revision, new EnemyFormWire.Record[] { Row(1, EnemyFormWire.AdapterTBulon, 0, 0, 0) }, 0, 1)
            == null, "zero seq refused on build");
        EnemyFormWire.Record[] full = new EnemyFormWire.Record[EnemyFormWire.MaxRecords];
        for (int i = 0; i < full.Length; i++)
            full[i] = Row((ushort)(i + 1), EnemyFormWire.AdapterShelleton, 1, 0, (byte)(i % 255 + 1));
        byte[] fullPacket = EnemyFormWire.Build(Revision, full, 0, full.Length);
        Check(fullPacket != null && EnemyFormWire.Valid(fullPacket, Revision), "capacity packet validates");
        Check(fullPacket.Length <= WireProtocol.MaxInnerPayload, "capacity packet fits the payload budget");
        Check(EnemyFormWire.Build(Revision, full, 0, full.Length + 1) == null, "over capacity refused");

        // 适配器与状态白名单：每个已知适配器只接受自己声明的范围，编号之间不重叠。
        Check(EnemyFormWire.AdapterKnown(EnemyFormWire.AdapterBloodbulon), "bloodbulon known");
        Check(EnemyFormWire.AdapterKnown(EnemyFormWire.AdapterKeybullet), "keybullet known");
        Check(!EnemyFormWire.AdapterKnown(EnemyFormWire.AdapterNone), "adapter none not known");
        Check(!EnemyFormWire.AdapterKnown(9), "adapter 9 not known");
        Check(EnemyFormWire.AdapterKnown(EnemyFormWire.AdapterWizardSpin), "WizardSpin adapter known");
        Check(EnemyFormWire.AdapterKnown(EnemyFormWire.AdapterDisplacer), "Displacer adapter known");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterBloodbulon, 2), "bloodbulon large known");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterBloodbulon, 3), "bloodbulon state 3 refused");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterShelleton, 1), "shelleton regen known");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterShelleton, 2), "shelleton state 2 refused");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterGripMaster, 1), "gripmaster enemy known");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterGripMaster, 2), "gripmaster state 2 refused");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterTransform, 3), "transform out known");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterTransform, 4), "transform state 4 refused");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterKeybullet, 3), "keybullet disappearing known");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterKeybullet, 4), "keybullet state 4 refused");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterDisplacer, 102), "Displacer fade known");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterWizardSpin, 0), "WizardSpin None known");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterWizardSpin, 1), "WizardSpin Spawn known");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterWizardSpin, 2), "WizardSpin Prefire known");
        Check(EnemyFormWire.StateKnown(EnemyFormWire.AdapterWizardSpin, 3), "WizardSpin Fire known");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterWizardSpin, 4), "WizardSpin state 4 refused");
        Check(!EnemyFormWire.StateKnown(EnemyFormWire.AdapterNone, 0), "adapter none accepts nothing");

        // 状态名：与反编译枚举逐字一致（日志与回执按它核对）。
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterBloodbulon, 0) == "Small", "bloodbulon small name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterBloodbulon, 2) == "Large", "bloodbulon large name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterTBulon, 1) == "Transforming", "tbulon transforming name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterTBulon, 2) == "Enraged", "tbulon enraged name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterShelleton, 1) == "SkullRegeneration", "shelleton regen name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterTransform, 3) == "OutTrans", "transform out name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterKeybullet, 3) == "Disappearing", "keybullet disappear name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterDisplacer, 102) == "Fade(102/255)", "Displacer fade name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterGripMaster, 1) == "Enemy", "gripmaster enemy name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterNone, 0) == "none", "unknown adapter has no state name");
        Check(EnemyFormWire.AdapterName(EnemyFormWire.AdapterBloodbulon) == "bloodbulon", "adapter name");
        Check(EnemyFormWire.AdapterName(EnemyFormWire.AdapterNone) == "none", "no adapter has no name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterWizardSpin, 0) == "None", "WizardSpin None name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterWizardSpin, 1) == "Spawn", "WizardSpin Spawn name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterWizardSpin, 2) == "Prefire", "WizardSpin Prefire name");
        Check(EnemyFormWire.StateName(EnemyFormWire.AdapterWizardSpin, 3) == "Fire", "WizardSpin Fire name");
        Check(EnemyFormWire.AdapterName(EnemyFormWire.AdapterWizardSpin) == "wizard-spin", "WizardSpin adapter name");

        // 掩码语义：三个已知标志都被允许，其余位一律不允许。
        Check((EnemyFormWire.FlagTransitioning & ~EnemyFormWire.FlagMask) == 0, "transitioning allowed");
        Check((EnemyFormWire.FlagHidden & ~EnemyFormWire.FlagMask) == 0, "hidden allowed");
        Check((EnemyFormWire.FlagNoCollision & ~EnemyFormWire.FlagMask) == 0, "no-collision allowed");
        byte hitboxes = EnemyFormWire.FlagShelletonHitboxes;
        foreach (byte enabled in new byte[] { 0, EnemyFormWire.FlagShelletonBody, EnemyFormWire.FlagShelletonSkull,
            EnemyFormWire.FlagShelletonBody | EnemyFormWire.FlagShelletonSkull })
        {
            byte flags = (byte)(hitboxes | enabled | EnemyFormWire.FlagNoCollision);
            byte[] shape = EnemyFormWire.Build(Revision, new[] { Row(7, EnemyFormWire.AdapterShelleton, 1, flags, 1) }, 0, 1);
            Check(EnemyFormWire.Valid(shape, Revision) && EnemyFormWire.TryRead(shape, 0, out back) && back.flags == flags,
                "Shelleton sampled hitboxes independent of root collision: " + enabled);
        }
        byte[] invalidShape = (byte[])slice.Clone();
        invalidShape[EnemyFormWire.HeaderSize + 4] = EnemyFormWire.FlagShelletonSkull;
        Check(!EnemyFormWire.Valid(invalidShape, Revision) && !EnemyFormWire.TryRead(invalidShape, 0, out back),
            "Shelleton enable bits without a hitbox sample are not legacy records");
        Check(EnemyFormWire.Build(Revision, new[] { Row(7, EnemyFormWire.AdapterTransform, 1, hitboxes, 1) }, 0, 1) == null,
            "ordinary adapters do not accept Shelleton flags");
        EnemyFormWire.Record charmedWizard = Row(11, EnemyFormWire.AdapterWizardSpin, 2,
            EnemyFormWire.FlagWizardCharmed, 1);
        byte[] charmedPacket = EnemyFormWire.Build(Revision, new[] { charmedWizard }, 0, 1);
        Check(charmedPacket != null && EnemyFormWire.Valid(charmedPacket, Revision)
            && EnemyFormWire.TryRead(charmedPacket, 0, out back)
            && (back.flags & EnemyFormWire.FlagWizardCharmed) != 0,
            "WizardSpin native charm flag survives encoding and validation");
        Check(EnemyFormWire.Build(Revision,
            new[] { Row(11, EnemyFormWire.AdapterKeybullet, 2, EnemyFormWire.FlagWizardCharmed, 1) }, 0, 1) == null,
            "WizardSpin charm flag is not accepted on ordinary adapters");
        Check((EnemyFormWire.FlagDisplacerOutline & ~EnemyFormWire.FlagMask) != 0,
            "Displacer outline bit is adapter-specific");
        Check((EnemyFormWire.FlagDisplacerOverrideMaterial & ~EnemyFormWire.FlagMask) != 0,
            "Displacer material bit is adapter-specific");
        Check((EnemyFormWire.FlagDisplacerImage & ~EnemyFormWire.FlagMask) != 0,
            "Displacer image role bit is adapter-specific");
        EnemyFormWire.Record displacer = Row(10, EnemyFormWire.AdapterDisplacer, 102,
            (byte)(EnemyFormWire.FlagDisplacerOutline | EnemyFormWire.FlagDisplacerOverrideMaterial
                | EnemyFormWire.FlagDisplacerImage), 1);
        displacer.shadowAlpha = 153;
        byte[] displacerPacket = EnemyFormWire.Build(Revision, new[] { displacer }, 0, 1);
        Check(displacerPacket != null && EnemyFormWire.TryRead(displacerPacket, 0, out back)
            && back.shadowAlpha == 153 && back.state == 102,
            "Displacer body fade and shadow alpha round trip independently");
        EnemyFormWire.Record badDisplacerFlags = Row(10, EnemyFormWire.AdapterDisplacer, 102,
            EnemyFormWire.FlagTransitioning, 1);
        Check(EnemyFormWire.Build(Revision, new[] { badDisplacerFlags }, 0, 1) == null,
            "Displacer form rejects unrelated transition flags");
        EnemyFormWire.Record badRegularShadow = Row(10, EnemyFormWire.AdapterKeybullet, 2, 0, 1);
        badRegularShadow.shadowAlpha = 1;
        Check(EnemyFormWire.Build(Revision, new[] { badRegularShadow }, 0, 1) == null,
            "ordinary adapters keep the added shadow byte reserved");
        Check((EnemyFormWire.AdapterMask & EnemyFormWire.AdapterNone) == 0, "adapter mask excludes none");
        for (byte a = 1; a <= 7; a++) Check(EnemyFormWire.AdapterKnown(a), "adapter " + a + " is known");

        Console.WriteLine("OK " + checks + " checks");
        return 0;
    }
}
